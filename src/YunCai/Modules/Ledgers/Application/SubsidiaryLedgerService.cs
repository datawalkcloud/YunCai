using YunCai.Modules.Accounting.Domain;

namespace YunCai.Modules.Ledgers.Application
{
    /// <summary>明细账行种类。</summary>
    public enum SubsidiaryRowKind
    {
        /// <summary>逐笔发生额。</summary>
        Entry = 0,

        /// <summary>期初余额行（不参与发生额合计）。</summary>
        Opening = 1,

        /// <summary>本月合计。</summary>
        MonthTotal = 2,

        /// <summary>本年累计。</summary>
        YearTotal = 3,

        /// <summary>期末余额行（只填方向与余额，多栏账收尾用）。</summary>
        EndingBalance = 4,
    }

    /// <summary>明细账的一行。</summary>
    public sealed class SubsidiaryLedgerRowDto
    {
        /// <summary>行种类。</summary>
        public SubsidiaryRowKind Kind { get; init; }

        /// <summary>凭证日期（期初行为空）。</summary>
        public string? Date { get; init; }

        /// <summary>凭证字号，如「记-1」（期初行为空）。</summary>
        public string? VoucherNo { get; init; }

        /// <summary>摘要。合计行显示「本月合计」「本年累计」。</summary>
        public string Summary { get; init; } = null!;

        /// <summary>对方科目（查询条件开启「显示对方科目」时填充）。</summary>
        public string? CounterAccount { get; init; }

        /// <summary>借方金额（本位币）。</summary>
        public decimal Debit { get; init; }

        /// <summary>贷方金额（本位币）。</summary>
        public decimal Credit { get; init; }

        /// <summary>借方原币（按币种查看时填充；综合本位币口径为 0）。</summary>
        public decimal DebitForeign { get; init; }

        /// <summary>贷方原币（按币种查看时填充；综合本位币口径为 0）。</summary>
        public decimal CreditForeign { get; init; }

        /// <summary>结存原币（按币种查看时填充；综合本位币口径为 0）。</summary>
        public decimal BalanceForeign { get; init; }

        /// <summary>借方数量（数量金额式；非数量行 / 未开启为 0）。</summary>
        public decimal DebitQty { get; init; }

        /// <summary>借方单价（数量金额式）。</summary>
        public decimal DebitPrice { get; init; }

        /// <summary>贷方数量（数量金额式）。</summary>
        public decimal CreditQty { get; init; }

        /// <summary>贷方单价（数量金额式）。</summary>
        public decimal CreditPrice { get; init; }

        /// <summary>结存数量（数量金额式；按科目自然方向带符号）。</summary>
        public decimal BalanceQty { get; init; }

        /// <summary>结存单价（数量金额式；= 结存金额 ÷ 结存数量，结存数量为 0 时为 0）。</summary>
        public decimal BalancePrice { get; init; }

        /// <summary>余额方向：借 / 贷 / 平。</summary>
        public string? Direction { get; init; }

        /// <summary>余额金额（按方向取绝对值）。</summary>
        public decimal? Balance { get; init; }
    }

    /// <summary>明细账的一个科目段。</summary>
    public sealed class SubsidiaryLedgerAccountDto
    {
        /// <summary>科目编码。</summary>
        public string Code { get; init; } = null!;

        /// <summary>科目名称。</summary>
        public string Name { get; init; } = null!;

        /// <summary>该科目在查询区间内的借方合计（本位币）。</summary>
        public decimal TotalDebit { get; init; }

        /// <summary>该科目在查询区间内的贷方合计（本位币）。</summary>
        public decimal TotalCredit { get; init; }

        /// <summary>该科目区间内借方原币合计（按币种查看时填充）。</summary>
        public decimal TotalDebitForeign { get; init; }

        /// <summary>该科目区间内贷方原币合计（按币种查看时填充）。</summary>
        public decimal TotalCreditForeign { get; init; }

