using System.Net;
using System.Net.Http.Json;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Api;

/// <summary>
/// 「忘记密码」链路：先 /Auth/sms-code 拿模拟验证码（测试工厂已启用 Mock 通道回显 DebugCode），
/// 再 /Auth/reset-password。锁死两条关键行为：
///   ① 手机号未注册 → 明确 400「尚未注册」，绝不能静默 200 骗用户（曾经的 bug）；
///   ② 手机号已注册 → 重置成功，旧密码失效、新密码可登录。
/// </summary>
public sealed class AuthResetPasswordApiTests : IDisposable
{
    private readonly ApiTestFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private sealed record SendCodeStub(bool Success, int RetrySeconds, string Message, string? DebugCode);

    /// <summary>取该手机号的模拟验证码（Mock 通道回显）。</summary>
    private static async Task<string> GetCodeAsync(HttpClient client, string phone)
    {
        var resp = await client.PostAsJsonAsync("/Auth/sms-code", new { phone });
        resp.EnsureSuccessStatusCode();
        var body = await resp.Content.ReadFromJsonAsync<SendCodeStub>();
        Assert.False(string.IsNullOrWhiteSpace(body?.DebugCode));
        return body!.DebugCode!;
    }

    [Fact]
    public async Task ResetPassword_UnregisteredPhone_RejectedWithClearMessage()
    {
        const string phone = "13900000201"; // 从未注册
        var client = _factory.CreateClient();
        var code = await GetCodeAsync(client, phone);

        var response = await client.PostAsJsonAsync(
            "/Auth/reset-password",
            new { phone, code, newPassword = "Newpass123" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("尚未注册", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ResetPassword_RegisteredPhone_OldPasswordInvalidNewWorks()
    {
        const string phone = "13900000202";
        const string oldPassword = "Register123";
        const string newPassword = "Newpass789";
        var client = _factory.CreateClient();

        // 先注册出账号与初始密码。
        var register = await client.PostAsJsonAsync("/Auth/register", new { phone, password = oldPassword });
        Assert.Equal(HttpStatusCode.OK, register.StatusCode);

        // 走忘记密码：取码 → 重置。
        var code = await GetCodeAsync(client, phone);
        var reset = await client.PostAsJsonAsync(
            "/Auth/reset-password",
            new { phone, code, newPassword });
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);

        // 旧密码登录失败，新密码登录成功。
        var oldLogin = await client.PostAsJsonAsync("/Auth/login", new { username = phone, password = oldPassword });
        Assert.Equal(HttpStatusCode.Unauthorized, oldLogin.StatusCode);

        var newLogin = await client.PostAsJsonAsync("/Auth/login", new { username = phone, password = newPassword });
        Assert.Equal(HttpStatusCode.OK, newLogin.StatusCode);
    }
}
