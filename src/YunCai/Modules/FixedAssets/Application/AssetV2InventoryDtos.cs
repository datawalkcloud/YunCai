namespace YunCai.Modules.FixedAssets.Application
{
    /// <summary>创建盘点单：按期间 + 可选部门/地点筛选在账实物并冻结清单。</summary>
    public sealed record FaV2InventoryCreateRequest(
        string Title,
        int Period,
        string? DeptFilter = null,
        string? LocationFilter = null,
        string? Remark = null);

    public sealed record FaV2InventorySummaryDto(
        Guid Id,
        string Title,
        int Period,
        int Status,
        DateTime? FrozenAt,
        DateTime? ReviewedAt,
        DateTime? FinishedAt,
        int LineCount,
        int DifferenceCount,
        int PendingReviewCount,
        long Revision);

    public sealed record FaV2InventoryListDto(IReadOnlyList<FaV2InventorySummaryDto> Items, int Total);

    public sealed record FaV2InventoryLineDto(
        Guid Id,
        Guid? AssetId,
        string? Code,
        string Name,
        string? Model,
        string? Dept,
        string? Location,
        string BookStatusText,
        int Result,
        bool Processed,
        Guid? DocumentId,
        Guid? FrozenVersionId,
        string? ActualLocation,
        string? ActualOccupant,
        string? EvidenceRef,
        int? Decision,
        string? Note,
        long Revision);

    public sealed record FaV2InventoryDetailDto(
        Guid Id,
        string Title,
        int Period,
        string? DeptFilter,
        string? LocationFilter,
        string? Remark,
        int Status,
        DateTime? FrozenAt,
        DateTime? ReviewedAt,
        DateTime? FinishedAt,
        long Revision,
        IReadOnlyList<FaV2InventoryLineDto> Lines);

    /// <summary>登记盘盈候选行（账上无实物有，尚未定估值）。</summary>
    public sealed record FaV2InventoryGainLineRequest(
        string Name,
        string? Code = null,
        string? Model = null,
        string? Dept = null,
        string? Location = null,
        string? Note = null);

    /// <summary>录入实盘结果与实物信息。</summary>
    public sealed record FaV2InventoryRecordLineRequest(
        int? Result = null,
        string? Note = null,
        string? ActualLocation = null,
        string? ActualOccupant = null,
        string? EvidenceRef = null,
        long? ExpectedRevision = null);

    public sealed record FaV2InventoryReviewItem(Guid LineId, long ExpectedRevision, int Decision, string? Reason = null);

    public sealed record FaV2InventoryReviewRequest(IReadOnlyList<FaV2InventoryReviewItem> Items);

    /// <summary>
    /// 处理盘点差异行：<see cref="Handling"/> 取 confirm / transfer / gain / loss。
    /// 错位发调拨、盘亏生成处置单、盘盈补估值依据建卡并生成盘盈单。
    /// </summary>
    public sealed record FaV2InventoryResolveRequest(
        Guid LineId,
        string Handling,
        long ExpectedRevision,
        Guid? CounterAccountId = null,
        Guid? TargetDeptId = null,
        Guid? TargetProjectId = null,
        string? TargetLocation = null,
        string? TargetOccupant = null,
        Guid? CategoryId = null,
        string? Code = null,
        string? Name = null,
        DateOnly? StartDate = null,
        decimal? Cost = null,
        Guid? DebitAccountId = null,
        string? Reason = null);

    public sealed record FaV2InventoryResolveDto(
        Guid LineId,
        int Result,
        bool Processed,
        Guid? DocumentId,
        Guid? AssetId,
        string Message);
}
