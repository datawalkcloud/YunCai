namespace YunCai.Modules.Inights.Domain
{
    /// <summary>运营看板一次请求共用的时间窗口（由应用层按东八区自然日口径算好后传入，仓储只做聚合）。</summary>
    public sealed record InsightsQueryWindow(
        DateTime ScanSinceUtc,
        DateTime RangeSinceUtc,
        DateTime RangeStartLocalUtc,
        DateTime TodayStartLocalUtc,
        DateTime Active7SinceUtc,
        DateTime Active30SinceUtc);

    /// <summary>全平台标量汇总（一行）：用户 / 账套 / 成员 / 激活漏斗 / 工单 / 税局渗透。</summary>
    public sealed record InsightsScalarRow(
        int TotalUsers,
        int NewUsers,
        int SilentUsers,
        int DisabledUsers,
        int UsersBeforeRange,
        int TotalTenants,
        int NewTenants,
        int TenantsBeforeRange,
        int TotalMembers,
        int CreatedTenantUsers,
        int BookedVoucherUsers,
        int TicketsTotal,
        int TicketsInRange,
        int TicketsPendingInRange,
        int TaxActiveTenants);

    /// <summary>注册当日 cohort 的留存投影：当日注册人数与注册后 7 天内登录过的人数。</summary>
    public sealed record RetentionDayRow(DateTime Day, int Registered, int Retained);

    /// <summary>登录审计按东八区自然日聚合：去重登录用户数与登录事件数。</summary>
    public sealed record LoginDayRow(DateTime Day, int ActiveUsers);

    /// <summary>登录审计按东八区小时聚合的事件数（0–23）。</summary>
    public sealed record HourCountRow(int Hour, int Count);

    /// <summary>固定滚动窗口与所选范围内的去重活跃用户数。</summary>
    public sealed record LoginWindowRow(int ActiveToday, int Active7Days, int Active30Days, int ActiveInRange);

    /// <summary>按日计数投影（操作日志日量、账套日新增等）。</summary>
    public sealed record DayCountRow(DateTime Day, int Count);

    /// <summary>功能模块热度：模块名、操作次数、去重操作人数。</summary>
    public sealed record ModuleUsageRow(string Module, int Operations, int Users);

    /// <summary>活跃账套排行投影（名称与成员数在数据库端一并取出）。</summary>
    public sealed record TenantRankRow(Guid AccountSetId, string Name, int Operations, int Members);

    /// <summary>客户结构：准则 × 纳税人类型的交叉计数，服务层汇总成两个边际分布。</summary>
    public sealed record CompositionRow(int Standard, int TaxpayerType, int Count);

    /// <summary>地域分布计数（已按数量倒序取前 N）。</summary>
    public sealed record RegionCountRow(string Region, int Count);

    /// <summary>账套结账期间分布（按 closed_period 分组，聚合在数据库端完成）。</summary>
    public sealed record ClosedPeriodCountRow(int ClosedPeriod, int Count);

    /// <summary>单日未删除凭证计数投影（在数据库端 GROUP BY 业务日期，避免整表拉取）。</summary>
    public sealed record VoucherDayCountRow(DateOnly Date, int Count);
}
