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
        /// <summary>行种类（期初 / 逐笔 / 本月合计 / 本年累计）。</summary>
        public SubsidiaryRowKind Kind { get; init; }

        /// <summary>凭证日期（期初行为空）。</summary>
        public string? Date { get; init; }

        /// <summary>凭证字号（期初行为空）。</summary>
        public string? VoucherNo { get; init; }

        /// <summary>摘要。合计行显示「本月合计」「本年累计」。</summary>
        public required string Summary { get; init; }

        /// <summary>各栏借方金额。</summary>
        public IReadOnlyList<decimal> Debits { get; init; } = [];

        /// <summary>各栏贷方金额。</summary>
        public IReadOnlyList<decimal> Credits { get; init; } = [];

        /// <summary>余额方向：借 / 贷 / 平（合计行为空）。</summary>
        public string? Direction { get; init; }

        /// <summary>余额金额（合计行为空）。</summary>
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

        /// <summary>栏头：主科目的直接下级科目；主科目为明细科目时只有其自身一栏。</summary>
        public IReadOnlyList<MultiColumnHeaderDto> Columns { get; init; } = [];

        /// <summary>行序列：期初 → 逐笔（每月末「本月合计」）→「本年累计」。</summary>
        public IReadOnlyList<MultiColumnRowDto> Rows { get; init; } = [];

        /// <summary>区间内借方总计。</summary>
        public decimal TotalDebit { get; init; }

        /// <summary>区间内贷方总计。</summary>
        public decimal TotalCredit { get; init; }
    }

    /// <summary>
    /// 多栏账应用服务：选定一个科目（如 5602 管理费用），把其下级科目展开成栏，逐笔登记到对应栏。
    /// 与其他明细类账页一样，装载区间向前扩展到本年 1 月 1 日，以支撑逐笔余额与「本年累计」；
    /// 行序列按自然月推进，区间内没有发生额的月份同样出「本月合计」「本年累计」，口径与明细账一致。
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

            var yearDebits = new decimal[columns.Count];
            var yearCredits = new decimal[columns.Count];
            var index = 0;

            // openingNet 已是查询起始日的余额，起始月之前的事实只补进「本年累计」，不重复滚入余额。
            while (index < facts.Count && facts[index].Date < rangeStart)
            {
                var fact = facts[index++];
                var cell = cellOf(fact.AccountId);
                yearDebits[cell] += fact.Debit;
                yearCredits[cell] += fact.Credit;
            }

            // 期初行余额列是期初余额，各栏借贷是本年初至期初的累计发生额（与明细账同一口径）。
            var rows = new List<MultiColumnRowDto>
            {
                new MultiColumnRowDto
                {
                    Kind = SubsidiaryRowKind.Opening,
                    Date = rangeStart.ToString("yyyy-MM-dd"),
                    Summary = "期初余额",
                    Debits = (decimal[])yearDebits.Clone(),
                    Credits = (decimal[])yearCredits.Clone(),
                    Direction = LedgerDirectionText.Of(openingNet),
                    Balance = Math.Abs(openingNet),
                },
            };

            var running = openingNet;
            var year = rangeStart.Year;
            decimal rangeDebit = 0m, rangeCredit = 0m;
            var lastMonth = new DateOnly(rangeEnd.Year, rangeEnd.Month, 1);
            for (var monthStart = rangeStart; monthStart <= lastMonth; monthStart = monthStart.AddMonths(1))
            {
                if (monthStart.Year != year)
                {
                    year = monthStart.Year;
                    Array.Fill(yearDebits, 0m);
                    Array.Fill(yearCredits, 0m);
                }

                var period = monthStart.Year * 100 + monthStart.Month;
                var monthDebits = new decimal[columns.Count];
                var monthCredits = new decimal[columns.Count];

                while (index < facts.Count && facts[index].Period == period)
                {
                    var fact = facts[index++];
                    // 逐笔滚动按全量事实推进，摘要关键字只影响是否列示该行。
                    running += fact.NetDebit;
                    var cell = cellOf(fact.AccountId);
                    monthDebits[cell] += fact.Debit;
                    monthCredits[cell] += fact.Credit;
                    yearDebits[cell] += fact.Debit;
                    yearCredits[cell] += fact.Credit;
                    rangeDebit += fact.Debit;
                    rangeCredit += fact.Credit;

                    if (keyword is { Length: > 0 } && !fact.Summary.Contains(keyword, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    var debits = new decimal[columns.Count];
                    var credits = new decimal[columns.Count];
                    debits[cell] = fact.Debit;
                    credits[cell] = fact.Credit;
                    rows.Add(new MultiColumnRowDto
                    {
                        Kind = SubsidiaryRowKind.Entry,
                        Date = fact.Date.ToString("yyyy-MM-dd"),
                        VoucherNo = fact.VoucherNo,
                        Summary = fact.Summary,
                        Debits = debits,
                        Credits = credits,
                        Direction = LedgerDirectionText.Of(running),
                        Balance = Math.Abs(running),
                    });
                }

                // 区间内没有发生额的月份也出两行合计，行序列按自然月连续，与明细账一致。
                var monthEnd = monthStart.AddMonths(1).AddDays(-1);
                rows.Add(TotalRow("本月合计", monthEnd, monthDebits, monthCredits, running));
                rows.Add(TotalRow("本年累计", monthEnd, yearDebits, yearCredits, running));
            }

            // 收尾一行期末余额：只填方向与余额，各栏留空（与主流代账软件多栏账一致）。
            rows.Add(new MultiColumnRowDto
            {
                Kind = SubsidiaryRowKind.EndingBalance,
                Date = rangeEnd.ToString("yyyy-MM-dd"),
                Summary = "期末余额",
                Debits = new decimal[columns.Count],
                Credits = new decimal[columns.Count],
                Direction = LedgerDirectionText.Of(running),
                Balance = Math.Abs(running),
            });

            return new MultiColumnDto
            {
                Meta = LedgerMetaDto.From(dataSet, rangeStart, rangeEnd),
                Code = account.Code,
                Name = account.Name,
                Path = dataSet.AccountPath(account),
                Columns = columns.Select(c => new MultiColumnHeaderDto { Code = c.Code, Name = c.Name }).ToList(),
                Rows = rows,
                TotalDebit = rangeDebit,
                TotalCredit = rangeCredit,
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

        private static MultiColumnRowDto TotalRow(string label, DateOnly date, decimal[] debits, decimal[] credits, decimal running) => new()
        {
            Kind = label == "本年累计" ? SubsidiaryRowKind.YearTotal : SubsidiaryRowKind.MonthTotal,
            Date = date.ToString("yyyy-MM-dd"),
            Summary = label,
            Debits = (decimal[])debits.Clone(),
            Credits = (decimal[])credits.Clone(),
            Direction = LedgerDirectionText.Of(running),
            Balance = Math.Abs(running),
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
