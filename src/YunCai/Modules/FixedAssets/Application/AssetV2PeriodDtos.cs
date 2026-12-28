namespace YunCai.Modules.FixedAssets.Application
{
    public sealed record FaV2PeriodPreviewLineDto(
        Guid AssetId,
        string Code,
        string Name,
        Guid PolicyVersionId,
        decimal OpeningCost,
        decimal OpeningAccum,
        decimal OpeningImpair,
        decimal CostChange,
        decimal AccumChange,
        decimal ImpairChange,
        decimal OutCost,
        decimal Charge,
        decimal ClosingCost,
        decimal ClosingAccum,
        decimal ClosingImpair,
        int? ZeroReason,
        string Formula,
        IReadOnlyList<FaV2ExpenseLineDto> Expenses)
    {
        internal int UsedMonths { get; init; }
        internal decimal UsedQty { get; init; }
    }

    public sealed record FaV2ExpenseLineDto(Guid AllocationId, Guid DebitAccountId, Guid? DeptId, Guid? ProjectId, decimal Amount);

    public sealed record FaV2PeriodPreviewDto(
        int Period,
        long InputRevision,
        int ExpectedCount,
        int ZeroCount,
        decimal TotalCharge,
        IReadOnlyList<FaV2PeriodPreviewLineDto> Lines,
        IReadOnlyList<FaV2WorkloadResultItem> Workloads,
        IReadOnlyList<FaV2RowError> BlockingErrors);

    public sealed record FaV2PeriodConfirmRequest(int Period, long InputRevision);

    public sealed record FaV2WorkloadItemInput(Guid AssetId, decimal? Quantity, string? Unit = null);

    public sealed record FaV2SaveWorkloadsRequest(
        int Period,
        IReadOnlyList<FaV2WorkloadItemInput> Items,
        long? InputRevision = null);

    public sealed record FaV2WorkloadResultItem(Guid AssetId, decimal? Quantity, string? Unit, bool Missing, string? Label = null);

    public sealed record FaV2WorkloadsDto(
        int Period,
        long InputRevision,
        IReadOnlyList<FaV2WorkloadResultItem> Items,
        IReadOnlyList<Guid> MissingAssetIds);

    public sealed record FaV2PeriodConfirmDto(Guid RunId, int Period, int ExpectedCount, int ZeroCount, decimal TotalCharge);

    public sealed record FaV2PeriodUndoRequest(int Period, Guid RunId, string Reason);

    public sealed record FaV2PeriodSealRequest(int Period, string? Reason = null);

    public sealed record FaV2DocumentLineInput(
        Guid AssetId,
        int? ExpectedSeq = null,
        decimal CostDelta = 0m,
        decimal AccumDelta = 0m,
        decimal ProceedsExTax = 0m,
        decimal OutputTax = 0m,
        decimal Fee = 0m,
        decimal InputTax = 0m,
        Guid? CounterAccountId = null,
        Guid? TargetCategoryId = null,
        Guid? TargetDeptId = null,
        Guid? TargetProjectId = null,
        string? AfterJson = null,
        decimal ImpairDelta = 0m);

    public sealed record FaV2CreateDocumentRequest(
        int Kind,
        string Way,
        DateOnly DocDate,
        int Period,
        string Reason,
        IReadOnlyList<FaV2DocumentLineInput> Lines,
        string? ExternalRef = null,
        Guid? ReversesId = null);

    public sealed record FaV2DocumentDto(Guid Id, string DocNo, int Kind, int Status, int Period, int LineCount, decimal ImpactAmount);

    public sealed record FaV2PostingPreviewDto(
        int Period,
        IReadOnlyList<FaV2PostingSourceDto> Sources,
        decimal TotalDebit,
        decimal TotalCredit,
        IReadOnlyList<FaV2RowError> BlockingErrors);

    public sealed record FaV2PostingSourceDto(
        Guid MovementId,
        Guid AssetId,
        int Kind,
        Guid AccountId,
        int Side,
        decimal Amount,
        string Summary)
    {
        internal Guid? DeptId { get; init; }
        internal Guid? ProjectId { get; init; }
    }

    public sealed record FaV2GeneratePostingRequest(int Period, string Word, DateOnly Date, string? Summary = null);

    public sealed record FaV2GeneratePostingDto(Guid PostingId, Guid VoucherId, string VoucherRef, int SourceCount, decimal TotalAmount);

    public sealed record FaV2ReconciliationDto(
        int Period,
        decimal OpeningCost,
        decimal CostChange,
        decimal Depreciation,
        decimal OutCost,
        decimal ClosingCost,
        decimal ClosingAccum,
        decimal ClosingImpair,
        int ExpectedCardCount,
        int ActualCardCount,
        int MissingSourceCount,
        decimal UnpostedAmount,
        IReadOnlyList<FaV2RowError> Differences);

    public sealed record FaV2CardDto(
        Guid Id,
        string Code,
        string Name,
        Guid CategoryId,
        int Attr,
        string? Dept,
        string? Location,
        string? Manager,
        string? Occupant,
        DateOnly StartDate,
        decimal OriginValue,
        decimal AccumulatedDepreciation,
        decimal Impairment,
        int Status,
        int PhysicalState,
        bool PendingDisposal,
        long Revision,
        Guid? VersionId,
        int? VersionSeq,
        int? Method,
        int? Months,
        decimal? ResidualRate,
        decimal? BaseAmount,
        bool? Paused);

    public sealed record FaV2CardListDto(
        IReadOnlyList<FaV2CardDto> Items,
        int Total,
        int Page,
        int PageSize);

    public sealed record FaV2PeriodStateDto(
        int Period,
        int State,
        long InputRevision,
        DateTime? SealedAt,
        int RunCount,
        Guid? ActiveRunId);
}
