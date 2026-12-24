using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Assist.Domain;

namespace YunCai.Modules.Ledgers.Application
{
    /// <summary>核算项目余额表的一个档案行。</summary>
    public sealed class AssistBalanceRowDto
    {
        public Guid ItemId { get; init; }

        /// <summary>档案编码。</summary>
        public required string Code { get; init; }

        /// <summary>档案名称。</summary>
        public required string Name { get; init; }

        /// <summary>期初余额（借方）。</summary>
        public decimal OpeningDebit { get; init; }

        /// <summary>期初余额（贷方）。</summary>
        public decimal OpeningCredit { get; init; }

        /// <summary>本期借方发生额。</summary>
        public decimal PeriodDebit { get; init; }

        /// <summary>本期贷方发生额。</summary>
        public decimal PeriodCredit { get; init; }

        /// <summary>期末余额（借方）。</summary>
        public decimal EndingDebit { get; init; }

        /// <summary>期末余额（贷方）。</summary>
        public decimal EndingCredit { get; init; }

        /// <summary>余额方向：借 / 贷 / 平。</summary>
        public required string Direction { get; init; }

        /// <summary>该档案在本科目下是否涉及数量核算（分录带数量即为真）。</summary>
        public bool IsQuantityAccounted { get; init; }

        /// <summary>计量单位（取自科目，跨单位为空）。</summary>
        public string? Unit { get; init; }

        /// <summary>期初数量（按科目方向为正；数量金额式专用）。</summary>
        public decimal OpeningQty { get; init; }

        /// <summary>本期收入数量（借方发生数量合计）。</summary>
        public decimal PeriodInQty { get; init; }

        /// <summary>本期发出数量（贷方发生数量合计）。</summary>
        public decimal PeriodOutQty { get; init; }

        /// <summary>结存数量（期初 + 收入 - 发出）。</summary>
        public decimal EndingQty { get; init; }

        public decimal? YearDebit { get; init; }

        public decimal? YearCredit { get; init; }
    }

    /// <summary>核算项目余额表的一个科目段。</summary>
    public sealed class AssistBalanceAccountDto
    {
        /// <summary>科目编码。</summary>
        public required string Code { get; init; }

        /// <summary>科目名称。</summary>
        public required string Name { get; init; }

        /// <summary>该科目下各档案的余额行，按档案编码排序。</summary>
        public IReadOnlyList<AssistBalanceRowDto> Rows { get; init; } = [];
    }

    /// <summary>核算项目余额表。</summary>
    public sealed record AssistBalanceDto
    {
        /// <summary>页头公共信息。</summary>
        public required LedgerMetaDto Meta { get; init; }

        /// <summary>主维度中文名，如「客户」。</summary>
        public required string AssistTypeText { get; init; }

        /// <summary>按科目分段的档案余额。</summary>
        public IReadOnlyList<AssistBalanceAccountDto> Accounts { get; init; } = [];

        public AssistBalanceViewDto? View { get; init; }
    }

    /// <summary>核算项目明细账的一个档案段（结构与明细账的科目段一致）。</summary>
    public sealed class AssistSubsidiaryItemDto
    {
        /// <summary>档案编码。</summary>
        public required string Code { get; init; }

        /// <summary>档案名称。</summary>
        public required string Name { get; init; }

        /// <summary>区间内借方合计。</summary>
        public decimal TotalDebit { get; init; }

        /// <summary>区间内贷方合计。</summary>
        public decimal TotalCredit { get; init; }

        /// <summary>期初 → 逐笔（每月末「本月合计」）→ 本年累计。</summary>
        public IReadOnlyList<SubsidiaryLedgerRowDto> Rows { get; init; } = [];
    }

    /// <summary>核算项目明细账的一个科目段。</summary>
    public sealed class AssistSubsidiaryAccountDto
    {
        /// <summary>科目编码。</summary>
        public required string Code { get; init; }

        /// <summary>科目名称。</summary>
        public required string Name { get; init; }

        /// <summary>该科目下各档案的明细账段。</summary>
        public IReadOnlyList<AssistSubsidiaryItemDto> Items { get; init; } = [];
    }

    /// <summary>核算项目明细账。</summary>
    public sealed class AssistSubsidiaryDto
    {
        /// <summary>页头公共信息。</summary>
        public required LedgerMetaDto Meta { get; init; }

        /// <summary>主维度中文名。</summary>
        public required string AssistTypeText { get; init; }

