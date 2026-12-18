using Microsoft.Extensions.Caching.Memory;
using YunCai.Modules.Inights.Domain;

namespace YunCai.Modules.Inights.Application
{
    /// <summary>
    /// 平台运营报表应用服务：跨租户聚合「用户增长 / 活跃度 / 留存 / 激活漏斗 / 账套增长与结账健康度 /
    /// 客户结构 / 功能热度 / 工单负载 / 税局渗透」。时间口径统一为东八区自然日（库内 UTC，展示按 +08:00 分桶）。
    /// 结果按时间窗做短 TTL 内存缓存，避免看板反复刷新时重复跨库聚合。
    /// </summary>
    public sealed class InsightsService
    {
        private static readonly TimeSpan LocalOffset = TimeSpan.FromHours(8);
        private static readonly int[] AllowedRanges = [7, 30, 90];
        private const int MaxFeatureUsage = 12;
        private const int MaxTopTenants = 10;
        private const int MaxRegions = 8;

        /// <summary>看板数据缓存时长：管理分析场景，60 秒陈旧度可接受，显著降低跨库聚合与网络往返。</summary>
        private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(60);
        private static string CacheKey(int range) => $"insights:overview:{range}";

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
        private readonly IMemoryCache _cache;

        public InsightsService(IInsightsRepository repo, IMemoryCache cache)
        {
            _repo = repo;
            _cache = cache;
        }

        /// <summary>
        /// 运营看板总览。<paramref name="forceRefresh"/> 为真（手动点「刷新」）时跳过缓存重算，
        /// 否则命中 60 秒缓存直接返回。
        /// </summary>
        public async Task<InsightsOverviewDto> GetOverviewAsync(int rangeDays, bool forceRefresh = false, CancellationToken cancellationToken = default)
        {
            var range = AllowedRanges.Contains(rangeDays) ? rangeDays : 7;
            var key = CacheKey(range);
            if (!forceRefresh && _cache.TryGetValue(key, out InsightsOverviewDto? cached) && cached is not null)
            {
                return cached;
            }

            var dto = await ComputeOverviewAsync(range, cancellationToken);
            _cache.Set(key, dto, CacheTtl);
            return dto;
        }