        /// <summary>行序列：期初 → 逐笔（每月末插「本月合计」「本年累计」）。</summary>
        public IReadOnlyList<SubsidiaryLedgerRowDto> Rows { get; init; } = [];
    }

    /// <summary>明细账。</summary>
    public sealed class SubsidiaryLedgerDto
    {
        /// <summary>页头公共信息。</summary>
        public required LedgerMetaDto Meta { get; init; }

        /// <summary>查看币种标识（综合本位币为 null）。</summary>
        public Guid? CurrencyId { get; init; }

        /// <summary>查看币种代码（综合本位币为 null）。</summary>
        public string? CurrencyCode { get; init; }

        /// <summary>查看币种名称（综合本位币为 null）。</summary>
        public string? CurrencyName { get; init; }

        /// <summary>各科目的明细账段（按科目编码排序，空段已按显示开关剔除）。</summary>
        public IReadOnlyList<SubsidiaryLedgerAccountDto> Accounts { get; init; } = [];

        /// <summary>
        /// 查询区间内「有数据」的科目编码（本期借/贷任一方向有发生额，或期末余额不为零），
        /// 不受「余额为0不显示」等显示开关影响，供页面右侧科目树裁剪：表体被隐藏的科目仍留在树上可点选。
        /// </summary>
        public IReadOnlyList<string> ActiveAccountCodes { get; init; } = [];
    }

    /// <summary>
    /// 明细账应用服务：按科目分段投影逐笔余额。
    /// <para>
    /// 为算出「本年累计」，装载区间会向前扩展到查询起始月所在年的 1 月 1 日；
    /// 1 月至查询起始月之间的事实只参与累计与余额滚动，不逐笔列示。
    /// 摘要关键字只影响列示的行，余额滚动始终按全量事实计算，保证逐笔余额连续且末行等于科目余额表期末。
    /// </para>
    /// </summary>
    public sealed class SubsidiaryLedgerService
    {
        private readonly LedgerDataSetFactory _factory;
        private readonly YunCai.Modules.AccountSets.Domain.ICurrencyRepository? _currencies;

        public SubsidiaryLedgerService(LedgerDataSetFactory factory, YunCai.Modules.AccountSets.Domain.ICurrencyRepository? currencies = null)
        {
            _factory = factory;
            _currencies = currencies;
        }

