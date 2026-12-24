using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Assist.Domain;

namespace YunCai.Modules.Ledgers.Application
{
    /// <summary>
    /// 账簿数据装载工厂：把查询条件归一成自然月区间，一次性读入科目、档案、事实与期初，产出 <see cref="LedgerDataSet"/>。
    /// 注册为 Scoped，同一次请求内按「账套 + 区间 + 排序方式」复用同一份装载结果，
    /// 因此一个账页里多次取数不会重复查库。
    /// </summary>
    public sealed class LedgerDataSetFactory
    {
        private readonly IAccountSetRepository _accountSetRepository;
        private readonly IAccountRepository _accountRepository;
        private readonly IAssistItemRepository _assistItemRepository;
        private readonly ILedgerSource _source;
        private readonly Dictionary<(Guid AccountSetId, DateOnly Start, DateOnly End, LedgerSortBy SortBy, Guid? CurrencyId, bool RmbOnly), LedgerDataSet> _cache = [];

        public LedgerDataSetFactory(
            IAccountSetRepository accountSetRepository,
            IAccountRepository accountRepository,
            IAssistItemRepository assistItemRepository,
            ILedgerSource source)
        {
            _accountSetRepository = accountSetRepository;
            _accountRepository = accountRepository;
            _assistItemRepository = assistItemRepository;
            _source = source;
        }

        /// <summary>按条件装载账簿数据。条件非法或账套不存在时抛 <see cref="LedgerException"/>。</summary>
        public async Task<LedgerDataSet> LoadAsync(Guid accountSetId, LedgerQueryOptions options, CancellationToken cancellationToken = default)
        {
            var validationError = options.Validate();
            if (validationError is not null)
            {
                throw new LedgerException(validationError);
            }

            var accountSet = await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken)
                             ?? throw new LedgerException("指定的账套不存在。");

            var (start, end) = await ResolveRangeAsync(accountSet, options, cancellationToken);
            var key = (accountSetId, start, end, options.SortBy, options.CurrencyId, options.RmbOnly);
            if (_cache.TryGetValue(key, out var cached))
            {
                // 数据只取决于（账套、区间、排序），但缓存里存的 Options 会被 SelectAccounts 等
                // 读取做「选科目」：科目编码、级次、只列明细这些条件不同的第二个查询不能复用
                // 第一个查询的筛选结果，浅拷贝一份只换 Options（集合共享，不重复查库）。
                return SameSelection(cached.Options, options) ? cached : CloneWith(cached, options);
            }

            var dataSet = await BuildDataSet(accountSet, options, start, end, cancellationToken);
            _cache[key] = dataSet;
            return dataSet;
        }

        /// <summary>影响「选哪些科目」的条件是否一致（科目编码串、级次上下限、只列明细科目）。</summary>
        private static bool SameSelection(LedgerQueryOptions a, LedgerQueryOptions b)
            => a.AccountExpression == b.AccountExpression
               && a.MinLevel == b.MinLevel
               && a.MaxLevel == b.MaxLevel
               && a.ShowOnlyLeaf == b.ShowOnlyLeaf;

        /// <summary>数据集合原样共享，仅把 Options 换成新查询的条件。</summary>
        private static LedgerDataSet CloneWith(LedgerDataSet source, LedgerQueryOptions options) => new()
        {
            AccountSet = source.AccountSet,
            Options = options,
            StartDate = source.StartDate,
            EndDate = source.EndDate,
            Accounts = source.Accounts,
            AccountsById = source.AccountsById,
            AssistItemsById = source.AssistItemsById,
            Facts = source.Facts,
            OpeningByAccount = source.OpeningByAccount,
            OpeningQtyByAccount = source.OpeningQtyByAccount,
            OpeningByAccountAssist = source.OpeningByAccountAssist,
            OpeningQtyByAccountAssist = source.OpeningQtyByAccountAssist,
            OpeningForeignByAccountCurrency = source.OpeningForeignByAccountCurrency,
            UnpostedVoucherCount = source.UnpostedVoucherCount,
        };

