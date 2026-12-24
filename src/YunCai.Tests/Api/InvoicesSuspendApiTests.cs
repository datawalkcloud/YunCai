using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace YunCai.Tests.Api;

/// <summary>
/// 进项「暂不入账」HTTP 端到端：录入勾选、单条 / 批量状态切换的方向与凭证守卫、
/// 以及主列表 / 合计对暂不入账的默认排除与按 status=3 的可见性。
/// 走真实组合根 + 内存库 + 已鉴权客户端，覆盖 控制器→服务→仓储→DB 全链路。
/// </summary>
public sealed class InvoicesSuspendApiTests : IDisposable
{
    private readonly ApiHarness _h = new();
    private readonly HttpClient _client;

    public InvoicesSuspendApiTests() => _client = _h.Client;

    public void Dispose() => _h.Dispose();

    private static readonly JsonSerializerOptions JsonWeb = new(JsonSerializerDefaults.Web);

    private sealed record InvoiceStub(Guid Id);

    private static object Body(string invoiceNo, bool? suspended = null) => new
    {
        invoiceType = "增值税专用发票",
        inputDate = "2026-01-10",
        issueDate = "2026-01-10",
        invoiceNo,
        partnerName = "供应商甲",
        suspended,
        lines = new[] { new { goodsName = "商品", amount = 1000m, taxRate = 13m, taxAmount = 130m } },
    };

    private async Task<Guid> CreateAsync(string invoices, int direction, string invoiceNo, bool? suspended = null)
    {
        var resp = await _client.PostAsJsonAsync($"{invoices}?direction={direction}", Body(invoiceNo, suspended));
        Assert.True(resp.StatusCode is HttpStatusCode.OK or HttpStatusCode.Created, await resp.Content.ReadAsStringAsync());
        return (await resp.Content.ReadFromJsonAsync<InvoiceStub>(JsonWeb))!.Id;
    }

    [Fact]
    public async Task Create_PurchaseSuspendedFlag_SetsSuspended_AndHiddenFromDefaultList()
    {
        var accountSetId = await _h.CreateAccountSetAsync("录入勾选暂缓");
        var invoices = ApiHarness.ResourcePath(accountSetId, "invoices");

        var created = await _client.PostAsJsonAsync($"{invoices}?direction=2", Body("P-SUS", suspended: true));
        created.EnsureSuccessStatusCode();
        Assert.Contains("暂不入账", await created.Content.ReadAsStringAsync());

        // 默认列表（不传状态）看不到，显式 status=3 才看得到。
        Assert.DoesNotContain("P-SUS", await _client.GetStringAsync($"{invoices}?direction=2"));
        Assert.Contains("P-SUS", await _client.GetStringAsync($"{invoices}?direction=2&status=3"));
    }

    [Fact]
    public async Task SingleStatus_Purchase_TogglesAndRestores()
    {
        var accountSetId = await _h.CreateAccountSetAsync("单条切换");
        var invoices = ApiHarness.ResourcePath(accountSetId, "invoices");
        var id = await CreateAsync(invoices, 2, "P-TOG");

        // 置为暂不入账 → 默认列表排除
        var suspend = await _client.PostAsJsonAsync($"{invoices}/{id}/status", new { status = 3 });
        suspend.EnsureSuccessStatusCode();
        Assert.Contains("暂不入账", await suspend.Content.ReadAsStringAsync());
        Assert.DoesNotContain("P-TOG", await _client.GetStringAsync($"{invoices}?direction=2"));

        // 恢复正常入账 → 回到默认列表
        var restore = await _client.PostAsJsonAsync($"{invoices}/{id}/status", new { status = 1 });
        restore.EnsureSuccessStatusCode();
        Assert.Contains("未入账", await restore.Content.ReadAsStringAsync());
        Assert.Contains("P-TOG", await _client.GetStringAsync($"{invoices}?direction=2"));
    }

    [Fact]
    public async Task SingleStatus_Sales_IsRejected()
    {
        var accountSetId = await _h.CreateAccountSetAsync("销项拒切");
        var invoices = ApiHarness.ResourcePath(accountSetId, "invoices");
        var id = await CreateAsync(invoices, 1, "S-TOG");

        var resp = await _client.PostAsJsonAsync($"{invoices}/{id}/status", new { status = 3 });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        Assert.Contains("仅进项发票支持暂不入账", await resp.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task SingleStatus_IllegalTarget_IsRejected()
    {
        var accountSetId = await _h.CreateAccountSetAsync("非法目标");
        var invoices = ApiHarness.ResourcePath(accountSetId, "invoices");
        var id = await CreateAsync(invoices, 2, "P-BAD");

        var resp = await _client.PostAsJsonAsync($"{invoices}/{id}/status", new { status = 2 });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        Assert.Contains("只能在「正常入账」与「暂不入账」之间切换", await resp.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task BulkStatus_SkipsSales_AndExcludesSuspendedFromList()
    {
        var accountSetId = await _h.CreateAccountSetAsync("批量切换");
        var invoices = ApiHarness.ResourcePath(accountSetId, "invoices");
        var p = await CreateAsync(invoices, 2, "B-P");
        var s = await CreateAsync(invoices, 1, "B-S");

        var resp = await _client.PostAsJsonAsync($"{invoices}/bulk-status", new { ids = new[] { p, s }, status = 3 });
        resp.EnsureSuccessStatusCode();
        var result = await resp.Content.ReadFromJsonAsync<BulkStub>(JsonWeb)!;
        Assert.Equal(1, result.Affected); // 仅进项
        Assert.Equal(1, result.Skipped);  // 销项被方向守卫跳过

        // 进项那张已移出默认列表
        Assert.DoesNotContain("B-P", await _client.GetStringAsync($"{invoices}?direction=2"));
    }

    [Fact]
    public async Task Summary_ExcludesSuspended_ForDefaultPurchaseScope()
    {
        var accountSetId = await _h.CreateAccountSetAsync("合计排除");
        var invoices = ApiHarness.ResourcePath(accountSetId, "invoices");
        await CreateAsync(invoices, 2, "N-KEEP"); // 1000 未入账
        await CreateAsync(invoices, 2, "S-CUT", suspended: true); // 1000 但暂缓

        var summary = await _client.GetStringAsync($"{invoices}/summary?direction=2");
        // 默认合计只计正常那张：价税合计应为 1130（含税），且不应等于 2260（含暂缓）。
        Assert.Contains("1130", summary);
    }

    private sealed record BulkStub(int Affected, int Skipped);
}
