namespace YunCai.Modules.Ledgers.Application
{
    /// <summary>核算项目余额表账页投影的一列。</summary>
    public sealed class AssistBalanceColumnDto
    {
        /// <summary>列标题（借方 / 贷方 / 档案编码 / 数量栏名等）。</summary>
        public required string Title { get; init; }

        /// <summary>一级表头分组；纵向 / 默认为期初余额等，横向为科目「编码 名称」。</summary>
        public string? Group { get; init; }

        /// <summary>二级表头分组；仅横向模式使用（期初余额 / 本期发生 / 期末余额 / 数量 / 本年累计）。</summary>
        public string? SubGroup { get; init; }

        /// <summary>是否为数值列（金额 / 数量）。</summary>
        public bool IsNumeric { get; init; }
    }

    /// <summary>核算项目余额表账页投影的一个单元格；文本与金额皆空即留白。</summary>
    public sealed class AssistBalanceCellDto
    {
        /// <summary>文本内容（编码、名称、单位、合计标签）；数值单元格为空。</summary>
        public string? Text { get; init; }

        /// <summary>金额或数量；未知（null 传播、跨单位禁总、缺档）时为 null，渲染为空白。</summary>
        public decimal? Amount { get; init; }
    }

    /// <summary>核算项目余额表账页投影的一行，单元格与列同序等长。</summary>
    public sealed class AssistBalanceViewRowDto
    {
        /// <summary>按列顺序排列的单元格。</summary>
        public IReadOnlyList<AssistBalanceCellDto> Cells { get; init; } = [];

        /// <summary>是否为末尾合计行。</summary>
        public bool IsTotal { get; init; }
    }

    /// <summary>核算项目余额表的纯账页投影：列定义加行单元格，供前端直接渲染（最多三级表头）。</summary>
    public sealed class AssistBalanceViewDto
    {
        /// <summary>列定义，顺序即渲染顺序。</summary>
        public IReadOnlyList<AssistBalanceColumnDto> Columns { get; init; } = [];

        /// <summary>数据行，末尾至多一条合计行；行单元格与列同序等长。</summary>
        public IReadOnlyList<AssistBalanceViewRowDto> Rows { get; init; } = [];
    }

    /// <summary>
    /// 把核算项目余额表（按科目分段、每科目各档案一行）投影成一张账页表。
    /// 三种模式：默认按档案跨科目汇总，ShowAccount 纵向展开档案 × 科目，
    /// ShowAccount + ShowAccountHorizontal 横向以科目为列组。纯函数，不触数据源。
    /// 金额一律按「展示栏」口径求和：期初 / 期末先合净额再拆借贷，本期发生与本年累计分别加毛借贷；
    /// null（本年数据未知）传播；跨单位数量禁总、留白。
    /// </summary>
    internal static class AssistBalanceView
    {
        private const string OpeningGroup = "期初余额";
        private const string PeriodGroup = "本期发生额";
        private const string EndingGroup = "期末余额";
        private const string QtyGroup = "数量";
        private const string YearGroup = "本年累计";
        private const string DebitTitle = "借方";
        private const string CreditTitle = "贷方";
        private const string TotalLabel = "合计";

        /// <summary>生成账页投影。ShowAccountHorizontal 仅在 ShowAccount 为真时生效。</summary>
        public static AssistBalanceViewDto Project(AssistBalanceDto report, LedgerQueryOptions options)
        {
            var year = options.ShowYearToDate;
            var qty = options.ShowQtyAmount;
            if (options.ShowAccount && options.ShowAccountHorizontal)
            {
                return ProjectHorizontal(report, year, qty);
            }

            if (options.ShowAccount)
            {
                return ProjectVertical(report, year, qty);
            }

            return ProjectDefault(report, year, qty);
        }

        // ---- 单行数值（源行口径） ----

        /// <summary>余额表一个档案行的全部可加数值；本年借贷为可空，null 即未知。</summary>
        private sealed record CellValues(
            decimal OpeningNet,
            decimal PeriodDebit,
            decimal PeriodCredit,
            decimal EndingNet,
            decimal? YearDebit,
            decimal? YearCredit,
            bool HasQty,
            decimal OpeningQty,
            decimal InQty,
            decimal OutQty,
            string? Unit,
            bool MixedQuantity = false);

        private static CellValues Of(AssistBalanceRowDto row, bool year) => new(
            row.OpeningDebit - row.OpeningCredit,
            row.PeriodDebit,
            row.PeriodCredit,
            row.EndingDebit - row.EndingCredit,
            year ? row.YearDebit : null,
            year ? row.YearCredit : null,
            row.IsQuantityAccounted,
            row.OpeningQty,
            row.PeriodInQty,
            row.PeriodOutQty,
            row.Unit);

