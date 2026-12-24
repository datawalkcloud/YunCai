using Microsoft.EntityFrameworkCore;
using YunCai.Modules.Inights.Domain;
using YunCai.SharedKernel.Infrastructure.Data;

namespace YunCai.Modules.Inights.Infrastructure;

/// <summary>基于 AppDbContext 的跨租户只读聚合实现。仅取聚合结果、AsNoTracking；
/// 全部计数/分组/条件过滤下推到数据库端（FILTER / COUNT DISTINCT / GROUP BY），不拉明细行。</summary>
public sealed class InsightsRepository : IInsightsRepository
{
    private const int LocalOffsetHours = 8;
    private readonly AppDbContext _context;

    public InsightsRepository(AppDbContext context)
    {
        _context = context;
    }

    // 标量汇总用一条可移植的原始 SQL 一次带回：PostgreSQL 与 SQLite 都支持这些语法，
    // 既省去十几个相关子查询的 EF 表达式编译开销，也避免多次往返。
    private const string ScalarSummarySql = """
        SELECT
          CAST((SELECT COUNT(*) FROM users) AS integer) AS "TotalUsers",
          CAST((SELECT COUNT(*) FROM users WHERE created_at >= {0}) AS integer) AS "NewUsers",
          CAST((SELECT COUNT(*) FROM users WHERE is_active AND (last_login_at IS NULL OR last_login_at < {0})) AS integer) AS "SilentUsers",
          CAST((SELECT COUNT(*) FROM users WHERE NOT is_active) AS integer) AS "DisabledUsers",
          CAST((SELECT COUNT(*) FROM users WHERE created_at < {1}) AS integer) AS "UsersBeforeRange",
          CAST((SELECT COUNT(*) FROM account_sets) AS integer) AS "TotalTenants",
          CAST((SELECT COUNT(*) FROM account_sets WHERE created_at >= {0}) AS integer) AS "NewTenants",
          CAST((SELECT COUNT(*) FROM account_sets WHERE created_at < {1}) AS integer) AS "TenantsBeforeRange",
          CAST((SELECT COUNT(*) FROM account_set_members) AS integer) AS "TotalMembers",
          CAST((SELECT COUNT(DISTINCT user_id) FROM account_set_members WHERE is_owner AND user_id IS NOT NULL) AS integer) AS "CreatedTenantUsers",
          CAST((SELECT COUNT(DISTINCT m.user_id) FROM account_set_members m
                WHERE m.is_owner AND m.user_id IS NOT NULL
                  AND EXISTS (SELECT 1 FROM vouchers v WHERE v.account_set_id = m.account_set_id AND v.deleted_at IS NULL)) AS integer) AS "BookedVoucherUsers",
          CAST((SELECT COUNT(*) FROM tickets) AS integer) AS "TicketsTotal",
          CAST((SELECT COUNT(*) FROM tickets WHERE created_at >= {0}) AS integer) AS "TicketsInRange",
          CAST((SELECT COUNT(*) FROM tickets WHERE created_at >= {0} AND status = 0) AS integer) AS "TicketsPendingInRange",
          CAST((SELECT COUNT(DISTINCT account_set_id) FROM tax_tasks) AS integer) AS "TaxActiveTenants"
        """;

    public async Task<InsightsScalarRow?> GetScalarSummaryAsync(InsightsQueryWindow window, CancellationToken cancellationToken = default)
    {
        var rows = await _context.Database
            .SqlQueryRaw<InsightsScalarRow>(ScalarSummarySql, window.RangeSinceUtc, window.RangeStartLocalUtc)
            .ToListAsync(cancellationToken);
        return rows.FirstOrDefault();
    }

    public async Task<IReadOnlyList<RetentionDayRow>> GetRetentionAsync(DateTime rangeStartLocalUtc, CancellationToken cancellationToken = default)
        => await _context.Users.AsNoTracking()
            .Where(u => u.CreatedAt >= rangeStartLocalUtc)
            .Select(u => new
            {
                Day = u.CreatedAt.AddHours(LocalOffsetHours).Date,
                // 注册当日起连续 8 个东八区自然日（注册当天 + 之后 7 天）内是否有登录。
                Retained = _context.LoginLogs.Any(l =>
                    l.UserId == u.Id
                    && l.Time >= u.CreatedAt.AddHours(LocalOffsetHours).Date.AddHours(-LocalOffsetHours)
                    && l.Time < u.CreatedAt.AddHours(LocalOffsetHours).Date.AddDays(8).AddHours(-LocalOffsetHours)),
            })
            .GroupBy(x => x.Day)
            .Select(g => new RetentionDayRow(g.Key, g.Count(), g.Count(x => x.Retained)))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<LoginDayRow>> GetLoginDailyAsync(DateTime rangeStartLocalUtc, CancellationToken cancellationToken = default)
        => await _context.LoginLogs.AsNoTracking()
            .Where(l => l.Time >= rangeStartLocalUtc)
            .GroupBy(l => l.Time.AddHours(LocalOffsetHours).Date)
            .Select(g => new LoginDayRow(g.Key, g.Select(x => x.UserId).Distinct().Count()))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<HourCountRow>> GetLoginHourlyAsync(DateTime rangeStartLocalUtc, CancellationToken cancellationToken = default)
        => await _context.LoginLogs.AsNoTracking()
            .Where(l => l.Time >= rangeStartLocalUtc)
            .GroupBy(l => l.Time.AddHours(LocalOffsetHours).Hour)
            .Select(g => new HourCountRow(g.Key, g.Count()))
            .ToListAsync(cancellationToken);

