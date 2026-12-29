using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Funds.Domain;

namespace YunCai.Modules.Funds.Application
{
    /// <summary>
    /// 出纳台账与会计账簿重复登记提示：会计账簿的现金 / 银行存款日记账由已过账凭证自动派生，
    /// 若出纳台账里存在未关联凭证的流水，且与已过账凭证在同科目、同日期有同方向同金额的分录，
    /// 提示用户核对，避免同一笔业务既手工登记流水又直接记凭证造成两套账重复。
    /// 只做提示，不做保存拦截（不同业务的同日期同金额属于合理情况，硬拦截容易误伤）。
    /// </summary>
    public sealed class JournalDuplicateService
    {
        private const string CashCodePrefix = "1001";
        private const string BankCodePrefix = "1002";

        private readonly IAccountSetRepository _accountSetRepository;
        private readonly IAccountRepository _accountRepository;
        private readonly IJournalDuplicateQuery _query;

        public JournalDuplicateService(
            IAccountSetRepository accountSetRepository,
            IAccountRepository accountRepository,
            IJournalDuplicateQuery query)
        {
            _accountSetRepository = accountSetRepository;
            _accountRepository = accountRepository;
            _query = query;
        }

        /// <summary>
        /// 检查指定出纳账簿类型（现金 / 银行）在日期区间（可省略）与可选科目下是否存在疑似重复登记的流水。
        /// </summary>
        public async Task<JournalDuplicateCheckDto> CheckAsync(
            Guid accountSetId,
            JournalType type,
            DateOnly? startDate,
            DateOnly? endDate,
            Guid? accountId = null,
            CancellationToken cancellationToken = default)
        {
            _ = await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken)
                ?? throw new JournalException("指定的账套不存在。");

            if (startDate is { } start && endDate is { } end && start > end)
            {
                throw new JournalException("起始日期不能晚于截止日期。");
            }

            var codePrefix = type switch
            {
                JournalType.Cash => CashCodePrefix,
                JournalType.BankDeposit => BankCodePrefix,
                _ => throw new JournalException("账簿类型无效。"),
            };
            var subjectLabel = type == JournalType.Cash ? "库存现金" : "银行存款";
            var accounts = await _accountRepository.GetAllAsync(accountSetId, cancellationToken);
            var prefixAccounts = accounts
                .Where(a => a.Code.StartsWith(codePrefix, StringComparison.Ordinal))
                .ToList();

            HashSet<Guid> scopeIds;
            if (accountId is { } chosenId)
            {
                var chosen = prefixAccounts.FirstOrDefault(a => a.Id == chosenId);
                if (chosen is null)
                {
                    throw new JournalException($"所选科目不属于{subjectLabel}科目。");
                }

                scopeIds = accounts
                    .Where(a => a.Id == chosen.Id || a.Code.StartsWith(chosen.Code, StringComparison.Ordinal))
                    .Select(a => a.Id)
                    .ToHashSet();
            }
            else
            {
                scopeIds = prefixAccounts.Select(a => a.Id).ToHashSet();
            }

            if (scopeIds.Count == 0)
            {
                return new JournalDuplicateCheckDto();
            }

            var matches = await _query.FindAsync(accountSetId, type, scopeIds, startDate, endDate, cancellationToken);
            return new JournalDuplicateCheckDto { Count = matches.Count, Matches = matches };
        }
    }
}
