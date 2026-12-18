using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Invoices.Domain;

namespace YunCai.Modules.Invoices.Application
{
    /// <summary>发票凭证模板 DTO（含适用方向、三组关键字、三档科目及其编码 / 名称、优先级与启用状态）。</summary>
    public sealed class InvoiceVoucherTemplateDto
    {
        public Guid Id { get; init; }

        public string Name { get; init; } = null!;

        /// <summary>适用方向（0=不限，1=销项，2=进项）。</summary>
        public int Direction { get; init; }

        public string DirectionText { get; init; } = null!;

        /// <summary>商品名称关键字（逗号分隔）。</summary>
        public string? GoodsKeywords { get; init; }

        /// <summary>客户 / 供应商关键字（逗号分隔）。</summary>
        public string? PartnerKeywords { get; init; }

        /// <summary>发票种类 / 业务类型关键字（逗号分隔）。</summary>
        public string? TypeKeywords { get; init; }

        public Guid? CounterAccountId { get; init; }

        public string? CounterAccountCode { get; init; }

        public string? CounterAccountName { get; init; }

        public Guid? SubjectAccountId { get; init; }

        public string? SubjectAccountCode { get; init; }

        public string? SubjectAccountName { get; init; }

        public Guid? TaxAccountId { get; init; }

        public string? TaxAccountCode { get; init; }

        public string? TaxAccountName { get; init; }

        /// <summary>冲突排序（数值小者优先）。</summary>
        public int Priority { get; init; }

        public bool IsEnabled { get; init; }

        public static InvoiceVoucherTemplateDto FromDomain(
            InvoiceVoucherTemplate template,
            Account? counter = null,
            Account? subject = null,
            Account? tax = null) => new()
        {
            Id = template.Id,
            Name = template.Name,
            Direction = (int)template.Direction,
            DirectionText = DirectionTextOf(template.Direction),
            GoodsKeywords = template.GoodsKeywords,
            PartnerKeywords = template.PartnerKeywords,
            TypeKeywords = template.TypeKeywords,
            CounterAccountId = template.CounterAccountId,
            CounterAccountCode = counter?.Code,
            CounterAccountName = counter?.Name,
            SubjectAccountId = template.SubjectAccountId,
            SubjectAccountCode = subject?.Code,
            SubjectAccountName = subject?.Name,
            TaxAccountId = template.TaxAccountId,
            TaxAccountCode = tax?.Code,
            TaxAccountName = tax?.Name,
            Priority = template.Priority,
            IsEnabled = template.IsEnabled,
        };

        internal static string DirectionTextOf(TemplateDirection direction) => direction switch
        {
            TemplateDirection.Any => "不限",
            TemplateDirection.Sales => "销项",
            TemplateDirection.Purchase => "进项",
            _ => direction.ToString(),
        };
    }

    /// <summary>新建发票凭证模板请求。</summary>
    public sealed class CreateInvoiceVoucherTemplateRequest
    {
        /// <summary>模板名（账套内唯一）。</summary>
        public string Name { get; init; } = null!;

        /// <summary>适用方向（0=不限，1=销项，2=进项），默认不限。</summary>
        public int Direction { get; init; }

        /// <summary>商品名称关键字（逗号分隔，选填）。</summary>
        public string? GoodsKeywords { get; init; }

        /// <summary>客户 / 供应商关键字（逗号分隔，选填）。</summary>
        public string? PartnerKeywords { get; init; }

        /// <summary>发票种类 / 业务类型关键字（逗号分隔，选填）。</summary>
        public string? TypeKeywords { get; init; }

        /// <summary>对方科目（选填；须为末级启用科目，留空则回落默认）。</summary>
        public Guid? CounterAccountId { get; init; }

        /// <summary>收入 / 商品科目（选填）。</summary>
        public Guid? SubjectAccountId { get; init; }

        /// <summary>税额科目（选填）。</summary>
        public Guid? TaxAccountId { get; init; }

        /// <summary>冲突排序，默认 100。</summary>
        public int Priority { get; init; } = 100;
    }

    /// <summary>
    /// 修改发票凭证模板请求（方向可变更）。
    /// 关键字与科目按三态处理：null = 保持不变，空串 / Guid.Empty = 清除，其余 = 设置。
    /// </summary>
    public sealed class UpdateInvoiceVoucherTemplateRequest
    {
        public string Name { get; init; } = null!;

        /// <summary>适用方向；null = 保持不变。</summary>
        public int? Direction { get; init; }

        /// <summary>商品名称关键字；null = 保持不变，空串 = 清除。</summary>
        public string? GoodsKeywords { get; init; }

        /// <summary>客户 / 供应商关键字；null = 保持不变，空串 = 清除。</summary>
        public string? PartnerKeywords { get; init; }

        /// <summary>发票种类 / 业务类型关键字；null = 保持不变，空串 = 清除。</summary>
        public string? TypeKeywords { get; init; }

        /// <summary>对方科目；null = 保持不变，Guid.Empty = 清除。</summary>
        public Guid? CounterAccountId { get; init; }

        /// <summary>收入 / 商品科目；null = 保持不变，Guid.Empty = 清除。</summary>
        public Guid? SubjectAccountId { get; init; }

        /// <summary>税额科目；null = 保持不变，Guid.Empty = 清除。</summary>
        public Guid? TaxAccountId { get; init; }

        /// <summary>冲突排序；null = 保持不变。</summary>
        public int? Priority { get; init; }
    }

    /// <summary>启用 / 停用模板请求。</summary>
    public sealed class SetInvoiceVoucherTemplateEnabledRequest
    {
        public bool Enabled { get; init; }
    }

    /// <summary>
    /// 单张发票的「生成凭证」模板试算结果：命中模板时给出模板名与三档科目标识（供弹窗预选），
    /// 未命中则三档为空、模板名为空（弹窗保持「自动」，由后端按默认编码处理）。
    /// </summary>
    public sealed class InvoiceVoucherPreviewDto
    {
        public Guid InvoiceId { get; init; }

        /// <summary>命中的模板名；未命中为 null。</summary>
        public string? TemplateName { get; init; }

        /// <summary>模板给出的对方科目；未命中或该档留空为 null。</summary>
        public Guid? CounterAccountId { get; init; }

        /// <summary>模板给出的收入 / 商品科目；未命中或该档留空为 null。</summary>
        public Guid? SubjectAccountId { get; init; }

        /// <summary>模板给出的税额科目；未命中或该档留空为 null。</summary>
        public Guid? TaxAccountId { get; init; }

        /// <summary>对方科目最终会用的「编码 名称」；解析失败为 null（弹窗继续显示自动）。</summary>
        public string? CounterAccountText { get; init; }

        /// <summary>收入 / 商品科目最终会用的「编码 名称」；解析失败为 null。</summary>
        public string? SubjectAccountText { get; init; }

        /// <summary>税额科目最终会用的「编码 名称」；解析失败为 null。用于确认前展示真实科目。</summary>
        public string? TaxAccountText { get; init; }
    }
}
