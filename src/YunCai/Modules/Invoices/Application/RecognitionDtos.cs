using System.ComponentModel.DataAnnotations;

namespace YunCai.Modules.Invoices.Application
{
    // ─── recognition/check ────────────────────────────────────────────────

    /// <summary>票号批量查重请求。</summary>
    public sealed class RecognitionCheckRequest
    {
        /// <summary>发票方向：1 销项 / 2 进项。</summary>
        [Required]
        public int Direction { get; init; }

        /// <summary>待查发票号码，1–100 个非空字符串。</summary>
        [Required]
        [MinLength(1)]
        [MaxLength(100)]
        public IReadOnlyList<string> InvoiceNos { get; init; } = null!;
    }

    /// <summary>票号批量查重结果。</summary>
    public sealed class RecognitionCheckResponse
    {
        /// <summary>当前账套该方向下已存在的发票号码。</summary>
        public IReadOnlyList<string> ExistingInvoiceNos { get; init; } = [];
    }

    // ─── recognition/confirm ──────────────────────────────────────────────

    /// <summary>识别确认请求。</summary>
    public sealed class RecognitionConfirmRequest
    {
        [Required]
        public int Direction { get; init; }

        [Required]
        [MinLength(1)]
        [MaxLength(20)]
        public IReadOnlyList<RecognitionInvoiceItem> Items { get; init; } = null!;
    }

    /// <summary>单张识别发票。</summary>
    public sealed class RecognitionInvoiceItem
    {
        /// <summary>批内唯一关联标识（1–64 字符），仅用于请求-结果配对，非持久化幂等键。</summary>
        [Required]
        [StringLength(64, MinimumLength = 1)]
        public string ClientId { get; init; } = null!;

        /// <summary>来源格式：xml / ofd / pdf。</summary>
        [Required]
        [StringLength(10)]
        public string Format { get; init; } = null!;

        /// <summary>发票种类。</summary>
        [Required]
        [StringLength(50)]
        public string InvoiceType { get; init; } = null!;

        /// <summary>发票代码，数电票留空。</summary>
        [StringLength(50)]
        public string? InvoiceCode { get; init; }

        /// <summary>发票号码。</summary>
        [Required]
        [StringLength(50)]
        public string InvoiceNo { get; init; } = null!;

        /// <summary>开票日期 yyyy-MM-dd。</summary>
        [Required]
        public DateOnly IssueDate { get; init; }

        /// <summary>录入日期 yyyy-MM-dd。</summary>
        [Required]
        public DateOnly InputDate { get; init; }

        [Required]
        public PartyDto Buyer { get; init; } = null!;

        [Required]
        public PartyDto Seller { get; init; } = null!;

        /// <summary>票面三项合计（不含税、税额、价税合计）。</summary>
        [Required]
        public TotalsDto Totals { get; init; } = null!;

        /// <summary>商品明细行，1–500。</summary>
        [Required]
        [MinLength(1)]
        [MaxLength(500)]
        public IReadOnlyList<RecognitionLineItem> Lines { get; init; } = null!;

        /// <summary>用户已确认的特殊项：missingTaxNo / taxRounding。</summary>
        public IReadOnlyList<string> Confirmations { get; init; } = [];

        [StringLength(500)]
        public string? Remark { get; init; }

        /// <summary>业务类型。</summary>
        [StringLength(50)]
        public string? BizType { get; init; }
    }

    public sealed class PartyDto
    {
        [Required]
        [StringLength(200)]
        public string Name { get; init; } = null!;

        [StringLength(50)]
        public string? TaxNo { get; init; }
    }

    public sealed class TotalsDto
    {
        /// <summary>不含税金额（十进制字符串，无千分位）。</summary>
        [Required]
        public string Amount { get; init; } = null!;

        [Required]
        public string TaxAmount { get; init; } = null!;

        [Required]
        public string WithTax { get; init; } = null!;
    }

    public sealed class RecognitionLineItem
    {
        [Required]
        [StringLength(200)]
        public string GoodsName { get; init; } = null!;

        /// <summary>不含税金额（十进制字符串）。</summary>
        [Required]
        public string Amount { get; init; } = null!;

        /// <summary>税率（百分数，13% 传 "13"）。</summary>
        [Required]
        public string TaxRate { get; init; } = null!;

        [Required]
        public string TaxAmount { get; init; } = null!;

        [StringLength(100)]
        public string? Spec { get; init; }

        [StringLength(20)]
        public string? Unit { get; init; }

        public string? Quantity { get; init; }
    }

    // ─── recognition/confirm 结果 ─────────────────────────────────────────

    /// <summary>识别确认逐票结果。</summary>
    public sealed class RecognitionConfirmResponse
    {
        public IReadOnlyList<RecognitionResult> Results { get; init; } = [];
    }

    public sealed class RecognitionResult
    {
        public string ClientId { get; init; } = null!;

        /// <summary>created / duplicate / rejected。</summary>
        public string Status { get; init; } = null!;

        public Guid? InvoiceId { get; init; }

        public IReadOnlyList<RecognitionIssue> Issues { get; init; } = [];
    }

    public sealed class RecognitionIssue
    {
        /// <summary>DUPLICATE / DIRECTION_MISMATCH / TAXPAYER_MISMATCH / CONFIRMATION_REQUIRED / TOTAL_MISMATCH / INVALID_LINE / UNSUPPORTED_TYPE / INVALID_REFERENCE</summary>
        public string Code { get; init; } = null!;

        /// <summary>字段路径，如 lines[1].taxAmount。无特定字段时为空。</summary>
        public string? Field { get; init; }

        public string Message { get; init; } = null!;
    }
}
