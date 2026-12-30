using System.Net;
using System.Net.Http.Json;
using YunCai.Modules.Identity.Domain;
using YunCai.Modules.Identity.Infrastructure;
using Xunit;
using YunCai.Tests.Support;

namespace YunCai.Tests.Api;

/// <summary>
/// 管理后台「错误日志」查询端点的集成测试：分页筛选（关键词 / 级别 / 路径前缀）、
/// 详情返回完整异常、非系统管理员拒绝访问。数据由测试直插 error_logs（生产写入方是 Serilog sink）。
/// </summary>
public sealed class ErrorLogsApiTests : IDisposable
{
    private readonly ApiHarness _h = new();

    public void Dispose() => _h.Dispose();

    private sealed record PagedStub(List<ItemStub> Items, int Total, int Page, int PageSize);

    private sealed record ItemStub(Guid Id, DateTime LoggedAt, string Level, string MessagePreview,
        bool HasException, string? SourceContext, string? RequestMethod, string? RequestPath, string? UserId, string? TraceId);

    private sealed record DetailStub(Guid Id, string Level, string Message, string? Exception,
        string? SourceContext, string? RequestMethod, string? RequestPath, string? UserId, string? TraceId);

    private Guid SeedError(string level, string message, string? exception = null, string? path = null, DateTime? loggedAt = null)
    {
        using var db = _h.NewContext();
        var log = new Modules.Diagnostics.Domain.ErrorLog(
            Guid.CreateVersion7(), loggedAt ?? DateTime.UtcNow, level, message,
            exception, "YunCai.Tests", "POST", path, "seed-user", $"trace-{Guid.NewGuid():N}");
        db.ErrorLogs.Add(log);
        db.SaveChanges();
        return log.Id;
    }

    [Fact]
    public async Task Page_ReturnsNewestFirst()
    {
        var older = SeedError("Error", "较早一条", loggedAt: DateTime.UtcNow.AddHours(-2));
        var newer = SeedError("Error", "较新一条", loggedAt: DateTime.UtcNow.AddMinutes(-5));

        var page = await _h.Client.GetFromJsonAsync<PagedStub>("/admin/error-logs/page?keyword=较");
        Assert.NotNull(page);
        Assert.Equal(2, page.Total);
        Assert.Equal(newer, page.Items[0].Id);
        Assert.Equal(older, page.Items[1].Id);
    }

    [Fact]
    public async Task Page_FiltersByKeywordLevelAndPath()
    {
        var hit = SeedError("Error", "凭证导出失败：金额不平", "System.InvalidOperationException: 借贷不等", "/accountsets/1/Vouchers/export");
        SeedError("Fatal", "YunCai 启动失败。", null, null);

        var byKeyword = await _h.Client.GetFromJsonAsync<PagedStub>("/admin/error-logs/page?keyword=凭证导出");
        Assert.NotNull(byKeyword);
        Assert.Equal(1, byKeyword.Total);
        Assert.Equal(hit, byKeyword.Items[0].Id);
        Assert.Equal("Error", byKeyword.Items[0].Level);
        Assert.True(byKeyword.Items[0].HasException);
        Assert.Equal("/accountsets/1/Vouchers/export", byKeyword.Items[0].RequestPath);

        var byLevel = await _h.Client.GetFromJsonAsync<PagedStub>("/admin/error-logs/page?level=Fatal");
        Assert.Equal(1, byLevel!.Total);
        Assert.False(byLevel.Items[0].HasException);

        var byPath = await _h.Client.GetFromJsonAsync<PagedStub>("/admin/error-logs/page?path=/accountsets");
        Assert.Equal(1, byPath!.Total);

        // 关键词命中异常全文也算。
        var byException = await _h.Client.GetFromJsonAsync<PagedStub>("/admin/error-logs/page?keyword=借贷不等");
        Assert.Equal(1, byException!.Total);
    }

    [Fact]
    public async Task Detail_ReturnsFullException_AndMissingIdIs404()
    {
        var longMessage = new string('堆', 300);
        var id = SeedError("Error", "超长消息", longMessage, null);

        var detail = await _h.Client.GetFromJsonAsync<DetailStub>($"/admin/error-logs/{id}");
        Assert.NotNull(detail);
        Assert.Equal(longMessage, detail.Exception);

        var missing = await _h.Client.GetAsync($"/admin/error-logs/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task NonSystemAdmin_Forbidden()
    {
        using (var db = _h.NewContext())
        {
            var plain = new User { Id = Guid.CreateVersion7().ToString("N"), Username = "errlog_plain", DisplayName = "普通账号" };
            plain.SetPassword(PasswordHasher.Hash("plain-password-123"));
            db.Users.Add(plain);
            db.SaveChanges();
            PlainUserId = plain.Id;
        }

        using var client = _h.Factory.CreateAuthenticatedClient(PlainUserId);
        var response = await client.GetAsync("/admin/error-logs/page");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private string PlainUserId { get; set; } = "";
}
