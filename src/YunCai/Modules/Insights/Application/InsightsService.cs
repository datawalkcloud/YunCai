using YunCai.Modules.Inights.Domain;

namespace YunCai.Modules.Inights.Application
{
    /// <summary>
    /// 平台运营报表应用服务：跨租户聚合「用户增长 / 活跃度 / 留存 / 激活漏斗 / 账套增长与结账健康度 /
    /// 客户结构 / 功能热度 / 工单负载 / 税局渗透」。时间口径统一为东八区自然日（库内 UTC，展示按 +08:00 分桶）。
    /// 不做结果缓存：所有计数与分组在数据库端聚合，单次请求只回传小结果集，实时刷新也在目标延迟内。
    /// </summary>
    public sealed class InsightsService
    {
        private const int LocalOffsetHours = 8;
        private static readonly int[] AllowedRanges = [7, 30, 90];
        private const int MaxFeatureUsage = 12;
        private const int MaxTopTenants = 10;
        private const int MaxRegions = 8;

        private static readonly Dictionary<int, string> StandardLabels = new()
        {
            [1] = "企业会计准则",
            [2] = "小企业会计准则",
            [3] = "民间非营利制度",
            [4] = "新准则(2006)",
            [5] = "企业会计准则(现行)",
            [6] = "民间非营利制度(2024)",
        };
        private static readonly Dictionary<int, string> TaxpayerLabels = new()
        {
            [1] = "一般纳税人",
            [2] = "小规模纳税人",
        };

        private readonly IInsightsRepository _repo;

        public InsightsService(IInsightsRepository repo)
        {
            _repo = repo;
        }

        /// <summary>运营看板总览。<paramref name="rangeDays"/> 仅接受 7 / 30 / 90 天，其余回落到 7 天。</summary>
        public Task<InsightsOverviewDto> GetOverviewAsync(int rangeDays, CancellationToken cancellationToken = default)
        {
            var range = AllowedRanges.Contains(rangeDays) ? rangeDays : 7;
            return ComputeOverviewAsync(range, cancellationToken);
        }

