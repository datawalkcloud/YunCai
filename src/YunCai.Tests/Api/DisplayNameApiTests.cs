using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Api;

/// <summary>
/// 已登录用户自助修改昵称：改名落库并换发新令牌（displayName 是令牌 claim），
/// 但昵称非安全敏感项，旧令牌不吊销；空昵称拒绝。
/// </summary>
public sealed class DisplayNameApiTests : IDisposable
{
    private readonly ApiTestFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task UpdateDisplayName_PersistsAndResignsTokenWithoutRevokingOld()
    {
        var client = _factory.CreateAuthenticatedClient();
        var oldToken = client.DefaultRequestHeaders.Authorization!.Parameter!;

        var response = await client.PutAsJsonAsync("/Auth/display-name", new { displayName = "  小财  " });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<LoginResultStub>();
        Assert.Equal("小财", result!.User.DisplayName);
        Assert.False(string.IsNullOrWhiteSpace(result.Token));
        Assert.NotEqual(oldToken, result.Token);

        // 新令牌访问 /Auth/me 返回新昵称。
        using var fresh = _factory.CreateClient();
        fresh.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", result.Token);
        // CreateClient 触发宿主启动即可，这里手动挂新令牌。
        var me = await fresh.GetFromJsonAsync<UserStub>("/Auth/me");
        Assert.Equal("小财", me!.DisplayName);

        // 旧令牌未被吊销（昵称改动不影响会话），仍可访问。
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Auth/me")).StatusCode);
    }

    [Fact]
    public async Task UpdateDisplayName_BlankRejected()
    {
        var response = await _factory.CreateAuthenticatedClient().PutAsJsonAsync("/Auth/display-name", new { displayName = "   " });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("昵称不能为空", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task UpdateDisplayName_RequiresLogin()
    {
        var response = await _factory.CreateClient()
            .PutAsJsonAsync("/Auth/display-name", new { displayName = "匿名改" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private sealed record UserStub(string Id, string Username, string DisplayName);

    private sealed record LoginResultStub(string Token, UserStub User);
}
