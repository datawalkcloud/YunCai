using YunCai.Modules.FixedAssets.Domain;

namespace YunCai.Modules.FixedAssets.Application
{
    /// <summary>
    /// 资产 V2 日常新增（购入建卡）请求。JSON 采用 camelCase 属性契约（框架默认命名策略），
    /// C# 侧沿用 PascalCase 记录属性。新资产不接收任何历史折旧字段，初始累计与减值恒为 0。
    /// </summary>
    /// <param name="Code">资产编号；可空，留空时按类别序号自动生成。</param>
    /// <param name="CategoryId">资产类别，决定默认折旧政策与资产科目。</param>
    /// <param name="Name">资产名称。</param>
    /// <param name="MethodOverride">卡片级折旧方法覆盖；null 取类别默认。</param>
    /// <param name="MonthsOverride">卡片级折旧月数覆盖；null 取类别默认。</param>
    /// <param name="ResidualRateOverride">卡片级净残值率覆盖（百分比 0-100）；null 取类别默认。</param>
    /// <param name="TotalWorkload">预计总工作量，工作量法必填。</param>
    /// <param name="AcquisitionMethod">取得方式，默认 1（外购）；供并行任务的 SetAcquisitionDetails 记录。</param>
    /// <param name="CounterAccountId">对方科目（购置结算科目），必填，制证时作为成对分录的对方。</param>
    /// <param name="CostAccountId">资产原值科目，可空默认取类别科目；须在启用且末级、余额方向为借方。</param>
    /// <param name="AccumAccountId">累计折旧（摊销）科目，可空默认取最近确认期初映射；须为末级、方向贷方。</param>
    /// <param name="ExpenseAccountId">折旧费用科目，当 Allocations 为空时必选；否则由分摊行决定。</param>
    /// <param name="Allocations">折旧费用分摊行，复用期初分摊契约；提供时合计须为 100。</param>
    /// <param name="ChargeInCurrentPeriod">录入当期是否折旧（摊销）：true 于开始使用当月即计提；false 次月起提；
    /// null 按资产属性取默认（固定资产次月、无形资产与长期待摊费用当期）。</param>
    public sealed record FaV2AcquireAssetRequest(
        Guid CategoryId,
        string Name,
        DateOnly StartDate,
        decimal OriginValue,
        Guid CounterAccountId,
        string? Code = null,
        string? Model = null,
        string? Dept = null,
        string? Location = null,
        string? Manager = null,
        string? Occupant = null,
        int? MethodOverride = null,
        int? MonthsOverride = null,
        decimal? ResidualRateOverride = null,
        decimal? TotalWorkload = null,
        Guid? DeptAssistItemId = null,
        Guid? ProjectAssistItemId = null,
        int? AcquisitionMethod = 1,
        Guid? VendorAssistItemId = null,
        string? Remark = null,
        Guid? CostAccountId = null,
        Guid? AccumAccountId = null,
        Guid? ExpenseAccountId = null,
        IReadOnlyList<FaV2OpeningAllocationInput>? Allocations = null,
        Guid? DisposalAccountId = null,
        bool? ChargeInCurrentPeriod = null);

    /// <summary>日常新增建卡成功回执：新卡片、关联购入单据与最终生效的资产编号。</summary>
    public sealed record FaV2AcquiredAssetDto(Guid AssetId, Guid DocumentId, string Code);
}