        /// <summary>生成明细账。</summary>
        public async Task<SubsidiaryLedgerDto> GetAsync(Guid accountSetId, LedgerQueryOptions options, CancellationToken cancellationToken = default)
        {
            var (rangeStart, rangeEnd) = await _factory.ResolveRangeAsync(accountSetId, options, cancellationToken);

            // 装载本年 1 月起的事实，以便逐笔滚动余额与「本年累计」都用同一份数据。
            // 注意：因此 dataSet.Balances 的「本期」是年累计口径，本账页一律自行按 rangeStart 切分区间。
            var dataSet = await _factory.LoadAsync(
                accountSetId,
                options with { StartDate = new DateOnly(rangeStart.Year, 1, 1), EndDate = rangeEnd },
                cancellationToken);

            var keyword = options.SummaryKeyword?.Trim();
            var currencyId = options.CurrencyId;
            var accounts = new List<SubsidiaryLedgerAccountDto>();

            foreach (var account in dataSet.SelectAccounts())
            {
                if (BuildSection(dataSet, account, rangeStart, rangeEnd, keyword, options) is { } section)
                {
                    accounts.Add(section);
                }
            }

            // 条件点名了一条编码（总账下钻、左侧科目树点选），而分录直接挂在该上级自身、下级全是空段时，
            // 「只显示明细科目」挑出的下级会被整段裁掉，页面于是空白——回退列该科目自己的合并明细。
            if (accounts.Count == 0 && NamedParentAccount(dataSet, options) is { } named
                && BuildSection(dataSet, named, rangeStart, rangeEnd, keyword, options) is { } fallback)
            {
                accounts.Add(fallback);
            }

            // 右侧科目树的裁剪口径：本期借贷任一方向有发生额，或期末余额不为零；与显示开关无关，
            // 保证表体被开关隐藏、但账上确有往来的科目仍能在树上点进来。
            // dataSet 从本年 1 月起装载，故「期初 + 全部发生净额」即截止 rangeEnd 的期末余额。
            var activeCodes = new SortedSet<string>(StringComparer.Ordinal);
            var netByAccount = new Dictionary<Guid, decimal>();
            var hasPeriodActivity = new HashSet<Guid>();
            foreach (var fact in dataSet.Facts)
            {
                netByAccount[fact.AccountId] = netByAccount.GetValueOrDefault(fact.AccountId) + fact.NetDebit;
                if (fact.Date >= rangeStart && fact.Date <= rangeEnd && (fact.Debit != 0m || fact.Credit != 0m))
                {
                    hasPeriodActivity.Add(fact.AccountId);
                }
            }

            foreach (var (accountId, net) in netByAccount)
            {
                var ending = dataSet.OpeningByAccount.GetValueOrDefault(accountId) + net;
                if (!hasPeriodActivity.Contains(accountId) && ending == 0m)
                {
                    continue;
                }

                if (dataSet.AccountsById.GetValueOrDefault(accountId)?.Code is { } code)
                {
                    activeCodes.Add(code);
                }
            }

            var (currencyCode, currencyName) = await ResolveCurrencyAsync(accountSetId, currencyId, cancellationToken);
            return new SubsidiaryLedgerDto
            {
                Meta = LedgerMetaDto.From(dataSet, rangeStart, rangeEnd),
                CurrencyId = currencyId,
                CurrencyCode = currencyCode,
                CurrencyName = currencyName,
                Accounts = accounts,
                ActiveAccountCodes = activeCodes.ToArray(),
            };
        }

        /// <summary>取查看币种的代码与名称；综合本位币或未注入币别仓储时返回空。</summary>
        private async Task<(string? Code, string? Name)> ResolveCurrencyAsync(Guid accountSetId, Guid? currencyId, CancellationToken cancellationToken)
        {
            if (currencyId is not { } id || _currencies is null)
            {
                return (null, null);
            }

            var currency = await _currencies.GetByIdAsync(accountSetId, id, cancellationToken);
            return (currency?.Code, currency?.Name);
        }

