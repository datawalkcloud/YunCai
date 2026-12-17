using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.AccountSets.Domain;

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
    /// </summary>
    public sealed class OpeningBalanceService
    {
        private readonly IAccountSetRepository _accountSetRepository;
        private readonly IAccountRepository _accountRepository;

        private readonly ICurrencyRepository? _currencies;

        public OpeningBalanceService(
            IAccountSetRepository accountSetRepository,
            IAccountRepository accountRepository, ICurrencyRepository? currencies = null)
        {
            _accountSetRepository = accountSetRepository;
            _accountRepository = accountRepository;
            _currencies = currencies;
        }

        /// <summary>获取指定账套的期初余额表（全部科目，按编码排序，含试算平衡合计）。</summary>
        public async Task<OpeningBalancesDto> GetAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            await EnsureAccountSetExists(accountSetId, cancellationToken);
            var accounts = await _accountRepository.GetAllWithSettingsAsync(accountSetId, cancellationToken);
            return Build(accounts);
        }

        /// <summary>
        /// 批量保存期初余额：仅末级科目允许录入，金额按科目余额方向为正（反方向余额用负数）。
        /// 保存后返回最新的期初余额表。
        /// </summary>
        public async Task<OpeningBalancesDto> SaveAsync(Guid accountSetId, SaveOpeningBalancesRequest request, CancellationToken cancellationToken = default)
        {
            await EnsureAccountSetExists(accountSetId, cancellationToken);

            var accounts = await _accountRepository.GetAllWithSettingsAsync(accountSetId, cancellationToken);
            var accountsById = accounts.ToDictionary(a => a.Id, a => a);

            var items = request.Items ?? [];
            Dictionary<Guid, Currency> currencies = items.Any(i => i.ForeignBalances?.Count > 0) && _currencies != null
                ? (await _currencies.GetAllAsync(accountSetId, cancellationToken)).ToDictionary(c => c.Id) : [];
            foreach (var item in items)
            {
                if (!accountsById.TryGetValue(item.AccountId, out var account))
                {
                    throw new OpeningBalanceException("存在不属于当前账套的科目，请刷新后重试。");
                }

                try
                {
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
                }
                catch (InvalidOperationException ex)
                {
                    throw new OpeningBalanceException(ex.Message);
                }
            }

            await _accountRepository.SaveChangesAsync(cancellationToken);
            return Build(accounts);
        }

        /// <summary>构建期初余额表：末级取自身余额，非末级按下级末级科目净额向上汇总。</summary>
        private static OpeningBalancesDto Build(IReadOnlyList<Account> accounts)
        {
            // 净借方余额（借-贷视角）：末级科目按方向换算，再沿上级链路向上累计。
            var netDebitById = new Dictionary<Guid, decimal>();
            // 净借方数量（借-贷视角）：同口径向上累计，供数量核算科目汇总期初数量。
            var netQtyById = new Dictionary<Guid, decimal>();
            var accountsById = accounts.ToDictionary(a => a.Id, a => a);

            foreach (var account in accounts.Where(a => a.IsLeaf))
            {
                var netDebit = account.Direction == BalanceDirection.Debit
                    ? account.OpeningBalance
                    : -account.OpeningBalance;
                var netQty = account.Direction == BalanceDirection.Debit
                    ? account.OpeningQuantity
                    : -account.OpeningQuantity;

                var current = account;
                while (current is not null)
                {
                    netDebitById[current.Id] = netDebitById.GetValueOrDefault(current.Id) + netDebit;
                    netQtyById[current.Id] = netQtyById.GetValueOrDefault(current.Id) + netQty;
                    current = current.ParentId is { } parentId ? accountsById.GetValueOrDefault(parentId) : null;
                }
            }

            var rows = accounts
                .OrderBy(a => a.Code, StringComparer.Ordinal)
                .Select(a =>
                {
                    var netDebit = netDebitById.GetValueOrDefault(a.Id);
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
                        OpeningBalance = a.IsLeaf
                            ? a.OpeningBalance
                            : (a.Direction == BalanceDirection.Debit ? netDebit : -netDebit),
                        OpeningQuantity = a.IsLeaf
                            ? a.OpeningQuantity
                            : (a.Direction == BalanceDirection.Debit ? netQtyById.GetValueOrDefault(a.Id) : -netQtyById.GetValueOrDefault(a.Id)),
                        Debit = netDebit > 0m ? netDebit : 0m,
                        Credit = netDebit < 0m ? -netDebit : 0m,
                        // 年初余额：期初余额扣掉本年累计借贷发生额（当前无跨年累计，与期初余额一致）
                        YearOpeningBalance = a.IsLeaf
                            ? a.OpeningBalance
                            : (a.Direction == BalanceDirection.Debit ? netDebit : -netDebit),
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
            };
        }

        private async Task EnsureAccountSetExists(Guid accountSetId, CancellationToken cancellationToken)
        {
            if (accountSetId == Guid.Empty || await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken) is null)
            {
                throw new OpeningBalanceException("指定的账套不存在。");
            }
        }
    }
}
