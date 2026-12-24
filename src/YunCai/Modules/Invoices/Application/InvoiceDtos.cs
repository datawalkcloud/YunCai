using YunCai.Modules.Invoices.Domain;

namespace YunCai.Modules.Invoices.Application
{
    /// <summary>发票明细行 DTO。</summary>
    public sealed class InvoiceLineDto
    {
        public Guid Id { get; init; }

        public int LineNumber { get; init; }

        public string GoodsName { get; init; } = null!;

        public decimal Amount { get; init; }

        public decimal TaxRate { get; init; }

        public decimal TaxAmount { get; init; }

        /// <summary>征税项目。</summary>
        public string? TaxItem { get; init; }

        /// <summary>计税方法：0 一般 / 1 简易。</summary>
        public int? TaxMethod { get; init; }

        /// <summary>印花税税目。</summary>
        public string? StampTaxItem { get; init; }

        /// <summary>印花税子目。</summary>
        public string? StampTaxSubitem { get; init; }

        /// <summary>规格型号。</summary>
        public string? Spec { get; init; }

        /// <summary>单位。</summary>
        public string? Unit { get; init; }

        /// <summary>数量。</summary>
        public decimal? Quantity { get; init; }

        /// <summary>价税合计。</summary>
        public decimal TotalWithTax => Amount + TaxAmount;
    }

    /// <summary>发票 DTO（含明细行）。</summary>
    public sealed class InvoiceDto
    {
        public Guid Id { get; init; }

        public string InvoiceType { get; init; } = null!;

        public DateOnly InputDate { get; init; }

        public DateOnly IssueDate { get; init; }

        /// <summary>发票代码。</summary>
        public string? InvoiceCode { get; init; }

        public string InvoiceNo { get; init; } = null!;

        public string PartnerName { get; init; } = null!;

        /// <summary>客户 / 供应商统一社会信用代码。</summary>
        public string? PartnerTaxNo { get; init; }

        /// <summary>表头辅助核算：项目。</summary>
        public Guid? ProjectId { get; init; }

        /// <summary>表头辅助核算：部门。</summary>
        public Guid? DepartmentId { get; init; }

        /// <summary>表头辅助核算：职员。</summary>
        public Guid? EmployeeId { get; init; }

        /// <summary>选用的发票凭证模板。</summary>
        public Guid? VoucherTemplateId { get; init; }

        /// <summary>业务类型。</summary>
        public string? BizType { get; init; }

        /// <summary>认证日期（进项）。</summary>
        public DateOnly? AuthDate { get; init; }

        /// <summary>税款所属期（进项，yyyyMM）。</summary>
        public int? TaxPeriod { get; init; }

        /// <summary>合计金额（不含税）。</summary>
        public decimal TotalAmount { get; init; }

        /// <summary>合计税额。</summary>
        public decimal TotalTax { get; init; }

        /// <summary>价税合计。</summary>
        public decimal TotalWithTax { get; init; }

        /// <summary>关联凭证标识（用于前端点击查看凭证详情）。</summary>
        public Guid? VoucherId { get; init; }

        /// <summary>关联凭证文本。</summary>
        public string? VoucherText { get; init; }

        /// <summary>发票来源。</summary>
        public string? Source { get; init; }

        /// <summary>备注。</summary>
        public string? Remark { get; init; }

        public string StatusText { get; init; } = null!;

        /// <summary>附件数量（列表「附件(N)」用，不含文件内容）。</summary>
        public int AttachmentCount { get; init; }

        public IReadOnlyList<InvoiceLineDto> Lines { get; init; } = [];

        public static string StatusTextOf(InvoiceStatus status) => status switch
        {
            InvoiceStatus.Pending => "未入账",
            InvoiceStatus.Posted => "已入账",
            InvoiceStatus.Offset => "已补票",
            _ => "暂不入账",
        };
    }

    /// <summary>发票汇总（列表页合计行）。</summary>
    public sealed class InvoiceSummaryDto
    {
        public int Count { get; init; }

        public decimal TotalAmount { get; init; }

        public decimal TotalTax { get; init; }

        public decimal TotalWithTax { get; init; }
    }

    /// <summary>新建 / 修改发票请求。</summary>
    public sealed class SaveInvoiceRequest
    {
        public string InvoiceType { get; init; } = null!;