        /// <summary>跨科目合并：净额与毛额直接加；本年借贷任一端未知即 null；单位取并集。</summary>
        private static CellValues Merge(CellValues a, CellValues b)
        {
            var mixesUnits = a.HasQty && b.HasQty
                && (string.IsNullOrWhiteSpace(a.Unit) || string.IsNullOrWhiteSpace(b.Unit) || a.Unit != b.Unit);
            return new CellValues(
                a.OpeningNet + b.OpeningNet,
                a.PeriodDebit + b.PeriodDebit,
                a.PeriodCredit + b.PeriodCredit,
                a.EndingNet + b.EndingNet,
                Sum(a.YearDebit, b.YearDebit),
                Sum(a.YearCredit, b.YearCredit),
                a.HasQty || b.HasQty,
                a.OpeningQty + b.OpeningQty,
                a.InQty + b.InQty,
                a.OutQty + b.OutQty,
                a.Unit ?? b.Unit,
                a.MixedQuantity || b.MixedQuantity || mixesUnits);
        }

        private static decimal? Sum(decimal? x, decimal? y) => x is null || y is null ? null : x + y;

        // ---- 三种模式 ----

        private static AssistBalanceViewDto ProjectDefault(AssistBalanceDto report, bool year, bool qty)
        {
            var columns = new List<AssistBalanceColumnDto>();
            AddIdentityColumns(columns, report.AssistTypeText);
            AddLinearGroups(columns, year, qty);

            var merged = new Dictionary<(string Code, Guid Id), (string Name, CellValues Values)>();
            foreach (var account in report.Accounts)
            {
                foreach (var row in account.Rows)
                {
                    var v = Of(row, year);
                    var key = (row.Code, row.ItemId);
                    merged[key] = merged.TryGetValue(key, out var old)
                        ? (row.Name, Merge(old.Values, v))
                        : (row.Name, v);
                }
            }

            var entries = merged.OrderBy(x => x.Key.Code, StringComparer.Ordinal).ThenBy(x => x.Key.Id)
                .Select(x => (x.Key.Code, x.Value.Name, AccountCode: (string?)null, AccountName: (string?)null, x.Value.Values))
                .ToList();
            return BuildLinearView(columns, entries, year, qty);
        }

        private static AssistBalanceViewDto ProjectVertical(AssistBalanceDto report, bool year, bool qty)
        {
            var columns = new List<AssistBalanceColumnDto>();
            AddIdentityColumns(columns, report.AssistTypeText);
            columns.Add(new AssistBalanceColumnDto { Title = "科目编码" });
            columns.Add(new AssistBalanceColumnDto { Title = "科目名称" });
            AddLinearGroups(columns, year, qty);

            var entries = report.Accounts
                .SelectMany(a => a.Rows.Select(r => (Code: r.Code, Name: r.Name, AccountCode: (string?)a.Code, AccountName: (string?)a.Name, Values: Of(r, year))))
                .OrderBy(x => x.Code, StringComparer.Ordinal)
                .ThenBy(x => x.AccountCode, StringComparer.Ordinal)
                .ToList();
            return BuildLinearView(columns, entries, year, qty);
        }

        private static AssistBalanceViewDto BuildLinearView(
            List<AssistBalanceColumnDto> columns,
            List<(string Code, string Name, string? AccountCode, string? AccountName, CellValues Values)> entries,
            bool year, bool qty)
        {
            var rows = new List<AssistBalanceViewRowDto>();
            foreach (var e in entries)
            {
                var cells = new List<AssistBalanceCellDto> { Text(e.Code), Text(e.Name) };
                if (e.AccountCode is not null)
                {
                    cells.Add(Text(e.AccountCode));
                    cells.Add(Text(e.AccountName ?? string.Empty));
                }

                AppendValueCells(cells, e.Values, year, qty);

                rows.Add(new AssistBalanceViewRowDto { Cells = cells });
            }

            if (rows.Count == 0)
            {
                return new AssistBalanceViewDto { Columns = columns, Rows = rows };
            }

            var total = new List<AssistBalanceCellDto> { Text(string.Empty), Text(TotalLabel) };
            if (entries.Count > 0 && entries[0].AccountCode is not null)
            {
                total.Add(Text(string.Empty));
                total.Add(Text(string.Empty));
            }

            AppendLinearTotalCells(total, entries.Select(e => e.Values).ToList(), year, qty);
            return new AssistBalanceViewDto { Columns = columns, Rows = [.. rows, new AssistBalanceViewRowDto { Cells = total, IsTotal = true }] };
        }

