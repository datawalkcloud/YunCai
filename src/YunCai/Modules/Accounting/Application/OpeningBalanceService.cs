using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Assist.Domain;

namespace YunCai.Modules.Accounting.Application
{
    /// <summary>期初余额业务中的可预期错误（如账套不存在、科目非末级），用于向前端返回友好提示。</summary>
    public sealed class OpeningBalanceException : Exception
    {
        public OpeningBalanceException(string message) : base(message)
        {
        }
    }

    /// <summary>
    /// 期初余额应用服务：查询与批量保存账套启用期间的科目期初余额。
    /// 余额录在末级科目上（按余额方向为正），非末级科目由下级汇总；
    /// 合计按借贷拆列并给出试算平衡结论（借方合计 = 贷方合计）。
    /// 辅助核算末级科目进一步拆为「辅助档案组合 × 币别」的期初明细行，科目总额由明细汇总派生。
    /// </summary>
    public sealed class OpeningBalanceService
    {
        private readonly IAccountSetRepository _accountSetRepository;
        private readonly IAccountRepository _accountRepository;

        private readonly ICurrencyRepository? _currencies;
        private readonly IAssistItemRepository? _assistItems;

        public OpeningBalanceService(
            IAccountSetRepository accountSetRepository,
            IAccountRepository accountRepository,
            ICurrencyRepository? currencies = null,
            IAssistItemRepository? assistItems = null)
        {
            _accountSetRepository = accountSetRepository;
            _accountRepository = accountRepository;
            _currencies = currencies;
            _assistItems = assistItems;
        }