        /// <summary>
        /// 一个科目的明细账段：取其全部下级（含自身直接挂账）的事实合并列示，
        /// 并按显示开关决定是否整段不列（返回 null）。
        /// </summary>
        private static SubsidiaryLedgerAccountDto? BuildSection(
            LedgerDataSet dataSet,
            Account account,
            DateOnly rangeStart,
            DateOnly rangeEnd,
            string? keyword,
            LedgerQueryOptions options)
        {
            var factsByAccount = dataSet.FactsByAccount;
            var currencyId = options.CurrencyId;

            // 按币种查看：只取该币别的分录（含期末调汇的纯本位币调整行，其原币为 0），
            // 期初取该币别口径，逐笔同时滚动「原币」与「本位币」两条余额。
            if (currencyId is { } curId)
            {
                var curFacts = OrderFacts(dataSet.SubtreeAccountIds(account)
                    .SelectMany(id => factsByAccount[id])
                    .Where(f => f.CurrencyId == curId));
                var curOpening = dataSet.GetAccountBalanceInCurrency(account, curId);
                var curPriorLocal = curFacts.Where(f => f.Date < rangeStart).Sum(f => f.NetDebit);
                var curPriorForeign = curFacts.Where(f => f.Date < rangeStart).Sum(f => f.Debit != 0m ? f.ForeignAmount : -f.ForeignAmount);
                var curOpeningLocal = curOpening.OpeningLocalNet + curPriorLocal;
                var curOpeningForeign = curOpening.OpeningForeignNet + curPriorForeign;
                var curInRange = curFacts.Where(f => f.Date >= rangeStart).ToList();
                var curPeriodDebit = curInRange.Sum(f => f.Debit);
                var curPeriodCredit = curInRange.Sum(f => f.Credit);
                var curPeriodDebitForeign = curInRange.Where(f => f.Debit != 0m).Sum(f => f.ForeignAmount);
                var curPeriodCreditForeign = curInRange.Where(f => f.Debit == 0m).Sum(f => f.ForeignAmount);
                var curEndingLocal = curOpeningLocal + curPeriodDebit - curPeriodCredit;

                if (options.HideZeroBalance && curEndingLocal == 0m && curOpeningForeign == 0m && curPeriodDebitForeign == 0m && curPeriodCreditForeign == 0m)
                {
                    return null;
                }

                if (options.HideNoActivity && curPeriodDebit == 0m && curPeriodCredit == 0m && curEndingLocal == 0m)
                {
                    return null;
                }

                if (curInRange.Count == 0 && curOpeningLocal == 0m && curOpeningForeign == 0m && !options.IncludeIdleAccounts)
                {
                    return null;
                }

                return new SubsidiaryLedgerAccountDto
                {
                    Code = account.Code,
                    Name = account.Name,
                    TotalDebit = curPeriodDebit,
                    TotalCredit = curPeriodCredit,
                    TotalDebitForeign = curPeriodDebitForeign,
                    TotalCreditForeign = curPeriodCreditForeign,
                    Rows = BuildRows(dataSet, curFacts, rangeStart, rangeEnd, curOpeningLocal, keyword, options.ShowCounterAccount, options.HideTotalsNoActivity, account.Direction, options.ShowQtyAmount, 0m, curId, curOpeningForeign),
                };
            }

            var facts = OrderFacts(dataSet.SubtreeAccountIds(account).SelectMany(id => factsByAccount[id]));
            var priorNet = facts.Where(f => f.Date < rangeStart).Sum(f => f.NetDebit);
            var priorQty = facts.Where(f => f.Date < rangeStart).Sum(f => f.Debit != 0m ? f.Quantity : -f.Quantity);
            var inRange = facts.Where(f => f.Date >= rangeStart).ToList();
            var periodDebit = inRange.Sum(f => f.Debit);
            var periodCredit = inRange.Sum(f => f.Credit);

            // 期初 = 本年 1 月 1 日的期初（含启用期初与各下级）+ 查询起始月之前的累计净额。
            var openingNet = dataSet.SubtreeAccountIds(account).Sum(id => dataSet.OpeningByAccount.GetValueOrDefault(id)) + priorNet;
            var openingQty = dataSet.SubtreeAccountIds(account).Sum(id => dataSet.OpeningQtyByAccount.GetValueOrDefault(id)) + priorQty;
            var endingNet = openingNet + periodDebit - periodCredit;
            var history = dataSet.PriorFlows(dataSet.SubtreeAccountIds(account));
            var hasQuantity = options.ShowQtyAmount && (openingQty != 0m || inRange.Any(f => f.Quantity != 0m));

            if (options.HideZeroBalance && endingNet == 0m && !hasQuantity)
            {
                return null;
            }

            if (options.HideNoActivity && periodDebit == 0m && periodCredit == 0m && endingNet == 0m && !hasQuantity)
            {
                return null;
            }

            if (inRange.Count == 0 && openingNet == 0m && !hasQuantity && history == default && !options.IncludeIdleAccounts)
            {
                return null;
            }

            return new SubsidiaryLedgerAccountDto
            {
                Code = account.Code,
                Name = account.Name,
                TotalDebit = periodDebit,
                TotalCredit = periodCredit,
                Rows = BuildRows(dataSet, facts, rangeStart, rangeEnd, openingNet, keyword, options.ShowCounterAccount, options.HideTotalsNoActivity, account.Direction, options.ShowQtyAmount, openingQty, history: history),
            };
        }

