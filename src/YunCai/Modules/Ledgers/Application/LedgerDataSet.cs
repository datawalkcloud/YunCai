using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Assist.Domain;

namespace YunCai.Modules.Ledgers.Application
{
    /// <summary>
    /// 一次账簿查询的装载结果：同一请求内所有账页共用的事实、期初与两级聚合。
    /// <para>
    /// 装载只按「日期区间 + 已过账」裁剪，科目条件、级次、摘要关键字等显示条件一律在投影阶段应用
    /// （见 <see cref="SelectAccounts"/> 与各账页 Service）。这样合计口径不受显示条件影响，
    /// 也允许同一份数据在多个账页间复用。
    /// </para>
    /// </summary>
    public sealed class LedgerDataSet
    {
        private Dictionary<Guid, List<Guid>>? _subtreeIndex;
        private Dictionary<Guid, List<LedgerFact>>? _factsByVoucher;
        private ILookup<Guid, LedgerFact>? _factsByAccount;
        private LedgerBalances? _balances;
        private Dictionary<CurrencyBalanceKey, CurrencyBalance>? _balancesByCurrency;
        private Dictionary<Guid, CurrencyBalance>? _foreignByAccount;

        /// <summary>所属账套。</summary>
        public required AccountSet AccountSet { get; init; }

        /// <summary>本次查询条件（已校验）。</summary>
        public required LedgerQueryOptions Options { get; init; }

        /// <summary>起始日期，已归一到所在月首日。</summary>
        public required DateOnly StartDate { get; init; }

        /// <summary>截止日期，已归一到所在月末日。</summary>
        public required DateOnly EndDate { get; init; }

        /// <summary>账套内全部科目，按编码排序。</summary>
        public required IReadOnlyList<Account> Accounts { get; init; }

        /// <summary>科目标识索引。</summary>
        public required IReadOnlyDictionary<Guid, Account> AccountsById { get; init; }

        /// <summary>账套内全部辅助核算档案，按标识索引。</summary>
        public required IReadOnlyDictionary<Guid, AssistItem> AssistItemsById { get; init; }

        /// <summary>区间内的已过账分录事实，已按查询条件的排序方式排好序。</summary>
        public required IReadOnlyList<LedgerFact> Facts { get; init; }

        /// <summary>期初净额（借 - 贷）：科目启用期初 + 起始日之前已过账分录累计。</summary>
        public required IReadOnlyDictionary<Guid, decimal> OpeningByAccount { get; init; }

        /// <summary>期初净数量（借 - 贷）：数量核算科目启用期初数量 + 起始日之前已过账分录累计。非数量科目无键。</summary>
        public IReadOnlyDictionary<Guid, decimal> OpeningQtyByAccount { get; init; } = new Dictionary<Guid, decimal>();

        /// <summary>期初净额（借 - 贷）：起始日之前已过账分录按「科目 × 档案」累计。</summary>
        public required IReadOnlyDictionary<BalanceKey, decimal> OpeningByAccountAssist { get; init; }

        /// <summary>期初净数量（借 - 贷）：起始日之前已过账分录按「科目 × 档案」累计的数量，仅数量核算分录有键。</summary>
        public IReadOnlyDictionary<BalanceKey, decimal> OpeningQtyByAccountAssist { get; init; } = new Dictionary<BalanceKey, decimal>();

        /// <summary>
        /// 指定币别的期初净额（原币 / 本位币，借 - 贷）：该币别启用期初 + 起始日前该币别已过账分录累计。
        /// 仅「按币种查看」（<see cref="LedgerQueryOptions.CurrencyId"/> 非空）时装载，综合本位币口径为空表。
        /// </summary>
        public IReadOnlyDictionary<CurrencyBalanceKey, ForeignNet> OpeningForeignByAccountCurrency { get; init; } = new Dictionary<CurrencyBalanceKey, ForeignNet>();

        /// <summary>区间内未过账凭证张数，供页头提示「有 N 张凭证未过账，未纳入账簿」。</summary>
        public required int UnpostedVoucherCount { get; init; }

        /// <summary>起始会计期间（yyyyMM）。</summary>
        public int StartPeriod => PeriodOf(StartDate);

        /// <summary>截止会计期间（yyyyMM）。</summary>
        public int EndPeriod => PeriodOf(EndDate);

        /// <summary>期间显示文本，形如 2026-07-01 至 2026-07-31。</summary>
        public string PeriodText => $"{StartDate:yyyy-MM-dd} 至 {EndDate:yyyy-MM-dd}";

