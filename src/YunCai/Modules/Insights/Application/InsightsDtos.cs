namespace YunCai.Modules.Inights.Application
{
    /// <summary>管理后台运营报表总览（一次请求返回看板全部区块，时间均为东八区自然日）。</summary>
    public sealed record InsightsOverviewDto(
        int RangeDays,
        DateTime GeneratedAt,
        InsightsSummaryDto Summary,
        InsightsFunnelDto ActivationFunnel,
        InsightsSupportDto Support,
        InsightsTaxUsageDto TaxUsage,
        InsightsClosingHealthDto ClosingHealth,
        InsightsCompositionDto Composition,
        IReadOnlyList<InsightsGrowthPointDto> UserGrowth,
        IReadOnlyList<InsightsGrowthPointDto> TenantGrowth,
        IReadOnlyList<InsightsActivityPointDto> UserActivity,
        IReadOnlyList<InsightsVoucherPointDto> VoucherVolume,
        IReadOnlyList<InsightsRetentionPointDto> Retention,
        IReadOnlyList<InsightsNameValueDto> ActivityByHour,
        IReadOnlyList<InsightsFeatureUsageDto> FeatureUsage,
        IReadOnlyList<InsightsTenantRankDto> TopTenants);

    /// <summary>顶部 KPI 卡片指标。</summary>
    public sealed record InsightsSummaryDto(
        // 用户
        int TotalUsers,
        int NewUsers,
        int ActiveUsers,
        int SilentUsers,
        int DisabledUsers,
        // 固定窗口的活跃（与所选范围无关）
        int ActiveToday,
        int Active7Days,
        int Active30Days,
        // 粘性：今日活跃 / 30 天活跃
        decimal StickinessDauMau,
        // 账套 / 成员
        int TotalTenants,
        int NewTenants,
        int TotalMembers,
        decimal AvgMembersPerTenant);

    /// <summary>激活漏斗：注册 → 建账 → 记账。</summary>
    public sealed record InsightsFunnelDto(
        int Registered,
        int CreatedTenant,
        int BookedVoucher,
        decimal TenantRate,
        decimal BookedRate);

    /// <summary>客服工单负载。</summary>
    public sealed record InsightsSupportDto(int NewInRange, int Pending, int Total);

    /// <summary>税局助手渗透。</summary>
    public sealed record InsightsTaxUsageDto(int ActiveTenants, decimal Rate);

    /// <summary>账套结账进度健康度分桶。</summary>
    public sealed record InsightsClosingHealthDto(int OnTrack, int Behind1To3, int BehindOver3, int NeverClosed);

    /// <summary>客户结构分布（准则 / 纳税人 / 地域）。</summary>
    public sealed record InsightsCompositionDto(
        IReadOnlyList<InsightsNameValueDto> Standards,
        IReadOnlyList<InsightsNameValueDto> TaxpayerTypes,
        IReadOnlyList<InsightsNameValueDto> Regions);

    /// <summary>通用「名称-数值」点，用于分布类图表。</summary>
    public sealed record InsightsNameValueDto(string Name, int Value);

    /// <summary>增长序列的单日点：当天新增 + 截至当天累计。</summary>
    public sealed record InsightsGrowthPointDto(DateOnly Day, int New, int Total);

    /// <summary>活跃序列的单日点：当日去重活跃用户 + 当日操作次数。</summary>
    public sealed record InsightsActivityPointDto(DateOnly Day, int ActiveUsers, int Operations);

    /// <summary>每日凭证录入量点。</summary>
    public sealed record InsightsVoucherPointDto(DateOnly Day, int Count);

    /// <summary>注册当日 cohort 的 7 日留存点（留存=注册后 7 天内有操作日志）。</summary>
    public sealed record InsightsRetentionPointDto(DateOnly Day, int Registered, int Retained, decimal Rate);

    /// <summary>功能模块使用热度。</summary>
    public sealed record InsightsFeatureUsageDto(string Module, int Operations, int Users);

    /// <summary>活跃账套排行。</summary>
    public sealed record InsightsTenantRankDto(Guid Id, string Name, int Operations, int Members);
}
