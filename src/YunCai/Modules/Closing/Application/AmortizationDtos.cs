using YunCai.Modules.Closing.Domain;

namespace YunCai.Modules.Closing.Application
{
    /// <summary>预提 / 摊销计划（含进度与逐期安排）。</summary>
    public sealed class AmortizationPlanDto
    {
        public Guid Id { get; init; }

        public string Name { get; init; } = "";

        /// <summary>方向：Prepaid / Accrued。</summary>
        public int Kind { get; init; }

        public string KindText { get; init; } = "";

        public Guid DebitAccountId { get; init; }

        public string DebitAccountCode { get; init; } = "";

        public string DebitAccountName { get; init; } = "";

        public Guid CreditAccountId { get; init; }

        public string CreditAccountCode { get; init; } = "";

        public string CreditAccountName { get; init; } = "";

        public decimal TotalAmount { get; init; }

        public int PeriodCount { get; init; }

        public int StartPeriod { get; init; }

        public string StartPeriodText { get; init; } = "";

        public int EndPeriod { get; init; }

        public string EndPeriodText { get; init; } = "";

        public string Summary { get; init; } = "";

        /// <summary>每期标准金额（末期取余数）。</summary>
        public decimal AmountPerPeriod { get; init; }

        public int ExecutedCount { get; init; }

        public decimal ExecutedAmount { get; init; }

        public decimal RemainingAmount { get; init; }

        public bool IsCompleted { get; init; }

        /// <summary>逐期安排（按期数顺序）。</summary>
        public IReadOnlyList<AmortizationPeriodDto> Periods { get; init; } = [];
    }

    /// <summary>计划中的一期。</summary>
    public sealed class AmortizationPeriodDto
    {
        public int Period { get; init; }

        public string PeriodText { get; init; } = "";

        /// <summary>本期应摊金额。</summary>
        public decimal Amount { get; init; }

        /// <summary>是否已生成。</summary>
        public bool Done { get; init; }

        /// <summary>已生成的凭证标识。</summary>
        public Guid? VoucherId { get; init; }

        /// <summary>已生成凭证字号（如「记-3」）。</summary>
        public string? VoucherLabel { get; init; }
    }

    /// <summary>保存预提 / 摊销计划请求（新增与编辑共用）。</summary>
    public sealed class SaveAmortizationPlanRequest
    {
        public string Name { get; init; } = "";

        public AmortizationKind Kind { get; init; } = AmortizationKind.Prepaid;

        public Guid DebitAccountId { get; init; }

        public Guid CreditAccountId { get; init; }

        public decimal TotalAmount { get; init; }

        public int PeriodCount { get; init; }

        public int StartPeriod { get; init; }

        public string? Summary { get; init; }
    }

    /// <summary>生成一期凭证的请求。</summary>
    public sealed class GenerateAmortizationRequest
    {
        public Guid PlanId { get; init; }

        public int Year { get; init; }

        public int Month { get; init; }
    }

    /// <summary>生成一期凭证的结果。</summary>
    public sealed class GenerateAmortizationResultDto
    {
        public string Message { get; init; } = "";

        public AmortizationPlanDto? Plan { get; init; }
    }
}