        private async Task<LedgerDataSet> BuildDataSet(
            AccountSet accountSet,
            LedgerQueryOptions options,
            DateOnly start,
            DateOnly end,
            CancellationToken cancellationToken)
        {
            var accountSetId = accountSet.Id;
            var accounts = start.Year == accountSet.StartYear && accountSet.StartMonth > 1
                ? await _accountRepository.GetAllWithSettingsAsync(accountSetId, cancellationToken)
                : await _accountRepository.GetAllAsync(accountSetId, cancellationToken);
            var assistItems = await _assistItemRepository.GetAllAsync(accountSetId, cancellationToken);
            var facts = await _source.GetFactsAsync(accountSetId, start, end, cancellationToken);
            var openingFromVouchers = await _source.GetOpeningNetByAccountAsync(accountSetId, start, cancellationToken);
            var openingQtyFromVouchers = await _source.GetOpeningNetQtyByAccountAsync(accountSetId, start, cancellationToken);
            var openingFromAssist = await _source.GetOpeningNetByAssistAsync(accountSetId, start, cancellationToken);
            var openingQtyFromAssist = await _source.GetOpeningNetQtyByAssistAsync(accountSetId, start, cancellationToken);
            var unposted = await _source.CountUnpostedAsync(accountSetId, start, end, cancellationToken);

            var opening = MergeAccountOpening(accounts, openingFromVouchers);
            var openingQty = MergeAccountOpeningQty(accounts, openingQtyFromVouchers);

            // 按币种查看时才额外装载该币别的期初（启用期初 + 起始日前分录）；综合本位币口径不需要。
            IReadOnlyDictionary<CurrencyBalanceKey, ForeignNet> openingForeign = new Dictionary<CurrencyBalanceKey, ForeignNet>();
            if (options.CurrencyId is { } currencyId)
            {
                var enabled = await _source.GetEnabledForeignOpeningAsync(accountSetId, cancellationToken);
                var fromVouchers = await _source.GetOpeningNetByAccountCurrencyAsync(accountSetId, start, cancellationToken);
                openingForeign = MergeAccountCurrencyOpening(currencyId, enabled, fromVouchers);
            }
            else if (options.RmbOnly)
            {
                // 仅人民币视图：从综合本位币扣减全部外币，需带出所有外币期初（不按单一币别过滤）。
                var enabled = await _source.GetEnabledForeignOpeningAsync(accountSetId, cancellationToken);
                var fromVouchers = await _source.GetOpeningNetByAccountCurrencyAsync(accountSetId, start, cancellationToken);
                openingForeign = MergeAllCurrencyOpening(enabled, fromVouchers);
            }

            return new LedgerDataSet
            {
                AccountSet = accountSet,
                Options = options,
                StartDate = start,
                EndDate = end,
                Accounts = accounts,
                AccountsById = accounts.ToDictionary(a => a.Id),
                AssistItemsById = assistItems.ToDictionary(i => i.Id),
                Facts = SortFacts(facts, options.SortBy),
                OpeningByAccount = opening,
                OpeningQtyByAccount = openingQty,
                OpeningByAccountAssist = openingFromAssist,
                OpeningQtyByAccountAssist = openingQtyFromAssist,
                OpeningForeignByAccountCurrency = openingForeign,
                UnpostedVoucherCount = unposted,
            };
        }

        /// <summary>
        /// 科目期初 = 科目录入的启用期初余额（按余额方向换算为借 - 贷视角）+ 起始日之前已过账分录的累计净额。
        /// 启用期初只登记在明细科目上，故仅取 <see cref="Account.IsLeaf"/> 为真的科目。
        /// </summary>
        private static Dictionary<Guid, decimal> MergeAccountOpening(
            IReadOnlyList<Account> accounts,
            IReadOnlyDictionary<Guid, decimal> openingFromVouchers)
        {
            var opening = new Dictionary<Guid, decimal>(openingFromVouchers.Count);
            foreach (var pair in openingFromVouchers)
            {
                opening[pair.Key] = pair.Value;
            }

            foreach (var account in accounts)
            {
                if (!account.IsLeaf || account.OpeningBalance == 0m)
                {
                    continue;
                }

                var netDebit = account.Direction == BalanceDirection.Debit ? account.OpeningBalance : -account.OpeningBalance;
                opening[account.Id] = opening.GetValueOrDefault(account.Id) + netDebit;
            }

            return opening;
        }

        /// <summary>
        /// 科目期初数量（净借方视角）= 科目录入的启用期初数量（按余额方向换算）+ 起始日之前分录的累计净数量。
        /// 仅数量核算的明细科目录入期初数量，其余无键。
        /// </summary>
        private static Dictionary<Guid, decimal> MergeAccountOpeningQty(
            IReadOnlyList<Account> accounts,
            IReadOnlyDictionary<Guid, decimal> openingQtyFromVouchers)
        {
            var opening = new Dictionary<Guid, decimal>(openingQtyFromVouchers.Count);
            foreach (var pair in openingQtyFromVouchers)
            {
                opening[pair.Key] = pair.Value;
            }

            foreach (var account in accounts)
            {
                if (!account.IsLeaf || account.OpeningQuantity == 0m)
                {
                    continue;
                }

                var netQty = account.Direction == BalanceDirection.Debit ? account.OpeningQuantity : -account.OpeningQuantity;
                opening[account.Id] = opening.GetValueOrDefault(account.Id) + netQty;
            }

            return opening;
        }