        /// <summary>账套已结账到的期间文本（未结账为 null），供页头标注进度。</summary>
        public string? ClosedPeriodText => AccountSet.ClosedPeriodText();

        /// <summary>截止期间是否已结账（未结账期间允许查询，仅在页头标注状态）。</summary>
        public bool IsEndPeriodClosed => AccountSet.ClosedPeriod >= EndPeriod;

        /// <summary>把日期换算成会计期间标识 yyyyMM。</summary>
        public static int PeriodOf(DateOnly date) => date.Year * 100 + date.Month;

        /// <summary>按查询条件挑选要列示的科目：编码条件、级次上限、是否只列最明细。</summary>
        public IReadOnlyList<Account> SelectAccounts()
        {
            var selector = AccountCodeSelector.Parse(Options.AccountExpression);
            var maxLevel = Options.MaxLevel;
            var minLevel = Options.MinLevel;
            var result = new List<Account>();
            foreach (var account in Accounts)
            {
                if (Options.ShowOnlyLeaf && !account.IsLeaf)
                {
                    continue;
                }

                if (maxLevel is { } level && account.Level > level)
                {
                    continue;
                }

                if (minLevel is { } lo && account.Level < lo)
                {
                    continue;
                }

                if (selector.Matches(account))
                {
                    result.Add(account);
                }
            }

            return result;
        }

        /// <summary>科目自身及其全部下级科目的标识（含自身），按编码排序。用上级链路构建，不依赖编码前缀约定。</summary>
        public IReadOnlyList<Guid> SubtreeAccountIds(Account account)
        {
            _subtreeIndex ??= BuildSubtreeIndex();
            return _subtreeIndex.TryGetValue(account.Id, out var ids) ? ids : [account.Id];
        }

        /// <summary>
        /// 取科目余额：明细科目直接取聚合值；非明细科目为其全部下级科目（含自身直接挂账部分）的合计，
        /// 使总账与余额表的上级行恒等于下级之和。
        /// </summary>
        public BalanceAmounts GetAccountBalance(Account account)
        {
            var ids = SubtreeAccountIds(account);
            if (ids.Count == 1)
            {
                return Balances.ByAccount.GetValueOrDefault(account.Id);
            }

            decimal opening = 0m, debit = 0m, credit = 0m;
            foreach (var id in ids)
            {
                var balance = Balances.ByAccount.GetValueOrDefault(id);
                opening += balance.OpeningNet;
                debit += balance.PeriodDebit;
                credit += balance.PeriodCredit;
            }

            return new BalanceAmounts(opening, debit, credit);
        }

        /// <summary>
        /// 取科目在指定币别口径下的余额：明细科目直接取聚合值；上级为整棵子树合计，与 <see cref="GetAccountBalance"/> 同口径。
        /// 只累计该币别的分录（原币取 <see cref="LedgerFact.ForeignAmount"/>、本位币取该币别分录折算额），
        /// 期初取 <see cref="OpeningForeignByAccountCurrency"/>。
        /// </summary>
        public CurrencyBalance GetAccountBalanceInCurrency(Account account, Guid currencyId)
        {
            var byCurrency = BalancesByCurrency;
            decimal openingForeign = 0m, openingLocal = 0m;
            decimal periodForeignDebit = 0m, periodForeignCredit = 0m;
            decimal periodLocalDebit = 0m, periodLocalCredit = 0m;
            foreach (var id in SubtreeAccountIds(account))
            {
                var leaf = byCurrency.GetValueOrDefault(new CurrencyBalanceKey(id, currencyId));
                openingForeign += leaf.OpeningForeignNet;
                openingLocal += leaf.OpeningLocalNet;
                periodForeignDebit += leaf.PeriodForeignDebit;
                periodForeignCredit += leaf.PeriodForeignCredit;
                periodLocalDebit += leaf.PeriodLocalDebit;
                periodLocalCredit += leaf.PeriodLocalCredit;
            }

            return new CurrencyBalance(openingForeign, openingLocal, periodForeignDebit, periodForeignCredit, periodLocalDebit, periodLocalCredit);
        }