        public DateOnly InputDate { get; init; }

        public DateOnly IssueDate { get; init; }

        /// <summary>发票代码，可空。</summary>
        public string? InvoiceCode { get; init; }

        public string InvoiceNo { get; init; } = null!;

        public string PartnerName { get; init; } = null!;

        /// <summary>客户 / 供应商统一社会信用代码，可空。</summary>
        public string? PartnerTaxNo { get; init; }

        /// <summary>表头辅助核算：项目，可空。</summary>
        public Guid? ProjectId { get; init; }

        /// <summary>表头辅助核算：部门，可空。</summary>
        public Guid? DepartmentId { get; init; }

        /// <summary>表头辅助核算：职员，可空。</summary>
        public Guid? EmployeeId { get; init; }

        /// <summary>选用的发票凭证模板，可空（空则按编码取默认科目）。</summary>
        public Guid? VoucherTemplateId { get; init; }

        public string? BizType { get; init; }

        public string? Remark { get; init; }

        /// <summary>进项：登记 / 编辑时直接置为「暂不入账」。销项忽略；编辑时为空表示保持原状态不变。</summary>
        public bool? Suspended { get; init; }

        public IReadOnlyList<SaveInvoiceLineRequest> Lines { get; init; } = [];
    }

    /// <summary>发票明细行请求。</summary>
    public sealed class SaveInvoiceLineRequest
    {
        public string GoodsName { get; init; } = null!;

        public decimal Amount { get; init; }

        public decimal TaxRate { get; init; }

        public decimal TaxAmount { get; init; }

        /// <summary>征税项目（货物 / 劳务 / 服务…），可空。</summary>
        public string? TaxItem { get; init; }

        /// <summary>计税方法：0 一般计税 / 1 简易计税，可空。</summary>
        public int? TaxMethod { get; init; }

        /// <summary>印花税税目，可空。</summary>
        public string? StampTaxItem { get; init; }

        /// <summary>印花税子目，可空。</summary>
        public string? StampTaxSubitem { get; init; }

        /// <summary>规格型号，可空。</summary>
        public string? Spec { get; init; }

        /// <summary>单位，可空。</summary>
        public string? Unit { get; init; }

        /// <summary>数量，可空。</summary>
        public decimal? Quantity { get; init; }
    }

    /// <summary>发票认证请求（仅进项）。</summary>
    public sealed class AuthenticateInvoiceRequest
    {
        public DateOnly AuthDate { get; init; }

        /// <summary>税款所属期（yyyyMM），可为空。</summary>
        public int? TaxPeriod { get; init; }
    }

    /// <summary>发票入账状态变更请求。</summary>
    public sealed class ChangeInvoiceStatusRequest
    {
        /// <summary>目标状态（1 未入账 / 2 已入账 / 3 暂不入账）。</summary>
        public int Status { get; init; }
    }

    /// <summary>
    /// 由发票生成凭证的请求。
    /// 销项：借 对方科目 价税合计 / 贷 收入科目 金额、贷 销项税额科目 税额；
    /// 进项：借 商品科目 金额、借 进项税额科目 税额 / 贷 对方科目 价税合计。
    /// 三个科目均可省略，省略时按科目编码取系统默认（销项 1122/5001/222100105，进项 2202/1405/222100101）。
    /// </summary>
    public sealed class GenerateInvoiceVoucherRequest
    {
        /// <summary>对方科目（销项记应收、进项记应付）；省略时按编码取默认科目。</summary>
        public Guid? CounterAccountId { get; init; }

        /// <summary>收入（销项）/ 商品或费用（进项）科目；省略时按编码取默认科目。</summary>
        public Guid? SubjectAccountId { get; init; }

        /// <summary>税额科目（销项税额 / 进项税额）；省略时按编码取默认科目。</summary>
        public Guid? TaxAccountId { get; init; }

        /// <summary>凭证字，省略为「记」。</summary>
        public string? Word { get; init; }

        /// <summary>凭证日期，省略取发票开票日期。</summary>
        public DateOnly? Date { get; init; }
    }

    /// <summary>由发票生成凭证的结果。</summary>
    public sealed class InvoiceVoucherResultDto
    {
        /// <summary>发票标识。</summary>
        public Guid InvoiceId { get; init; }

