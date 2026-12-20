using YunCai.Modules.Uninvoiced.Domain;

namespace YunCai.Modules.Uninvoiced.Application
{
    /// <summary>无票业务明细行 DTO。</summary>
    public sealed class UninvoicedLineDto
    {
        public Guid Id { get; init; }

        public int LineNumber { get; init; }

        public string GoodsName { get; init; } = null!;

        public decimal Amount { get; init; }

        public decimal TaxRate { get; init; }

        public decimal TaxAmount { get; init; }

        /// <summary>价税合计。</summary>
        public decimal TotalWithTax => Amount + TaxAmount;
    }

    /// <summary>无票业务单据 DTO（含明细行）。</summary>
    public sealed class UninvoicedDocDto
    {
        public Guid Id { get; init; }

        /// <summary>业务方向（1 收入 / 2 成本费用）。</summary>
        public int Direction { get; init; }

        public string DirectionText { get; init; } = null!;

        /// <summary>税务处理口径（1 计提销项 / 2 免征 / 3 不得抵扣）。</summary>
        public int TaxTreatment { get; init; }

        public string TaxTreatmentText { get; init; } = null!;

        public DateOnly InputDate { get; init; }

        public DateOnly BizDate { get; init; }

        /// <summary>所属期（yyyyMM）。</summary>
        public int TaxPeriod { get; init; }

        public string Counterparty { get; init; } = null!;

        public string EvidenceType { get; init; } = null!;

        public string? EvidenceNo { get; init; }

        public string? BizType { get; init; }

        public string? Remark { get; init; }

        public string? Source { get; init; }

        /// <summary>合计金额（不含税）。</summary>
        public decimal TotalAmount { get; init; }

        /// <summary>合计税额。</summary>
        public decimal TotalTax { get; init; }

        /// <summary>价税合计。</summary>
        public decimal TotalWithTax { get; init; }

        /// <summary>关联凭证文本，形如「记-12」。</summary>
        public string? VoucherText { get; init; }

        public int Status { get; init; }

        public string StatusText { get; init; } = null!;

        /// <summary>附件数量（列表「附件(N)」用，不含文件内容）。</summary>
        public int AttachmentCount { get; init; }

        public IReadOnlyList<UninvoicedLineDto> Lines { get; init; } = [];

        public static string DirectionTextOf(UninvoicedDirection direction)
            => direction == UninvoicedDirection.Income ? "收入" : "成本费用";

        public static string TaxTreatmentTextOf(UninvoicedTaxTreatment treatment) => treatment switch
        {
            UninvoicedTaxTreatment.OutputTax => "计提销项税额",
            UninvoicedTaxTreatment.Exempt => "免征不计提",
            _ => "非扣税凭证不抵扣",
        };

        public static string StatusTextOf(UninvoicedStatus status) => status switch
        {
            UninvoicedStatus.Pending => "未入账",
            UninvoicedStatus.Posted => "已入账",
            _ => "暂不入账",
        };
    }

    /// <summary>无票业务汇总（列表页合计行）。</summary>
    public sealed class UninvoicedSummaryDto
    {
        public int Count { get; init; }

        public decimal TotalAmount { get; init; }

        public decimal TotalTax { get; init; }

        public decimal TotalWithTax { get; init; }

        /// <summary>按所属期归集的收入合计，用于与申报口径核对。</summary>
        public IReadOnlyList<UninvoicedPeriodRowDto> Periods { get; init; } = [];
    }

    /// <summary>所属期归集行。</summary>
    public sealed class UninvoicedPeriodRowDto
    {
        /// <summary>所属期（yyyyMM）。</summary>
        public int TaxPeriod { get; init; }

        /// <summary>该期已入账的收入端合计（价税合计）。</summary>
        public decimal IncomeWithTax { get; init; }

        /// <summary>该期已入账的收入端税额合计。</summary>
        public decimal IncomeTax { get; init; }

        /// <summary>该期已入账的成本费用端合计（价税合计）。</summary>
        public decimal ExpenseWithTax { get; init; }
    }

    /// <summary>新建 / 修改无票业务单据请求。</summary>
    public sealed class SaveUninvoicedDocRequest
    {
        /// <summary>业务方向（1 收入 / 2 成本费用）。</summary>
        public int Direction { get; init; }

        /// <summary>税务处理口径（1 计提销项 / 2 免征 / 3 不得抵扣）。</summary>
        public int TaxTreatment { get; init; }

        public DateOnly InputDate { get; init; }