        /// <summary>
        /// 仅人民币（本位币）口径余额：综合本位币扣减全部外币的本位币折算额，只留未挂外币（CurrencyId 为空）的分录。
        /// 明细科目直接取聚合值；上级为整棵子树合计，与 <see cref="GetAccountBalance"/> 同口径。
        /// <para>
        /// 依赖装载时以 <see cref="LedgerQueryOptions.RmbOnly"/> 带出「全部外币」期初（否则期初扣减不完整）；
        /// 本期外币发生额本就来自全量 <see cref="Facts"/>，无需额外装载。
        /// </para>
        /// </summary>
        public BalanceAmounts GetRmbBalance(Account account)
        {
            var foreign = ForeignByAccountAllCurrency;
            decimal opening = 0m, debit = 0m, credit = 0m;
            foreach (var id in SubtreeAccountIds(account))
            {
                var comp = Balances.ByAccount.GetValueOrDefault(id);
                var cur = foreign.GetValueOrDefault(id);
                opening += comp.OpeningNet - cur.OpeningLocalNet;
                debit += comp.PeriodDebit - cur.PeriodLocalDebit;
                credit += comp.PeriodCredit - cur.PeriodLocalCredit;
            }

            return new BalanceAmounts(opening, debit, credit);
        }

        /// <summary>按「科目」聚合的全部外币（跨所有币别）期初与本期本位币折算额，供 <see cref="GetRmbBalance"/> 扣减。</summary>
        private Dictionary<Guid, CurrencyBalance> ForeignByAccountAllCurrency => _foreignByAccount ??= BuildForeignByAccountAllCurrency();

        private Dictionary<Guid, CurrencyBalance> BuildForeignByAccountAllCurrency()
        {
            var result = new Dictionary<Guid, CurrencyBalance>();
            foreach (var pair in BalancesByCurrency)
            {
                var id = pair.Key.AccountId;
                var cur = result.GetValueOrDefault(id);
                var b = pair.Value;
                result[id] = cur with
                {
                    OpeningLocalNet = cur.OpeningLocalNet + b.OpeningLocalNet,
                    PeriodLocalDebit = cur.PeriodLocalDebit + b.PeriodLocalDebit,
                    PeriodLocalCredit = cur.PeriodLocalCredit + b.PeriodLocalCredit,
                };
            }

            return result;
        }

        /// <summary>按「科目 × 币别」聚合的本期发生与期初（惰性构建）。仅外币核算分录有键。</summary>
        private Dictionary<CurrencyBalanceKey, CurrencyBalance> BalancesByCurrency => _balancesByCurrency ??= BuildBalancesByCurrency();

        private Dictionary<CurrencyBalanceKey, CurrencyBalance> BuildBalancesByCurrency()
        {
            var result = new Dictionary<CurrencyBalanceKey, CurrencyBalance>();

            void Add(Guid accountId, Guid currencyId, CurrencyBalance delta)
            {
                var key = new CurrencyBalanceKey(accountId, currencyId);
                var cur = result.GetValueOrDefault(key);
                result[key] = cur with
                {
                    OpeningForeignNet = cur.OpeningForeignNet + delta.OpeningForeignNet,
                    OpeningLocalNet = cur.OpeningLocalNet + delta.OpeningLocalNet,
                    PeriodForeignDebit = cur.PeriodForeignDebit + delta.PeriodForeignDebit,
                    PeriodForeignCredit = cur.PeriodForeignCredit + delta.PeriodForeignCredit,
                    PeriodLocalDebit = cur.PeriodLocalDebit + delta.PeriodLocalDebit,
                    PeriodLocalCredit = cur.PeriodLocalCredit + delta.PeriodLocalCredit,
                };
            }

            // 期初：来自装载好的该币别启用期初 + 起始日前分录净额。
            foreach (var pair in OpeningForeignByAccountCurrency)
            {
                Add(pair.Key.AccountId, pair.Key.CurrencyId, new CurrencyBalance(
                    pair.Value.Foreign, pair.Value.Local, 0m, 0m, 0m, 0m));
            }

            // 本期：按外币核算分录累计原币与本位币的借 / 贷发生额（红字保留在对应侧）。
            // 期末调汇的纯本位币调整分录也挂币种标签（原币为 0），计入该币别的本位币发生额、不动原币。
            foreach (var fact in Facts)
            {
                if (fact.CurrencyId is not { } currencyId)
                {
                    continue;
                }

                if (fact.Debit != 0m)
                {
                    Add(fact.AccountId, currencyId, new CurrencyBalance(0m, 0m, fact.ForeignAmount, 0m, fact.Debit, 0m));
                }
                else
                {
                    Add(fact.AccountId, currencyId, new CurrencyBalance(0m, 0m, 0m, fact.ForeignAmount, 0m, fact.Credit));
                }
            }

            return result;
        }

        /// <summary>两级聚合结果（惰性计算并缓存）。</summary>
        public LedgerBalances Balances => _balances ??= BuildBalances();