        /// <summary>获取指定账套的期初余额表（全部科目，按编码排序，含试算平衡合计）。</summary>
        public async Task<OpeningBalancesDto> GetAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            var accountSet = await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken)
                             ?? throw new OpeningBalanceException("指定的账套不存在。");
            var accounts = await _accountRepository.GetAllWithSettingsAsync(accountSetId, cancellationToken);
            return Build(accounts, lockAccum: accountSet.StartMonth == 1);
        }

        /// <summary>
        /// 批量保存期初余额：仅末级科目允许录入，金额按科目余额方向为正（反方向余额用负数）。
        /// 辅助核算科目须按辅助明细行录入，服务端做维度/必填/重复/币别/并发版本/删除保护校验，
        /// 科目总额由明细汇总派生。保存后返回最新的期初余额表。
        /// </summary>
        public Task<OpeningBalancesDto> SaveAsync(Guid accountSetId, SaveOpeningBalancesRequest request, CancellationToken cancellationToken = default)
            => _accountRepository.ExecuteInTransactionAsync(
                () => SaveLockedAsync(accountSetId, request, cancellationToken), cancellationToken);

        private async Task<OpeningBalancesDto> SaveLockedAsync(Guid accountSetId, SaveOpeningBalancesRequest request, CancellationToken cancellationToken)
        {
            await _accountRepository.LockOpeningAsync(accountSetId, cancellationToken);
            var accountSet = await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken)
                             ?? throw new OpeningBalanceException("指定的账套不存在。");

            // 启用期已结账后禁止改写期初：期初属启用期间的账，账套一旦结至启用期（含）即视为历史账务，须先反结账。
            var startKey = accountSet.StartYear * 100 + accountSet.StartMonth;
            if (accountSet.ClosedPeriod != 0 && accountSet.ClosedPeriod >= startKey)
            {
                throw new OpeningBalanceException($"账套启用期已结账（已结账至 {accountSet.ClosedPeriodText()}），请先反结账后再修改期初。");
            }

            var accounts = await _accountRepository.GetAllWithSettingsAsync(accountSetId, cancellationToken);
            var accountsById = accounts.ToDictionary(a => a.Id, a => a);
            // 年初启用（1 月）的账套不存在「年初至启用月前」的累计发生额：累计锁定为零，年初余额即期初余额。
            var lockAccum = accountSet.StartMonth == 1;

            var items = request.Items ?? [];
            var needsForeign = items.Any(i => i.ForeignBalances?.Count > 0
                || i.AssistLines?.Any(l => l.CurrencyId != Guid.Empty && (l.ForeignAmount ?? 0m) != 0m) == true);
            var currencies = needsForeign && _currencies is not null
                ? (await _currencies.GetAllAsync(accountSetId, cancellationToken)).ToDictionary(c => c.Id)
                : [];

            // 档案字典（itemId -> 类别）：仅当本次提交涉及非空辅助组合时加载，用于跨账套/维度校验与回显。
            Dictionary<Guid, AssistType>? assistItemIndex = null;
            if (_assistItems is not null
                && items.Any(i => i.AssistLines?.Any(l => l.Assists?.Any(a => a.ItemId != Guid.Empty) == true) == true))
            {
                var all = await _assistItems.GetAllAsync(accountSetId, cancellationToken);
                assistItemIndex = all.ToDictionary(x => x.Id, x => x.Type);
            }

            foreach (var item in items)
            {
                if (!accountsById.TryGetValue(item.AccountId, out var account))
                {
                    throw new OpeningBalanceException("存在不属于当前账套的科目，请刷新后重试。");
                }

                if (account.IsAssistAccounted)
                {
                    ApplyAssistAccount(account, item, currencies, assistItemIndex, lockAccum);
                    continue;
                }

                try
                {
                    if (item.AssistLines is not null)
                    {
                        throw new OpeningBalanceException($"科目「{account.Code} {account.Name}」未开启辅助核算，不接受辅助明细录入。");
                    }

                    if (item.ForeignBalances is { } balances)
                    {
                        if (balances.Select(b => b.CurrencyId).Distinct().Count() != balances.Count)
                            throw new OpeningBalanceException("同一科目的外币期初不能重复录入同一币别。");
                        var total = balances.Sum(b => new ForeignMoney(b.CurrencyId, b.ForeignAmount, b.ExchangeRate, b.ConvertType)
                            .ToLocal(account, currencies));
                        if (balances.Count > 0 && total != item.Amount)
                            throw new OpeningBalanceException("外币期初折算合计与本币余额不一致。");
                        foreach (var c in account.Currencies)
                        {
                            var b = balances.FirstOrDefault(x => x.CurrencyId == c.CurrencyId);
                            c.SetOpening(b?.ForeignAmount ?? 0, b?.ExchangeRate ?? 0, b?.ConvertType ?? 0);
                        }
                    }
                    else if (account.Currencies.Any(c => c.ForeignAmount != 0) && item.Amount != account.OpeningBalance)
                        throw new OpeningBalanceException("请通过外币期初明细修改该科目的余额。");

                    account.SetOpeningBalance(item.Amount);
                    account.SetOpeningQuantity(item.Quantity);
                    account.SetOpeningAccumulations(
                        lockAccum ? null : item.DebitAccum,
                        lockAccum ? null : item.CreditAccum);
                }
                catch (InvalidOperationException ex)
                {
                    throw new OpeningBalanceException(ex.Message);
                }
            }

            if (await _accountRepository.HasProtectedOpeningChangesAsync(accountSetId, cancellationToken))
                throw new OpeningBalanceException("资产期初已确认，不能直接修改受控科目。请先撤销资产启用或在开放月办理更正。");
            await _accountRepository.SaveChangesAsync(cancellationToken);
            return Build(accounts, lockAccum);
        }

        /// <summary>
        /// 应用某辅助核算科目的明细集合（权威替换）：整批校验通过才落库，任一行不合规即抛错、不部分写入。
        /// </summary>
        private static void ApplyAssistAccount(
            Account account,
            OpeningBalanceItem item,
            Dictionary<Guid, Currency> currencies,
            IReadOnlyDictionary<Guid, AssistType>? assistItemIndex,
            bool lockAccum)
        {
            if (item.AssistLines is null)
            {
                throw new OpeningBalanceException($"辅助核算科目「{account.Code} {account.Name}」须按辅助明细录入期初，请刷新后重试。");
            }

            var configured = account.AssistTypes.Select(t => t.Type).ToHashSet();
            var required = account.AssistTypes.Where(t => t.IsRequired).Select(t => t.Type).ToList();
            var existingById = account.OpeningAssistLines.ToDictionary(l => l.Id);
            var keepIds = new HashSet<Guid>();
            var deleteIds = new HashSet<Guid>();
            var seenKeys = new HashSet<(Guid Currency, string Combo)>();

            foreach (var input in item.AssistLines)
            {
                if (input.Delete)
                {
                    if (input.Id is not { } deleteId || !existingById.TryGetValue(deleteId, out var target))
                    {
                        throw new OpeningBalanceException("存在无效的辅助明细行标识，请刷新后重试。");
                    }

                    if (input.ExpectedVersion != target.Version)
                    {
                        throw new OpeningBalanceException("有辅助期初明细已被他人修改，请刷新后重试。");
                    }

                    if (!seenKeys.Add((target.CurrencyId, target.ComboKey)))
                    {
                        throw new OpeningBalanceException("同一辅助期初明细行不能重复操作。");
                    }

                    deleteIds.Add(deleteId);
                    continue;
                }

                var refs = (input.Assists ?? Array.Empty<AssistRefDto>())
                    .Where(a => a.ItemId != Guid.Empty)
                    .Select(a => new AssistRef((AssistType)a.Type, a.ItemId))
                    .ToList();

                // 未配置的维度直接拒绝（例如科目只开客户却塞了项目）。
                foreach (var r in refs)
                {
                    if (!configured.Contains(r.Type))
                    {
                        throw new OpeningBalanceException($"科目「{account.Code} {account.Name}」未配置辅助维度「{AssistTypeText.Of(r.Type)}」。");
                    }
                }

                var comboKey = OpeningAssistCombo.Normalize(refs);
                var currencyId = input.CurrencyId == Guid.Empty ? OpeningAssistCombo.LocalCurrencyId : input.CurrencyId;

                if (!OpeningAssistCombo.IsEmpty(comboKey))
                {
                    // 跨账套 / 维度不符 / 档案不存在，均在此拒绝（组合键里的 ItemId 已在上方过滤掉空值）。
                    foreach (var r in refs)
                    {
                        if (assistItemIndex is null || !assistItemIndex.TryGetValue(r.ItemId, out var actualType) || actualType != r.Type)
                        {
                            throw new OpeningBalanceException($"辅助档案不存在、维度不符或不属于当前账套（{AssistTypeText.Of(r.Type)}）。");
                        }
                    }

                    // 非空组合须覆盖全部必填维度；空组合（未录入辅助核算）作为待分配草稿豁免。
                    var present = refs.Select(r => r.Type).ToHashSet();
                    var missing = required.Where(t => !present.Contains(t)).ToList();
                    if (missing.Count > 0)
                    {
                        throw new OpeningBalanceException("缺少必填辅助维度：" + string.Join("、", missing.Select(AssistTypeText.Of)) + "。");
                    }
                }

                if (!seenKeys.Add((currencyId, comboKey)))
                {
                    throw new OpeningBalanceException("存在重复的「辅助组合 + 币别」明细行，请合并后重试。");
                }

                if (currencyId != OpeningAssistCombo.LocalCurrencyId && !account.Currencies.Any(c => c.CurrencyId == currencyId))
                {
                    throw new OpeningBalanceException($"科目「{account.Code} {account.Name}」未启用该币别的外币核算。");
                }

                if (input.Quantity != 0m && !account.IsQuantityAccounted)
                {
                    throw new OpeningBalanceException($"科目「{account.Code} {account.Name}」未设置数量核算，不能录入期初数量。");
                }

                AccountOpeningAssistLine line;
                if (input.Id is { } id)
                {
                    if (!existingById.TryGetValue(id, out var existing))
                    {
                        throw new OpeningBalanceException("存在无效的辅助明细行标识，请刷新后重试。");
                    }

                    line = existing;
                    // 组合与币别是行身份，不允许原地改；要变更须删除后新增（避免静默移动余额）。
                    if (!string.Equals(line.ComboKey, comboKey, StringComparison.Ordinal) || line.CurrencyId != currencyId)
                    {
                        throw new OpeningBalanceException("辅助组合或币别不可直接修改，请删除该明细行后重新新增。");
                    }

                    if (input.ExpectedVersion is { } expected && expected != line.Version)
                    {
                        throw new OpeningBalanceException("有辅助期初明细已被他人修改，请刷新后重试。");
                    }
                }
                else
                {
                    // 新增：若同组合同币别已存在（前端未带 Id），归并为对该行的更新，保持幂等。
                    line = account.GetOrCreateOpeningAssistLine(currencyId, comboKey);
                }

                keepIds.Add(line.Id);

                if (decimal.Round(input.Amount, 2) != input.Amount || decimal.Round(input.Quantity, 8) != input.Quantity
                    || (input.DebitAccum is decimal dr && decimal.Round(dr, 2) != dr)
                    || (input.CreditAccum is decimal cr && decimal.Round(cr, 2) != cr))
                    throw new OpeningBalanceException("辅助期初金额与累计最多两位小数，数量最多八位小数。");
                if (currencyId == Guid.Empty && input.ForeignAmount is not (null or 0)
                    || currencyId != Guid.Empty && input.ForeignAmount is null or 0 && input.Amount != 0)
                    throw new OpeningBalanceException("辅助期初明细的币别与原币金额不一致。");
                var local = input.Amount;
                if (currencyId != OpeningAssistCombo.LocalCurrencyId && (input.ForeignAmount ?? 0m) != 0m)
                {
                    var foreignAmount = input.ForeignAmount ?? 0m;
                    var rate = input.ExchangeRate ?? 0m;
                    var convertType = input.ConvertType ?? 0;
                    local = new ForeignMoney(currencyId, foreignAmount, rate, convertType).ToLocal(account, currencies);
                    line.SetForeign(foreignAmount, rate, convertType);
                }
                else
                {
                    line.ClearForeign();
                }

                line.SetAmounts(local, input.Quantity);
                line.SetAccumulations(
                    lockAccum ? null : input.DebitAccum,
                    lockAccum ? null : input.CreditAccum);
                line.BumpVersion();
            }

            // 仅显式删除允许移除有数据的行，防止漏传明细误删余额。
            foreach (var stale in account.OpeningAssistLines.Where(l => !keepIds.Contains(l.Id)).ToList())
            {
                if (stale.HasData && !deleteIds.Contains(stale.Id))
                {
                    throw new OpeningBalanceException("含金额、累计、数量或外币的辅助期初明细行不能直接删除，请先清空或转移其余额。");
                }

                account.RemoveOpeningAssistLine(stale.Id);
            }

            // 科目总额/数量由明细汇总派生（按科目方向为正）。
            var total = account.OpeningAssistLines.Sum(l => l.OpeningBalance);
            var totalQty = account.OpeningAssistLines.Sum(l => l.OpeningQuantity);
            var flows = account.OpeningAssistLines.Count == 0 ? (Debit: (decimal?)null, Credit: (decimal?)null) : account.OpeningFlows();
            account.SetOpeningBalance(total);
            account.SetOpeningQuantity(totalQty);
            account.SetOpeningAccumulations(flows.Debit, flows.Credit);
            // 明细一旦接管外币，原科目单汇率值不再保留，避免清空明细后旧金额重新入账。
            foreach (var currency in account.Currencies) currency.SetOpening(0, 0, 0);
        }

        /// <summary>
        /// 年初余额反算：借方科目＝期初＋本年累计贷方－本年累计借方，贷方科目＝期初＋本年累计借方－本年累计贷方。
        /// 累计留空按 0 计（未填视为未发生）；年初启用（1 月）时累计整体锁定为零，年初＝期初。
        /// </summary>
        private static decimal ComputeYear(BalanceDirection direction, decimal opening, decimal? debitAccum, decimal? creditAccum)
        {
            var debit = debitAccum ?? 0m;
            var credit = creditAccum ?? 0m;
            return direction == BalanceDirection.Debit
                ? opening + credit - debit
                : opening + debit - credit;
        }

        /// <summary>
        /// 年初余额反算所需的累计发生额（借/贷）：辅助科目按明细行汇总，逐行把留空累计按 0 计；
        /// 普通科目取自身列。年初启用时统一按 0。
        /// </summary>
        private static (decimal Debit, decimal Credit) YearAccumulations(Account account, bool lockAccum)
        {
            if (lockAccum)
            {
                return (0m, 0m);
            }

            if (account.IsAssistAccounted && account.OpeningAssistLines.Count > 0)
            {
                return (account.OpeningAssistLines.Sum(l => l.DebitAccum ?? 0m),
                    account.OpeningAssistLines.Sum(l => l.CreditAccum ?? 0m));
            }

            return (account.OpeningDebitAccum ?? 0m, account.OpeningCreditAccum ?? 0m);
        }

        /// <summary>
        /// 构建期初余额表：末级取自身余额，非末级按下级末级科目净额向上汇总。
        /// 年初余额同口径沿上级汇总（年初净额＝期初净额－（借累计－贷累计）），
        /// 上级行因此与「期初＋累计」公式在整棵子树上一致。
        /// </summary>
        private static OpeningBalancesDto Build(IReadOnlyList<Account> accounts, bool lockAccum)
        {
            // 净借方余额（借-贷视角）：末级科目按方向换算，再沿上级链路向上累计。
            var netDebitById = new Dictionary<Guid, decimal>();
            // 净借方数量（借-贷视角）：同口径向上累计，供数量核算科目汇总期初数量。
            var netQtyById = new Dictionary<Guid, decimal>();
            // 年初净借方余额（借-贷视角）：期初净额扣掉年初至启用月前的累计净发生（借－贷），沿上级汇总。
            var yearNetById = new Dictionary<Guid, decimal>();
            var accountsById = accounts.ToDictionary(a => a.Id, a => a);

            foreach (var account in accounts.Where(a => a.IsLeaf))
            {
                var netDebit = account.Direction == BalanceDirection.Debit
                    ? account.OpeningBalance
                    : -account.OpeningBalance;
                var netQty = account.Direction == BalanceDirection.Debit
                    ? account.OpeningQuantity
                    : -account.OpeningQuantity;
                var (yearDebit, yearCredit) = YearAccumulations(account, lockAccum);
                var yearNet = netDebit - (yearDebit - yearCredit);

                var current = account;
                while (current is not null)
                {
                    netDebitById[current.Id] = netDebitById.GetValueOrDefault(current.Id) + netDebit;
                    netQtyById[current.Id] = netQtyById.GetValueOrDefault(current.Id) + netQty;
                    yearNetById[current.Id] = yearNetById.GetValueOrDefault(current.Id) + yearNet;
                    current = current.ParentId is { } parentId ? accountsById.GetValueOrDefault(parentId) : null;
                }
            }

            var rows = accounts
                .OrderBy(a => a.Code, StringComparer.Ordinal)
                .Select(a =>
                {
                    var assistRows = BuildAssistRows(a, lockAccum);
                    // 科目行累计：辅助科目按明细行汇总（任一未知则整体未知）；普通科目取自身列。
                    decimal? debitAccum;
                    decimal? creditAccum;
                    bool hasUnassigned;
                    if (a.IsAssistAccounted)
                    {
                        var persisted = a.OpeningAssistLines;
                        (debitAccum, creditAccum) = lockAccum ? (null, null) : a.OpeningFlows();
                        // 待分配：有真实空组合明细且带数据；或尚无任何明细但科目本身已有总额（旧科目刚开启辅助核算）。
                        hasUnassigned = persisted.Count == 0
                            ? (a.OpeningBalance != 0m || a.OpeningQuantity != 0m || debitAccum is not (null or 0)
                                || creditAccum is not (null or 0) || a.Currencies.Any(c => c.ForeignAmount != 0))
                            : persisted.Any(l => OpeningAssistCombo.IsEmpty(l.ComboKey) && l.HasData);
                    }
                    else
                    {
                        debitAccum = lockAccum ? null : a.OpeningDebitAccum;
                        creditAccum = lockAccum ? null : a.OpeningCreditAccum;
                        hasUnassigned = false;
                    }

                    var netDebit = netDebitById.GetValueOrDefault(a.Id);
                    var yearNet = yearNetById.GetValueOrDefault(a.Id);
                    var year = a.Direction == BalanceDirection.Debit ? yearNet : -yearNet;

                    return new OpeningBalanceRowDto
                    {
                        CurrencyIds = a.Currencies.Select(c => c.CurrencyId).ToArray(),
                        ForeignBalances = a.Currencies.Where(c => c.ForeignAmount != 0)
                            .Select(c => new ForeignBalanceDto(c.CurrencyId, c.ForeignAmount, c.ExchangeRate, c.ConvertType)).ToArray(),
                        AccountId = a.Id,
                        Code = a.Code,
                        Name = a.Name,
                        Category = a.Category,
                        Direction = a.Direction,
                        Level = a.Level,
                        IsLeaf = a.IsLeaf,
                        IsQuantityAccounted = a.IsQuantityAccounted,
                        Unit = a.Unit,
                        IsAssistAccounted = a.IsAssistAccounted,
                        AssistDims = a.AssistTypes
                            .OrderBy(t => (int)t.Type)
                            .Select(t => new AssistDimDto { Type = (int)t.Type, IsRequired = t.IsRequired })
                            .ToList(),
                        DebitAccum = debitAccum,
                        CreditAccum = creditAccum,
                        AssistRows = assistRows,
                        HasUnassigned = hasUnassigned,
                        OpeningBalance = a.IsLeaf
                            ? a.OpeningBalance
                            : (a.Direction == BalanceDirection.Debit ? netDebit : -netDebit),
                        OpeningQuantity = a.IsLeaf
                            ? a.OpeningQuantity
                            : (a.Direction == BalanceDirection.Debit ? netQtyById.GetValueOrDefault(a.Id) : -netQtyById.GetValueOrDefault(a.Id)),
                        Debit = netDebit > 0m ? netDebit : 0m,
                        Credit = netDebit < 0m ? -netDebit : 0m,
                        YearOpeningBalance = year,
                    };
                })
                .ToList();

            // 合计只统计末级科目，避免与上级汇总重复计数。
            var totalDebit = 0m;
            var totalCredit = 0m;
            foreach (var account in accounts.Where(a => a.IsLeaf))
            {
                var netDebit = netDebitById.GetValueOrDefault(account.Id);
                if (netDebit > 0m)
                {
                    totalDebit += netDebit;
                }
                else
                {
                    totalCredit += -netDebit;
                }
            }

            return new OpeningBalancesDto
            {
                Rows = rows,
                TotalDebit = totalDebit,
                TotalCredit = totalCredit,
                Balanced = totalDebit == totalCredit,
                UnassignedAccountCount = rows.Count(r => r.HasUnassigned),
            };
        }

        /// <summary>
        /// 返回辅助期初明细，尚无明细的旧科目仅将实际历史数据投影为空组合行。
        /// </summary>
        private static List<OpeningAssistRowDto> BuildAssistRows(Account a, bool lockAccum)
        {
            if (!a.IsAssistAccounted)
            {
                return [];
            }

            var rows = a.OpeningAssistLines
                .OrderBy(l => l.ComboKey, StringComparer.Ordinal)
                .ThenBy(l => l.CurrencyId.ToString("N"), StringComparer.Ordinal)
                .Select(l =>
                {
                    var debitAccum = lockAccum ? null : l.DebitAccum;
                    var creditAccum = lockAccum ? null : l.CreditAccum;
                    return new OpeningAssistRowDto
                    {
                        Id = l.Id,
                        ComboKey = l.ComboKey,
                        Assists = OpeningAssistCombo.Parse(l.ComboKey)
                            .Select(r => new AssistRefDto { Type = (int)r.Type, ItemId = r.ItemId }).ToList(),
                        CurrencyId = l.CurrencyId,
                        ForeignAmount = l.ForeignAmount,
                        ExchangeRate = l.ExchangeRate,
                        ConvertType = l.ConvertType,
                        OpeningBalance = l.OpeningBalance,
                        OpeningQuantity = l.OpeningQuantity,
                        DebitAccum = debitAccum,
                        CreditAccum = creditAccum,
                        YearOpeningBalance = ComputeYear(a.Direction, l.OpeningBalance, debitAccum, creditAccum),
                        Version = l.Version,
                    };
                })
                .ToList();

            if (rows.Count == 0)
            {
                // 旧外币逐币承接，只有剩余本币和未分币种的累计、数量进入本币行。
                var remaining = a.OpeningBalance;
                foreach (var c in a.Currencies.Where(c => c.ForeignAmount != 0 && c.ExchangeRate > 0))
                {
                    var local = decimal.Round(c.ConvertType == (int)CurrencyConvertType.Divide
                        ? c.ForeignAmount / c.ExchangeRate : c.ForeignAmount * c.ExchangeRate, 2, MidpointRounding.AwayFromZero);
                    remaining -= local;
                    rows.Add(new OpeningAssistRowDto
                    {
                        CurrencyId = c.CurrencyId, ForeignAmount = c.ForeignAmount, ExchangeRate = c.ExchangeRate,
                        ConvertType = c.ConvertType, OpeningBalance = local,
                        DebitAccum = lockAccum ? null : a.OpeningDebitAccum.HasValue ? 0 : null,
                        CreditAccum = lockAccum ? null : a.OpeningCreditAccum.HasValue ? 0 : null,
                        YearOpeningBalance = ComputeYear(a.Direction, local, null, null),
                    });
                }
                var debitAccum = lockAccum ? null : a.OpeningDebitAccum;
                var creditAccum = lockAccum ? null : a.OpeningCreditAccum;
                if (remaining != 0m || a.OpeningQuantity != 0m || debitAccum is not (null or 0) || creditAccum is not (null or 0))
                {
                    rows.Add(new OpeningAssistRowDto
                    {
                        CurrencyId = OpeningAssistCombo.LocalCurrencyId,
                        OpeningBalance = remaining,
                        OpeningQuantity = a.OpeningQuantity,
                        DebitAccum = debitAccum,
                        CreditAccum = creditAccum,
                        YearOpeningBalance = ComputeYear(a.Direction, remaining, debitAccum, creditAccum),
                    });
                }
            }

            return rows;
        }
    }
}