        /// <summary>业务发生日期。</summary>
        public DateOnly BizDate { get; init; }

        /// <summary>所属期（yyyyMM）；省略时按业务发生日期推导。</summary>
        public int? TaxPeriod { get; init; }

        public string Counterparty { get; init; } = null!;

        /// <summary>记账依据类型。</summary>
        public string EvidenceType { get; init; } = null!;

        /// <summary>记账依据上的单据编号。</summary>
        public string? EvidenceNo { get; init; }

        public string? BizType { get; init; }

        public string? Remark { get; init; }

        public IReadOnlyList<SaveUninvoicedLineRequest> Lines { get; init; } = [];
    }

    /// <summary>无票业务明细行请求。</summary>
    public sealed class SaveUninvoicedLineRequest
    {
        public string GoodsName { get; init; } = null!;

        public decimal Amount { get; init; }

        public decimal TaxRate { get; init; }

        public decimal TaxAmount { get; init; }
    }

    /// <summary>入账状态变更请求。</summary>
    public sealed class ChangeUninvoicedStatusRequest
    {
        /// <summary>目标状态（1 未入账 / 2 已入账 / 3 暂不入账）。</summary>
        public int Status { get; init; }
    }

    /// <summary>
    /// 由无票业务单据生成凭证的请求。
    /// 收入端 借 对方科目 价税合计 / 贷 收入科目 金额、贷 销项税额科目 税额；
    /// 成本费用端 借 科目 金额 / 贷 对方科目 价税合计（非扣税凭证不出税额行）。
    /// 科目可省略，省略时按科目编码取系统默认（收入端 1122/5001/222100105，成本费用端 2202/1405）。
    /// </summary>
    public sealed class GenerateUninvoicedVoucherRequest
    {
        /// <summary>对方科目（收入端记应收、成本费用端记应付）；省略时按编码取默认科目。</summary>
        public Guid? CounterAccountId { get; init; }

        /// <summary>收入 / 成本费用科目；省略时按编码取默认科目。</summary>
        public Guid? SubjectAccountId { get; init; }

        /// <summary>销项税额科目；仅「计提销项税额」口径使用，省略时按编码取默认科目。</summary>
        public Guid? TaxAccountId { get; init; }

        /// <summary>凭证字，省略为「记」。</summary>
        public string? Word { get; init; }

        /// <summary>凭证日期，省略取单据业务发生日期。</summary>
        public DateOnly? Date { get; init; }
    }

    /// <summary>由无票业务单据生成凭证的结果。</summary>
    public sealed class UninvoicedVoucherResultDto
    {
        public Guid DocId { get; init; }

        /// <summary>新生成的凭证标识。</summary>
        public Guid VoucherId { get; init; }

        /// <summary>凭证字号，形如「记-12」。</summary>
        public string VoucherNo { get; init; } = null!;
    }

    /// <summary>批量生成无票业务凭证的请求。</summary>
    public sealed class GenerateUninvoicedVouchersRequest
    {
        /// <summary>待生成凭证的单据标识集合。</summary>
        public IReadOnlyList<Guid> Ids { get; init; } = [];

        /// <summary>科目与凭证字 / 日期设置，对整批生效；各项省略时按方向取默认科目。</summary>
        public GenerateUninvoicedVoucherRequest Options { get; init; } = new();
    }

    /// <summary>批量生成无票业务凭证的结果。</summary>
    public sealed class UninvoicedVoucherBatchResultDto
    {
        /// <summary>成功生成的张数。</summary>
        public int Created { get; init; }

        /// <summary>跳过的张数（已入账 / 暂不入账 / 不存在）。</summary>
        public int Skipped { get; init; }

        /// <summary>失败明细。</summary>
        public IReadOnlyList<UninvoicedVoucherFailureDto> Failures { get; init; } = [];
    }

    /// <summary>批量生成凭证的单条失败明细。</summary>
    public sealed class UninvoicedVoucherFailureDto
    {
        public Guid DocId { get; init; }

        /// <summary>单据编号，便于前端提示定位。</summary>
        public string? EvidenceNo { get; init; }

        public string Reason { get; init; } = null!;
    }

    /// <summary>批量删除 / 变更状态的结果。</summary>
    public sealed class BulkUninvoicedResultDto
    {
        public int Affected { get; init; }

        public int Skipped { get; init; }

        /// <summary>受阻单据（如凭证所属期间已结账）的提示文案。</summary>
        public IReadOnlyList<string> Failures { get; init; } = [];
    }
}