        /// <summary>
        /// 取科目数量余额（数量金额式）：明细科目取自身，上级取整棵子树合计，与 <see cref="GetAccountBalance"/> 同口径。
        /// 返回 期初净数量 / 本期收入数量 / 本期发出数量 / 结存净数量。结存单价由调用方按 结存金额 ÷ 结存数量 计算。
        /// </summary>
        public (decimal Opening, decimal In, decimal Out, decimal Ending) GetAccountBalanceQty(Account account)
        {
            var ids = SubtreeAccountIds(account);
            decimal opening = 0m, periodIn = 0m, periodOut = 0m;
            foreach (var id in ids)
            {
                opening += OpeningQtyByAccount.GetValueOrDefault(id);
                var qty = Balances.ByAccountQty.GetValueOrDefault(id);
                periodIn += qty.PeriodIn;
                periodOut += qty.PeriodOut;
            }

            return (opening, periodIn, periodOut, opening + periodIn - periodOut);
        }

        /// <summary>同一凭证内的全部事实（保持装载顺序），供「显示对方科目」等需要按凭证取邻行数据的投影复用。</summary>
        public IReadOnlyList<LedgerFact> FactsOfVoucher(Guid voucherId)
        {
            _factsByVoucher ??= Facts.GroupBy(f => f.VoucherId).ToDictionary(g => g.Key, g => g.ToList());
            return _factsByVoucher.TryGetValue(voucherId, out var facts) ? facts : [];
        }

        /// <summary>同一科目下的事实分组（惰性构建），供各账页按科目取流水时避免全表扫描。</summary>
        public ILookup<Guid, LedgerFact> FactsByAccount => _factsByAccount ??= Facts.ToLookup(f => f.AccountId);

        /// <summary>
        /// 指定科目集合（通常是某科目的全部下级）在该辅助核算维度下登记过的档案标识。
        /// 除区间内分录外，还包含期初（起始日之前分录与启用期初辅助明细）登记过的档案，
        /// 否则「仅有期初、本期无发生」的档案会整行丢失；数量核算档案只有期初数量时同样要出现在账上，
        /// 故金额期初与数量期初两个键集都并入。
        /// </summary>
        public IEnumerable<Guid> AssistItemIds(AssistType type, IReadOnlyList<Guid> accountIds)
        {
            var set = new HashSet<Guid>();
            var idSet = accountIds.ToHashSet();
            foreach (var accountId in idSet)
            {
                foreach (var fact in FactsByAccount[accountId])
                {
                    foreach (var assist in fact.Assists)
                    {
                        if (assist.Type == type)
                        {
                            set.Add(assist.ItemId);
                        }
                    }
                }
            }

            foreach (var source in new IReadOnlyDictionary<BalanceKey, decimal>[] { OpeningByAccountAssist, OpeningQtyByAccountAssist })
            {
                foreach (var key in source.Keys)
                {
                    if (key.AssistType == type && key.AssistItemId is { } itemId && idSet.Contains(key.AccountId))
                    {
                        set.Add(itemId);
                    }
                }
            }

            return set;
        }

        /// <summary>把科目名称按编码前缀展开成「上级科目 → 本级」的完整路径文本，用于多栏账与明细账表头。</summary>
        public string AccountPath(Account account)
        {
            var segments = new List<string>();
            var current = account;
            while (current is not null)
            {
                segments.Add(current.Name);
                current = current.ParentId is { } parentId ? AccountsById.GetValueOrDefault(parentId) : null;
            }

            segments.Reverse();
            return string.Join(" / ", segments);
        }

