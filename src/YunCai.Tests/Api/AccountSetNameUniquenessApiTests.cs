using System.Net;
using System.Net.Http.Json;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Api;

/// <summary>
/// 账套名唯一性：多租户下不同用户可有同名账套（不再全局互斥），
/// 但同一用户自己参与的账套之间仍不允许重名。锁死方案 B 的两条边界。
/// </summary>
public sealed class AccountSetNameUniquenessApiTests : IDisposable
{
    private readonly ApiTestFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private sealed record UserStub(string Id, string Username, string DisplayName, string? Phone, bool HasPassword);
    private sealed record LoginResultStub(string Token, UserStub User);
    private sealed record AccountSetStub(Guid Id, string Name);

    /// <summary>注册一个新账号并返回带令牌（含二级确认密码）的客户端。</summary>
    private async Task<(HttpClient client, string userId)> RegisterUserAsync(string phone, string password)
    {
        var anon = _factory.CreateClient();
        var resp = await anon.PostAsJsonAsync("/Auth/register", new { phone, password });
        resp.EnsureSuccessStatusCode();
        var result = await resp.Content.ReadFromJsonAsync<LoginResultStub>();
        return (_factory.CreateAuthenticatedClient(result!.User.Id, stepUpPassword: password), result.User.Id);
    }

    private static async Task<HttpResponseMessage> CreateSetAsync(HttpClient client, string name)
        => await client.PostAsJsonAsync("/AccountSets", new
        {
            name,
            companyName = $"{name}公司",
            standard = 1,
            taxpayerType = 2,
            baseCurrency = "人民币",
            startYear = 2026,
            startMonth = 1,
            preset = false,
        });

    [Fact]
    public async Task DifferentUsers_CanCreateSameNameAccountSet()
    {
        var (clientA, _) = await RegisterUserAsync("13900000301", "Passw0rdA");
        var (clientB, _) = await RegisterUserAsync("13900000302", "Passw0rdB");

        var first = await CreateSetAsync(clientA, "同名账套");
        Assert.True(first.IsSuccessStatusCode, $"A 建账套应成功，实际 {(int)first.StatusCode}");

        // 关键回归：换另一个用户建同名账套，过去会被「全局唯一」挡成 400，现在应放行。
        var second = await CreateSetAsync(clientB, "同名账套");
        Assert.True(second.IsSuccessStatusCode, $"B 建同名账套应放行，实际 {(int)second.StatusCode}");
    }

    [Fact]
    public async Task SameUser_CannotCreateDuplicateName()
    {
        var (clientA, _) = await RegisterUserAsync("13900000303", "Passw0rdC");

        var first = await CreateSetAsync(clientA, "我的账套");
        Assert.True(first.IsSuccessStatusCode, $"首次建账套应成功，实际 {(int)first.StatusCode}");

        var dup = await CreateSetAsync(clientA, "我的账套");
        Assert.Equal(HttpStatusCode.BadRequest, dup.StatusCode);
        Assert.Contains("同名", await dup.Content.ReadAsStringAsync());
    }
}
