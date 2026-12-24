namespace YunCai.Modules.Inights.Domain
{
    /// <summary>平台运营报表的只读仓储：跨租户聚合，不做账套隔离。
    /// 所有计数与分组均在数据库端完成，只回传小结果集，避免运营看板跨网拉取明细行。</summary>
    public interface IInsightsRepository
    {
        /// <summary>全平台标量汇总（用户 / 账套 / 成员 / 漏斗 / 工单 / 税局渗透），一次查询返回一行。</summary>
        Task<InsightsScalarRow?> GetScalarSummaryAsync(InsightsQueryWindow window, CancellationToken cancellationToken = default);

        /// <summary>所选范围内每日注册 cohort 与 7 日内留存人数（数据库端按 cohort 关联登录审计）。</summary>
        Task<IReadOnlyList<RetentionDayRow>> GetRetentionAsync(DateTime rangeStartLocalUtc, CancellationToken cancellationToken = default);

        /// <summary>所选范围内每日去重登录用户数与登录次数。</summary>
        Task<IReadOnlyList<LoginDayRow>> GetLoginDailyAsync(DateTime rangeStartLocalUtc, CancellationToken cancellationToken = default);

        /// <summary>所选范围内按东八区小时统计的登录事件数。</summary>
        Task<IReadOnlyList<HourCountRow>> GetLoginHourlyAsync(DateTime rangeStartLocalUtc, CancellationToken cancellationToken = default);

        /// <summary>固定窗口（今日 / 7 天 / 30 天）与所选范围内的去重活跃用户数。</summary>
        Task<LoginWindowRow?> GetLoginWindowsAsync(InsightsQueryWindow window, CancellationToken cancellationToken = default);

        /// <summary>所选范围内每日操作日志条数。</summary>
        Task<IReadOnlyList<DayCountRow>> GetOperationDailyAsync(DateTime rangeStartLocalUtc, CancellationToken cancellationToken = default);

        /// <summary>所选范围内功能模块热度前 N（操作次数倒序）。</summary>
        Task<IReadOnlyList<ModuleUsageRow>> GetModuleUsageAsync(DateTime rangeStartLocalUtc, int take, CancellationToken cancellationToken = default);

        /// <summary>所选范围内活跃账套前 N（含账套名与成员数，操作次数倒序）。</summary>
        Task<IReadOnlyList<TenantRankRow>> GetTopTenantsAsync(DateTime rangeStartLocalUtc, int take, CancellationToken cancellationToken = default);

        /// <summary>所选范围内每日新增账套数。</summary>
        Task<IReadOnlyList<DayCountRow>> GetTenantDailyAsync(DateTime rangeStartLocalUtc, CancellationToken cancellationToken = default);

        /// <summary>全部账套按准则 × 纳税人类型的交叉计数。</summary>
        Task<IReadOnlyList<CompositionRow>> GetCompositionAsync(CancellationToken cancellationToken = default);

        /// <summary>全部账套按地域分布前 N（已去空白，数量倒序）。</summary>
        Task<IReadOnlyList<RegionCountRow>> GetRegionsAsync(int take, CancellationToken cancellationToken = default);

        /// <summary>全部账套按当前结账期间的分布。</summary>
        Task<IReadOnlyList<ClosedPeriodCountRow>> GetClosedPeriodCountsAsync(CancellationToken cancellationToken = default);

        /// <summary>指定业务日期（含）之后、未删除凭证的「日期→录入量」聚合。</summary>
        Task<IReadOnlyList<VoucherDayCountRow>> GetVoucherDailyCountsAsync(DateOnly sinceDate, CancellationToken cancellationToken = default);
    }
}