        private LedgerBalances BuildBalances()
        {
            var periodDebit = new Dictionary<Guid, decimal>();
            var periodCredit = new Dictionary<Guid, decimal>();
            var periodQtyIn = new Dictionary<Guid, decimal>();
            var periodQtyOut = new Dictionary<Guid, decimal>();
            var assistDebit = new Dictionary<BalanceKey, decimal>();
            var assistCredit = new Dictionary<BalanceKey, decimal>();
            var assistQtyIn = new Dictionary<BalanceKey, decimal>();
            var assistQtyOut = new Dictionary<BalanceKey, decimal>();

            foreach (var fact in Facts)
            {
                periodDebit[fact.AccountId] = periodDebit.GetValueOrDefault(fact.AccountId) + fact.Debit;
                periodCredit[fact.AccountId] = periodCredit.GetValueOrDefault(fact.AccountId) + fact.Credit;

                // 数量核算分录按发生侧累计收入 / 发出数量（红字保留在对应侧）。
                if (fact.Quantity != 0m)
                {
                    if (fact.Debit != 0m)
                    {
                        periodQtyIn[fact.AccountId] = periodQtyIn.GetValueOrDefault(fact.AccountId) + fact.Quantity;
                    }
                    else
                    {
                        periodQtyOut[fact.AccountId] = periodQtyOut.GetValueOrDefault(fact.AccountId) + fact.Quantity;
                    }
                }

                // 同一分录挂同一类别的多个档案时，各档案分别计一次全额（多选辅助核算的通行口径）。
                foreach (var assist in fact.Assists)
                {
                    var key = new BalanceKey(fact.AccountId, assist.Type, assist.ItemId);
                    assistDebit[key] = assistDebit.GetValueOrDefault(key) + fact.Debit;
                    assistCredit[key] = assistCredit.GetValueOrDefault(key) + fact.Credit;

                    if (fact.Quantity != 0m)
                    {
                        if (fact.Debit != 0m)
                        {
                            assistQtyIn[key] = assistQtyIn.GetValueOrDefault(key) + fact.Quantity;
                        }
                        else
                        {
                            assistQtyOut[key] = assistQtyOut.GetValueOrDefault(key) + fact.Quantity;
                        }
                    }
                }
            }

            var byAccount = new Dictionary<Guid, BalanceAmounts>();
            foreach (var accountId in UnionKeys(periodDebit.Keys, periodCredit.Keys, OpeningByAccount.Keys))
            {
                var opening = OpeningByAccount.GetValueOrDefault(accountId);
                byAccount[accountId] = new BalanceAmounts(opening, periodDebit.GetValueOrDefault(accountId), periodCredit.GetValueOrDefault(accountId));
            }

            var byAccountAssist = new Dictionary<BalanceKey, BalanceAmounts>();
            foreach (var key in UnionKeys(assistDebit.Keys, assistCredit.Keys, OpeningByAccountAssist.Keys))
            {
                byAccountAssist[key] = new BalanceAmounts(
                    OpeningByAccountAssist.GetValueOrDefault(key),
                    assistDebit.GetValueOrDefault(key),
                    assistCredit.GetValueOrDefault(key));
            }

            var byAccountQty = new Dictionary<Guid, BalanceQty>();
            foreach (var accountId in UnionKeys(periodQtyIn.Keys, periodQtyOut.Keys, Array.Empty<Guid>()))
            {
                byAccountQty[accountId] = new BalanceQty(periodQtyIn.GetValueOrDefault(accountId), periodQtyOut.GetValueOrDefault(accountId));
            }

            var byAccountAssistQty = new Dictionary<BalanceKey, BalanceQty>();
            foreach (var key in UnionKeys(assistQtyIn.Keys, assistQtyOut.Keys, Array.Empty<BalanceKey>()))
            {
                byAccountAssistQty[key] = new BalanceQty(assistQtyIn.GetValueOrDefault(key), assistQtyOut.GetValueOrDefault(key));
            }

            return new LedgerBalances
            {
                ByAccount = byAccount,
                ByAccountAssist = byAccountAssist,
                ByAccountQty = byAccountQty,
                ByAccountAssistQty = byAccountAssistQty,
            };
        }

        private static IEnumerable<T> UnionKeys<T>(IEnumerable<T> a, IEnumerable<T> b, IEnumerable<T> c)
        {
            var set = new HashSet<T>(a);
            set.UnionWith(b);
            set.UnionWith(c);
            return set;
        }

        private Dictionary<Guid, List<Guid>> BuildSubtreeIndex()
        {
            var childrenByParent = new Dictionary<Guid, List<Account>>();
            foreach (var account in Accounts)
            {
                if (account.ParentId is { } parentId)
                {
                    if (!childrenByParent.TryGetValue(parentId, out var list))
                    {
                        list = [];
                        childrenByParent[parentId] = list;
                    }

                    list.Add(account);
                }
            }

            var index = new Dictionary<Guid, List<Guid>>(Accounts.Count);
            foreach (var account in Accounts)
            {
                CollectSubtree(account, childrenByParent, index);
            }

            return index;
        }

        private static void CollectSubtree(
            Account account,
            Dictionary<Guid, List<Account>> childrenByParent,
            Dictionary<Guid, List<Guid>> index)
        {
            if (index.TryGetValue(account.Id, out var collected))
            {
                return;
            }

            // 先占位再递归，保证父级列表在子级补齐后可直接追加，整棵树只遍历一遍。
            var ids = new List<Guid> { account.Id };
            index[account.Id] = ids;
            if (childrenByParent.TryGetValue(account.Id, out var children))
            {
                children.Sort((a, b) => string.CompareOrdinal(a.Code, b.Code));
                foreach (var child in children)
                {
                    CollectSubtree(child, childrenByParent, index);
                    ids.AddRange(index[child.Id]);
                }
            }
        }
    }
}
