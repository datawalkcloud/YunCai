namespace YunCai.Modules.FixedAssets.Application
{
    /// <summary>
    /// 资产报表下钻结果。不同 <see cref="Kind"/> 填充对应字段：
    /// summary（卡片汇总）、depreciation（逐期逐卡明细）、dep-summary（按费用科目汇总）、
    /// change-ledger（变动单据流水）、check（逐期核对）。
    /// </summary>
    public sealed record FaV2ReportRowDto(
        Guid? AssetId,
        int? Period,
        Guid? AccountId,
        Guid? DocumentId,
        string Label,
        decimal OpeningCost,
        decimal CostChange,
        decimal Depreciation,
        decimal OutCost,
        decimal ClosingCost,
        decimal ClosingAccum,
        decimal ClosingImpair,
        decimal Amount);

    public sealed record FaV2ReportDto(
        string Kind,
        int FromPeriod,
        int ToPeriod,
        IReadOnlyList<FaV2ReportRowDto> Rows,
        decimal TotalAmount,
        int RowCount);
}