        private async Task<InsightsOverviewDto> ComputeOverviewAsync(int range, CancellationToken cancellationToken)
        {
            var nowUtc = DateTime.UtcNow;

            var sinceUtc = nowUtc - TimeSpan.FromDays(Math.Max(range, 30));
            var rangeSinceUtc = nowUtc - TimeSpan.FromDays(range);
            var today = LocalDay(nowUtc);
            var rangeStart = today.AddDays(-(range - 1));
            var rangeStartLocalUtc = LocalDayStartUtc(rangeStart);
            var todayStartLocalUtc = LocalDayStartUtc(today);

            var window = new InsightsQueryWindow(
                ScanSinceUtc: sinceUtc,
                RangeSinceUtc: rangeSinceUtc,
                RangeStartLocalUtc: rangeStartLocalUtc,
                TodayStartLocalUtc: todayStartLocalUtc,
                Active7SinceUtc: nowUtc.AddDays(-7),
                Active30SinceUtc: nowUtc.AddDays(-30));

            // 同一请求作用域共用一个 AppDbContext（非线程安全）：顺序执行，避免并发访问上下文。
            var scalar = await _repo.GetScalarSummaryAsync(window, cancellationToken) ?? EmptyScalar;
            var retentionRows = await _repo.GetRetentionAsync(rangeStartLocalUtc, cancellationToken);
            var loginDayRows = await _repo.GetLoginDailyAsync(rangeStartLocalUtc, cancellationToken);
            var loginHourRows = await _repo.GetLoginHourlyAsync(rangeStartLocalUtc, cancellationToken);
            var loginWindows = await _repo.GetLoginWindowsAsync(window, cancellationToken);
            var opDayRows = await _repo.GetOperationDailyAsync(rangeStartLocalUtc, cancellationToken);
            var moduleUsageRows = await _repo.GetModuleUsageAsync(rangeStartLocalUtc, MaxFeatureUsage, cancellationToken);
            var topTenantRows = await _repo.GetTopTenantsAsync(rangeStartLocalUtc, MaxTopTenants, cancellationToken);
            var tenantDayRows = await _repo.GetTenantDailyAsync(rangeStartLocalUtc, cancellationToken);
            var compositionRows = await _repo.GetCompositionAsync(cancellationToken);
            var regionRows = await _repo.GetRegionsAsync(MaxRegions, cancellationToken);
            var closedPeriodRows = await _repo.GetClosedPeriodCountsAsync(cancellationToken);
            var voucherByDay = (await _repo.GetVoucherDailyCountsAsync(rangeStart, cancellationToken))
                .ToDictionary(x => x.Date, x => x.Count);

            var buckets = Enumerable.Range(0, range).Select(i => rangeStart.AddDays(i)).ToArray();

            // —— 注册 cohort 留存与用户增长（注册日计数来自同一份 cohort 聚合）——
            var registeredByDay = new Dictionary<DateOnly, int>();
            var retainedByDay = new Dictionary<DateOnly, int>();
            foreach (var row in retentionRows)
            {
                var day = DateOnly.FromDateTime(row.Day);
                registeredByDay[day] = row.Registered;
                retainedByDay[day] = row.Retained;
            }

            var retention = buckets.Select(day =>
            {
                var registered = registeredByDay.GetValueOrDefault(day, 0);
                var retained = retainedByDay.GetValueOrDefault(day, 0);
                var rate = registered == 0 ? 0m : Math.Round(retained * 100m / registered, 1);
                return new InsightsRetentionPointDto(day, registered, retained, rate);
            }).ToList();
            var userGrowth = BuildGrowth(registeredByDay, buckets, scalar.UsersBeforeRange);

            // —— 账套增长 ——
            var tenantNewByDay = new Dictionary<DateOnly, int>();
            foreach (var row in tenantDayRows)
            {
                tenantNewByDay[DateOnly.FromDateTime(row.Day)] = row.Count;
            }
            var tenantGrowth = BuildGrowth(tenantNewByDay, buckets, scalar.TenantsBeforeRange);

            // —— 活跃度（严格登录口径：每日去重登录用户 + 当日操作次数）——
            var loginActiveByDay = new Dictionary<DateOnly, int>();
            foreach (var row in loginDayRows)
            {
                loginActiveByDay[DateOnly.FromDateTime(row.Day)] = row.ActiveUsers;
            }
            var opCountByDay = new Dictionary<DateOnly, int>();
            foreach (var row in opDayRows)
            {
                opCountByDay[DateOnly.FromDateTime(row.Day)] = row.Count;
            }
            var activity = buckets
                .Select(day => new InsightsActivityPointDto(
                    day, loginActiveByDay.GetValueOrDefault(day, 0), opCountByDay.GetValueOrDefault(day, 0)))
                .ToList();

            // —— 每日凭证录入量（凭证日计数已在数据库端聚合）——
            var voucherVolume = buckets
                .Select(day => new InsightsVoucherPointDto(day, voucherByDay.GetValueOrDefault(day, 0)))
                .ToList();

            // —— 激活漏斗：注册 → 建账 → 记账 ——
            var totalUsers = scalar.TotalUsers;
            var funnel = new InsightsFunnelDto(
                totalUsers, scalar.CreatedTenantUsers, scalar.BookedVoucherUsers,
                Percent(scalar.CreatedTenantUsers, totalUsers), Percent(scalar.BookedVoucherUsers, totalUsers));

            // —— 账套结账健康度 ——
            var (ty, tm) = LastCompletedMonth(today);
            var onTrack = 0; var behind13 = 0; var behindOver3 = 0; var neverClosed = 0;
            foreach (var row in closedPeriodRows)
            {
                if (row.ClosedPeriod == 0) { neverClosed += row.Count; continue; }
                var behind = (ty - row.ClosedPeriod / 100) * 12 + (tm - row.ClosedPeriod % 100);
                if (behind <= 0) onTrack += row.Count;
                else if (behind <= 3) behind13 += row.Count;
                else behindOver3 += row.Count;
            }
            var closingHealth = new InsightsClosingHealthDto(onTrack, behind13, behindOver3, neverClosed);

            // —— 客户结构（标准与纳税人由交叉分组汇总成边际分布）——
            var standards = compositionRows
                .GroupBy(r => r.Standard)
                .Select(g => new InsightsNameValueDto(StandardLabels.GetValueOrDefault(g.Key, $"准则{g.Key}"), g.Sum(r => r.Count)))
                .OrderByDescending(x => x.Value).ToList();
            var taxpayerTypes = compositionRows
                .GroupBy(r => r.TaxpayerType)
                .Select(g => new InsightsNameValueDto(TaxpayerLabels.GetValueOrDefault(g.Key, $"纳税人{g.Key}"), g.Sum(r => r.Count)))
                .OrderByDescending(x => x.Value).ToList();
            var regions = regionRows
                .Select(r => new InsightsNameValueDto(r.Region, r.Count))
                .ToList();
            var composition = new InsightsCompositionDto(standards, taxpayerTypes, regions);

            // —— 活跃时段（24h，严格登录口径）——
            var hourCounts = new int[24];
            foreach (var row in loginHourRows)
            {
                if (row.Hour is >= 0 and < 24) hourCounts[row.Hour] = row.Count;
            }
            var activityByHour = Enumerable.Range(0, 24).Select(h => new InsightsNameValueDto($"{h:D2}", hourCounts[h])).ToList();

            // —— 功能热度 / 活跃账套榜 ——
            var featureUsage = moduleUsageRows
                .Select(r => new InsightsFeatureUsageDto(r.Module, r.Operations, r.Users))
                .ToList();
            var opsByTenant = topTenantRows
                .Select(r => new InsightsTenantRankDto(r.AccountSetId, r.Name, r.Operations, r.Members))
                .ToList();

            // —— KPI（活跃一律按登录口径）——
            var activeToday = loginWindows?.ActiveToday ?? 0;
            var active7 = loginWindows?.Active7Days ?? 0;
            var active30 = loginWindows?.Active30Days ?? 0;
            var activeUsers = loginWindows?.ActiveInRange ?? 0;
            var totalTenants = scalar.TotalTenants;
            var avgMembers = totalTenants == 0 ? 0m : Math.Round((decimal)scalar.TotalMembers / totalTenants, 2);

            var summary = new InsightsSummaryDto(
                totalUsers, scalar.NewUsers, activeUsers, scalar.SilentUsers, scalar.DisabledUsers,
                activeToday, active7, active30, Percent(activeToday, active30),
                totalTenants, scalar.NewTenants, scalar.TotalMembers, avgMembers);

            var support = new InsightsSupportDto(
                scalar.TicketsInRange, scalar.TicketsPendingInRange, scalar.TicketsTotal);
            var taxUsage = new InsightsTaxUsageDto(scalar.TaxActiveTenants, Percent(scalar.TaxActiveTenants, totalTenants));

            return new InsightsOverviewDto(
                range, nowUtc, summary, funnel, support, taxUsage, closingHealth, composition,
                userGrowth, tenantGrowth, activity, voucherVolume, retention, activityByHour, featureUsage, opsByTenant);
        }

