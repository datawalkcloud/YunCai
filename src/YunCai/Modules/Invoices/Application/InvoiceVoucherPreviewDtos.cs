namespace YunCai.Modules.Invoices.Application
{
    /// <summary>发票生成凭证的智能预览：单张发票的可出票性与三档科目建议。</summary>
    public sealed class InvoiceVoucherPreviewDto
    {
        public Guid InvoiceId { get; init; }

        public string? InvoiceNo { get; init; }

        public string? PartnerName { get; init; }

        public DateOnly IssueDate { get; init; }

        /// <summary>方向（1=销项，2=进项）。</summary>
        public int Direction { get; init; }

        public decimal Amount { get; init; }

        public decimal Tax { get; init; }

        public decimal TotalWithTax { get; init; }

        /// <summary>是否可出票；false 时计入跳过并展示 <see cref="IneligibleReason"/>。</summary>
        public bool Eligible { get; init; }

        /// <summary>不可出票的原因（已入账 / 暂不入账 / 已补票冲销 / 金额为零）。</summary>
        public string? IneligibleReason { get; init; }

        /// <summary>命中的模板名；未命中为 null。</summary>
        public string? TemplateName { get; init; }

        /// <summary>模板给出的对方科目；未命中或该档留空为 null。</summary>
        public Guid? CounterAccountId { get; init; }

        /// <summary>模板给出的收入 / 商品科目；未命中或该档留空为 null。</summary>
        public Guid? SubjectAccountId { get; init; }

        /// <summary>模板给出的税额科目；未命中或该档留空为 null。</summary>
        public Guid? TaxAccountId { get; init; }

        /// <summary>对方科目最终会用的「编码 名称」；解析失败为 null（需人工选择）。</summary>
        public string? CounterAccountText { get; init; }

        /// <summary>收入 / 商品科目最终会用的「编码 名称」；解析失败为 null。</summary>
        public string? SubjectAccountText { get; init; }

        /// <summary>税额科目最终会用的「编码 名称」；无税额或解析失败为 null。</summary>
        public string? TaxAccountText { get; init; }

        /// <summary>科目来源 / 解析失败提示（如「模板「销售货物」」或缺失科目的原因）。</summary>
        public string? Reason { get; init; }

        /// <summary>
        /// 模板实际分摊出的完整分录行（预览即所记）。为空表示未走模板多行分摊，将按三档全额逻辑生成。
        /// </summary>
        public IReadOnlyList<InvoiceVoucherEntryPreviewDto>? Entries { get; init; }
    }

    /// <summary>预览里展示的单条模板分摊分录行。</summary>
    public sealed class InvoiceVoucherEntryPreviewDto
    {
        public Guid AccountId { get; init; }

        public bool IsDebit { get; init; }

        public decimal Amount { get; init; }

        public string Summary { get; init; } = null!;

        /// <summary>取值来源（1=流水金额 / 2=发票金额 / 3=税额 / 4=价税合计）。</summary>
        public int Source { get; init; }
    }

    /// <summary>发票生成凭证的智能预览结果：一次性返回建议、科目下拉与用于提交校验的预览标识。</summary>
    public sealed class InvoiceVoucherPreviewResultDto
    {
        public string Token { get; init; } = null!;

        public IReadOnlyList<InvoiceVoucherPreviewDto> Suggestions { get; init; } = [];

        /// <summary>可改选的末级启用科目（按编码排序）。</summary>
        public IReadOnlyList<InvoiceVoucherAccountOptionDto> Accounts { get; init; } = [];
    }

    /// <summary>智能预览弹窗里的科目下拉选项。</summary>
    public sealed class InvoiceVoucherAccountOptionDto
    {
        public Guid Id { get; init; }

        public string Code { get; init; } = null!;

        public string Name { get; init; } = null!;
    }
}