    public async Task<LoginWindowRow?> GetLoginWindowsAsync(InsightsQueryWindow window, CancellationToken cancellationToken = default)
    {
        var rows = await _context.LoginLogs.AsNoTracking()
            .Where(l => l.Time >= window.ScanSinceUtc)
            .GroupBy(_ => 1)
            .Select(g => new LoginWindowRow(
                g.Where(l => l.UserId != "" && l.Time >= window.TodayStartLocalUtc)
                    .Select(l => l.UserId).Distinct().Count(),
                g.Where(l => l.UserId != "" && l.Time >= window.Active7SinceUtc)
                    .Select(l => l.UserId).Distinct().Count(),
                g.Where(l => l.UserId != "" && l.Time >= window.Active30SinceUtc)
                    .Select(l => l.UserId).Distinct().Count(),
                g.Where(l => l.UserId != "" && l.Time >= window.RangeStartLocalUtc)
                    .Select(l => l.UserId).Distinct().Count()))
            .ToListAsync(cancellationToken);

        return rows.FirstOrDefault();
    }

    public async Task<IReadOnlyList<DayCountRow>> GetOperationDailyAsync(DateTime rangeStartLocalUtc, CancellationToken cancellationToken = default)
        => await _context.OperationLogs.AsNoTracking()
            .Where(o => o.Time >= rangeStartLocalUtc)
            .GroupBy(o => o.Time.AddHours(LocalOffsetHours).Date)
            .Select(g => new DayCountRow(g.Key, g.Count()))
            .ToListAsync(cancellationToken);

    // 模块热度与活跃账套榜同样用可移植原始 SQL：聚合 + 排序 + TopN 一次完成，避免复杂分组表达式的 EF 编译开销。
    private const string ModuleUsageSql = """
        SELECT
          CASE WHEN TRIM(o.module) = '' THEN '未归类' ELSE TRIM(o.module) END AS "Module",
          CAST(COUNT(*) AS integer) AS "Operations",
          CAST(COUNT(DISTINCT CASE WHEN o.user_id <> '' THEN o.user_id END) AS integer) AS "Users"
        FROM operation_logs o
        WHERE o.time >= {0}
        GROUP BY CASE WHEN TRIM(o.module) = '' THEN '未归类' ELSE TRIM(o.module) END
        ORDER BY COUNT(*) DESC
        LIMIT {1}
        """;

    public async Task<IReadOnlyList<ModuleUsageRow>> GetModuleUsageAsync(DateTime rangeStartLocalUtc, int take, CancellationToken cancellationToken = default)
        => await _context.Database
            .SqlQueryRaw<ModuleUsageRow>(ModuleUsageSql, rangeStartLocalUtc, take)
            .ToListAsync(cancellationToken);

    private const string TopTenantsSql = """
        SELECT
          o.account_set_id AS "AccountSetId",
          COALESCE((SELECT a.name FROM account_sets a WHERE a.id = o.account_set_id LIMIT 1), '已删除账套') AS "Name",
          CAST(COUNT(*) AS integer) AS "Operations",
          CAST((SELECT COUNT(*) FROM account_set_members m WHERE m.account_set_id = o.account_set_id) AS integer) AS "Members"
        FROM operation_logs o
        WHERE o.time >= {0}
        GROUP BY o.account_set_id
        ORDER BY COUNT(*) DESC
        LIMIT {1}
        """;

    public async Task<IReadOnlyList<TenantRankRow>> GetTopTenantsAsync(DateTime rangeStartLocalUtc, int take, CancellationToken cancellationToken = default)
        => await _context.Database
            .SqlQueryRaw<TenantRankRow>(TopTenantsSql, rangeStartLocalUtc, take)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<DayCountRow>> GetTenantDailyAsync(DateTime rangeStartLocalUtc, CancellationToken cancellationToken = default)
        => await _context.AccountSets.AsNoTracking()
            .Where(a => a.CreatedAt >= rangeStartLocalUtc)
            .GroupBy(a => a.CreatedAt.AddHours(LocalOffsetHours).Date)
            .Select(g => new DayCountRow(g.Key, g.Count()))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<CompositionRow>> GetCompositionAsync(CancellationToken cancellationToken = default)
        => await _context.AccountSets.AsNoTracking()
            .GroupBy(a => new { a.Standard, a.TaxpayerType })
            .Select(g => new CompositionRow((int)g.Key.Standard, (int)g.Key.TaxpayerType, g.Count()))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<RegionCountRow>> GetRegionsAsync(int take, CancellationToken cancellationToken = default)
        => await _context.AccountSets.AsNoTracking()
            .Where(a => a.TaxRegion != null && a.TaxRegion.Trim() != "")
            .GroupBy(a => a.TaxRegion!.Trim())
            .Select(g => new { Region = g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count)
            .Take(take)
            .Select(x => new RegionCountRow(x.Region, x.Count))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ClosedPeriodCountRow>> GetClosedPeriodCountsAsync(CancellationToken cancellationToken = default)
        => await _context.AccountSets.AsNoTracking()
            .GroupBy(a => a.ClosedPeriod)
            .Select(g => new ClosedPeriodCountRow(g.Key, g.Count()))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<VoucherDayCountRow>> GetVoucherDailyCountsAsync(DateOnly sinceDate, CancellationToken cancellationToken = default)
        => await _context.Vouchers.AsNoTracking()
            .Where(v => v.DeletedAt == null && v.Date >= sinceDate)
            .GroupBy(v => v.Date)
            .Select(g => new VoucherDayCountRow(g.Key, g.Count()))
            .ToListAsync(cancellationToken);
}
