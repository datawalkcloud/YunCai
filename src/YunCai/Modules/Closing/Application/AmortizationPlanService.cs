using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Closing.Domain;
using YunCai.Modules.Vouchers.Domain;

namespace YunCai.Modules.Closing.Application
{
    /// <summary>
    /// 预提 / 摊销计划应用服务：计划的增删改查与按期生成凭证。
    /// 每期生成一张「借方科目 / 贷方科目」凭证并直接过账，登记进 <see cref="AmortizationPlan.Runs"/>；
    /// 同一期间只能生成一次，摊完（达到期数）后不再可生成。生成受期末期间闸门约束：已结账或已结转损益的期间拒绝出票。
    /// 科目合法性（末级、启用、归属账套）在保存时校验；每期金额在计划创建时确定，末期取余保证与总额一致。
    /// </summary>
    public sealed class AmortizationPlanService
    {
        private readonly IAmortizationPlanRepository _planRepository;
        private readonly IAccountSetRepository _accountSetRepository;
        private readonly IAccountRepository _accountRepository;
        private readonly IVoucherRepository _voucherRepository;

        public AmortizationPlanService(
            IAmortizationPlanRepository planRepository,
            IAccountSetRepository accountSetRepository,
            IAccountRepository accountRepository,
            IVoucherRepository voucherRepository)
        {
            _planRepository = planRepository;
            _accountSetRepository = accountSetRepository;
            _accountRepository = accountRepository;
            _voucherRepository = voucherRepository;
        }

        /// <summary>获取账套下全部计划（含逐期安排与生成状态）。</summary>
        public async Task<IReadOnlyList<AmortizationPlanDto>> ListAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            await LoadAccountSet(accountSetId, cancellationToken);
            var plans = await _planRepository.GetAllAsync(accountSetId, cancellationToken);
            var accountsById = await LoadAccountsById(accountSetId, cancellationToken);
            var vouchersById = await LoadVouchersById(accountSetId, cancellationToken);
            return plans.Select(p => ToDto(p, accountsById, vouchersById)).ToList();
        }

        /// <summary>新建预提 / 摊销计划。</summary>
        public async Task<AmortizationPlanDto> CreateAsync(Guid accountSetId, SaveAmortizationPlanRequest request, CancellationToken cancellationToken = default)
        {
            await LoadAccountSet(accountSetId, cancellationToken);
            var accountsById = await LoadAccountsById(accountSetId, cancellationToken);

            var name = (request.Name ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(name))
            {
                throw new ClosingException("计划名称不能为空。");
            }

            if (await _planRepository.ExistsByNameAsync(accountSetId, name, null, cancellationToken))
            {
                throw new ClosingException($"计划名称「{name}」已存在。");
            }

            EnsureUsableAccount(request.DebitAccountId, accountsById, "借方科目");
            EnsureUsableAccount(request.CreditAccountId, accountsById, "贷方科目");

            AmortizationPlan plan;
            try
            {
                plan = AmortizationPlan.Create(
                    accountSetId,
                    name,
                    request.Kind,
                    request.DebitAccountId,
                    request.CreditAccountId,
                    request.TotalAmount,
                    request.PeriodCount,
                    request.StartPeriod,
                    request.Summary);
            }
            catch (ArgumentException ex)
            {
                throw new ClosingException(ex.Message);
            }

            await _planRepository.AddAsync(plan, cancellationToken);
            await _planRepository.SaveChangesAsync(cancellationToken);
            return ToDto(plan, accountsById, await LoadVouchersById(accountSetId, cancellationToken));
        }

        /// <summary>编辑预提 / 摊销计划；计划不存在时返回 null。</summary>
        public async Task<AmortizationPlanDto?> UpdateAsync(Guid accountSetId, Guid id, SaveAmortizationPlanRequest request, CancellationToken cancellationToken = default)
        {
            await LoadAccountSet(accountSetId, cancellationToken);
            var plan = await _planRepository.GetByIdAsync(accountSetId, id, cancellationToken);
            if (plan is null)
            {
                return null;
            }

            var accountsById = await LoadAccountsById(accountSetId, cancellationToken);

            var name = (request.Name ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(name))
            {
                throw new ClosingException("计划名称不能为空。");
            }

            if (await _planRepository.ExistsByNameAsync(accountSetId, name, id, cancellationToken))
            {
                throw new ClosingException($"计划名称「{name}」已存在。");
            }

            if (plan.ExecutedCount == 0)
            {
                EnsureUsableAccount(request.DebitAccountId, accountsById, "借方科目");
                EnsureUsableAccount(request.CreditAccountId, accountsById, "贷方科目");
            }

            try
            {
                plan.Update(
                    name,
                    request.Kind,
                    request.DebitAccountId,
                    request.CreditAccountId,
                    request.TotalAmount,
                    request.PeriodCount,
                    request.StartPeriod,
                    request.Summary);
            }
            catch (ArgumentException ex)
            {
                throw new ClosingException(ex.Message);
            }

            await _planRepository.SaveChangesAsync(cancellationToken);
            return ToDto(plan, accountsById, await LoadVouchersById(accountSetId, cancellationToken));
        }