        /// <summary>按科目分段的档案明细账。</summary>
        public IReadOnlyList<AssistSubsidiaryAccountDto> Accounts { get; init; } = [];
    }

    /// <summary>核算项目组合表的行种类。</summary>
    public enum AssistCombineRowKind
    {
        /// <summary>「主档案 × 次档案」（勾选显示科目时再按科目拆行）明细行。</summary>
        Detail = 0,

        /// <summary>某个主档案的合计行，仅在勾选「显示主辅助类别合计」时出现。</summary>
        PrimaryTotal = 1,
    }

    /// <summary>核算项目组合表的一行：期初余额、本期发生额、期末余额各按借贷两栏列示。</summary>
    public sealed class AssistCombineRowDto
    {
        /// <summary>行种类。</summary>
        public AssistCombineRowKind Kind { get; init; }

        /// <summary>科目编码（未勾选「显示科目」时为空）。</summary>
        public string? AccountCode { get; init; }

        /// <summary>科目名称（未勾选「显示科目」时为空）。</summary>
        public string? AccountName { get; init; }

        /// <summary>主档案编码。合计行同样填所属主档案，便于页面归组。</summary>
        public required string PrimaryCode { get; init; }

        /// <summary>主档案名称。</summary>
        public required string PrimaryName { get; init; }

        /// <summary>次档案编码；合计行为空。</summary>
        public string? SecondaryCode { get; init; }

        /// <summary>次档案名称；合计行显示「合计」。</summary>
        public string? SecondaryName { get; init; }

        /// <summary>期初余额（借方）。</summary>
        public decimal OpeningDebit { get; init; }

        /// <summary>期初余额（贷方）。</summary>
        public decimal OpeningCredit { get; init; }

        /// <summary>本期借方发生额。</summary>
        public decimal PeriodDebit { get; init; }

        /// <summary>本期贷方发生额。</summary>
        public decimal PeriodCredit { get; init; }

        /// <summary>期末余额（借方）。</summary>
        public decimal EndingDebit { get; init; }

        /// <summary>期末余额（贷方）。</summary>
        public decimal EndingCredit { get; init; }

        /// <summary>期初数量（按科目余额方向为正；数量金额式专用）。</summary>
        public decimal OpeningQty { get; init; }

        /// <summary>本期收入数量（借方发生数量合计）。</summary>
        public decimal PeriodInQty { get; init; }

        /// <summary>本期发出数量（贷方发生数量合计）。</summary>
        public decimal PeriodOutQty { get; init; }

        /// <summary>结存数量（期初 + 收入 - 发出）。</summary>
        public decimal EndingQty { get; init; }
    }

    /// <summary>核算项目组合表：主、次档案编码与名称（勾选显示科目时再按科目拆一层）的期初 / 本期 / 期末。</summary>
    public sealed class AssistCombineDto
    {
        /// <summary>页头公共信息。</summary>
        public required LedgerMetaDto Meta { get; init; }

        /// <summary>主维度中文名，如「客户」。</summary>
        public required string AssistTypeText { get; init; }

        /// <summary>次维度中文名，如「项目」。</summary>
        public required string SecondaryAssistTypeText { get; init; }

        /// <summary>本次是否按科目拆行（回显查询开关，前端据此决定要不要出科目两列）。</summary>
        public bool ShowAccount { get; init; }

        /// <summary>本次是否列出主档案合计行。</summary>
        public bool ShowPrimaryTotal { get; init; }

        /// <summary>本次是否数量金额式（回显开关，前端据此决定是否出数量四列）。</summary>
        public bool ShowQtyAmount { get; init; }

        /// <summary>明细行（按「主档案编码 → 次档案编码 → 科目编码」排序），每个主档案之后可跟一条合计行。</summary>
        public IReadOnlyList<AssistCombineRowDto> Rows { get; init; } = [];

        /// <summary>期初余额借方总计（明细行借贷栏直接相加，与页面脚注一致）。</summary>
        public decimal TotalOpeningDebit { get; init; }

        /// <summary>期初余额贷方总计。</summary>
        public decimal TotalOpeningCredit { get; init; }

        /// <summary>本期借方发生额总计。</summary>
        public decimal TotalPeriodDebit { get; init; }

        /// <summary>本期贷方发生额总计。</summary>
        public decimal TotalPeriodCredit { get; init; }

        /// <summary>期末余额借方总计。</summary>
        public decimal TotalEndingDebit { get; init; }

        /// <summary>期末余额贷方总计。</summary>
        public decimal TotalEndingCredit { get; init; }
    }

