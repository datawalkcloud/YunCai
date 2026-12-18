namespace YunCai.Modules.Inights.Domain
{
    /// <summary>平台运营报表的只读仓储：跨租户聚合，不做账套隔离。</summary>
    public interface IInsightsRepository
    {
        /// <summary>全部登录账号的报表投影。</summary>
        Task<IReadOnlyList<UserRow>> GetUsersAsync(CancellationToken cancellationToken = default);

        /// <summary>全部账套的报表投影。</summary>
        Task<IReadOnlyList<TenantRow>> GetAccountSetsAsync(CancellationToken cancellationToken = default);

        /// <summary>指定时刻（UTC）之后的操作日志投影；时间正序无关，服务层自行分桶。</summary>
        Task<IReadOnlyList<OperationRow>> GetOperationsAsync(DateTime sinceUtc, CancellationToken cancellationToken = default);

        /// <summary>指定时刻（UTC）之后的登录审计事件投影（严格登录口径）。</summary>
        Task<IReadOnlyList<LoginLogRow>> GetLoginLogsAsync(DateTime sinceUtc, CancellationToken cancellationToken = default);

        /// <summary>各账套成员数（用于活跃账套排行展示规模，成员总数即其求和）。</summary>
        Task<IReadOnlyList<TenantMemberCountRow>> GetTenantMemberCountsAsync(CancellationToken cancellationToken = default);

        /// <summary>指定业务日期（含）之后、未删除凭证的「日期→录入量」聚合，用于每日趋势。数据库端分组，不拉明细。</summary>
        Task<IReadOnlyList<VoucherDayCountRow>> GetVoucherDailyCountsAsync(DateOnly sinceDate, CancellationToken cancellationToken = default);

        /// <summary>已绑定登录账号的账套创建者（owner）去重数，用于激活漏斗「已建账」。</summary>
        Task<int> GetOwnerUserCountAsync(CancellationToken cancellationToken = default);

        /// <summary>其名下账套已录入过凭证的 owner 去重数，用于激活漏斗「已录凭证」。数据库端半连接计数。</summary>
        Task<int> GetBookedVoucherOwnerCountAsync(CancellationToken cancellationToken = default);

        /// <summary>指定时刻（UTC）之后创建的工单投影，用于客服负载。</summary>
        Task<IReadOnlyList<TicketRow>> GetTicketsAsync(DateTime sinceUtc, CancellationToken cancellationToken = default);

        /// <summary>工单总数（含各状态）。</summary>
        Task<int> GetTicketCountAsync(CancellationToken cancellationToken = default);

        /// <summary>用过税局助手（存在任务留痕）的账套去重数。数据库端 DISTINCT 计数，不拉列表。</summary>
        Task<int> GetTaxActiveTenantCountAsync(CancellationToken cancellationToken = default);
    }
}