        private static AssistBalanceViewDto ProjectHorizontal(AssistBalanceDto report, bool year, bool qty)
        {
            var columns = new List<AssistBalanceColumnDto>();
            AddIdentityColumns(columns, report.AssistTypeText);
            var accountGroups = report.Accounts
                .Select(a => (Code: a.Code, Title: $"{a.Code} {a.Name}"))
                .OrderBy(a => a.Code, StringComparer.Ordinal)
                .ToList();
            foreach (var group in accountGroups)
            {
                AddHorizontalGroup(columns, group.Title, year, qty);
            }

            // 档案 →（科目编码 → 行值），档案按编码排序，科目缺档留空。
            var byItem = new Dictionary<(string Code, Guid Id), (string Name, Dictionary<string, CellValues> PerAccount)>();
            foreach (var account in report.Accounts)
            {
                foreach (var row in account.Rows)
                {
                    var key = (row.Code, row.ItemId);
                    if (!byItem.TryGetValue(key, out var entry))
                    {
                        entry = (row.Name, new Dictionary<string, CellValues>(StringComparer.Ordinal));
                        byItem[key] = entry;
                    }

                    entry.PerAccount[account.Code] = entry.PerAccount.TryGetValue(account.Code, out var prev)
                        ? Merge(prev, Of(row, year))
                        : Of(row, year);
                }
            }

            var rows = new List<AssistBalanceViewRowDto>();
            foreach (var (key, (name, perAccount)) in byItem.OrderBy(x => x.Key.Code, StringComparer.Ordinal).ThenBy(x => x.Key.Id))
            {
                var cells = new List<AssistBalanceCellDto> { Text(key.Code), Text(name) };
                foreach (var group in accountGroups)
                {
                    if (perAccount.TryGetValue(group.Code, out var v))
                    {
                        AppendValueCells(cells, v, year, qty);
                    }
                    else
                    {
                        for (var i = 0; i < GroupWidth(year, qty); i++)
                        {
                            cells.Add(Blank());
                        }
                    }
                }

                rows.Add(new AssistBalanceViewRowDto { Cells = cells });
            }

            if (rows.Count == 0)
            {
                return new AssistBalanceViewDto { Columns = columns, Rows = rows };
            }

            var totalCells = new List<AssistBalanceCellDto> { Text(string.Empty), Text(TotalLabel) };
            foreach (var group in accountGroups)
            {
                var vals = byItem.Values
                    .Select(e => e.PerAccount.TryGetValue(group.Code, out var v) ? (CellValues?)v : null)
                    .Where(v => v is not null)
                    .Select(v => v!)
                    .ToList();
                AppendLinearTotalCells(totalCells, vals, year, qty);
            }

            return new AssistBalanceViewDto { Columns = columns, Rows = [.. rows, new AssistBalanceViewRowDto { Cells = totalCells, IsTotal = true }] };
        }

        // ---- 列与单元格 ----

        private static void AddIdentityColumns(List<AssistBalanceColumnDto> columns, string category)
        {
            columns.Add(new AssistBalanceColumnDto { Title = $"{category}编码" });
            columns.Add(new AssistBalanceColumnDto { Title = $"{category}名称" });
        }

        /// <summary>纵向 / 默认模式的数值列组：group 为期初 / 本期 / 期末 / 数量 / 本年累计，subGroup 为空。</summary>
        private static void AddLinearGroups(List<AssistBalanceColumnDto> columns, bool year, bool qty)
        {
            AddPair(columns, OpeningGroup, null);
            AddPair(columns, PeriodGroup, null);
            AddPair(columns, EndingGroup, null);
            if (qty)
            {
                AddQtyColumns(columns, QtyGroup, null);
            }

            if (year)
            {
                AddPair(columns, YearGroup, null);
            }
        }

        /// <summary>横向模式一个科目组内的列：group 为科目，subGroup 为期初 / 本期 / 期末 / 数量 / 本年累计。</summary>
        private static void AddHorizontalGroup(List<AssistBalanceColumnDto> columns, string accountTitle, bool year, bool qty)
        {
            AddPair(columns, accountTitle, OpeningGroup);
            AddPair(columns, accountTitle, PeriodGroup);
            AddPair(columns, accountTitle, EndingGroup);
            if (qty)
            {
                AddQtyColumns(columns, accountTitle, QtyGroup);
            }

            if (year)
            {
                AddPair(columns, accountTitle, YearGroup);
            }
        }

        private static void AddPair(List<AssistBalanceColumnDto> columns, string group, string? subGroup)
        {
            columns.Add(new AssistBalanceColumnDto { Title = DebitTitle, Group = group, SubGroup = subGroup, IsNumeric = true });
            columns.Add(new AssistBalanceColumnDto { Title = CreditTitle, Group = group, SubGroup = subGroup, IsNumeric = true });
        }

        private static void AddQtyColumns(List<AssistBalanceColumnDto> columns, string group, string? subGroup)
        {
            columns.Add(new AssistBalanceColumnDto { Title = "单位", Group = group, SubGroup = subGroup });
            foreach (var title in new[] { "期初数量", "本期收入", "本期发出", "结存数量" })
            {
                columns.Add(new AssistBalanceColumnDto { Title = title, Group = group, SubGroup = subGroup, IsNumeric = true });
            }
        }