    /// <summary>凭证辅助余额接口的返回：科目 × 辅助组合截至月末的累计净额（借 - 贷，本位币）。</summary>
    public sealed record VoucherAssistBalanceDto(decimal Net);

    /// <summary>
    /// 核算项目（辅助核算）三张账页：余额表、明细账、组合表。
    /// <para>
    /// 档案行按凭证分录上登记的档案归集：一条分录在同一类别下挂多个档案时，各档案分别计一次全额，
    /// 因此「档案合计 = 科目金额」只在单档案分录上成立，多选档案的分录会同时出现在多行——
    /// 这与「核算项目余额表」的口径一致。组合表同理：一条分录主、次两维各挂多个档案时按笛卡尔组合展开。
    /// </para>
    /// 明细账的逐笔行、期初与本月/本年合计复用明细账的构造器，保证两张账页的余额口径完全相同。
    /// </summary>
    public sealed class AssistLedgerService
    {
        private readonly LedgerDataSetFactory _factory;
        private readonly ILedgerSource _source;

        public AssistLedgerService(LedgerDataSetFactory factory, ILedgerSource source)
        {
            _factory = factory;
            _source = source;
        }

        /// <summary>生成核算项目余额表。</summary>
        public async Task<AssistBalanceDto> GetBalanceAsync(Guid accountSetId, LedgerQueryOptions options, CancellationToken cancellationToken = default)
        {
            var type = RequireType(options);
            var categoryName = await GetCategoryNameAsync(accountSetId, type, cancellationToken);
            var dataSet = await _factory.LoadAsync(accountSetId, options, cancellationToken);
            var yearData = options.ShowYearToDate
                ? await _factory.LoadAsync(accountSetId, options with
                {
                    StartDate = new DateOnly(dataSet.EndDate.Year, 1, 1),
                    EndDate = dataSet.EndDate,
                }, cancellationToken)
                : null;

            var accounts = new List<AssistBalanceAccountDto>();
            foreach (var account in dataSet.SelectAccounts())
            {
                var subtreeIds = dataSet.SubtreeAccountIds(account);
                var rows = new List<AssistBalanceRowDto>();

                var itemIds = dataSet.AssistItemIds(type, subtreeIds);
                if (yearData is not null)
                {
                    itemIds = itemIds.Union(yearData.AssistItemIds(type, subtreeIds));
                }

                foreach (var (itemId, code, name) in OrderItems(dataSet, itemIds))
                {
                    // 尊重「指定档案」筛选：与明细账同口径，只列该档案在各科目下的行。
                    if (options.AssistItemId is { } only && itemId != only)
                    {
                        continue;
                    }

                    var balance = SumBalance(dataSet, type, itemId, subtreeIds);
                    decimal? yearDebit = null, yearCredit = null;
                    if (yearData is not null)
                    {
                        var year = SumBalance(yearData, type, itemId, subtreeIds);
                        var history = yearData.PriorFlows(subtreeIds, type, itemId);
                        yearDebit = history.Debit + year.PeriodDebit;
                        yearCredit = history.Credit + year.PeriodCredit;
                    }

                    decimal openQ = 0m, inQ = 0m, outQ = 0m, endQ = 0m;
                    string? unit = null;
                    bool isQty = false;
                    if (options.ShowQtyAmount)
                    {
                        (openQ, inQ, outQ, endQ) = SumBalanceQty(dataSet, type, itemId, subtreeIds);
                        isQty = openQ != 0m || inQ != 0m || outQ != 0m || endQ != 0m || account.IsQuantityAccounted;
                        unit = account.IsQuantityAccounted ? account.Unit : null;
                    }

                    // 数量金额式下「仅有期初数量、无金额」的档案也是有效行，不能被金额口径的过滤条件抹掉。
                    var hasQty = openQ != 0m || inQ != 0m || outQ != 0m || endQ != 0m;

                    var hasYearActivity = yearDebit.GetValueOrDefault() != 0m || yearCredit.GetValueOrDefault() != 0m;
                    if (balance.IsEmpty && !hasQty && !hasYearActivity && !options.IncludeIdleAccounts)
                    {
                        continue;
                    }

                    if (options.HideZeroBalance && balance.EndingNet == 0m && !hasQty)
                    {
                        continue;
                    }

                    if (options.HideNoActivity && balance.PeriodDebit == 0m && balance.PeriodCredit == 0m && balance.EndingNet == 0m && !hasQty)
                    {
                        continue;
                    }

                    var openingSplit = BalanceAmounts.SplitBySign(balance.OpeningNet);
                    var endingSplit = BalanceAmounts.SplitBySign(balance.EndingNet);

                    rows.Add(new AssistBalanceRowDto
                    {
                        ItemId = itemId,
                        Code = code,
                        Name = name,
                        OpeningDebit = openingSplit.Debit,
                        OpeningCredit = openingSplit.Credit,
                        PeriodDebit = balance.PeriodDebit,
                        PeriodCredit = balance.PeriodCredit,
                        EndingDebit = endingSplit.Debit,
                        EndingCredit = endingSplit.Credit,
                        Direction = LedgerDirectionText.Of(balance.EndingNet),
                        IsQuantityAccounted = isQty,
                        Unit = unit,
                        OpeningQty = openQ,
                        PeriodInQty = inQ,
                        PeriodOutQty = outQ,
                        EndingQty = endQ,
                        YearDebit = yearDebit,
                        YearCredit = yearCredit,
                    });
                }

                if (rows.Count > 0)
                {
                    accounts.Add(new AssistBalanceAccountDto
                    {
                        Code = account.Code,
                        Name = account.Name,
                        Rows = rows,
                    });
                }
            }

            var result = new AssistBalanceDto
            {
                Meta = LedgerMetaDto.From(dataSet),
                AssistTypeText = categoryName,
                Accounts = accounts,
            };
            return result with { View = AssistBalanceView.Project(result, options) };
        }

