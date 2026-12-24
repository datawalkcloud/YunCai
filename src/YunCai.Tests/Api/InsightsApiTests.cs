using System.Net.Http.Json;
using Xunit;
using YunCai.Modules.Auditing.Domain;
using YunCai.Modules.Identity.Domain;
using YunCai.SharedKernel.Infrastructure.Data;

namespace YunCai.Tests.Api;

/// <summary>
/// 管理后台运营报表的 HTTP 集成测试：验证跨租户聚合（用户增长 / 活跃度 / 账套增长 / 功能热度 / 活跃账套榜）
/// 的分桶长度与关键计数，并确认接口仅系统管理员可访问。
/// </summary>
public sealed class InsightsApiTests : IDisposable
{
    private readonly ApiHarness _h = new();

    public void Dispose() => _h.Dispose();

    [Fact]
    public async Task Overview_ReturnsBucketedSeries_AndCountsSeededData()
    {
        Guid tenantId;
        using (var db = _h.NewContext())
        {
            tenantId = db.AccountSets.Select(a => a.Id).First();

            // 两个新增登录账号 + 若干操作日志（同一模块），构造可预期的增长 / 活跃 / 热度。
            var u1 = new User { Id = Guid.CreateVersion7().ToString("N"), Username = "insights_u1", DisplayName = "洞察一号" };
            var u2 = new User { Id = Guid.CreateVersion7().ToString("N"), Username = "insights_u2", DisplayName = "洞察二号" };
            db.Users.AddRange(u1, u2);

            // 登录审计（活跃 / 留存的严格登录口径数据源）：两个账号今天各登录一次。
            db.LoginLogs.Add(new LoginLog(Guid.CreateVersion7(), u1.Id, DateTime.UtcNow));
            db.LoginLogs.Add(new LoginLog(Guid.CreateVersion7(), u2.Id, DateTime.UtcNow));

            db.OperationLogs.Add(OperationLog.Create(tenantId, u1.Id, u1.DisplayName, "操作", "凭证", "录入凭证一"));
            db.OperationLogs.Add(OperationLog.Create(tenantId, u1.Id, u1.DisplayName, "操作", "凭证", "录入凭证二"));
            db.OperationLogs.Add(OperationLog.Create(tenantId, u2.Id, u2.DisplayName, "操作", "资金", "登记流水"));
            await db.SaveChangesAsync();
        }

        var overview = await _h.Client.GetFromJsonAsync<OverviewDto>("/admin/insights/overview?range=7");
        Assert.NotNull(overview);

        // 分桶长度等于所选范围（7 天）。
        Assert.Equal(7, overview!.RangeDays);
        Assert.Equal(7, overview.UserGrowth.Count);
        Assert.Equal(7, overview.TenantGrowth.Count);
        Assert.Equal(7, overview.UserActivity.Count);
        // 增长序列最后一天累计值应等于全量用户/账套总数（区间前存量 + 区间内新增）。
        Assert.Equal(overview.Summary.TotalUsers, overview.UserGrowth[^1].Total);
        Assert.Equal(overview.Summary.TotalTenants, overview.TenantGrowth[^1].Total);
        // 当日注册 cohort 在当日有登录，留存应为 2（数据库端 cohort 关联聚合）。
        Assert.True(overview.Retention[^1].Registered >= 2);
        Assert.True(overview.Retention[^1].Retained >= 2);

        // 默认账套 + 测试内建的账套；至少覆盖到刚播种的默认账套。
        Assert.True(overview.Summary.TotalTenants >= 1);
        // 新增的两个账号一定计入总量，且今日操作产生了活跃用户与操作次数。
        Assert.True(overview.Summary.TotalUsers >= 3);
        Assert.True(overview.Summary.ActiveToday >= 2);
        Assert.True(overview.UserActivity.Sum(p => p.Operations) >= 3);

        // 功能热度应出现「凭证」（两条）与「资金」（一条）。
        Assert.Contains(overview.FeatureUsage, f => f.Module == "凭证" && f.Operations >= 2);
        Assert.Contains(overview.FeatureUsage, f => f.Module == "资金");

        // 活跃账套榜应包含刚产生操作的默认账套。
        Assert.Contains(overview.TopTenants, t => t.Id == tenantId);

        // 新增区块：激活漏斗 / 留存 / 结账健康度 / 客户结构 / 每日凭证量 / 时段分布 / 工单 / 税局渗透。
        Assert.Equal(7, overview.Retention.Count);
        Assert.Equal(7, overview.VoucherVolume.Count);
        Assert.Equal(24, overview.ActivityByHour.Count);
        Assert.True(overview.ActivationFunnel.Registered >= 3);
        Assert.True(overview.ActivationFunnel.CreatedTenant >= 0);
        Assert.Equal(
            overview.ClosingHealth.OnTrack + overview.ClosingHealth.Behind1To3 + overview.ClosingHealth.BehindOver3 + overview.ClosingHealth.NeverClosed,
            overview.Summary.TotalTenants);
        Assert.NotNull(overview.Composition);
        Assert.True(overview.Support.Total >= 0);
        Assert.True(overview.TaxUsage.ActiveTenants >= 0);
    }

