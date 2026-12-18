namespace YunCai.Modules.Closing.Domain
{
    /// <summary>预提 / 摊销的方向。二者每期分录同为「借方科目 / 贷方科目」，仅业务含义与默认摘要不同。</summary>
    public enum AmortizationKind
    {
        /// <summary>待摊费用摊销：先计入资产后分期摊入费用（借费用 / 贷待摊、长期待摊费用）。</summary>
        Prepaid = 1,

        /// <summary>预提费用：费用先分期计提后一次性支付（借费用 / 贷预提、其他应付款）。</summary>
        Accrued = 2,
    }

    /// <summary>
    /// 预提 / 摊销计划聚合根：把一笔固定总额在若干连续会计期间内等额分期自动生成凭证，
    /// 摊完（预提完）即止。每期生成一张「借方科目 / 贷方科目」凭证并直接过账；已生成的期间会记录在
    /// <see cref="Runs"/> 中并据此追踪进度与剩余金额，避免重复出票。计划只描述「怎么摊」，
    /// 每期金额按总额与期数在创建时即确定（末期取余数保证合计与总额分毫不差）。
    /// </summary>
    public class AmortizationPlan
    {
        /// <summary>计划名称最大长度。</summary>
        public const int MaxNameLength = 50;

        /// <summary>摘要最大长度。</summary>
        public const int MaxSummaryLength = 100;

        /// <summary>分摊期数上限（最多 50 年）。</summary>
        public const int MaxPeriodCount = 600;

        private readonly List<AmortizationRun> _runs = [];

        // EF Core 物化实体所需的无参构造函数。
        private AmortizationPlan()
        {
        }

        private AmortizationPlan(
            Guid id,
            Guid accountSetId,
            string name,
            AmortizationKind kind,
            Guid debitAccountId,
            Guid creditAccountId,
            decimal totalAmount,
            int periodCount,
            int startPeriod,
            string summary)
        {
            Id = id;
            AccountSetId = accountSetId;
            Name = name;
            Kind = kind;
            DebitAccountId = debitAccountId;
            CreditAccountId = creditAccountId;
            TotalAmount = totalAmount;
            PeriodCount = periodCount;
            StartPeriod = startPeriod;
            Summary = summary;
        }

        /// <summary>计划标识。</summary>
        public Guid Id { get; private set; }

        /// <summary>所属账套标识。</summary>
        public Guid AccountSetId { get; private set; }

        /// <summary>计划名称（同一账套内唯一）。</summary>
        public string Name { get; private set; } = null!;

        /// <summary>预提 / 摊销方向。</summary>
        public AmortizationKind Kind { get; private set; }

        /// <summary>每期借方科目（通常为费用科目或待摊资产的对应费用去向）。</summary>
        public Guid DebitAccountId { get; private set; }

        /// <summary>每期贷方科目（待摊资产 / 预提负债科目）。</summary>
        public Guid CreditAccountId { get; private set; }

        /// <summary>待摊 / 预提总额。</summary>
        public decimal TotalAmount { get; private set; }

        /// <summary>分摊期数（月）。</summary>
        public int PeriodCount { get; private set; }

        /// <summary>起算期间（yyyyMM 整数，首期即此期间）。</summary>
        public int StartPeriod { get; private set; }

        /// <summary>每期凭证摘要。</summary>
        public string Summary { get; private set; } = null!;

        /// <summary>已生成期间明细。</summary>
        public IReadOnlyList<AmortizationRun> Runs => _runs;

        /// <summary>已摊期数。</summary>
        public int ExecutedCount => _runs.Count;

        /// <summary>已摊金额合计。</summary>
        public decimal ExecutedAmount => _runs.Sum(r => r.Amount);

        /// <summary>剩余未摊金额。</summary>
        public decimal RemainingAmount => TotalAmount - ExecutedAmount;

        /// <summary>是否已摊完（已生成期数达到总期数）。</summary>
        public bool IsCompleted => _runs.Count >= PeriodCount;

        /// <summary>计划覆盖的末期期间（含）。</summary>
        public int EndPeriod => PeriodAdd(StartPeriod, PeriodCount - 1);

        /// <summary>每期标准金额（非末期）。</summary>
        public decimal AmountPerPeriod => Math.Round(TotalAmount / PeriodCount, 2, MidpointRounding.AwayFromZero);

        /// <summary>新建预提 / 摊销计划。</summary>
        public static AmortizationPlan Create(
            Guid accountSetId,
            string name,
            AmortizationKind kind,
            Guid debitAccountId,
            Guid creditAccountId,
            decimal totalAmount,
            int periodCount,
            int startPeriod,
            string? summary = null)
        {
            if (accountSetId == Guid.Empty)
            {
                throw new ArgumentException("必须指定所属账套。");
            }

            var trimmed = ValidateCommon(name, debitAccountId, creditAccountId, totalAmount, periodCount, startPeriod, kind);
            return new AmortizationPlan(Guid.NewGuid(), accountSetId, trimmed, kind, debitAccountId, creditAccountId,
                totalAmount, periodCount, startPeriod, ResolveSummary(summary, kind, name));
        }

        /// <summary>编辑计划（仅在尚未生成任何一期时允许改取数口径；已摊过则只能改名称与摘要）。</summary>
        public void Update(
            string name,
            AmortizationKind kind,
            Guid debitAccountId,
            Guid creditAccountId,
            decimal totalAmount,
            int periodCount,
            int startPeriod,
            string? summary = null)
        {
            var trimmed = ValidateCommon(name, debitAccountId, creditAccountId, totalAmount, periodCount, startPeriod, kind);
            if (_runs.Count == 0)
            {
                Kind = kind;
                DebitAccountId = debitAccountId;
                CreditAccountId = creditAccountId;
                TotalAmount = totalAmount;
                PeriodCount = periodCount;
                StartPeriod = startPeriod;
                Summary = ResolveSummary(summary, kind, name);
            }

            Name = trimmed;
        }

        /// <summary>某期间（yyyyMM）本应分摊的金额与序号；不在计划区间内时 ordinal 为 0。</summary>
        public (int Ordinal, decimal Amount) PlanAmountFor(int period)
        {
            if (period < StartPeriod || period > EndPeriod || !IsValidPeriodKey(period))
            {
                return (0, 0m);
            }

            var ordinal = PeriodOrdinal(StartPeriod, period);
            if (ordinal < 1 || ordinal > PeriodCount)
            {
                return (0, 0m);
            }

            var amount = ordinal == PeriodCount
                ? TotalAmount - AmountPerPeriod * (PeriodCount - 1)
                : AmountPerPeriod;
            return (ordinal, amount);
        }

        /// <summary>该期间是否已生成过。</summary>
        public bool HasRun(int period) => _runs.Any(r => r.Period == period);

        /// <summary>该期间是否可生成（在区间内、未摊完且未生成过）。</summary>
        public bool CanGenerate(int period) =>
            !IsCompleted && !HasRun(period) && PlanAmountFor(period).Amount > 0m;

        /// <summary>登记一期已生成的凭证。</summary>
        public void RecordRun(int period, Guid voucherId, decimal amount)
        {
            if (HasRun(period))
            {
                throw new ArgumentException("该期间已生成过凭证。");
            }

            var run = new AmortizationRun(Guid.NewGuid(), Id, period, amount, voucherId, DateTimeOffset.UtcNow);
            _runs.Add(run);
        }

        private static string ValidateCommon(
            string name,
            Guid debitAccountId,
            Guid creditAccountId,
            decimal totalAmount,
            int periodCount,
            int startPeriod,
            AmortizationKind kind)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("计划名称不能为空。");
            }

            if (name.Trim().Length > MaxNameLength)
            {
                throw new ArgumentException($"计划名称不能超过 {MaxNameLength} 个字符。", nameof(name));
            }

            if (!Enum.IsDefined(kind))
            {
                throw new ArgumentException("预提 / 摊销方向不合法。");
            }

            if (debitAccountId == Guid.Empty || creditAccountId == Guid.Empty)
            {
                throw new ArgumentException("必须选择借方与贷方科目。");
            }

            if (debitAccountId == creditAccountId)
            {
                throw new ArgumentException("借方科目与贷方科目不能相同。");
            }

            if (totalAmount <= 0m)
            {
                throw new ArgumentException("待摊 / 预提总额必须大于 0。");
            }

            if (periodCount < 1 || periodCount > MaxPeriodCount)
            {
                throw new ArgumentException($"分摊期数必须在 1 到 {MaxPeriodCount} 之间。");
            }

            if (!IsValidPeriodKey(startPeriod))
            {
                throw new ArgumentException("起算期间不合法（应为 yyyyMM）。");
            }

            return name.Trim();
        }

        private static string ResolveSummary(string? summary, AmortizationKind kind, string name)
        {
            var value = summary?.Trim();
            if (string.IsNullOrEmpty(value))
            {
                value = kind == AmortizationKind.Prepaid ? $"{name.Trim()} 摊销" : $"{name.Trim()} 预提";
            }

            return value.Length > MaxSummaryLength ? value[..MaxSummaryLength] : value;
        }

        private static bool IsValidPeriodKey(int period)
        {
            var year = period / 100;
            var month = period % 100;
            return year >= 1900 && year <= 9999 && month >= 1 && month <= 12;
        }

        /// <summary>把 yyyyMM 期间前进若干个月。</summary>
        internal static int PeriodAdd(int period, int months)
        {
            var total = (period / 100) * 12 + (period % 100 - 1) + months;
            var year = total / 12;
            var month = total % 12 + 1;
            return year * 100 + month;
        }

        /// <summary>目标期间相对起算期间的序号（起算期 = 1）。调用方需保证目标期间不早于起算期间。</summary>
        internal static int PeriodOrdinal(int startPeriod, int period)
        {
            var startMonths = (startPeriod / 100) * 12 + (startPeriod % 100 - 1);
            var targetMonths = (period / 100) * 12 + (period % 100 - 1);
            return targetMonths - startMonths + 1;
        }
    }

    /// <summary>预提 / 摊销计划的一期生成记录。</summary>
    public class AmortizationRun
    {
        // EF Core 物化实体所需的无参构造函数。
        private AmortizationRun()
        {
        }

        internal AmortizationRun(Guid id, Guid planId, int period, decimal amount, Guid voucherId, DateTimeOffset executedAt)
        {
            Id = id;
            PlanId = planId;
            Period = period;
            Amount = amount;
            VoucherId = voucherId;
            ExecutedAt = executedAt;
        }

        /// <summary>记录标识。</summary>
        public Guid Id { get; private set; }

        /// <summary>所属计划标识。</summary>
        public Guid PlanId { get; private set; }

        /// <summary>生成期间（yyyyMM）。</summary>
        public int Period { get; private set; }

        /// <summary>本期金额。</summary>
        public decimal Amount { get; private set; }

        /// <summary>生成的凭证标识。</summary>
        public Guid VoucherId { get; private set; }

        /// <summary>生成时间。</summary>
        public DateTimeOffset ExecutedAt { get; private set; }
    }
}