        /// <summary>生成核算项目明细账。</summary>
        public async Task<AssistSubsidiaryDto> GetSubsidiaryAsync(Guid accountSetId, LedgerQueryOptions options, CancellationToken cancellationToken = default)
        {
            var type = RequireType(options);
            var categoryName = await GetCategoryNameAsync(accountSetId, type, cancellationToken);
            var (rangeStart, rangeEnd) = await _factory.ResolveRangeAsync(accountSetId, options, cancellationToken);

            // 与明细账同一做法：向前装到本年 1 月 1 日，逐笔余额与「本年累计」才有数据。
            var dataSet = await _factory.LoadAsync(
                accountSetId,
                options with { StartDate = new DateOnly(rangeStart.Year, 1, 1), EndDate = rangeEnd },
                cancellationToken);

            var keyword = options.SummaryKeyword?.Trim();
            var onlyItemId = options.AssistItemId;
            var factsByAccount = dataSet.FactsByAccount;
            var accounts = new List<AssistSubsidiaryAccountDto>();

            foreach (var account in dataSet.SelectAccounts())
            {
                var subtreeIds = dataSet.SubtreeAccountIds(account);

                // 一条分录可挂多个同类别档案，同一事实会进入多个档案段，各段分别计全额。
                var factsByItem = new Dictionary<Guid, List<LedgerFact>>();
                foreach (var fact in subtreeIds.SelectMany(id => factsByAccount[id]))
                {
                    foreach (var assist in fact.Assists)
                    {
                        if (assist.Type != type || (onlyItemId is { } only && assist.ItemId != only))
                        {
                            continue;
                        }

                        if (!factsByItem.TryGetValue(assist.ItemId, out var list))
                        {
                            list = [];
                            factsByItem[assist.ItemId] = list;
                        }

                        list.Add(fact);
                    }
                }

                var items = new List<AssistSubsidiaryItemDto>();
                // 档案集合要把「仅有期初、区间内无发生」的档案并进来（期初键来自启用辅助明细与起始日前分录），
                // 否则这类档案在辅助明细账上整行看不见，与余额表口径不一致。
                foreach (var (itemId, code, name) in OrderItems(dataSet, factsByItem.Keys.Concat(dataSet.AssistItemIds(type, subtreeIds)).Distinct()))
                {
                    if (onlyItemId is { } filter && itemId != filter)
                    {
                        continue;
                    }

                    List<LedgerFact> entryFacts = factsByItem.TryGetValue(itemId, out var itemFacts) ? itemFacts : [];
                    var facts = SubsidiaryLedgerService.OrderFacts(entryFacts);
                    var priorNet = facts.Where(f => f.Date < rangeStart).Sum(f => f.NetDebit);
                    var priorQty = facts.Where(f => f.Date < rangeStart).Sum(f => f.Debit != 0m ? f.Quantity : -f.Quantity);
                    var inRange = facts.Where(f => f.Date >= rangeStart).ToList();
                    var openingNet = subtreeIds.Sum(id => dataSet.OpeningByAccountAssist.GetValueOrDefault(new BalanceKey(id, type, itemId))) + priorNet;
                    var openingQty = subtreeIds.Sum(id => dataSet.OpeningQtyByAccountAssist.GetValueOrDefault(new BalanceKey(id, type, itemId))) + priorQty;
                    var endingNet = openingNet + inRange.Sum(f => f.NetDebit);
                    var periodQty = inRange.Sum(f => f.Debit != 0m ? f.Quantity : -f.Quantity);
                    var endingQty = openingQty + periodQty;

                    // 数量金额式下纯数量期初（金额为零）也是有效行，不被「余额为零不显示」抹掉。
                    var hasQty = options.ShowQtyAmount && (openingQty != 0m || periodQty != 0m || endingQty != 0m);
                    if (entryFacts.Count == 0 && openingNet == 0m && !hasQty && !options.IncludeIdleAccounts
                        && dataSet.PriorFlows(subtreeIds, type, itemId) == default) continue;

                    if (options.HideZeroBalance && endingNet == 0m && !hasQty)
                    {
                        continue;
                    }

                    if (options.HideNoActivity && inRange.Count == 0 && endingNet == 0m && !hasQty)
                    {
                        continue;
                    }

                    items.Add(new AssistSubsidiaryItemDto
                    {
                        Code = code,
                        Name = name,
                        TotalDebit = inRange.Sum(f => f.Debit),
                        TotalCredit = inRange.Sum(f => f.Credit),
                        Rows = SubsidiaryLedgerService.BuildRows(dataSet, facts, rangeStart, rangeEnd, openingNet, keyword, options.ShowCounterAccount, nature: account.Direction, showQty: options.ShowQtyAmount, openingQty: openingQty,
                            history: dataSet.PriorFlows(subtreeIds, type, itemId)),
                    });
                }

                if (items.Count > 0)
                {
                    accounts.Add(new AssistSubsidiaryAccountDto
                    {
                        Code = account.Code,
                        Name = account.Name,
                        Items = items,
                    });
                }
            }

            return new AssistSubsidiaryDto
            {
                Meta = LedgerMetaDto.From(dataSet, rangeStart, rangeEnd),
                AssistTypeText = categoryName,
                Accounts = accounts,
            };
        }