        private static readonly InsightsScalarRow EmptyScalar = new(
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);

        /// <summary>
        /// 增长序列：点 =「当日新增」+「截至当日累计」。<paramref name="beforeRange"/> 为区间起点之前的累计存量，
        /// 其余按分桶逐日累加新增，复杂度 O(分桶数)。
        /// </summary>
        private static List<InsightsGrowthPointDto> BuildGrowth(Dictionary<DateOnly, int> newByDay, DateOnly[] buckets, int beforeRange)
        {
            if (buckets.Length == 0) return [];
            var result = new List<InsightsGrowthPointDto>(buckets.Length);
            var running = beforeRange;
            foreach (var day in buckets)
            {
                var added = newByDay.GetValueOrDefault(day, 0);
                running += added;
                result.Add(new InsightsGrowthPointDto(day, added, running));
            }
            return result;
        }

        private static decimal Percent(int part, int whole)
            => whole == 0 ? 0m : Math.Round(part * 100m / whole, 1);

        /// <summary>上一个已完成的自然月（当前月通常尚未结账，作为「达标」基准）。</summary>
        private static (int Year, int Month) LastCompletedMonth(DateOnly today)
            => today.Month == 1 ? (today.Year - 1, 12) : (today.Year, today.Month - 1);

        private static DateOnly LocalDay(DateTime utc) => DateOnly.FromDateTime(utc.AddHours(LocalOffsetHours));

        /// <summary>东八区某自然日 00:00 对应的 UTC 时刻。</summary>
        private static DateTime LocalDayStartUtc(DateOnly localDay)
            => DateTime.SpecifyKind(localDay.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc).AddHours(-LocalOffsetHours);
    }
}
