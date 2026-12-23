using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Auditing.Application;
using YunCai.Modules.Funds.Domain;
using YunCai.Modules.Vouchers.Domain;

namespace YunCai.Modules.AccountSets.Application
{
    /// <summary>修改启用期间相关业务错误（对外回 400 + 中文文案）。</summary>
    public sealed class AccountSetPeriodException : Exception
    {
        public AccountSetPeriodException(string message) : base(message)
        {
        }
    }

    /// <summary>
    /// 修改账套启用期间的应用服务：先做数据检查预览，再在服务端复核后落库。
    /// 落库不以客户端传来的预览结论为准——一律重算检查项，只有无阻断项才允许修改，
    /// 避免绕过「已结转 / 已结账 / 早于启用期的业务记录」这些硬约束。
    /// </summary>
    public sealed class AccountSetPeriodService
    {
        private readonly IAccountSetRepository _accountSetRepository;
        private readonly IAccountRepository _accountRepository;
        private readonly IVoucherRepository _voucherRepository;
        private readonly IJournalRepository _journalRepository;
        private readonly OperationLogService _operationLogService;

        public AccountSetPeriodService(
            IAccountSetRepository accountSetRepository,
            IAccountRepository accountRepository,
            IVoucherRepository voucherRepository,
            IJournalRepository journalRepository,
            OperationLogService operationLogService)
        {
            _accountSetRepository = accountSetRepository;
            _accountRepository = accountRepository;
            _voucherRepository = voucherRepository;
            _journalRepository = journalRepository;
            _operationLogService = operationLogService;
        }

        /// <summary>预览修改到指定启用期间的影响（不落库）。</summary>
        public async Task<StartPeriodPreviewDto> PreviewAsync(Guid accountSetId, int year, int month, CancellationToken cancellationToken = default)
        {
            var accountSet = await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken)
                             ?? throw new AccountSetPeriodException("指定的账套不存在。");
            return await BuildPreviewAsync(accountSet, year, month, cancellationToken);
        }

        /// <summary>
        /// 执行修改：服务端重算检查，无阻断项才改启用期间并提交，写操作日志。
        /// 返回修改后的账套快照，供前端刷新期间范围。
        /// </summary>
        public async Task<AccountSetDto> ChangeAsync(
            Guid accountSetId, int year, int month,
            string operatorUserId, string operatorUserName,
            CancellationToken cancellationToken = default)
        {
            var accountSet = await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken)
                             ?? throw new AccountSetPeriodException("指定的账套不存在。");

            var preview = await BuildPreviewAsync(accountSet, year, month, cancellationToken);
            if (!preview.Allowed)
            {
                throw new AccountSetPeriodException(preview.BlockingReason ?? "当前不满足修改启用期间的条件。");
            }

            var fromPeriod = accountSet.StartPeriodText();
            try
            {
                accountSet.ChangeStartPeriod(year, month);
            }
            catch (ArgumentException ex)
            {
                throw new AccountSetPeriodException(ex.Message);
            }
            catch (InvalidOperationException ex)
            {
                // 领域层的结转 / 结账前置：与预览口径一致，这里是提交瞬间的兜底。
                throw new AccountSetPeriodException(ex.Message);
            }

            await _accountSetRepository.SaveChangesAsync(cancellationToken);
            await _operationLogService.RecordAsync(
                accountSetId, operatorUserId, operatorUserName,
                "修改", "启用期间",
                $"启用期间由 {fromPeriod} 调整为 {accountSet.StartPeriodText()}",
                cancellationToken);