        private async Task<InsightsOverviewDto> ComputeOverviewAsync(int range, CancellationToken cancellationToken)
        {
            var nowUtc = DateTime.UtcNow;

            // 拉取窗口取「所选范围」与「固定 30 天活跃 / 留存」的较大者，保证固定窗口始终有数。
            var sinceUtc = nowUtc - TimeSpan.FromDays(Math.Max(range, 30));

            // 四个查询共用同一作用域的 AppDbContext，EF 上下文非线程安全，必须顺序执行（勿并发）。
            var users = await _repo.GetUsersAsync(cancellationToken);
            var tenants = await _repo.GetAccountSetsAsync(cancellationToken);
            var ops = await _repo.GetOperationsAsync(sinceUtc, cancellationToken);
            var logins = await _repo.GetLoginLogsAsync(sinceUtc, cancellationToken);
            var memberCounts = (await _repo.GetTenantMemberCountsAsync(cancellationToken))
                .ToDictionary(x => x.AccountSetId, x => x.Members);
            var voucherSince = DateOnly.FromDateTime(nowUtc + LocalOffset).AddDays(-(range - 1));
            var voucherByDay = (await _repo.GetVoucherDailyCountsAsync(voucherSince, cancellationToken))
                .ToDictionary(x => x.Date, x => x.Count);
            var createdTenant = await _repo.GetOwnerUserCountAsync(cancellationToken);
            var bookedVoucher = await _repo.GetBookedVoucherOwnerCountAsync(cancellationToken);
            var tickets = await _repo.GetTicketsAsync(nowUtc - TimeSpan.FromDays(range), cancellationToken);
            var ticketTotal = await _repo.GetTicketCountAsync(cancellationToken);
            var taxActiveTenantCount = await _repo.GetTaxActiveTenantCountAsync(cancellationToken);

            var totalMembers = memberCounts.Values.Sum();
            var totalTenants = tenants.Count;

            var today = LocalDay(nowUtc);
            var rangeStart = today.AddDays(-(range - 1));
            var buckets = Enumerable.Range(0, range).Select(i => rangeStart.AddDays(i)).ToArray();

            // —— 用户增长 ——
            var userNewByDay = users.GroupBy(u => LocalDay(u.CreatedAt)).ToDictionary(g => g.Key, g => g.Count());
            var userGrowth = BuildGrowth(userNewByDay, buckets);

            // —— 账套增长 ——
            var tenantNewByDay = tenants.GroupBy(t => LocalDay(t.CreatedAt)).ToDictionary(g => g.Key, g => g.Count());
            var tenantGrowth = BuildGrowth(tenantNewByDay, buckets);

            // —— 活跃度（严格登录口径：每日去重登录用户 + 当日操作次数）——
            var opsInRange = ops.Where(o => LocalDay(o.Time) >= rangeStart).ToList();
            var loginsInRange = logins.Where(o => LocalDay(o.Time) >= rangeStart).ToList();
            var loginsByDay = loginsInRange
                .GroupBy(o => LocalDay(o.Time))
                .ToDictionary(g => g.Key, g => g.Select(o => o.UserId).Distinct().Count());
            var opsCountByDay = opsInRange
                .GroupBy(o => LocalDay(o.Time))
                .ToDictionary(g => g.Key, g => g.Count());
            var activity = buckets
                .Select(day => new InsightsActivityPointDto(
                    day, loginsByDay.GetValueOrDefault(day, 0), opsCountByDay.GetValueOrDefault(day, 0)))
                .ToList();

            // —— 每日凭证录入量（凭证日计数已在数据库端聚合）——
            var voucherVolume = buckets
                .Select(day => new InsightsVoucherPointDto(day, voucherByDay.GetValueOrDefault(day, 0)))
                .ToList();

            // —— 7 日留存（按注册日 cohort，严格登录口径：注册后 7 天内有登录）——
            var loginDaysByUser = logins
                .Where(o => !string.IsNullOrEmpty(o.UserId))
                .GroupBy(o => o.UserId)
                .ToDictionary(g => g.Key, g => g.Select(o => LocalDay(o.Time)).ToHashSet());
            var usersByRegDay = users.GroupBy(u => LocalDay(u.CreatedAt)).ToDictionary(g => g.Key, g => g.ToList());
            var retention = buckets.Select(day =>
            {
                var cohort = usersByRegDay.GetValueOrDefault(day) ?? [];
                var retained = cohort.Count(u =>
                {
                    var days = loginDaysByUser.GetValueOrDefault(u.Id);
                    if (days is null) return false;
                    for (var k = 0; k <= 7; k++)
                    {
                        if (days.Contains(day.AddDays(k))) return true;
                    }
                    return false;
                });
                var rate = cohort.Count == 0 ? 0m : Math.Round(retained * 100m / cohort.Count, 1);
                return new InsightsRetentionPointDto(day, cohort.Count, retained, rate);
            }).ToList();

            // —— 激活漏斗：注册 → 建账 → 记账（createdTenant / bookedVoucher 已在数据库端计数）——
            var totalUsers = users.Count;
            var funnel = new InsightsFunnelDto(
                totalUsers, createdTenant, bookedVoucher,
                Percent(createdTenant, totalUsers), Percent(bookedVoucher, totalUsers));

            // —— 账套结账健康度 ——
            var (ty, tm) = LastCompletedMonth(today);
            var onTrack = 0; var behind13 = 0; var behindOver3 = 0; var neverClosed = 0;
            foreach (var t in tenants)
            {
                if (t.ClosedPeriod == 0) { neverClosed++; continue; }
                var behind = (ty - t.ClosedPeriod / 100) * 12 + (tm - t.ClosedPeriod % 100);
                if (behind <= 0) onTrack++;
                else if (behind <= 3) behind13++;
                else behindOver3++;
            }
            var closingHealth = new InsightsClosingHealthDto(onTrack, behind13, behindOver3, neverClosed);

            // —— 客户结构 ——
            var standards = tenants.GroupBy(t => t.Standard)
                .Select(g => new InsightsNameValueDto(StandardLabels.GetValueOrDefault(g.Key, $"准则{g.Key}"), g.Count()))
                .OrderByDescending(x => x.Value).ToList();
            var taxpayerTypes = tenants.GroupBy(t => t.TaxpayerType)
                .Select(g => new InsightsNameValueDto(TaxpayerLabels.GetValueOrDefault(g.Key, $"纳税人{g.Key}"), g.Count()))
                .OrderByDescending(x => x.Value).ToList();
            var regions = tenants
                .Where(t => !string.IsNullOrWhiteSpace(t.TaxRegion))
                .GroupBy(t => t.TaxRegion!.Trim())
                .Select(g => new InsightsNameValueDto(g.Key, g.Count()))
                .OrderByDescending(x => x.Value)
                .Take(MaxRegions)
                .ToList();
            var composition = new InsightsCompositionDto(standards, taxpayerTypes, regions);

            // —— 活跃时段（24h，严格登录口径）——
            var hourCounts = new int[24];
            foreach (var o in loginsInRange)
            {
                hourCounts[(o.Time + LocalOffset).Hour]++;
            }
            var activityByHour = Enumerable.Range(0, 24).Select(h => new InsightsNameValueDto($"{h:D2}", hourCounts[h])).ToList();

            // —— 功能热度 ——
            var featureUsage = opsInRange
                .GroupBy(o => string.IsNullOrWhiteSpace(o.Module) ? "未归类" : o.Module.Trim())
                .Select(g => new InsightsFeatureUsageDto(g.Key, g.Count(), g.Select(o => o.UserId).Where(id => !string.IsNullOrEmpty(id)).Distinct().Count()))
                .OrderByDescending(x => x.Operations)
                .Take(MaxFeatureUsage)
                .ToList();

            // —— 活跃账套榜 ——
            var tenantNames = tenants.ToDictionary(t => t.Id, t => t.Name);
            var opsByTenant = opsInRange
                .GroupBy(o => o.AccountSetId)
                .Select(g => new { Id = g.Key, Ops = g.Count() })
                .OrderByDescending(x => x.Ops)
                .Take(MaxTopTenants)
                .Select(x => new InsightsTenantRankDto(x.Id, tenantNames.GetValueOrDefault(x.Id, "已删除账套"), x.Ops, memberCounts.GetValueOrDefault(x.Id, 0)))
                .ToList();

            // —— KPI（活跃一律按登录口径）——
            var rangeSinceUtc = nowUtc - TimeSpan.FromDays(range);
            var newUsers = users.Count(u => u.CreatedAt >= rangeSinceUtc);
            var activeUsers = loginsInRange.Select(o => o.UserId).Where(id => !string.IsNullOrEmpty(id)).Distinct().Count();
            var silentUsers = users.Count(u => u.IsActive && (u.LastLoginAt == null || u.LastLoginAt < rangeSinceUtc));
            var disabledUsers = users.Count(u => !u.IsActive);
            var activeToday = DistinctUsers(logins.Where(o => LocalDay(o.Time) == today));
            var active7 = DistinctUsers(logins.Where(o => o.Time >= nowUtc - TimeSpan.FromDays(7)));
            var active30 = DistinctUsers(logins.Where(o => o.Time >= nowUtc - TimeSpan.FromDays(30)));
            var newTenants = tenants.Count(t => t.CreatedAt >= rangeSinceUtc);
            var avgMembers = totalTenants == 0 ? 0m : Math.Round((decimal)totalMembers / totalTenants, 2);

            var summary = new InsightsSummaryDto(
                totalUsers, newUsers, activeUsers, silentUsers, disabledUsers,
                activeToday, active7, active30, Percent(activeToday, active30),
                totalTenants, newTenants, totalMembers, avgMembers);

            var support = new InsightsSupportDto(
                tickets.Count, tickets.Count(t => t.Status == 0), ticketTotal);
            var taxUsage = new InsightsTaxUsageDto(taxActiveTenantCount, Percent(taxActiveTenantCount, totalTenants));

            return new InsightsOverviewDto(
                range, nowUtc, summary, funnel, support, taxUsage, closingHealth, composition,
                userGrowth, tenantGrowth, activity, voucherVolume, retention, activityByHour, featureUsage, opsByTenant);
        }

