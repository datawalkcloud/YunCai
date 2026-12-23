using System.Net;
using System.Net.Http.Json;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Api;

/// <summary>
/// 修改启用期间的端点集成测试：走真实组合根验证路由注册、依赖注入、账套管理员鉴权与制单守卫。
/// 只读预览放行、修改落库、以及启用期之前的凭证被拒三条链路。
/// </summary>
public sealed class AccountSetStartPeriodApiTests : IDisposable
{
    private readonly ApiHarness _harness = new();

    public void Dispose() => _harness.Dispose();

    [Fact]
    public async Task Preview_And_Change_StartPeriod_Endpoints_Work()
    {
        var set = await _harness.CreateAccountSetAsync("启用期修改账套", startMonth: 3);

        // 提前到 1 月（无凭证、无期初）→ 预览允许。
        var previewResp = await _harness.Client.PostAsJsonAsync(
            $"/accountsets/{set}/start-period/preview", new { year = 2026, month = 1 });
        Assert.Equal(HttpStatusCode.OK, previewResp.StatusCode);
        var preview = await previewResp.Content.ReadFromJsonAsync<PreviewStub>();
        Assert.NotNull(preview);
        Assert.True(preview!.Allowed);
        Assert.Equal("2026-03", preview.CurrentPeriod);

        // 提交修改，返回的账套启用期间已更新。
        var changeResp = await _harness.Client.PutAsJsonAsync(
            $"/accountsets/{set}/start-period", new { year = 2026, month = 1 });
        Assert.Equal(HttpStatusCode.OK, changeResp.StatusCode);
        var dto = await changeResp.Content.ReadFromJsonAsync<AccountSetPeriodStub>();
        Assert.Equal("2026-01", dto!.StartPeriod);
    }

    [Fact]
    public async Task Voucher_Before_StartPeriod_IsRejected_By_Guard()
    {
        var set = await _harness.CreateAccountSetAsync("启用期守卫账套", startMonth: 3);
        var cash = _harness.AddRootAccount(set, "1001", "现金");
        var income = _harness.AddRootAccount(set, "6001", "收入");

        // 2026-01 早于启用期 2026-03，制单应被统一守卫拒绝。
        var resp = await _harness.Client.PostAsJsonAsync($"/accountsets/{set}/vouchers", new
        {
            word = "记",
            date = "2026-01-15",
            entries = new[]
            {
                new { summary = "早于启用期", accountId = cash, debit = 100m, credit = 0m },
                new { summary = "早于启用期", accountId = income, debit = 0m, credit = 100m },
            },
        });

        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        Assert.Contains("早于账套启用期间", await resp.Content.ReadAsStringAsync());
    }

    // 默认 web JSON 大小写不敏感映射：startPeriod / currentPeriod 等驼峰键对应记录属性。
    private sealed record PreviewStub(bool Allowed, string CurrentPeriod, string? BlockingReason);

    private sealed record AccountSetPeriodStub(string StartPeriod);
}
