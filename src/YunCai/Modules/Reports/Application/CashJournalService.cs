using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Ledgers.Application;
using YunCai.Modules.Reports.Domain;

namespace YunCai.Modules.Reports.Application
{
    /// <summary>
    /// 现金 / 银行存款日记账应用服务：从已过账凭证分录派生序时流水（账簿口径 §0.1）。
    /// 库存现金取 1001 及明细，银行存款取 1002 及明细；借方计入收入、贷方计入支出。
    /// 期初余额 = 科目启用期初 + 起始日之前已过账分录净额（借 - 贷）；逐行余额由前端累计。
    /// 取数统一走 <see cref="ILedgerSource"/>：区间内分录按投影直出、期初净额由数据库聚合，
    /// 不装载全部历史凭证，凭证过账 / 反过账后再次查询即可得到最新流水。
    /// </summary>
    public sealed class CashJournalService
    {
        /// <summary>库存现金一级科目编码。</summary>
        private const string CashCodePrefix = "1001";

        /// <summary>银行存款一级科目编码。</summary>
        private const string BankCodePrefix = "1002";

        private readonly IAccountSetRepository _accountSetRepository;
        private readonly IAccountRepository _accountRepository;
        private readonly ILedgerSource _ledgerSource;

        public CashJournalService(
            IAccountSetRepository accountSetRepository,
            IAccountRepository accountRepository,
            ILedgerSource ledgerSource)
        {
            _accountSetRepository = accountSetRepository;
            _accountRepository = accountRepository;
            _ledgerSource = ledgerSource;
        }

        /// <summary>
        /// 生成指定账套、指定日期范围的现金日记账。startDate/endDate 省略时默认取全部凭证的日期范围。
        /// accountId 可选：只看某个库存现金明细科目（含其下级）。
        /// </summary>
        public Task<CashJournalDto> GetAsync(
            Guid accountSetId, DateOnly? startDate, DateOnly? endDate, CancellationToken cancellationToken = default)
            => GetAsync(accountSetId, startDate, endDate, null, cancellationToken);

        /// <summary>现金日记账（可按库存现金明细科目筛选）。</summary>
        public Task<CashJournalDto> GetAsync(
            Guid accountSetId, DateOnly? startDate, DateOnly? endDate, Guid? accountId, CancellationToken cancellationToken = default)
            => GetJournalAsync(
                accountSetId, CashCodePrefix, "库存现金", startDate, endDate, accountId, cancellationToken);

        /// <summary>银行存款日记账（可按银行存款明细科目筛选）。</summary>
        public Task<CashJournalDto> GetBankAsync(
            Guid accountSetId, DateOnly? startDate, DateOnly? endDate, Guid? accountId = null, CancellationToken cancellationToken = default)
            => GetJournalAsync(
                accountSetId, BankCodePrefix, "银行存款", startDate, endDate, accountId, cancellationToken);

        private async Task<CashJournalDto> GetJournalAsync(
            Guid accountSetId,
            string codePrefix,
            string subjectLabel,
            DateOnly? startDate,
            DateOnly? endDate,
            Guid? accountId,
            CancellationToken cancellationToken)
        {
            var accountSet = await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken)
                             ?? throw new ReportException("指定的账套不存在。");

            if (startDate is { } rawStart && endDate is { } rawEnd && rawStart > rawEnd)
            {
                throw new ReportException("起始日期不能晚于截止日期。");
            }

            var accounts = await _accountRepository.GetAllAsync(accountSetId, cancellationToken);
            var accountsById = accounts.ToDictionary(a => a.Id, a => a);
            var prefixAccounts = accounts
                .Where(a => a.Code.StartsWith(codePrefix, StringComparison.Ordinal))
                .ToList();
            var prefixAccountIds = prefixAccounts.Select(a => a.Id).ToHashSet();

            Account? selectedAccount = null;
            if (accountId is { } chosenId)
            {
                selectedAccount = accountsById.GetValueOrDefault(chosenId);
                if (selectedAccount is null
                    || !selectedAccount.Code.StartsWith(codePrefix, StringComparison.Ordinal))
                {
                    throw new ReportException($"所选科目不属于{subjectLabel}科目。");
                }
            }

            // 选了具体科目时包含其下级明细（科目编码层级）；未选则合并该账簿下的全部科目。
            var scopeAccountIds = selectedAccount is null
                ? prefixAccountIds
                : accounts
                    .Where(a => a.Id == selectedAccount.Id
                                || a.Code.StartsWith(selectedAccount.Code, StringComparison.Ordinal))
                    .Select(a => a.Id)
                    .ToHashSet();

            var (resolvedStart, resolvedEnd) = await ResolveDateRangeAsync(
                accountSet, accountSetId, startDate, endDate, cancellationToken);