        /// <summary>新生成的凭证标识。</summary>
        public Guid VoucherId { get; init; }

        /// <summary>凭证字号，形如「记-12」。</summary>
        public string VoucherNo { get; init; } = null!;
    }

    /// <summary>批量生成发票凭证的请求。</summary>
    public sealed class GenerateInvoiceVouchersRequest
    {
        /// <summary>待生成凭证的发票标识集合。</summary>
        public IReadOnlyList<Guid> Ids { get; init; } = [];

        /// <summary>凭证字 / 日期设置（以及非智能模式下的统一科目），对整批生效；省略时按方向取默认科目。</summary>
        public GenerateInvoiceVoucherRequest Options { get; init; } = new();

        /// <summary>
        /// 智能预览标识（由 voucher-preview 返回）。非空时启用逐张科目：
        /// 生成前重新试算并校验建议未过期，再按逐张覆盖 / 建议科目出票。
        /// </summary>
        public string? PreviewToken { get; init; }

        /// <summary>逐张科目覆盖（仅智能预览模式可用，且不能与统一科目同时指定）。</summary>
        public IReadOnlyList<InvoiceVoucherAccountOverride>? Overrides { get; init; }
    }

    /// <summary>逐张发票人工改选的三档科目；未填写的档位沿用预览建议。</summary>
    public sealed class InvoiceVoucherAccountOverride
    {
        public Guid InvoiceId { get; init; }

        public Guid? CounterAccountId { get; init; }

        public Guid? SubjectAccountId { get; init; }

        public Guid? TaxAccountId { get; init; }
    }

    /// <summary>批量生成发票凭证的结果。</summary>
    public sealed class InvoiceVoucherBatchResultDto
    {
        /// <summary>成功生成的张数。</summary>
        public int Created { get; init; }

        /// <summary>跳过的张数（已入账 / 暂不入账 / 不存在）。</summary>
        public int Skipped { get; init; }

        /// <summary>失败明细：发票标识 → 原因。</summary>
        public IReadOnlyList<InvoiceVoucherFailureDto> Failures { get; init; } = [];

        /// <summary>成功生成的凭证明细（按生成顺序），便于前端展示凭证字号。</summary>
        public IReadOnlyList<InvoiceVoucherResultDto> Vouchers { get; init; } = [];
    }

    /// <summary>批量生成凭证的单条失败明细。</summary>
    public sealed class InvoiceVoucherFailureDto
    {
        public Guid InvoiceId { get; init; }

        /// <summary>发票号码，便于前端提示定位。</summary>
        public string? InvoiceNo { get; init; }

        public string Reason { get; init; } = null!;
    }

    /// <summary>发票导入的一行（对应导出的一个商品明细行）。</summary>
    public sealed class InvoiceImportRow
    {
        public string? InvoiceType { get; init; }
        public DateOnly? InputDate { get; init; }
        public DateOnly? IssueDate { get; init; }
        public string? InvoiceCode { get; init; }
        public string? InvoiceNo { get; init; }
        public string? PartnerName { get; init; }
        public string? PartnerTaxNo { get; init; }
        public string? BizType { get; init; }
        public string? Remark { get; init; }
        public string? GoodsName { get; init; }
        public decimal Amount { get; init; }
        public decimal TaxRate { get; init; }
        public decimal? TaxAmount { get; init; }
        public string? TaxItem { get; init; }
        /// <summary>计税方法文本（导入时解析为 0/1）。</summary>
        public string? TaxMethodText { get; init; }
        public string? StampTaxItem { get; init; }
        public string? StampTaxSubitem { get; init; }
        public string? Spec { get; init; }
        public string? Unit { get; init; }
        public decimal? Quantity { get; init; }
        public DateOnly? AuthDate { get; init; }
        public int? TaxPeriod { get; init; }
    }

    /// <summary>发票导入结果。</summary>
    public sealed class InvoiceImportResult
    {
        /// <summary>解析出的数据行数。</summary>
        public int TotalRows { get; init; }

        /// <summary>成功导入的发票张数（多行商品按发票号聚合后计 1 张）。</summary>
        public int Imported { get; init; }

        /// <summary>跳过的数据行数。</summary>
        public int Skipped { get; init; }