        /// <summary>
        /// 生成核算项目组合表：一行一个「主档案 × 次档案」组合（勾选「显示科目」时再按科目拆一层），
        /// 列出期初余额、本期发生额、期末余额的借贷两栏。
        /// </summary>
        public async Task<AssistCombineDto> GetCombineAsync(Guid accountSetId, LedgerQueryOptions options, CancellationToken cancellationToken = default)
        {
            var primary = RequireType(options);
            var secondary = options.SecondaryAssistType
                            ?? throw new LedgerException("组合表需要同时指定主、次两个辅助核算类别。");
            // 表头维度名走账套类别表，自定义类别（8+）也能取到真实名称，而不是 AssistTypeText.Of 兜底出的数字串。
            var primaryName = await GetCategoryNameAsync(accountSetId, primary, cancellationToken);
            var secondaryName = await GetCategoryNameAsync(accountSetId, secondary, cancellationToken);

            var dataSet = await _factory.LoadAsync(accountSetId, options, cancellationToken);
            var listedIds = dataSet.SelectAccounts().SelectMany(a => dataSet.SubtreeAccountIds(a)).ToHashSet();
            // 尊重「指定档案」筛选：组合表按主维度档案过滤行。
            var onlyPrimaryId = options.AssistItemId;

            // 本期发生额：区间内分录按「科目 × 主档案 × 次档案」累计毛借贷（红字保留，不按净额抵消）。
            // qtyByPair 同时累计收入（借方分录数量）/ 发出（贷方分录数量），供数量金额式。
            var periodByPair = new Dictionary<AssistPairKey, (decimal Debit, decimal Credit)>();
            var qtyByPair = new Dictionary<AssistPairKey, (decimal In, decimal Out)>();
            foreach (var fact in dataSet.Facts)
            {
                if (!listedIds.Contains(fact.AccountId))
                {
                    continue;
                }

                var primaries = fact.Assists
                    .Where(a => a.Type == primary && (onlyPrimaryId is null || a.ItemId == onlyPrimaryId))
                    .Select(a => a.ItemId).Distinct().ToList();
                var secondaries = fact.Assists.Where(a => a.Type == secondary).Select(a => a.ItemId).Distinct().ToList();
                if (primaries.Count == 0 || secondaries.Count == 0)
                {
                    continue;
                }

                foreach (var p in primaries)
                {
                    foreach (var s in secondaries)
                    {
                        var key = new AssistPairKey(fact.AccountId, p, s);
                        var current = periodByPair.GetValueOrDefault(key);
                        periodByPair[key] = (current.Debit + fact.Debit, current.Credit + fact.Credit);

                        if (fact.Quantity != 0m)
                        {
                            var qty = qtyByPair.GetValueOrDefault(key);
                            qtyByPair[key] = fact.Debit != 0m
                                ? (qty.In + fact.Quantity, qty.Out)
                                : (qty.In, qty.Out + fact.Quantity);
                        }
                    }
                }
            }

            // 期初只有「借 - 贷」净额（与核算项目余额表同口径），借贷两栏在输出层按正负拆回。
            // 启用期初余额不带档案维度，因此手工录入的期初在本表里落不到具体档案对上。
            var openingByPair = new Dictionary<AssistPairKey, decimal>();
            foreach (var (key, net) in await _source.GetOpeningNetByAssistPairAsync(accountSetId, primary, secondary, dataSet.StartDate, cancellationToken))
            {
                if (net != 0m && listedIds.Contains(key.AccountId) && (onlyPrimaryId is null || key.PrimaryItemId == onlyPrimaryId))
                {
                    openingByPair[key] = net;
                }
            }

            // 期初净数量（仅数量金额式取数，避免平时多跑一次聚合）。
            var showQty = options.ShowQtyAmount;
            var openingQtyByPair = new Dictionary<AssistPairKey, decimal>();
            if (showQty)
            {
                foreach (var (key, netQty) in await _source.GetOpeningNetQtyByAssistPairAsync(accountSetId, primary, secondary, dataSet.StartDate, cancellationToken))
                {
                    if (netQty != 0m && listedIds.Contains(key.AccountId) && (onlyPrimaryId is null || key.PrimaryItemId == onlyPrimaryId))
                    {
                        openingQtyByPair[key] = netQty;
                    }
                }
            }

            // 不拆科目时把同组合下各科目并成一行（聚合键的科目置空）；只过期初、本期无发生额的对也要出行。
            var showAccount = options.ShowAccount;
            var merged = new Dictionary<(Guid Primary, Guid Secondary, Guid Account), (decimal Opening, decimal Debit, decimal Credit, decimal OpeningQty, decimal InQty, decimal OutQty)>();
            foreach (var key in periodByPair.Keys.Concat(openingByPair.Keys).Distinct())
            {
                var period = periodByPair.GetValueOrDefault(key);
                var qty = qtyByPair.GetValueOrDefault(key);
                var bucket = (key.PrimaryItemId, key.SecondaryItemId, showAccount ? key.AccountId : Guid.Empty);
                var current = merged.GetValueOrDefault(bucket);
                merged[bucket] = (
                    current.Opening + openingByPair.GetValueOrDefault(key),
                    current.Debit + period.Debit,
                    current.Credit + period.Credit,
                    current.OpeningQty + openingQtyByPair.GetValueOrDefault(key),
                    current.InQty + qty.In,
                    current.OutQty + qty.Out);
            }

            var ordered = merged
                .OrderBy(x => ItemCode(dataSet, x.Key.Primary))
                .ThenBy(x => ItemCode(dataSet, x.Key.Secondary))
                .ThenBy(x => showAccount ? AccountCode(dataSet, x.Key.Account) : string.Empty, StringComparer.Ordinal)
                .ToList();

            var rows = new List<AssistCombineRowDto>();
            decimal openingDebit = 0m, openingCredit = 0m, periodDebit = 0m, periodCredit = 0m, endingDebit = 0m, endingCredit = 0m;
            var index = 0;
            while (index < ordered.Count)
            {
                var primaryId = ordered[index].Key.Primary;
                decimal groupOpening = 0m, groupDebit = 0m, groupCredit = 0m;
                decimal groupOpeningQty = 0m, groupInQty = 0m, groupOutQty = 0m;
                for (; index < ordered.Count && ordered[index].Key.Primary == primaryId; index++)
                {
                    var (opening, debit, credit, openingQty, inQty, outQty) = ordered[index].Value;
                    var openingSplit = BalanceAmounts.SplitBySign(opening);
                    // 一条分录在主维度挂多个档案时会计入多个组合，合计与明细行同源，故按显示值累加。
                    var endingSplit = BalanceAmounts.SplitBySign(opening + debit - credit);
                    var endingQty = openingQty + inQty - outQty;
                    rows.Add(new AssistCombineRowDto
                    {
                        Kind = AssistCombineRowKind.Detail,
                        AccountCode = showAccount ? AccountCode(dataSet, ordered[index].Key.Account) : null,
                        AccountName = showAccount ? AccountName(dataSet, ordered[index].Key.Account) : null,
                        PrimaryCode = ItemCode(dataSet, primaryId),
                        PrimaryName = ItemName(dataSet, primaryId),
                        SecondaryCode = ItemCode(dataSet, ordered[index].Key.Secondary),
                        SecondaryName = ItemName(dataSet, ordered[index].Key.Secondary),
                        OpeningDebit = openingSplit.Debit,
                        OpeningCredit = openingSplit.Credit,
                        PeriodDebit = debit,
                        PeriodCredit = credit,
                        EndingDebit = endingSplit.Debit,
                        EndingCredit = endingSplit.Credit,
                        OpeningQty = showQty ? openingQty : 0m,
                        PeriodInQty = showQty ? inQty : 0m,
                        PeriodOutQty = showQty ? outQty : 0m,
                        EndingQty = showQty ? endingQty : 0m,
                    });

                    openingDebit += openingSplit.Debit;
                    openingCredit += openingSplit.Credit;
                    periodDebit += debit;
                    periodCredit += credit;
                    endingDebit += endingSplit.Debit;
                    endingCredit += endingSplit.Credit;
                    groupOpening += opening;
                    groupDebit += debit;
                    groupCredit += credit;
                    groupOpeningQty += openingQty;
                    groupInQty += inQty;
                    groupOutQty += outQty;
                }

                if (!options.ShowPrimaryTotal)
                {
                    continue;
                }

                var groupOpeningSplit = BalanceAmounts.SplitBySign(groupOpening);
                var groupEndingSplit = BalanceAmounts.SplitBySign(groupOpening + groupDebit - groupCredit);
                rows.Add(new AssistCombineRowDto
                {
                    Kind = AssistCombineRowKind.PrimaryTotal,
                    PrimaryCode = ItemCode(dataSet, primaryId),
                    PrimaryName = ItemName(dataSet, primaryId),
                    SecondaryName = "合计",
                    OpeningDebit = groupOpeningSplit.Debit,
                    OpeningCredit = groupOpeningSplit.Credit,
                    PeriodDebit = groupDebit,
                    PeriodCredit = groupCredit,
                    EndingDebit = groupEndingSplit.Debit,
                    EndingCredit = groupEndingSplit.Credit,
                    OpeningQty = showQty ? groupOpeningQty : 0m,
                    PeriodInQty = showQty ? groupInQty : 0m,
                    PeriodOutQty = showQty ? groupOutQty : 0m,
                    EndingQty = showQty ? groupOpeningQty + groupInQty - groupOutQty : 0m,
                });
            }

            return new AssistCombineDto
            {
                Meta = LedgerMetaDto.From(dataSet),
                AssistTypeText = primaryName,
                SecondaryAssistTypeText = secondaryName,
                ShowAccount = showAccount,
                ShowPrimaryTotal = options.ShowPrimaryTotal,
                ShowQtyAmount = showQty,
                Rows = rows,
                TotalOpeningDebit = openingDebit,
                TotalOpeningCredit = openingCredit,
                TotalPeriodDebit = periodDebit,
                TotalPeriodCredit = periodCredit,
                TotalEndingDebit = endingDebit,
                TotalEndingCredit = endingCredit,
            };
        }