        private static int DistinctUsers(IEnumerable<LoginLogRow> rows)
            => rows.Select(o => o.UserId).Where(id => !string.IsNullOrEmpty(id)).Distinct().Count();

        /// <summary>
        /// 增长序列：点 =「当日新增」+「截至当日累计」。先按天归并新增数，再用一次前缀和得到累计，
        /// 复杂度 O(有新增的天数 + 分桶数)，替代原先每个分桶全表扫描的 O(分桶数 × 总量)。
        /// </summary>
        private static List<InsightsGrowthPointDto> BuildGrowth(Dictionary<DateOnly, int> newByDay, DateOnly[] buckets)
        {
            if (buckets.Length == 0) return [];
            var days = newByDay.Keys.OrderBy(d => d).ToArray();
            var result = new List<InsightsGrowthPointDto>(buckets.Length);
            var running = 0;
            var idx = 0;
            // 先把分桶起点之前的历史新增并入累计基数。
            while (idx < days.Length && days[idx] < buckets[0])
            {
                running += newByDay[days[idx]];
                idx++;
            }
            foreach (var day in buckets)
            {
                while (idx < days.Length && days[idx] <= day)
                {
                    running += newByDay[days[idx]];
                    idx++;
                }
                result.Add(new InsightsGrowthPointDto(day, newByDay.GetValueOrDefault(day, 0), running));
            }
            return result;
        }

        private static decimal Percent(int part, int whole)
            => whole == 0 ? 0m : Math.Round(part * 100m / whole, 1);

        /// <summary>上一个已完成的自然月（当前月通常尚未结账，作为「达标」基准）。</summary>
        private static (int Year, int Month) LastCompletedMonth(DateOnly today)
            => today.Month == 1 ? (today.Year - 1, 12) : (today.Year, today.Month - 1);

        private static DateOnly LocalDay(DateTime utc) => DateOnly.FromDateTime(utc + LocalOffset);
    }
}
