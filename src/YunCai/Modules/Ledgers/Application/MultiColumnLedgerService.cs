using YunCai.Modules.Accounting.Domain;

namespace YunCai.Modules.Ledgers.Application
{
    /// <summary>多栏账的栏头：一个明细科目占一栏。</summary>
    public sealed class MultiColumnHeaderDto
    {
        /// <summary>科目编码。</summary>
        public required string Code { get; init; }

        /// <summary>科目名称。</summary>
        public required string Name { get; init; }
    }

    /// <summary>多栏账的一行。各栏金额与 <see cref="MultiColumnDto.Columns"/> 按顺序一一对应。</summary>
    public sealed class MultiColumnRowDto
    {
        /// <summary>行种类（期初 / 逐笔 / 本月合计 / 本年累计 / 期末余额）。</summary>
        public SubsidiaryRowKind Kind { get; init; }

        /// <summary>凭证日期（期初行为查询起始日，合计行为月末）。</summary>
        public string? Date { get; init; }

        /// <summary>凭证字号（期初与合计行为空）。</summary>
        public string? VoucherNo { get; init; }

        /// <summary>摘要。合计行显示「本月合计」「本年累计」「期末余额」。</summary>
        public required string Summary { get; init; }

        /// <summary>本科目借方发生额（红字为负）。</summary>
        public decimal Debit { get; init; }

        /// <summary>本科目贷方发生额（红字为负）。</summary>
        public decimal Credit { get; init; }

        /// <summary>各栏目发生额，按主科目方向取号（红字为负），不再拆借/贷两栏。</summary>
        public IReadOnlyList<decimal> Amounts { get; init; } = [];

        /// <summary>余额方向：余额为零出「平」，否则出科目本身的借贷方向。</summary>
        public string? Direction { get; init; }

        /// <summary>逐笔滚动余额，带符号（红字为负）。</summary>
        public decimal? Balance { get; init; }
    }

    /// <summary>多栏账：单一科目的逐笔发生额按明细科目分栏列示。</summary>
    public sealed class MultiColumnDto
    {
        /// <summary>页头公共信息。</summary>
        public required LedgerMetaDto Meta { get; init; }

        /// <summary>主科目编码。</summary>
        public required string Code { get; init; }

        /// <summary>主科目名称。</summary>
        public required string Name { get; init; }

        /// <summary>主科目全名路径，如「管理费用 / 办公费」。</summary>
        public required string Path { get; init; }

        /// <summary>栏目分组标题：主科目余额方向为借时「借方」，为贷时「贷方」。</summary>
        public required string ColumnDirection { get; init; }

        /// <summary>栏头：主科目的直接下级科目；主科目为明细科目时只有其自身一栏。</summary>
        public IReadOnlyList<MultiColumnHeaderDto> Columns { get; init; } = [];

        /// <summary>行序列：期初 → 逐月（逐笔 → 本月合计 → 本年累计 → 期末余额）。</summary>
        public IReadOnlyList<MultiColumnRowDto> Rows { get; init; } = [];
    }

    /// <summary>
    /// 多栏账应用服务：选定一个科目（如 5602 管理费用），把其下级科目展开成栏，逐笔登记到对应栏。
    /// 每栏只出一个带符号金额（按主科目方向取号，红字为负），与主流代账软件多栏账同一口径。
    /// 与其他明细类账页一样，装载区间向前扩展到本年 1 月 1 日，以支撑逐笔余额与「本年累计」；
    /// 行序列按自然月推进，区间内没有发生额的月份同样出「本月合计」「本年累计」「期末余额」，口径与明细账一致。
    /// </summary>
    public sealed class MultiColumnLedgerService
    {
        private readonly LedgerDataSetFactory _factory;

        public MultiColumnLedgerService(LedgerDataSetFactory factory)
        {
            _factory = factory;
        }