            var facts = await _ledgerSource.GetFactsAsync(accountSetId, resolvedStart, resolvedEnd, cancellationToken);
            var openingNetByAccount = await _ledgerSource.GetOpeningNetByAccountAsync(
                accountSetId, resolvedStart, cancellationToken);

            // 期初余额：科目启用期初（仅末级科目登记） + 起始日之前已过账分录净额。
            var openingBalance = 0m;
            foreach (var account in accounts.Where(a => a.IsLeaf && a.OpeningBalance != 0m && scopeAccountIds.Contains(a.Id)))
            {
                openingBalance += account.Direction == BalanceDirection.Debit
                    ? account.OpeningBalance
                    : -account.OpeningBalance;
            }

            foreach (var scopeId in scopeAccountIds)
            {
                openingBalance += openingNetByAccount.GetValueOrDefault(scopeId);
            }

            var factsByVoucher = facts
                .GroupBy(f => f.VoucherId)
                .ToDictionary(g => g.Key, g => g.ToList());

            var rows = new List<(DateOnly Date, int Number, int Line, CashJournalRowDto Row)>();

            foreach (var fact in facts)
            {
                if (!scopeAccountIds.Contains(fact.AccountId))
                {
                    continue;
                }

                // 对方科目：同一凭证中与本分录科目不同的其他科目（同一科目的多行不重复列示；
                // 选单科目或合并列示时，现金与银行之间的划转也能看到对方账户名称）。
                var contra = string.Join("、", factsByVoucher[fact.VoucherId]
                    .Where(e => e.AccountId != fact.AccountId)
                    .Select(e => accountsById.GetValueOrDefault(e.AccountId)?.Name)
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .Distinct());

                var account = accountsById.GetValueOrDefault(fact.AccountId);
                rows.Add((fact.Date, fact.Number, fact.LineNumber, new CashJournalRowDto
                {
                    Date = fact.Date.ToString("yyyy-MM-dd"),
                    VoucherNo = $"{fact.Word}-{fact.Number:000}",
                    VoucherId = fact.VoucherId,
                    AccountCode = account?.Code ?? "",
                    AccountName = account?.Name ?? "",
                    Summary = fact.Summary,
                    ContraAccount = contra,
                    Income = fact.Debit,
                    Expense = fact.Credit,
                }));
            }

            var orderedRows = rows
                .OrderBy(r => r.Date)
                .ThenBy(r => r.Number)
                .ThenBy(r => r.Line)
                .Select(r => r.Row)
                .ToList();

            var totalIncome = orderedRows.Sum(r => r.Income);
            var totalExpense = orderedRows.Sum(r => r.Expense);

            return new CashJournalDto
            {
                StartDate = resolvedStart.ToString("yyyy-MM-dd"),
                EndDate = resolvedEnd.ToString("yyyy-MM-dd"),
                PeriodText = $"{resolvedStart:yyyy-MM-dd} 至 {resolvedEnd:yyyy-MM-dd}",
                AccountId = selectedAccount?.Id,
                AccountCode = selectedAccount?.Code,
                AccountName = selectedAccount?.Name,
                OpeningBalance = openingBalance,
                TotalIncome = totalIncome,
                TotalExpense = totalExpense,
                ClosingBalance = openingBalance + totalIncome - totalExpense,
                Accounts = prefixAccounts
                    .Where(a => a.IsLeaf)
                    .OrderBy(a => a.Code, StringComparer.Ordinal)
                    .Select(a => new CashJournalAccountDto { Id = a.Id, Code = a.Code, Name = a.Name })
                    .ToList(),
                Rows = orderedRows,
            };
        }

        /// <summary>
        /// 解析日期范围：显式给定时校验后采用；否则取全部凭证的最小/最大日期（含未过账，使缺省区间与实际录入范围一致），
        /// 无凭证时回退到账套启用期间的月初至月末。
        /// </summary>
        private async Task<(DateOnly Start, DateOnly End)> ResolveDateRangeAsync(
            AccountSet accountSet,
            Guid accountSetId,
            DateOnly? startDate,
            DateOnly? endDate,
            CancellationToken cancellationToken)
        {
            var (first, last) = await _ledgerSource.GetVoucherDateBoundsAsync(accountSetId, cancellationToken);
            var fallbackStart = new DateOnly(accountSet.StartYear, accountSet.StartMonth, 1);
            var fallbackEnd = fallbackStart.AddMonths(1).AddDays(-1);

            var resolvedStart = startDate ?? first ?? fallbackStart;
            var resolvedEnd = endDate ?? last ?? fallbackEnd;

            if (resolvedStart > resolvedEnd)
            {
                throw new ReportException("起始日期不能晚于截止日期。");
            }

            return (resolvedStart, resolvedEnd);
        }
    }
}