        /// <summary>
        /// 指定币别的科目期初（借 - 贷视角）= 该币别启用期初 + 起始日前该币别已过账分录累计净额。
        /// 两份聚合均以「科目 × 币别」为键，先取启用期初再叠加起始日前分录。
        /// </summary>
        private static Dictionary<CurrencyBalanceKey, ForeignNet> MergeAccountCurrencyOpening(
            Guid currencyId,
            IReadOnlyDictionary<CurrencyBalanceKey, ForeignNet> enabledOpening,
            IReadOnlyDictionary<CurrencyBalanceKey, ForeignNet> openingFromVouchers)
        {
            var opening = new Dictionary<CurrencyBalanceKey, ForeignNet>();
            foreach (var pair in enabledOpening)
            {
                if (pair.Key.CurrencyId == currencyId)
                {
                    opening[pair.Key] = pair.Value;
                }
            }

            foreach (var pair in openingFromVouchers)
            {
                if (pair.Key.CurrencyId != currencyId)
                {
                    continue;
                }

                var cur = opening.GetValueOrDefault(pair.Key);
                opening[pair.Key] = new ForeignNet(cur.Foreign + pair.Value.Foreign, cur.Local + pair.Value.Local);
            }

            return opening;
        }

        /// <summary>
        /// 全部外币的科目期初（借 - 贷视角，原币 / 本位币）= 各币别启用期初 + 起始日前各币别已过账分录累计。
        /// 仅人民币视图用：保留所有「科目 × 币别」键，供账簿从综合本位币逐币扣减。
        /// </summary>
        private static Dictionary<CurrencyBalanceKey, ForeignNet> MergeAllCurrencyOpening(
            IReadOnlyDictionary<CurrencyBalanceKey, ForeignNet> enabledOpening,
            IReadOnlyDictionary<CurrencyBalanceKey, ForeignNet> openingFromVouchers)
        {
            var opening = new Dictionary<CurrencyBalanceKey, ForeignNet>();
            foreach (var pair in enabledOpening)
            {
                opening[pair.Key] = pair.Value;
            }

            foreach (var pair in openingFromVouchers)
            {
                var cur = opening.GetValueOrDefault(pair.Key);
                opening[pair.Key] = new ForeignNet(cur.Foreign + pair.Value.Foreign, cur.Local + pair.Value.Local);
            }

            return opening;
        }

        private static IReadOnlyList<LedgerFact> SortFacts(IReadOnlyList<LedgerFact> facts, LedgerSortBy sortBy)
        {
            // 装载查询恒按日期序返回，按凭证字号排序时在此重排；行号保证同一凭证内稳定。
            IEnumerable<LedgerFact> ordered = sortBy switch
            {
                LedgerSortBy.VoucherNumber => facts
                    .OrderBy(f => f.Word, StringComparer.Ordinal)
                    .ThenBy(f => f.Number)
                    .ThenBy(f => f.Date)
                    .ThenBy(f => f.LineNumber),
                _ => facts.OrderBy(f => f.Date).ThenBy(f => f.Word, StringComparer.Ordinal).ThenBy(f => f.Number).ThenBy(f => f.LineNumber),
            };

            return ordered.ToList();
        }

        /// <summary>
        /// 归一并补全查询区间（不装载数据）。账页需要知道归一后的月份边界时调用，
        /// 例如明细账要把本年 1 月起的事实一并装入以计算「本年累计」。
        /// </summary>
        public async Task<(DateOnly Start, DateOnly End)> ResolveRangeAsync(Guid accountSetId, LedgerQueryOptions options, CancellationToken cancellationToken = default)
        {
            var validationError = options.Validate();
            if (validationError is not null)
            {
                throw new LedgerException(validationError);
            }

            var accountSet = await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken)
                             ?? throw new LedgerException("指定的账套不存在。");

            return await ResolveRangeAsync(accountSet, options, cancellationToken);
        }

        /// <summary>按账套启用期间与凭证边界补全缺省区间，再把起止日各归一到所在月首日/末日。</summary>
        private async Task<(DateOnly Start, DateOnly End)> ResolveRangeAsync(
            AccountSet accountSet,
            LedgerQueryOptions options,
            CancellationToken cancellationToken)
        {
            var enabledStart = new DateOnly(accountSet.StartYear, accountSet.StartMonth, 1);
            if (options.StartDate is null && options.EndDate is null)
            {
                // 缺省区间从账套启用期间起算，启用后没有凭证的月份也占行；
                // 同时仍覆盖全部凭证（含未过账草稿），避免录入日期落在账页之外。
                var (first, last) = await _source.GetVoucherDateBoundsAsync(accountSet.Id, cancellationToken);
                var startDate = first is { } min && min < enabledStart ? min : enabledStart;
                var endDate = last is { } max && max > enabledStart ? max : enabledStart;
                return (MonthStart(startDate), MonthEnd(endDate));
            }

            var start = MonthStart(options.StartDate ?? (options.EndDate is { } onlyEnd ? onlyEnd : enabledStart));
            var end = MonthEnd(options.EndDate ?? options.StartDate ?? enabledStart);
            return (start, end);
        }

        private static DateOnly MonthStart(DateOnly date) => new(date.Year, date.Month, 1);

        private static DateOnly MonthEnd(DateOnly date) => new(date.Year, date.Month, DateTime.DaysInMonth(date.Year, date.Month));
    }
}