        /// <summary>
        /// 条件点名的那条上级科目（起始与终止填同一条编码、不含区间或逗号，且它不是明细科目）；
        /// 其余情形返回 null，交给常规的「只显示明细科目」挑选。
        /// </summary>
        private static Account? NamedParentAccount(LedgerDataSet dataSet, LedgerQueryOptions options)
        {
            var from = options.AccountFrom?.Trim();
            var to = options.AccountTo?.Trim();
            if (string.IsNullOrEmpty(from) || !string.Equals(from, to, StringComparison.Ordinal)
                || from.Contains('-') || from.Contains(','))
            {
                return null;
            }

            return dataSet.Accounts.FirstOrDefault(account => account.Code == from && !account.IsLeaf);
        }

        /// <summary>
        /// 把跨科目的事实子集重排成账簿顺序。主流代账软件明细账按凭证字号顺序列示（后补录入的
        /// 回日期凭证排在后面的凭证号上，逐笔余额跟着凭证号推进），故同一会计期间内以
        /// 凭证字、号、行号为主键；期间本身保持时间先后，供月份循环顺序消费，
        /// 期初与合计余额只受累计值影响，与行序无关。
        /// </summary>
        internal static List<LedgerFact> OrderFacts(IEnumerable<LedgerFact> facts)
        {
            return facts
                .OrderBy(f => f.Period)
                .ThenBy(f => f.Word, StringComparer.Ordinal)
                .ThenBy(f => f.Number)
                .ThenBy(f => f.LineNumber)
                .ToList();
        }