        /// <summary>删除预提 / 摊销计划；不存在时返回 false。已摊过的计划也允许删除（不影响已生成的历史凭证）。</summary>
        public async Task<bool> DeleteAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            var plan = await _planRepository.GetByIdAsync(accountSetId, id, cancellationToken);
            if (plan is null)
            {
                return false;
            }

            _planRepository.Remove(plan);
            await _planRepository.SaveChangesAsync(cancellationToken);
            return true;
        }

        /// <summary>为指定期间生成一期凭证并直接过账。</summary>
        public async Task<GenerateAmortizationResultDto> GenerateAsync(
            Guid accountSetId,
            string operatorName,
            GenerateAmortizationRequest request,
            CancellationToken cancellationToken = default)
        {
            var accountSet = await LoadAccountSet(accountSetId, cancellationToken);
            ClosingMath.ValidatePeriod(request.Year, request.Month);

            var plan = await _planRepository.GetByIdAsync(accountSetId, request.PlanId, cancellationToken)
                       ?? throw new ClosingException("预提 / 摊销计划不存在，请刷新后重试。");

            var period = request.Year * 100 + request.Month;
            var (ordinal, amount) = plan.PlanAmountFor(period);
            if (ordinal == 0)
            {
                throw new ClosingException($"期间 {PeriodText(period)} 不在计划「{plan.Name}」的分摊区间内。");
            }

            if (plan.IsCompleted)
            {
                throw new ClosingException($"计划「{plan.Name}」已摊完（共 {plan.PeriodCount} 期），无需再生成。");
            }

            if (plan.HasRun(period))
            {
                throw new ClosingException("本期已生成过凭证，如需重做请先删除该凭证。");
            }

            if (amount <= 0m)
            {
                throw new ClosingException($"本期应摊金额为 0，无需生成。");
            }

            // 期间闸门：已结账或已结转损益的期间不再生成凭证。
            var key = period;
            if (key <= accountSet.ClosedPeriod)
            {
                throw new ClosingException($"该期间已结账（已结账至 {accountSet.ClosedPeriodText()}），不能再生成凭证。");
            }

            if (key <= accountSet.CarriedPeriod)
            {
                throw new ClosingException("该期间已结转损益，如需补录请先「撤销结转」。");
            }

            var accountsById = await LoadAccountsById(accountSetId, cancellationToken);
            EnsureUsableAccount(plan.DebitAccountId, accountsById, "借方科目");
            EnsureUsableAccount(plan.CreditAccountId, accountsById, "贷方科目");

            var summary = $"{plan.Summary}（{ordinal}/{plan.PeriodCount}期）";
            var word = PreferredWord(accountSet);
            var nextNumber = await _voucherRepository.GetMaxNumberAsync(accountSetId, word, cancellationToken) + 1;
            var voucherDate = new DateOnly(request.Year, request.Month, DateTime.DaysInMonth(request.Year, request.Month));
            var voucher = Voucher.Create(accountSetId, word, nextNumber, voucherDate, operatorName);
            voucher.AddEntry(summary, plan.DebitAccountId, amount, 0m);
            voucher.AddEntry(summary, plan.CreditAccountId, 0m, amount);
            voucher.Post();

            await _voucherRepository.AddAsync(voucher, cancellationToken);
            plan.RecordRun(period, voucher.Id, amount);
            await _planRepository.SaveChangesAsync(cancellationToken);

            return new GenerateAmortizationResultDto
            {
                Message = $"已生成计划「{plan.Name}」第 {ordinal}/{plan.PeriodCount} 期凭证并自动过账：{voucher.Word}-{voucher.Number}，金额 {amount:0.00} 元。",
                Plan = ToDto(plan, accountsById, await LoadVouchersById(accountSetId, cancellationToken)),
            };
        }

        private static string KindText(AmortizationKind kind) =>
            kind == AmortizationKind.Prepaid ? "待摊费用摊销" : "预提费用计提";

        private static string PeriodText(int period) => $"{period / 100:D4}-{period % 100:D2}";

        private static string PreferredWord(AccountSet accountSet)
        {
            var words = accountSet.VoucherWordList();
            return words.Contains("记") ? "记" : words[0];
        }

        private static AmortizationPlanDto ToDto(
            AmortizationPlan plan,
            IReadOnlyDictionary<Guid, Account> accountsById,
            IReadOnlyDictionary<Guid, Voucher> vouchersById)
        {
            var debit = accountsById.GetValueOrDefault(plan.DebitAccountId);
            var credit = accountsById.GetValueOrDefault(plan.CreditAccountId);

            var periods = new List<AmortizationPeriodDto>();
            for (var ordinal = 1; ordinal <= plan.PeriodCount; ordinal++)
            {
                var period = AmortizationPlan.PeriodAdd(plan.StartPeriod, ordinal - 1);
                var planned = plan.PlanAmountFor(period).Amount;
                var run = plan.Runs.FirstOrDefault(r => r.Period == period);
                var voucher = run is not null ? vouchersById.GetValueOrDefault(run.VoucherId) : null;
                periods.Add(new AmortizationPeriodDto
                {
                    Period = period,
                    PeriodText = PeriodText(period),
                    Amount = planned,
                    Done = run is not null,
                    VoucherId = run?.VoucherId,
                    VoucherLabel = voucher is null ? null : $"{voucher.Word}-{voucher.Number}",
                });
            }

            return new AmortizationPlanDto
            {
                Id = plan.Id,
                Name = plan.Name,
                Kind = (int)plan.Kind,
                KindText = KindText(plan.Kind),
                DebitAccountId = plan.DebitAccountId,
                DebitAccountCode = debit?.Code ?? string.Empty,
                DebitAccountName = debit?.Name ?? string.Empty,
                CreditAccountId = plan.CreditAccountId,
                CreditAccountCode = credit?.Code ?? string.Empty,
                CreditAccountName = credit?.Name ?? string.Empty,
                TotalAmount = plan.TotalAmount,
                PeriodCount = plan.PeriodCount,
                StartPeriod = plan.StartPeriod,
                StartPeriodText = PeriodText(plan.StartPeriod),
                EndPeriod = plan.EndPeriod,
                EndPeriodText = PeriodText(plan.EndPeriod),
                Summary = plan.Summary,
                AmountPerPeriod = plan.AmountPerPeriod,
                ExecutedCount = plan.ExecutedCount,
                ExecutedAmount = plan.ExecutedAmount,
                RemainingAmount = plan.RemainingAmount,
                IsCompleted = plan.IsCompleted,
                Periods = periods,
            };
        }

        private static void EnsureUsableAccount(Guid accountId, IReadOnlyDictionary<Guid, Account> accountsById, string role)
        {
            if (!accountsById.TryGetValue(accountId, out var account))
            {
                throw new ClosingException($"{role}不存在，请重新选择。");
            }

            if (!account.IsLeaf)
            {
                throw new ClosingException($"{role}「{account.Code} {account.Name}」不是末级科目，不能用于预提 / 摊销计划。");
            }

            if (!account.IsEnabled)
            {
                throw new ClosingException($"{role}「{account.Code} {account.Name}」已停用，不能用于预提 / 摊销计划。");
            }
        }

        private async Task<AccountSet> LoadAccountSet(Guid accountSetId, CancellationToken cancellationToken)
        {
            var accountSet = accountSetId == Guid.Empty
                ? null
                : await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken);
            return accountSet ?? throw new ClosingException("指定的账套不存在。");
        }

        private async Task<IReadOnlyDictionary<Guid, Account>> LoadAccountsById(Guid accountSetId, CancellationToken cancellationToken)
        {
            var accounts = await _accountRepository.GetAllAsync(accountSetId, cancellationToken);
            return accounts.ToDictionary(a => a.Id, a => a);
        }

        private async Task<IReadOnlyDictionary<Guid, Voucher>> LoadVouchersById(Guid accountSetId, CancellationToken cancellationToken)
        {
            var vouchers = await _voucherRepository.GetAllAsync(accountSetId, cancellationToken);
            return vouchers.ToDictionary(v => v.Id, v => v);
        }
    }
}