            return AccountSetDto.FromDomain(accountSet);
        }

        /// <summary>逐项数据检查：结转结账闸门、最早业务期间、期初余额影响。</summary>
        private async Task<StartPeriodPreviewDto> BuildPreviewAsync(AccountSet accountSet, int year, int month, CancellationToken cancellationToken)
        {
            var checks = new List<StartPeriodCheck>();
            var proposedKey = year * 100 + month;

            checks.Add(BuildCarryCloseCheck(accountSet));
            checks.Add(await BuildEarliestBusinessCheckAsync(accountSet, proposedKey, cancellationToken));
            checks.Add(await BuildOpeningBalanceCheckAsync(accountSet, cancellationToken));

            var blocking = checks.FirstOrDefault(c => c.Status == StartPeriodCheckStatus.Fail);
            return new StartPeriodPreviewDto
            {
                CurrentYear = accountSet.StartYear,
                CurrentMonth = accountSet.StartMonth,
                CurrentPeriod = accountSet.StartPeriodText(),
                ProposedYear = year,
                ProposedMonth = month,
                ProposedPeriod = $"{year:D4}-{month:D2}",
                Allowed = blocking is null,
                HasWarning = checks.Any(c => c.Status == StartPeriodCheckStatus.Warning),
                Checks = checks,
                BlockingReason = blocking?.Detail,
            };
        }

        /// <summary>结转 / 结账闸门：存在已结转或已结账期间时必须先撤销，否则期间进度会与新的启用期冲突。</summary>
        private static StartPeriodCheck BuildCarryCloseCheck(AccountSet accountSet)
        {
            if (accountSet.ClosedPeriod != 0)
            {
                return Fail("carry-close", "结账进度",
                    $"已结账至 {accountSet.ClosedPeriodText()}，请先反结账后再修改启用期间。");
            }

            if (accountSet.CarriedPeriod != 0)
            {
                return Fail("carry-close", "结转进度",
                    $"已结转损益至 {accountSet.CarriedPeriodText()}，请先撤销结转后再修改启用期间。");
            }

            return new StartPeriodCheck
            {
                Key = "carry-close",
                Label = "结账 / 结转进度",
                Status = StartPeriodCheckStatus.Pass,
                Detail = "当前没有已结账或已结转的期间。",
            };
        }

        /// <summary>
        /// 最早业务期间检查：新启用期间不得晚于最早凭证 / 资金流水所在月，否则这些记录会落到启用期之外，
        /// 账簿与报表按启用期钳制取数后会与明细不一致。提前启用期不受此限。
        /// </summary>
        private async Task<StartPeriodCheck> BuildEarliestBusinessCheckAsync(AccountSet accountSet, int proposedKey, CancellationToken cancellationToken)
        {
            int? earliestKey = null;

            var vouchers = await _voucherRepository.GetAllAsync(accountSet.Id, cancellationToken);
            foreach (var voucher in vouchers)
            {
                var key = voucher.Date.Year * 100 + voucher.Date.Month;
                if (earliestKey is null || key < earliestKey)
                {
                    earliestKey = key;
                }
            }

            var journals = await _journalRepository.GetAllAsync(accountSet.Id, cancellationToken);
            foreach (var journal in journals)
            {
                foreach (var entry in journal.Entries)
                {
                    var key = entry.Date.Year * 100 + entry.Date.Month;
                    if (earliestKey is null || key < earliestKey)
                    {
                        earliestKey = key;
                    }
                }
            }

            if (earliestKey is null)
            {
                return new StartPeriodCheck
                {
                    Key = "earliest-business",
                    Label = "最早业务记录",
                    Status = StartPeriodCheckStatus.Pass,
                    Detail = "尚无凭证与资金流水，可自由调整启用期间。",
                };
            }

            var earliestPeriod = $"{earliestKey.Value / 100:D4}-{earliestKey.Value % 100:D2}";
            if (proposedKey > earliestKey.Value)
            {
                var outside = vouchers.Count(v => v.Date.Year * 100 + v.Date.Month < proposedKey)
                              + journals.Sum(j => j.Entries.Count(e => e.Date.Year * 100 + e.Date.Month < proposedKey));
                return Fail("earliest-business", "最早业务记录",
                    $"最早业务记录在 {earliestPeriod}，新启用期间不能晚于该月，否则 {outside} 笔记录会落到启用期间之外。");
            }

            return new StartPeriodCheck
            {
                Key = "earliest-business",
                Label = "最早业务记录",
                Status = StartPeriodCheckStatus.Pass,
                Detail = $"最早业务记录在 {earliestPeriod}，新启用期间符合要求。",
            };
        }

        /// <summary>期初余额检查：期初代表启用时点余额，改期后系统不自动重算，需人工核对。</summary>
        private async Task<StartPeriodCheck> BuildOpeningBalanceCheckAsync(AccountSet accountSet, CancellationToken cancellationToken)
        {
            var accounts = await _accountRepository.GetAllAsync(accountSet.Id, cancellationToken);
            var hasOpening = accounts.Any(a => a.OpeningBalance != 0m || a.OpeningQuantity != 0m);

            if (hasOpening)
            {
                return new StartPeriodCheck
                {
                    Key = "opening-balance",
                    Label = "科目期初余额",
                    Status = StartPeriodCheckStatus.Warning,
                    Detail = "存在科目期初余额。期初是启用时点的余额，调整启用期间后请重新核对期初是否仍代表新启用月份的余额；系统不会自动重算。",
                };
            }

            return new StartPeriodCheck
            {
                Key = "opening-balance",
                Label = "科目期初余额",
                Status = StartPeriodCheckStatus.Pass,
                Detail = "尚未录入科目期初余额。",
            };
        }

        private static StartPeriodCheck Fail(string key, string label, string detail) => new()
        {
            Key = key,
            Label = label,
            Status = StartPeriodCheckStatus.Fail,
            Detail = detail,
        };
    }
}