        /// <summary>
        /// 明细账行序列（期初 → 逐笔 → 每月「本月合计」「本年累计」）。
        /// 区间内没有发生额的月份同样列出两组合计行，本年累计按自然年重新起算。
        /// 核算项目明细账与本账页同构，故共用此构造器：传入该口径下的全部事实与期初净额即可。
        /// 余额列按科目自然方向带符号（主流代账软件口径：红字余额为负数），方向列恒为科目自然方向、零余额列「平」。
        /// </summary>
        internal static List<SubsidiaryLedgerRowDto> BuildRows(
            LedgerDataSet dataSet,
            IReadOnlyList<LedgerFact> facts,
            DateOnly rangeStart,
            DateOnly rangeEnd,
            decimal openingNet,
            string? keyword,
            bool showCounterAccount,
            bool hideTotalsNoActivity = false,
            BalanceDirection nature = BalanceDirection.Debit,
            bool showQty = false,
            decimal openingQty = 0m,
            Guid? currencyId = null,
            decimal openingForeignNet = 0m,
            (decimal Debit, decimal Credit) history = default)
        {
            var isCurrency = currencyId is not null;
            var running = openingNet;
            var runningForeign = openingForeignNet;
            var runningQty = openingQty;
            var year = rangeStart.Year;
            var (yearDebit, yearCredit) = history;
            decimal yearForeignDebit = 0m, yearForeignCredit = 0m;
            decimal yearQtyDebit = 0m, yearQtyCredit = 0m;
            var index = 0;

            // openingNet 已是查询起始日的余额，查询起始月之前的事实只补进「本年累计」，不重复滚入余额。
            while (index < facts.Count && facts[index].Date < rangeStart)
            {
                yearDebit += facts[index].Debit;
                yearCredit += facts[index].Credit;
                if (facts[index].Debit != 0m)
                {
                    yearForeignDebit += facts[index].ForeignAmount;
                    yearQtyDebit += facts[index].Quantity;
                }
                else
                {
                    yearForeignCredit += facts[index].ForeignAmount;
                    yearQtyCredit += facts[index].Quantity;
                }
                index++;
            }

            // 期初行余额列是期初余额，借贷两栏是本年初至期初的累计发生额。
            var rows = new List<SubsidiaryLedgerRowDto>
            {
                new SubsidiaryLedgerRowDto
                {
                    Kind = SubsidiaryRowKind.Opening,
                    Date = rangeStart.ToString("yyyy-MM-dd"),
                    Summary = "期初余额",
                    Debit = yearDebit,
                    Credit = yearCredit,
                    DebitForeign = isCurrency ? yearForeignDebit : 0m,
                    CreditForeign = isCurrency ? yearForeignCredit : 0m,
                    BalanceForeign = isCurrency ? LedgerDirectionText.NatureSigned(nature, openingForeignNet) : 0m,
                    Direction = LedgerDirectionText.OfNature(nature, openingNet),
                    Balance = LedgerDirectionText.NatureSigned(nature, openingNet),
                    DebitQty = showQty ? yearQtyDebit : 0m,
                    CreditQty = showQty ? yearQtyCredit : 0m,
                    BalanceQty = showQty ? runningQty : 0m,
                    BalancePrice = showQty ? UnitPriceOf(openingNet, runningQty) : 0m,
                },
            };

            var lastMonth = new DateOnly(rangeEnd.Year, rangeEnd.Month, 1);
            for (var monthStart = rangeStart; monthStart <= lastMonth; monthStart = monthStart.AddMonths(1))
            {
                if (monthStart.Year != year)
                {
                    year = monthStart.Year;
                    yearDebit = 0m;
                    yearCredit = 0m;
                    yearForeignDebit = 0m;
                    yearForeignCredit = 0m;
                    yearQtyDebit = 0m;
                    yearQtyCredit = 0m;
                }

                var period = monthStart.Year * 100 + monthStart.Month;
                decimal monthDebit = 0m, monthCredit = 0m;
                decimal monthForeignDebit = 0m, monthForeignCredit = 0m;
                decimal monthQtyDebit = 0m, monthQtyCredit = 0m;

                while (index < facts.Count && facts[index].Period == period)
                {
                    var fact = facts[index++];
                    // 逐笔滚动始终按全量事实推进，摘要过滤只影响是否列示该行。
                    var sideDebit = fact.Debit != 0m;
                    running += fact.NetDebit;
                    runningForeign += sideDebit ? fact.ForeignAmount : -fact.ForeignAmount;
                    runningQty += sideDebit ? fact.Quantity : -fact.Quantity;
                    monthDebit += fact.Debit;
                    monthCredit += fact.Credit;
                    yearDebit += fact.Debit;
                    yearCredit += fact.Credit;
                    if (sideDebit)
                    {
                        monthForeignDebit += fact.ForeignAmount;
                        yearForeignDebit += fact.ForeignAmount;
                        monthQtyDebit += fact.Quantity;
                        yearQtyDebit += fact.Quantity;
                    }
                    else
                    {
                        monthForeignCredit += fact.ForeignAmount;
                        yearForeignCredit += fact.ForeignAmount;
                        monthQtyCredit += fact.Quantity;
                        yearQtyCredit += fact.Quantity;
                    }

                    if (keyword is { Length: > 0 } && !fact.Summary.Contains(keyword, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    rows.Add(new SubsidiaryLedgerRowDto
                    {
                        Kind = SubsidiaryRowKind.Entry,
                        Date = fact.Date.ToString("yyyy-MM-dd"),
                        VoucherNo = fact.VoucherNo,
                        Summary = fact.Summary,
                        CounterAccount = showCounterAccount ? CounterAccountOf(dataSet, fact) : null,
                        Debit = fact.Debit,
                        Credit = fact.Credit,
                        DebitForeign = isCurrency && sideDebit ? fact.ForeignAmount : 0m,
                        CreditForeign = isCurrency && !sideDebit ? fact.ForeignAmount : 0m,
                        BalanceForeign = isCurrency ? LedgerDirectionText.NatureSigned(nature, runningForeign) : 0m,
                        Direction = LedgerDirectionText.OfNature(nature, running),
                        Balance = LedgerDirectionText.NatureSigned(nature, running),
                        DebitQty = showQty && sideDebit ? fact.Quantity : 0m,
                        DebitPrice = showQty && sideDebit ? fact.UnitPrice : 0m,
                        CreditQty = showQty && !sideDebit ? fact.Quantity : 0m,
                        CreditPrice = showQty && !sideDebit ? fact.UnitPrice : 0m,
                        BalanceQty = showQty ? runningQty : 0m,
                        BalancePrice = showQty ? UnitPriceOf(running, runningQty) : 0m,
                    });
                }

                var monthEnd = monthStart.AddMonths(1).AddDays(-1);
                // 无发生额时按条件跳过「本月合计」「本年累计」，避免空月份仍堆两行合计。
                if (!hideTotalsNoActivity || monthDebit != 0m || monthCredit != 0m)
                {
                    rows.Add(TotalRow(SubsidiaryRowKind.MonthTotal, "本月合计", monthEnd, monthDebit, monthCredit, running, nature, showQty, monthQtyDebit, monthQtyCredit, runningQty, isCurrency, monthForeignDebit, monthForeignCredit, runningForeign));
                    rows.Add(TotalRow(SubsidiaryRowKind.YearTotal, "本年累计", monthEnd, yearDebit, yearCredit, running, nature, showQty, yearQtyDebit, yearQtyCredit, runningQty, isCurrency, yearForeignDebit, yearForeignCredit, runningForeign));
                }
            }

            return rows;
        }

        /// <summary>结存单价 = 结存净额 ÷ 结存数量；数量为 0 时返回 0（避免除零）。</summary>
        private static decimal UnitPriceOf(decimal netAmount, decimal netQty) =>
            netQty == 0m ? 0m : Math.Round(netAmount / netQty, 4);

        private static SubsidiaryLedgerRowDto TotalRow(
            SubsidiaryRowKind kind,
            string label,
            DateOnly date,
            decimal debit,
            decimal credit,
            decimal running,
            BalanceDirection nature,
            bool showQty,
            decimal qtyDebit,
            decimal qtyCredit,
            decimal runningQty,
            bool isCurrency = false,
            decimal foreignDebit = 0m,
            decimal foreignCredit = 0m,
            decimal runningForeign = 0m)
        {
            return new SubsidiaryLedgerRowDto
            {
                Kind = kind,
                Date = date.ToString("yyyy-MM-dd"),
                Summary = label,
                Debit = debit,
                Credit = credit,
                DebitForeign = isCurrency ? foreignDebit : 0m,
                CreditForeign = isCurrency ? foreignCredit : 0m,
                BalanceForeign = isCurrency ? LedgerDirectionText.NatureSigned(nature, runningForeign) : 0m,
                Direction = LedgerDirectionText.OfNature(nature, running),
                Balance = LedgerDirectionText.NatureSigned(nature, running),
                DebitQty = showQty ? qtyDebit : 0m,
                CreditQty = showQty ? qtyCredit : 0m,
                BalanceQty = showQty ? runningQty : 0m,
                BalancePrice = showQty ? UnitPriceOf(running, runningQty) : 0m,
            };
        }

        /// <summary>对方科目：同一凭证内方向相反的分录科目名称串，多科目用顿号连接。</summary>
        internal static string? CounterAccountOf(LedgerDataSet dataSet, LedgerFact fact)
        {
            // 一借多贷 / 一贷多借时只取与本行方向相反的那些分录的科目。
            var takeCredit = fact.Debit != 0m;
            var names = dataSet.FactsOfVoucher(fact.VoucherId)
                .Where(f => f.AccountId != fact.AccountId && (takeCredit ? f.Credit != 0m : f.Debit != 0m))
                .Select(f => dataSet.AccountsById.GetValueOrDefault(f.AccountId)?.Name)
                .Where(name => !string.IsNullOrEmpty(name))
                .Distinct()
                .ToList();

            return names.Count == 0 ? null : string.Join("、", names);
        }
    }
}