        /// <summary>生成多栏账。</summary>
        public async Task<MultiColumnDto> GetAsync(Guid accountSetId, LedgerQueryOptions options, CancellationToken cancellationToken = default)
        {
            var (rangeStart, rangeEnd) = await _factory.ResolveRangeAsync(accountSetId, options, cancellationToken);
            var dataSet = await _factory.LoadAsync(
                accountSetId,
                options with { StartDate = new DateOnly(rangeStart.Year, 1, 1), EndDate = rangeEnd },
                cancellationToken);

            var account = options.SingleAccountId is { } singleAccountId
                ? dataSet.AccountsById.GetValueOrDefault(singleAccountId) ?? throw new LedgerException("选定的科目不属于当前账套。")
                : DefaultAccount(dataSet);

            var subtreeIds = dataSet.SubtreeAccountIds(account);
            var factsByAccount = dataSet.Facts.ToLookup(f => f.AccountId);
            var facts = SubsidiaryLedgerService.OrderFacts(subtreeIds.SelectMany(id => factsByAccount[id]));

            // 栏次取直接下级；主科目为明细科目时退化为单栏；本级直接挂账时追加「本级」栏，
            // 使逐笔金额不会因找不到所属栏而丢失。
            var children = dataSet.Accounts
                .Where(a => a.ParentId == account.Id)
                .OrderBy(a => a.Code, StringComparer.Ordinal)
                .ToList();
            var columns = children.Count > 0 ? new List<Account>(children) : new List<Account> { account };
            var columnIndex = new Dictionary<Guid, int>();
            for (var i = 0; i < columns.Count; i++)
            {
                columnIndex[columns[i].Id] = i;
            }

            if (children.Count > 0 && facts.Any(f => f.AccountId == account.Id))
            {
                columnIndex[account.Id] = columns.Count;
                columns.Add(account);
            }

            var cellOf = (Guid accountId) => ResolveColumnIndex(dataSet, columnIndex, accountId);
            var priorNet = facts.Where(f => f.Date < rangeStart).Sum(f => f.NetDebit);
            var openingNet = subtreeIds.Sum(id => dataSet.OpeningByAccount.GetValueOrDefault(id)) + priorNet;
            var keyword = options.SummaryKeyword?.Trim();

            // 栏目金额按主科目方向取号：借方科目以「借 - 贷」为正，贷方科目相反，红字直接出负数。
            var creditSide = account.Direction == BalanceDirection.Credit;
            var sign = creditSide ? -1m : 1m;
            var directionText = creditSide ? "贷" : "借";

            var yearAmounts = new decimal[columns.Count];
            decimal yearDebit = 0m, yearCredit = 0m;
            var index = 0;

            // openingNet 已是查询起始日的余额，起始月之前的事实只补进「本年累计」，不重复滚入余额。
            while (index < facts.Count && facts[index].Date < rangeStart)
            {
                var fact = facts[index++];
                yearAmounts[cellOf(fact.AccountId)] += sign * fact.NetDebit;
                yearDebit += fact.Debit;
                yearCredit += fact.Credit;
            }

            // 期初行的借贷与各栏都是本年初至期初的累计发生额，余额列才是真实期初净额（与总账同一口径）。
            var rows = new List<MultiColumnRowDto>
            {
                new MultiColumnRowDto
                {
                    Kind = SubsidiaryRowKind.Opening,
                    Date = rangeStart.ToString("yyyy-MM-dd"),
                    Summary = "期初余额",
                    Debit = yearDebit,
                    Credit = yearCredit,
                    Amounts = (decimal[])yearAmounts.Clone(),
                    Direction = openingNet == 0m ? "平" : directionText,
                    Balance = openingNet,
                },
            };

            var running = openingNet;
            var year = rangeStart.Year;
            var lastMonth = new DateOnly(rangeEnd.Year, rangeEnd.Month, 1);
            for (var monthStart = rangeStart; monthStart <= lastMonth; monthStart = monthStart.AddMonths(1))
            {
                if (monthStart.Year != year)
                {
                    year = monthStart.Year;
                    Array.Fill(yearAmounts, 0m);
                    yearDebit = 0m;
                    yearCredit = 0m;
                }

                var period = monthStart.Year * 100 + monthStart.Month;
                var monthAmounts = new decimal[columns.Count];
                decimal monthDebit = 0m, monthCredit = 0m;

                while (index < facts.Count && facts[index].Period == period)
                {
                    var fact = facts[index++];
                    // 逐笔滚动按全量事实推进，摘要关键字只影响是否列示该行。
                    running += fact.NetDebit;
                    var cell = cellOf(fact.AccountId);
                    var amount = sign * fact.NetDebit;
                    monthAmounts[cell] += amount;
                    yearAmounts[cell] += amount;
                    monthDebit += fact.Debit;
                    monthCredit += fact.Credit;
                    yearDebit += fact.Debit;
                    yearCredit += fact.Credit;

                    if (keyword is { Length: > 0 } && !fact.Summary.Contains(keyword, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    var amounts = new decimal[columns.Count];
                    amounts[cell] = amount;
                    rows.Add(new MultiColumnRowDto
                    {
                        Kind = SubsidiaryRowKind.Entry,
                        Date = fact.Date.ToString("yyyy-MM-dd"),
                        VoucherNo = fact.VoucherNo,
                        Summary = fact.Summary,
                        Debit = fact.Debit,
                        Credit = fact.Credit,
                        Amounts = amounts,
                        Direction = running == 0m ? "平" : directionText,
                        Balance = running,
                    });
                }

                // 区间内没有发生额的月份也出三行合计，行序列按自然月连续，与明细账一致。
                var monthEnd = monthStart.AddMonths(1).AddDays(-1);
                rows.Add(TotalRow(SubsidiaryRowKind.MonthTotal, "本月合计", monthEnd, monthDebit, monthCredit, monthAmounts, running, directionText));
                rows.Add(TotalRow(SubsidiaryRowKind.YearTotal, "本年累计", monthEnd, yearDebit, yearCredit, yearAmounts, running, directionText));
                // 每月收尾一行期末余额：只填方向与余额，各栏留空，避免与逐笔行重复。
                rows.Add(TotalRow(SubsidiaryRowKind.EndingBalance, "期末余额", monthEnd, 0m, 0m, new decimal[columns.Count], running, directionText));
            }

            return new MultiColumnDto
            {
                Meta = LedgerMetaDto.From(dataSet, rangeStart, rangeEnd),
                Code = account.Code,
                Name = account.Name,
                Path = dataSet.AccountPath(account),
                ColumnDirection = creditSide ? "贷方" : "借方",
                Columns = columns.Select(c => new MultiColumnHeaderDto { Code = c.Code, Name = c.Name }).ToList(),
                Rows = rows,
            };
        }

        /// <summary>
        /// 未指定科目时的默认科目：多栏账是给费用类科目看的，按编码取第一个「有下级科目、余额方向为借、
        /// 本年有发生额或年初有余额」的损益/成本类科目（典型即管理费用）。这样页面一打开就有内容，
        /// 不必先选科目。都找不到时仍要求手选。
        /// </summary>
        private static Account DefaultAccount(LedgerDataSet dataSet)
        {
            foreach (var candidate in dataSet.Accounts)
            {
                if (candidate.Direction != BalanceDirection.Debit
                    || candidate.Category is not (AccountCategory.ProfitAndLoss or AccountCategory.Cost))
                {
                    continue;
                }

                var subtree = dataSet.SubtreeAccountIds(candidate);
                if (subtree.Count <= 1)
                {
                    continue;
                }

                // 装载区间从本年 1 月 1 日起，因此这里的发生额就是本年累计、期初就是年初余额。
                if (dataSet.Facts.Any(fact => fact.AccountId != candidate.Id && subtree.Contains(fact.AccountId))
                    || subtree.Sum(id => dataSet.OpeningByAccount.GetValueOrDefault(id)) != 0m)
                {
                    return candidate;
                }
            }

            throw new LedgerException("多栏账需要先选择科目。");
        }

        private static MultiColumnRowDto TotalRow(
            SubsidiaryRowKind kind,
            string label,
            DateOnly date,
            decimal debit,
            decimal credit,
            decimal[] amounts,
            decimal running,
            string directionText) => new()
        {
            Kind = kind,
            Date = date.ToString("yyyy-MM-dd"),
            Summary = label,
            Debit = debit,
            Credit = credit,
            Amounts = (decimal[])amounts.Clone(),
            Direction = running == 0m ? "平" : directionText,
            Balance = running,
        };

        /// <summary>把分录科目归到最近的祖先栏：分录可登记在比栏次更明细的科目上。</summary>
        private static int ResolveColumnIndex(LedgerDataSet dataSet, Dictionary<Guid, int> columnIndex, Guid accountId)
        {
            var current = dataSet.AccountsById.GetValueOrDefault(accountId);
            while (current is not null)
            {
                if (columnIndex.TryGetValue(current.Id, out var index))
                {
                    return index;
                }

                current = current.ParentId is { } parentId ? dataSet.AccountsById.GetValueOrDefault(parentId) : null;
            }

            throw new LedgerException("科目层级数据不完整，无法分栏。");
        }
    }
}