        /// <summary>一个科目组（横向）的列宽。</summary>
        private static int GroupWidth(bool year, bool qty) => 6 + (qty ? 5 : 0) + (year ? 2 : 0);

        /// <summary>按 期初→本期→期末→[数量]→[本年累计] 追加单元格，与列构造顺序一致。</summary>
        private static void AppendValueCells(List<AssistBalanceCellDto> cells, CellValues v, bool year, bool qty)
        {
            AppendSplit(cells, v.OpeningNet);
            cells.Add(Num(v.PeriodDebit));
            cells.Add(Num(v.PeriodCredit));
            AppendSplit(cells, v.EndingNet);
            if (qty)
            {
                AppendQtyCells(cells, v);
            }

            if (year)
            {
                cells.Add(Opt(v.YearDebit));
                cells.Add(Opt(v.YearCredit));
            }
        }

        private static void AppendQtyCells(List<AssistBalanceCellDto> cells, CellValues v)
        {
            cells.Add(Text(v.HasQty && !v.MixedQuantity ? v.Unit ?? string.Empty : string.Empty));
            if (!v.HasQty || v.MixedQuantity)
            {
                cells.Add(Blank());
                cells.Add(Blank());
                cells.Add(Blank());
                cells.Add(Blank());
            }
            else
            {
                cells.Add(Num(v.OpeningQty));
                cells.Add(Num(v.InQty));
                cells.Add(Num(v.OutQty));
                cells.Add(Num(v.OpeningQty + v.InQty - v.OutQty));
            }
        }

        /// <summary>合计按展示栏分别相加，数量仅汇总单位一致的记录。</summary>
        private static void AppendLinearTotalCells(List<AssistBalanceCellDto> cells, List<CellValues> vals, bool year, bool qty)
        {
            AppendTotalSplit(cells, vals.Select(v => BalanceAmounts.SplitBySign(v.OpeningNet)));
            AppendTotalPair(cells, vals.Select(v => v.PeriodDebit), vals.Select(v => v.PeriodCredit));
            AppendTotalSplit(cells, vals.Select(v => BalanceAmounts.SplitBySign(v.EndingNet)));
            if (qty)
            {
                var quantities = vals.Where(v => v.HasQty).ToArray();
                if (quantities.Length == 0)
                {
                    cells.AddRange(Enumerable.Repeat(Blank(), 5));
                }
                else
                {
                    var totalQty = quantities.Aggregate(Merge);
                    AppendQtyCells(cells, totalQty with
                    {
                        MixedQuantity = totalQty.MixedQuantity || string.IsNullOrWhiteSpace(totalQty.Unit),
                    });
                }
            }

            if (year)
            {
                AppendTotalOptPair(cells, vals.Select(v => v.YearDebit), vals.Select(v => v.YearCredit));
            }
        }

        private static void AppendTotalSplit(
            List<AssistBalanceCellDto> cells, IEnumerable<(decimal Debit, decimal Credit)> splits)
        {
            var list = splits.ToList();
            cells.Add(Num(list.Sum(s => s.Debit)));
            cells.Add(Num(list.Sum(s => s.Credit)));
        }

        private static void AppendTotalPair(
            List<AssistBalanceCellDto> cells, IEnumerable<decimal> debits, IEnumerable<decimal> credits)
        {
            cells.Add(Num(debits.Sum()));
            cells.Add(Num(credits.Sum()));
        }

        /// <summary>本年合计：全部未知保持未知；已知与未知相加结果未知（传播）。</summary>
        private static void AppendTotalOptPair(
            List<AssistBalanceCellDto> cells, IEnumerable<decimal?> debits, IEnumerable<decimal?> credits)
        {
            cells.Add(TotalOpt(debits));
            cells.Add(TotalOpt(credits));
        }

        private static AssistBalanceCellDto TotalOpt(IEnumerable<decimal?> values)
        {
            var list = values.ToList();
            if (list.Count == 0 || list.All(v => v is null))
            {
                return Blank();
            }

            return list.Any(v => v is null) ? Blank() : Num(list.Sum(v => v!.Value));
        }

        private static void AppendSplit(List<AssistBalanceCellDto> cells, decimal net)
        {
            var (debit, credit) = BalanceAmounts.SplitBySign(net);
            cells.Add(Num(debit));
            cells.Add(Num(credit));
        }

        private static AssistBalanceCellDto Text(string value) => new() { Text = value };

        private static AssistBalanceCellDto Num(decimal value) => new() { Amount = value };

        private static AssistBalanceCellDto Opt(decimal? value) => value is null ? Blank() : new AssistBalanceCellDto { Amount = value };

        private static AssistBalanceCellDto Blank() => new();
    }
}
