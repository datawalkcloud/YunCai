using System.Net;
using System.Net.Http.Json;
using Xunit;
using YunCai.Tests.Support;

namespace YunCai.Tests.Api;

/// <summary>
/// 平台公告的 HTTP 集成测试：管理端发布 / 上下架 / 删除，用户端三种展示位取数、
/// 生效时间窗过滤，以及右上角公告栏的「按用户已读」红点口径。
/// 每组用例独立库（每类一个 harness），互不影响。
/// </summary>
public sealed class AnnouncementsApiTests : IDisposable
{
    private readonly ApiHarness _h = new();

    public void Dispose() => _h.Dispose();

    // 展示位掩码，与后端 [Flags] 枚举对齐。
    private const int TopBanner = 1;
    private const int LoginModal = 2;
    private const int Bell = 4;

    [Fact]
    public async Task PublishedAnnouncement_AppearsInAllSelectedModes()
    {
        var created = await _h.Client.PostAsJsonAsync("/admin/announcements", new
        {
            title = "系统维护通知",
            content = "本周六 02:00-04:00 停机维护。",
            displayModes = TopBanner | LoginModal | Bell,
            startAt = (string?)null,
            endAt = (string?)null,
            priority = 10,
            isPublished = true,
        });
        created.EnsureSuccessStatusCode();
        var dto = await created.Content.ReadFromJsonAsync<AdminDto>();

        var banner = await _h.Client.GetFromJsonAsync<List<ActiveDto>>("/announcements/banner");
        var modal = await _h.Client.GetFromJsonAsync<List<ActiveDto>>("/announcements/login-modal");
        var bell = await _h.Client.GetFromJsonAsync<List<ActiveDto>>("/announcements/bell");

        Assert.Contains(banner!, a => a.Id == dto!.Id);
        Assert.Contains(modal!, a => a.Id == dto.Id);
        Assert.Contains(bell!, a => a.Id == dto.Id);
    }

    [Fact]
    public async Task DraftAnnouncement_NotShownInActiveLists()
    {
        var created = await _h.Client.PostAsJsonAsync("/admin/announcements", new
        {
            title = "草稿公告",
            content = "尚未发布。",
            displayModes = TopBanner,
            priority = 0,
            isPublished = false,
        });
        created.EnsureSuccessStatusCode();
        var dto = await created.Content.ReadFromJsonAsync<AdminDto>();

        var banner = await _h.Client.GetFromJsonAsync<List<ActiveDto>>("/announcements/banner");
        Assert.DoesNotContain(banner!, a => a.Id == dto!.Id);
    }

    [Fact]
    public async Task PublishToggle_ControlsVisibility()
    {
        var created = await _h.Client.PostAsJsonAsync("/admin/announcements", new
        {
            title = "可上下架",
            content = "测试上下架开关。",
            displayModes = TopBanner,
            priority = 0,
            isPublished = true,
        });
        var dto = await created.Content.ReadFromJsonAsync<AdminDto>();

        // 下架后不再出现在生效列表。
        var off = await _h.Client.PutAsync($"/admin/announcements/{dto!.Id}/published?published=false", null);
        Assert.Equal(HttpStatusCode.NoContent, off.StatusCode);
        var afterOff = await _h.Client.GetFromJsonAsync<List<ActiveDto>>("/announcements/banner");
        Assert.DoesNotContain(afterOff!, a => a.Id == dto.Id);

        // 重新上架又出现。
        var on = await _h.Client.PutAsync($"/admin/announcements/{dto.Id}/published?published=true", null);
        Assert.Equal(HttpStatusCode.NoContent, on.StatusCode);
        var afterOn = await _h.Client.GetFromJsonAsync<List<ActiveDto>>("/announcements/banner");
        Assert.Contains(afterOn!, a => a.Id == dto.Id);
    }

