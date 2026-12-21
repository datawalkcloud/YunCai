using YunCai.Modules.Vouchers.Domain;

namespace YunCai.Modules.Vouchers.Application
{
    /// <summary>凭证模板行 DTO。</summary>
    public sealed class VoucherTemplateLineDto
    {
        public Guid Id { get; init; }

        public int LineNumber { get; init; }

        public string Summary { get; init; } = null!;

        public Guid AccountId { get; init; }

        public string AccountCode { get; init; } = null!;

        public string AccountName { get; init; } = null!;

        /// <summary>借贷方向（借 / 贷）。</summary>
        public string DirectionText { get; init; } = null!;

        public bool IsDebit { get; init; }

        /// <summary>取值来源数值（1 流水金额 / 2 发票金额 / 3 税额 / 4 价税合计）。</summary>
        public int ValueSource { get; init; }

        /// <summary>取值来源文案。</summary>
        public string ValueSourceText { get; init; } = null!;

        /// <summary>取值比例（百分比）。</summary>
        public decimal Ratio { get; init; }
    }

    /// <summary>凭证模板 DTO（含模板行、匹配关键字与科目解析）。</summary>
    public sealed class VoucherTemplateDto
    {
        public Guid Id { get; init; }

        public string Name { get; init; } = null!;

        /// <summary>模板类型数值（1 日常支出 / 2 采购 / 3 销售 / 4 其他），编辑回显用。</summary>
        public int Type { get; init; }

        public string TypeText { get; init; } = null!;

        /// <summary>模板级摘要。</summary>
        public string? Summary { get; init; }

        /// <summary>适用发票方向数值（0 不限 / 1 仅销项 / 2 仅进项）。</summary>
        public int Direction { get; init; }

        public string DirectionText { get; init; } = null!;

        /// <summary>摘要匹配关键字（命中日记账摘要 + 备注）。</summary>
        public string? SummaryKeywords { get; init; }

        /// <summary>商品名称关键字。</summary>
        public string? GoodsKeywords { get; init; }

        /// <summary>客户 / 供应商关键字。</summary>
        public string? PartnerKeywords { get; init; }

        /// <summary>发票种类 / 业务类型关键字。</summary>
        public string? TypeKeywords { get; init; }

        /// <summary>冲突排序（小者优先）。</summary>
        public int Priority { get; init; }

        /// <summary>是否启用（参与智能匹配）。</summary>
        public bool IsEnabled { get; init; }

        public IReadOnlyList<VoucherTemplateLineDto> Lines { get; init; } = [];

        public static string TypeTextOf(VoucherTemplateType type) => type switch
        {
            VoucherTemplateType.DailyExpense => "日常支出",
            VoucherTemplateType.Purchase => "采购",
            VoucherTemplateType.Sales => "销售",
            _ => "其他",
        };

        public static string DirectionTextOf(TemplateDirection direction) => direction switch
        {
            TemplateDirection.Sales => "仅销项",
            TemplateDirection.Purchase => "仅进项",
            _ => "不限",
        };

        public static string ValueSourceTextOf(TemplateValueSource source) => source switch
        {
            TemplateValueSource.InvoiceAmount => "发票金额",
            TemplateValueSource.InvoiceTax => "税额",
            TemplateValueSource.InvoiceTotal => "价税合计",
            _ => "流水金额",
        };
    }

    /// <summary>新建 / 修改凭证模板请求。</summary>
    public sealed class SaveVoucherTemplateRequest
    {
        public string Name { get; init; } = null!;

        /// <summary>模板类型（1 日常支出 / 2 采购 / 3 销售 / 4 其他）。</summary>
        public int Type { get; init; }

        /// <summary>模板级摘要（可空）。</summary>
        public string? Summary { get; init; }

        /// <summary>适用发票方向（0 不限 / 1 仅销项 / 2 仅进项）。</summary>
        public int Direction { get; init; }

        public string? SummaryKeywords { get; init; }

        public string? GoodsKeywords { get; init; }

        public string? PartnerKeywords { get; init; }

        public string? TypeKeywords { get; init; }

        /// <summary>冲突排序（缺省 100）。</summary>
        public int Priority { get; init; } = 100;

        /// <summary>是否启用（缺省启用）。</summary>
        public bool IsEnabled { get; init; } = true;

        public IReadOnlyList<SaveVoucherTemplateLineRequest> Lines { get; init; } = [];
    }

    /// <summary>凭证模板行请求。</summary>
    public sealed class SaveVoucherTemplateLineRequest
    {
        public string Summary { get; init; } = null!;

        public Guid AccountId { get; init; }

        /// <summary>是否借方。</summary>
        public bool IsDebit { get; init; }

        /// <summary>取值来源（1 流水金额 / 2 发票金额 / 3 税额 / 4 价税合计），缺省 1。</summary>
        public int ValueSource { get; init; } = 1;

        /// <summary>取值比例（百分比 0–100），缺省 100。</summary>
        public decimal Ratio { get; init; } = 100m;
    }

    /// <summary>启用 / 停用凭证模板请求。</summary>
    public sealed class SetVoucherTemplateEnabledRequest
    {
        public bool IsEnabled { get; init; }
    }

    /// <summary>凭证模板导入行。</summary>
    public sealed class VoucherTemplateImportRow
    {
        public int Row { get; init; }

        public string? Name { get; init; }

        public string? TypeText { get; init; }

        public string? Summary { get; init; }

        public string? AccountCode { get; init; }

        public string? Direction { get; init; }
    }

    /// <summary>凭证模板导入结果。</summary>
    public sealed class VoucherTemplateImportResultDto
    {
        /// <summary>成功导入的模板数。</summary>
        public int Imported { get; init; }

        /// <summary>因同名跳过的模板数。</summary>
        public int Skipped { get; init; }

        public IReadOnlyList<VoucherTemplateImportFailureDto> Failures { get; init; } = [];
    }

    /// <summary>凭证模板导入失败明细。</summary>
    public sealed class VoucherTemplateImportFailureDto
    {
        public int Row { get; init; }

        public string Reason { get; init; } = null!;
    }
}