    [Fact]
    public async Task Overview_FallsBackToSevenDays_OnInvalidRange()
    {
        var overview = await _h.Client.GetFromJsonAsync<OverviewDto>("/admin/insights/overview?range=13");
        Assert.NotNull(overview);
        Assert.Equal(7, overview!.RangeDays);
        Assert.Equal(7, overview.UserGrowth.Count);
    }

    [Fact]
    public async Task Overview_RequiresSystemAdmin()
    {
        // 以普通（非系统管理员）登录账号访问，应被授权策略拒绝。
        string userId;
        using (var db = _h.NewContext())
        {
            var plain = new User { Id = Guid.CreateVersion7().ToString("N"), Username = "insights_plain", DisplayName = "普通账号" };
            db.Users.Add(plain);
            db.SaveChanges();
            userId = plain.Id;
        }

        var client = _h.Factory.CreateAuthenticatedClient(userId);
        var response = await client.GetAsync("/admin/insights/overview");
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, response.StatusCode);
    }

    // —— 仅反序列化所需的最小 DTO（读取大小写不敏感，属性名对齐后端 records）——
    private sealed record OverviewDto(
        int RangeDays,
        DateTime GeneratedAt,
        SummaryDto Summary,
        FunnelDto ActivationFunnel,
        SupportDto Support,
        TaxUsageDto TaxUsage,
        ClosingHealthDto ClosingHealth,
        CompositionDto Composition,
        List<GrowthPointDto> UserGrowth,
        List<GrowthPointDto> TenantGrowth,
        List<ActivityPointDto> UserActivity,
        List<VoucherPointDto> VoucherVolume,
        List<RetentionPointDto> Retention,
        List<NameValueDto> ActivityByHour,
        List<FeatureUsageDto> FeatureUsage,
        List<TenantRankDto> TopTenants);

    private sealed record SummaryDto(
        int TotalUsers, int NewUsers, int ActiveUsers, int SilentUsers, int DisabledUsers,
        int ActiveToday, int Active7Days, int Active30Days, decimal StickinessDauMau,
        int TotalTenants, int NewTenants, int TotalMembers, decimal AvgMembersPerTenant);

    private sealed record FunnelDto(int Registered, int CreatedTenant, int BookedVoucher, decimal TenantRate, decimal BookedRate);
    private sealed record SupportDto(int NewInRange, int Pending, int Total);
    private sealed record TaxUsageDto(int ActiveTenants, decimal Rate);
    private sealed record ClosingHealthDto(int OnTrack, int Behind1To3, int BehindOver3, int NeverClosed);
    private sealed record NameValueDto(string Name, int Value);
    private sealed record CompositionDto(List<NameValueDto> Standards, List<NameValueDto> TaxpayerTypes, List<NameValueDto> Regions);

    private sealed record GrowthPointDto(DateOnly Day, int New, int Total);
    private sealed record ActivityPointDto(DateOnly Day, int ActiveUsers, int Operations);
    private sealed record VoucherPointDto(DateOnly Day, int Count);
    private sealed record RetentionPointDto(DateOnly Day, int Registered, int Retained, decimal Rate);
    private sealed record FeatureUsageDto(string Module, int Operations, int Users);
    private sealed record TenantRankDto(Guid Id, string Name, int Operations, int Members);
}