        /// <summary>
        /// 凭证辅助余额：某科目在一个辅助档案组合下、截至 endDate 所在自然月末的累计净额（借 - 贷，本位币）。
        /// 期初取「启用期初」中组合键正规化后完全匹配的行（按科目余额方向转借净额），
        /// 发生额取同科目、组合完全一致（不多挂、不少挂档案）的已过账分录；草稿与月末之后的凭证不计入。
        /// <paramref name="comboKey"/> 为非空组合串，由服务端统一归一键。
        /// </summary>
        public async Task<VoucherAssistBalanceDto?> GetVoucherAssistBalanceAsync(
            Guid accountSetId, Guid accountId, DateOnly? endDate, string? comboKey, CancellationToken cancellationToken = default)
        {
            if (accountId == Guid.Empty)
            {
                throw new LedgerException("请先选择科目。");
            }

            var until = endDate ?? throw new LedgerException("请指定截止日期。");
            var key = comboKey?.Trim() ?? string.Empty;
            if (key.Length == 0)
            {
                throw new LedgerException("辅助核算组合串不能为空。");
            }

            List<AssistRef> refs;
            try
            {
                refs = OpeningAssistCombo.Parse(key);
            }
            catch (Exception ex) when (ex is FormatException or OverflowException)
            {
                throw new LedgerException("辅助核算组合串格式非法。");
            }

            if (refs.Count == 0 || refs.Any(r => r.ItemId == Guid.Empty) || refs.Distinct().Count() != refs.Count)
            {
                throw new LedgerException("请选择有效且不重复的辅助档案组合。");
            }

            var openingNet = await _source.GetVoucherAssistEnabledOpeningNetAsync(
                accountSetId, accountId, OpeningAssistCombo.Normalize(refs), cancellationToken);
            if (openingNet is null)
            {
                return null;
            }

            var postedNet = await _source.GetVoucherAssistPostedNetAsync(accountSetId, accountId, refs, until, cancellationToken);
            return new VoucherAssistBalanceDto(openingNet.Value + postedNet);
        }

