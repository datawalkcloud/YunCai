using YunCai.Modules.Assist.Domain;

namespace YunCai.Modules.Settlement.Application
{
    /// <summary>可核销的来源分录（某往来单位名下一笔应收 / 应付的原始分录）及其核销进度。</summary>
    public sealed class OutstandingEntryDto
    {
        public Guid VoucherEntryId { get; init; }

        public Guid VoucherId { get; init; }

        public string VoucherLabel { get; init; } = "";

        public DateOnly Date { get; init; }

        public string Summary { get; init; } = "";

        public Guid AccountId { get; init; }

        public string AccountCode { get; init; } = "";

        public string AccountName { get; init; } = "";

        /// <summary>方向文案：应收（借方挂账）/ 应付（贷方挂账）。</summary>
        public string Direction { get; init; } = "";

        /// <summary>原始金额（该分录借或贷的非零一侧，取正值）。</summary>
        public decimal GrossAmount { get; init; }

        /// <summary>已核销金额。</summary>
        public decimal SettledAmount { get; init; }

        /// <summary>未核销余额。</summary>
        public decimal UnsettledAmount { get; init; }
    }

    /// <summary>某往来单位的未核销分录清单。</summary>
    public sealed class OutstandingListDto
    {
        public AssistType AssistType { get; init; }

        public string AssistTypeText { get; init; } = "";

        public Guid AssistItemId { get; init; }

        public string AssistItemCode { get; init; } = "";

        public string AssistItemName { get; init; } = "";

        public decimal TotalUnsettled { get; init; }

        public IReadOnlyList<OutstandingEntryDto> Entries { get; init; } = [];
    }

    /// <summary>核销单。</summary>
    public sealed class SettlementRecordDto
    {
        public Guid Id { get; init; }

        public AssistType AssistType { get; init; }

        public string AssistTypeText { get; init; } = "";

        public Guid AssistItemId { get; init; }

        public string AssistItemCode { get; init; } = "";

        public string AssistItemName { get; init; } = "";

        public DateOnly Date { get; init; }

        public string Memo { get; init; } = "";

        public decimal TotalAmount { get; init; }

        public IReadOnlyList<SettlementAllocationDto> Allocations { get; init; } = [];
    }

    /// <summary>核销单的分摊明细。</summary>
    public sealed class SettlementAllocationDto
    {
        public Guid Id { get; init; }

        public Guid VoucherEntryId { get; init; }

        public string VoucherLabel { get; init; } = "";

        public DateOnly Date { get; init; }

        public string Summary { get; init; } = "";

        public decimal Amount { get; init; }
    }

    /// <summary>保存核销单请求（新增）。</summary>
    public sealed class SaveSettlementRequest
    {
        public AssistType AssistType { get; init; }

        public Guid AssistItemId { get; init; }

        public DateOnly Date { get; init; }

        public string? Memo { get; init; }

        public IReadOnlyList<SaveSettlementAllocationRequest> Allocations { get; init; } = [];
    }

    /// <summary>保存核销单分摊明细。</summary>
    public sealed class SaveSettlementAllocationRequest
    {
        public Guid VoucherEntryId { get; init; }

        public decimal Amount { get; init; }
    }

    /// <summary>往来单位下拉项。</summary>
    public sealed class CounterpartyDto
    {
        public Guid Id { get; init; }

        public string Code { get; init; } = "";

        public string Name { get; init; } = "";

        /// <summary>该单位未核销余额合计（绝对值）。</summary>
        public decimal UnsettledAmount { get; init; }
    }

    /// <summary>核销业务中的可预期错误（校验、状态等），用于向用户返回友好提示。</summary>
    public sealed class SettlementException : Exception
    {
        public SettlementException(string message) : base(message)
        {
        }
    }
}