        /// <summary>告警信息（重复发票号、金额非法等）。</summary>
        public IReadOnlyList<string> Warnings { get; init; } = [];

        /// <summary>本次成功导入发票的最早开票日期，供前端把列表期间自动切到数据所在月份；无成功导入时为空。</summary>
        public DateOnly? FirstDate { get; init; }

        /// <summary>本次成功导入发票的最晚开票日期，供前端把列表期间自动切到数据所在月份；无成功导入时为空。</summary>
        public DateOnly? LastDate { get; init; }
    }

    /// <summary>按标识批量操作发票的请求。</summary>
    public sealed class BulkInvoiceIdsRequest
    {
        public IReadOnlyList<Guid> Ids { get; init; } = [];
    }

    /// <summary>批量变更发票入账状态的请求。</summary>
    public sealed class BulkInvoiceStatusRequest
    {
        public IReadOnlyList<Guid> Ids { get; init; } = [];

        /// <summary>目标状态（1 未入账 / 2 已入账 / 3 暂不入账）。</summary>
        public int Status { get; init; }
    }

    /// <summary>批量认证进项发票的请求。</summary>
    public sealed class BulkAuthenticateRequest
    {
        public IReadOnlyList<Guid> Ids { get; init; } = [];

        public DateOnly AuthDate { get; init; }

        /// <summary>税款所属期（yyyyMM），可为空。</summary>
        public int? TaxPeriod { get; init; }
    }

    /// <summary>批量操作结果。</summary>
    public sealed class BulkInvoiceResultDto
    {
        /// <summary>实际变更 / 删除的张数。</summary>
        public int Affected { get; init; }

        /// <summary>跳过的张数（不存在 / 方向不符等）。</summary>
        public int Skipped { get; init; }
    }

    /// <summary>补票冲销建议：一张真实发票可冲销的若干「未开具发票」收入。</summary>
    public sealed class InvoiceOffsetSuggestionDto
    {
        /// <summary>承接收入的真实发票标识。</summary>
        public Guid RealInvoiceId { get; init; }

        /// <summary>真实发票号码。</summary>
        public string RealInvoiceNo { get; init; } = null!;

        public string PartnerName { get; init; } = null!;

        public DateOnly IssueDate { get; init; }

        /// <summary>真实发票价税合计（匹配依据）。</summary>
        public decimal TotalWithTax { get; init; }

        /// <summary>与之同客户 + 同属期 + 同金额、且尚未被冲销的未开票收入候选。</summary>
        public IReadOnlyList<UninvoicedMatchDto> Candidates { get; init; } = [];
    }

    /// <summary>补票冲销候选的一条未开票收入。</summary>
    public sealed class UninvoicedMatchDto
    {
        public Guid InvoiceId { get; init; }

        /// <summary>占位票号（WK…）。</summary>
        public string InvoiceNo { get; init; } = null!;

        public decimal TotalWithTax { get; init; }

        /// <summary>当前入账状态文案（未入账 / 已入账）。</summary>
        public string StatusText { get; init; } = null!;
    }

    /// <summary>提交补票冲销：把若干未开票收入标记为已被某张真实发票承接。</summary>
    public sealed class OffsetInvoiceRequest
    {
        /// <summary>承接收入的真实发票。</summary>
        public Guid RealInvoiceId { get; init; }

        /// <summary>待冲销的未开票收入标识集合。</summary>
        public IReadOnlyList<Guid> UninvoicedIds { get; init; } = [];
    }

    /// <summary>发票资金一览表行 DTO。</summary>
    public sealed class InvoiceFundOverviewRowDto
    {
        /// <summary>往来单位名称。</summary>
        public string PartnerName { get; init; } = null!;

        /// <summary>销项发票金额（含税）。</summary>
        public decimal SalesWithTax { get; init; }

        /// <summary>收款金额。</summary>
        public decimal Received { get; init; }

        /// <summary>未开票金额（含税）= max(0, 收款 − 销项)。</summary>
        public decimal NotInvoiced => Math.Max(0m, Received - SalesWithTax);

        /// <summary>未收款金额 = max(0, 销项 − 收款)。</summary>
        public decimal NotReceived => Math.Max(0m, SalesWithTax - Received);
    }
}