        private static AssistType RequireType(LedgerQueryOptions options)
            => options.AssistType ?? throw new LedgerException("请先选择辅助核算类别。");

        private async Task<string> GetCategoryNameAsync(Guid accountSetId, AssistType type, CancellationToken cancellationToken)
            => await _source.GetAssistCategoryNameAsync(accountSetId, type, cancellationToken)
                ?? (Enum.IsDefined(type) ? AssistTypeText.Of(type) : throw new LedgerException("辅助核算类别无效。"));

        /// <summary>档案编码；档案已删除时取空串，排序时落在最后。</summary>
        private static string ItemCode(LedgerDataSet dataSet, Guid itemId)
            => dataSet.AssistItemsById.GetValueOrDefault(itemId)?.Code ?? "\uffff";

        private static string ItemName(LedgerDataSet dataSet, Guid itemId)
            => dataSet.AssistItemsById.GetValueOrDefault(itemId)?.Name ?? string.Empty;

        private static string AccountCode(LedgerDataSet dataSet, Guid accountId)
            => dataSet.AccountsById.GetValueOrDefault(accountId)?.Code ?? "\uffff";

        private static string AccountName(LedgerDataSet dataSet, Guid accountId)
            => dataSet.AccountsById.GetValueOrDefault(accountId)?.Name ?? string.Empty;

