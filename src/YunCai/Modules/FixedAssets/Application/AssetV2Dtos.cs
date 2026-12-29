namespace YunCai.Modules.FixedAssets.Application
{
    /// <summary>资产 v2 可预期业务异常，映射到 Problem Details 的 code / period / rowErrors / blockingIds。</summary>
    public sealed class FaV2Exception : Exception
    {
        public FaV2Exception(string message, string code = "ASSET_V2_ERROR", int status = 400,
            int? period = null, IReadOnlyList<FaV2RowError>? rowErrors = null, IReadOnlyList<string>? blockingIds = null)
            : base(message)
        {
            Code = code;
            Status = status;
            Period = period;
            RowErrors = rowErrors ?? [];
            BlockingIds = blockingIds ?? [];
        }

        public string Code { get; }
        public int Status { get; }
        public int? Period { get; }
        public IReadOnlyList<FaV2RowError> RowErrors { get; }
        public IReadOnlyList<string> BlockingIds { get; }
    }

    public sealed record FaV2RowError(int Row, string Column, string Message, string? RawValue = null);

    public sealed record FaV2CommandReceipt(string Operation, Guid ResourceId, string ResultJson);

    public sealed record FaV2WorkbenchDto(
        int Period,
        bool ModuleEnabled,
        bool OpeningConfirmed,
        int OpeningStartPeriod,
        int PendingDocumentCount,
        int MissingWorkloadCount,
        int ToCalculateCount,
        decimal ToPostAmount,
        int UnreconciledCount,
        DateTime? LastCalculatedAt,
        string NextAction);

    // —— 期初 ——

    /// <summary>资产 V2 期初卡片输入。<paramref name="ResidualRate"/> 为净残值率，百分数 0–100（原值 10000 元时 5 表示残值 500 元）；空为取类别默认。
    /// <paramref name="Model"/>、<paramref name="AcquisitionMethod"/>、<paramref name="VendorAssistItemId"/>、<paramref name="Remark"/>
    /// 与日常新增卡片的购置信息保持一致（规格型号 / 增加方式 / 供应商 / 备注），均为可选。</summary>
    public sealed record FaV2OpeningCardInput(
        string Code,
        string Name,
        Guid CategoryId,
        DateOnly StartDate,
        decimal OriginValue,
        decimal Accumulated,
        decimal Impairment = 0m,
        decimal? YtdCharge = null,
        int UsedMonths = 0,
        decimal UsedQty = 0m,
        int? TotalMonths = null,
        decimal? ResidualRate = null,
        int Method = 1,
        Guid? DebitAccountId = null,
        Guid? DeptId = null,
        Guid? ProjectId = null,
        string? Location = null,
        string? Manager = null,
        string? Occupant = null,
        string? SourceRef = null,
        int ExcelRow = 0,
        decimal? TotalQty = null,
        IReadOnlyList<FaV2OpeningAllocationInput>? Allocations = null,
        string? Model = null,
        int? AcquisitionMethod = null,
        Guid? VendorAssistItemId = null,
        string? Remark = null);

    public sealed record FaV2OpeningAllocationInput(
        Guid DebitAccountId, decimal Percent, Guid? DeptId = null, Guid? ProjectId = null);

    public sealed record FaV2AccountMapping(Guid AccountId, int Role, string? AssistKey = null);

    public sealed record FaV2OpeningPreviewRequest(int? StartPeriod = null, IReadOnlyList<FaV2AccountMapping>? Mappings = null);

    public sealed record FaV2BalanceLineDto(
        Guid AccountId,
        int Role,
        int Scope,
        string AssistKey,
        string AssistLabels,
        decimal GlAmount,
        decimal CardAmount,
        decimal Difference,
        string AccountLabel,
        int? ProposalAction = null,
        decimal? TargetAmount = null);

    public sealed record FaV2OpeningPreviewDto(
        Guid? BatchId,
        long Revision,
        int StartPeriod,
        int AsOf,
        DateOnly AsOfDate,
        bool CanWriteGl,
        string SourceToken,
        IReadOnlyList<FaV2BalanceLineDto> Lines,
        int CardCount,
        decimal CardCostTotal,
        decimal CardAccumTotal,
        decimal CardImpairTotal,
        IReadOnlyList<FaV2RowError> Anomalies,
        IReadOnlyList<FaV2OpeningCardInput>? Cards = null,
        bool Confirmed = false,
        int AccountSetStartPeriod = 0);

    public sealed record FaV2SaveOpeningDraftRequest(
        int StartPeriod,
        long? ExpectedRevision,
        string? SourceToken,
        IReadOnlyList<FaV2AccountMapping> Mappings,
        IReadOnlyList<FaV2OpeningCardInput> Cards,
        bool NoAssets = false);

    public sealed record FaV2OpeningDraftDto(Guid BatchId, long Revision, int CardCount, string? SourceToken);

    public sealed record FaV2ImportPreviewRequest(
        Guid? BatchId,
        long? ExpectedRevision,
        int StartPeriod,
        IReadOnlyList<FaV2OpeningCardInput> Rows);

    public sealed record FaV2ImportRowResultDto(
        int Row,
        string Code,
        string Action,
        string Message,
        IReadOnlyList<FaV2RowError> Errors);

    public sealed record FaV2ImportPreviewDto(
        IReadOnlyList<FaV2ImportRowResultDto> Rows,
        int Added,
        int Unchanged,
        int Conflicted,
        int Incomplete,
        IReadOnlyList<FaV2RowError> Errors,
        IReadOnlyList<FaV2OpeningCardInput>? Cards = null);

    public sealed record FaV2OpeningValidateRequest(Guid BatchId, long Revision, string SourceToken);

    public sealed record FaV2OpeningValidateDto(
        bool Ready,
        decimal DifferenceTotal,
        bool TrialBalanced,
        decimal TrialDebit,
        decimal TrialCredit,
        decimal FirstMonthCharge,
        IReadOnlyList<FaV2BalanceLineDto> Lines,
        IReadOnlyList<FaV2RowError> RowErrors);

    public sealed record FaV2GlProposalDto(
        Guid AccountId,
        string AccountLabel,
        string AssistKey,
        string AssistLabels,
        decimal CurrentAmount,
        decimal TargetAmount,
        string Action);

    public sealed record FaV2GlPreviewDto(
        Guid BatchId,
        long Revision,
        decimal TrialDebit,
        decimal TrialCredit,
        decimal TrialDifference,
        string ProposalToken,
        IReadOnlyList<FaV2GlProposalDto> Proposals);

    public sealed record FaV2GlApplyRequest(Guid BatchId, long Revision, string ProposalToken, IReadOnlyList<Guid> ConfirmedAccountIds);

    public sealed record FaV2GlApplyDto(
        Guid BatchId,
        long Revision,
        int WrittenCount,
        int SkippedCount,
        IReadOnlyList<string> Applied,
        decimal TrialDebit,
        decimal TrialCredit);

    public sealed record FaV2OpeningActivateRequest(Guid BatchId, long Revision, string SourceToken, bool NoAssets = false);

    public sealed record FaV2OpeningActivateDto(Guid BatchId, int StartPeriod, int CardCount, decimal CostTotal, decimal AccumTotal, decimal ImpairTotal);

    public sealed record FaV2OpeningReopenRequest(Guid BatchId, long Revision, string Reason);
}