    [Fact]
    public async Task Announcement_OutsideTimeWindow_NotShown()
    {
        var future = DateTime.UtcNow.AddDays(1).ToString("o");
        var created = await _h.Client.PostAsJsonAsync("/admin/announcements", new
        {
            title = "未来生效",
            content = "开始时间还没到。",
            displayModes = TopBanner,
            startAt = future,
            endAt = (string?)null,
            priority = 0,
            isPublished = true,
        });
        var dto = await created.Content.ReadFromJsonAsync<AdminDto>();

        var banner = await _h.Client.GetFromJsonAsync<List<ActiveDto>>("/announcements/banner");
        Assert.DoesNotContain(banner!, a => a.Id == dto!.Id);
    }

    [Fact]
    public async Task BellReadStateIsPerUser()
    {
        var created = await _h.Client.PostAsJsonAsync("/admin/announcements", new
        {
            title = "公告栏通知",
            content = "只有公告栏展示位。",
            displayModes = Bell,
            priority = 0,
            isPublished = true,
        });
        var dto = await created.Content.ReadFromJsonAsync<AdminDto>();

        var (userA, _) = await CreateUserAsync("13800000101", "甲用户");
        var (userB, _) = await CreateUserAsync("13800000102", "乙用户");
        var clientA = _h.Factory.CreateAuthenticatedClient(userA);
        var clientB = _h.Factory.CreateAuthenticatedClient(userB);

        // 初始两人都未读。
        var bellA = await clientA.GetFromJsonAsync<List<ActiveDto>>("/announcements/bell");
        Assert.False(bellA!.Single(a => a.Id == dto!.Id).IsRead);

        // A 标记已读后，只有 A 变已读，B 仍未读。
        var read = await clientA.PutAsync($"/announcements/{dto!.Id}/read", null);
        Assert.Equal(HttpStatusCode.NoContent, read.StatusCode);

        var bellA2 = await clientA.GetFromJsonAsync<List<ActiveDto>>("/announcements/bell");
        Assert.True(bellA2!.Single(a => a.Id == dto.Id).IsRead);

        var bellB = await clientB.GetFromJsonAsync<List<ActiveDto>>("/announcements/bell");
        Assert.False(bellB!.Single(a => a.Id == dto.Id).IsRead);
    }

    [Fact]
    public async Task DeleteAnnouncement_RemovesFromLists()
    {
        var created = await _h.Client.PostAsJsonAsync("/admin/announcements", new
        {
            title = "待删除",
            content = "删除后不应再出现。",
            displayModes = TopBanner,
            priority = 0,
            isPublished = true,
        });
        var dto = await created.Content.ReadFromJsonAsync<AdminDto>();

        var del = await _h.Client.DeleteAsync($"/admin/announcements/{dto!.Id}");
        Assert.Equal(HttpStatusCode.NoContent, del.StatusCode);

        var banner = await _h.Client.GetFromJsonAsync<List<ActiveDto>>("/announcements/banner");
        Assert.DoesNotContain(banner!, a => a.Id == dto.Id);
    }

    [Fact]
    public async Task CreateWithoutDisplayMode_Returns400()
    {
        var response = await _h.Client.PostAsJsonAsync("/admin/announcements", new
        {
            title = "无展示位",
            content = "一个展示位都没勾。",
            displayModes = 0,
            priority = 0,
            isPublished = true,
        });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("至少选择一个展示位", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task NonAdmin_CannotManageAnnouncements()
    {
        var (userId, _) = await CreateUserAsync("13800000103", "普通用户");
        var outsider = _h.Factory.CreateAuthenticatedClient(userId);

        var list = await outsider.GetAsync("/admin/announcements");
        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
    }

    /// <summary>以管理员身份经 /users 建一个普通登录账号（非系统管理员），返回其 id。</summary>
    private async Task<(string UserId, string Phone)> CreateUserAsync(string phone, string displayName)
    {
        var response = await _h.Client.PostAsJsonAsync("/users", new { displayName, phone });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var user = await response.Content.ReadFromJsonAsync<UserStub>();
        return (user!.Id, phone);
    }

    private sealed record AdminDto(
        Guid Id,
        string Title,
        int DisplayModes,
        bool IsPublished,
        int Priority);

    private sealed record ActiveDto(Guid Id, string Title, int DisplayModes, bool? IsRead);

    private sealed record UserStub(string Id, string DisplayName, string? Phone);
}