        private static BalanceAmounts SumBalance(LedgerDataSet dataSet, AssistType type, Guid itemId, IReadOnlyList<Guid> accountIds)
        {
            decimal opening = 0m, debit = 0m, credit = 0m;
            foreach (var accountId in accountIds)
            {
                var key = new BalanceKey(accountId, type, itemId);
                opening += dataSet.OpeningByAccountAssist.GetValueOrDefault(key);
                var balance = dataSet.Balances.ByAccountAssist.GetValueOrDefault(key);
                debit += balance.PeriodDebit;
                credit += balance.PeriodCredit;
            }

            return new BalanceAmounts(opening, debit, credit);
        }

        /// <summary>某档案在若干科目下的数量：期初净数量 + 本期收入 / 发出数量 + 结存净数量（与金额 SumBalance 同口径）。</summary>
        private static (decimal Opening, decimal In, decimal Out, decimal Ending) SumBalanceQty(
            LedgerDataSet dataSet, AssistType type, Guid itemId, IReadOnlyList<Guid> accountIds)
        {
            decimal opening = 0m, inQty = 0m, outQty = 0m;
            foreach (var accountId in accountIds)
            {
                var key = new BalanceKey(accountId, type, itemId);
                opening += dataSet.OpeningQtyByAccountAssist.GetValueOrDefault(key);
                var qty = dataSet.Balances.ByAccountAssistQty.GetValueOrDefault(key);
                inQty += qty.PeriodIn;
                outQty += qty.PeriodOut;
            }

            return (opening, inQty, outQty, opening + inQty - outQty);
        }

        /// <summary>把档案标识换成编码与名称并按编码排序；档案不存在（已删除）时排在最后。</summary>
        private static List<(Guid Id, string Code, string Name)> OrderItems(LedgerDataSet dataSet, IEnumerable<Guid> itemIds)
        {
            return itemIds
                .Select(id => (Id: id, Item: dataSet.AssistItemsById.GetValueOrDefault(id)))
                .OrderBy(x => x.Item?.Code ?? "\uffff", StringComparer.Ordinal)
                .Select(x => (x.Id, Code: x.Item?.Code ?? string.Empty, Name: x.Item?.Name ?? string.Empty))
                .ToList();
        }
    }
}
