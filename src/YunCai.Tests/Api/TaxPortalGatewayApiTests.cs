using System.Net;
using System.Net.Http.Json;
using YunCai.TaxGateway.Contracts;
using Xunit;
using YunCai.Tests.Support;

namespace YunCai.Tests.Api;

/// <summary>
/// 税局服务拆成独立进程后，主站侧剩下的两条边界：
/// 内部登录态回写接口只认共享密钥（nginx 不反代 /Internal，但进程间调用要能自证），
/// 以及没启用税局服务时对外接口给出中文提示而不是 500。
/// </summary>
public sealed class TaxPortalGatewayApiTests : IDisposable
{
    private const string StatePath = "/Internal/TaxPortalState";
    private const string StorageState =
        "{\"cookies\":[{\"name\":\"SESSION\",\"value\":\"abc123\"}],\"origins\":[]}";

    private readonly ApiHarness _h = new();

    public void Dispose() => _h.Dispose();

    // —— 内部回写接口的密钥闸门 ——

    [Fact]
    public async Task InternalStateEndpoints_WithoutKey_AreUnauthorized()
    {
        var anonymous = _h.Factory.CreateClient();

        var load = await anonymous.PostAsJsonAsync($"{StatePath}/load", LoadRequest(Guid.NewGuid()));
        var save = await anonymous.PostAsJsonAsync($"{StatePath}/save", SaveRequest(Guid.NewGuid()));
        var delete = await anonymous.PostAsJsonAsync($"{StatePath}/delete", DeleteRequest(Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.Unauthorized, load.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, save.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, delete.StatusCode);
    }

    [Fact]
    public async Task InternalStateEndpoints_WithWrongKey_AreUnauthorized()
    {
        var accountSetId = await _h.CreateAccountSetAsync("密钥不匹配");
        var client = GatewayClient("a-completely-different-internal-key-value");

        var response = await client.PostAsJsonAsync($"{StatePath}/save", SaveRequest(accountSetId));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        // 落库必须没发生，否则错的调用方能把别人的登录态顶掉。
        using (var db = _h.NewContext())
        {
            Assert.Empty(db.TaxPortalSessions);
        }
    }

    [Fact]
    public async Task InternalStateEndpoints_WithKey_RoundTripSaveLoadDelete()
    {
        var accountSetId = await _h.CreateAccountSetAsync("登录态回写");
        var client = GatewayClient();

        var save = await client.PostAsJsonAsync($"{StatePath}/save", SaveRequest(accountSetId));
        Assert.Equal(HttpStatusCode.NoContent, save.StatusCode);

        var loaded = await (await client.PostAsJsonAsync($"{StatePath}/load", LoadRequest(accountSetId)))
            .Content.ReadFromJsonAsync<TaxPortalStateLoadResponse>();
        Assert.NotNull(loaded!.State);
        Assert.Equal(StorageState, loaded.State!.StorageState);
        Assert.Equal("https://etax.zhejiang.chinatax.gov.cn:8443/", loaded.State.HomeUrl);

        // 库里只存密文，明文不得落盘。
        string cipher;
        using (var db = _h.NewContext())
        {
            cipher = db.TaxPortalSessions.Single().PayloadCipher;
        }
        Assert.DoesNotContain("SESSION", cipher);
        Assert.DoesNotContain("chinatax", cipher);

        var delete = await client.PostAsJsonAsync($"{StatePath}/delete", DeleteRequest(accountSetId));
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        var afterDelete = await (await client.PostAsJsonAsync($"{StatePath}/load", LoadRequest(accountSetId)))
            .Content.ReadFromJsonAsync<TaxPortalStateLoadResponse>();
        Assert.Null(afterDelete!.State);
    }

    [Fact]
    public async Task InternalStateSave_WithoutStorageState_IsRejected()
    {
        var accountSetId = await _h.CreateAccountSetAsync("空登录态");
        var client = GatewayClient();

        var response = await client.PostAsJsonAsync($"{StatePath}/save", new TaxPortalStateSaveRequest
        {
            AccountSetId = accountSetId,
            UserId = "gateway-test-user",
            Kind = TaxPortalKind.Enterprise,
            StorageState = "",
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("storageState", await response.Content.ReadAsStringAsync());
    }

    // —— 未启用税局服务时的对外表现 ——

    [Fact]
    public async Task TaxKindsWithoutTaxGateway_ReturnsChineseHintInsteadOfError()
    {
        var accountSetId = await _h.CreateAccountSetAsync("未启用报税");

        // 转发入口抛的 InvalidOperationException 必须经 GlobalExceptionHandler 落成 400 中文文案，
        // 这条用例同时兜住「处理器有没有真的挂进管道」——漏挂时这里是 500。
        var response = await _h.Client.GetAsync($"/TaxPortal/{accountSetId}/tax-kinds");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("未启用智能报税服务", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task LocalTaxEndpoints_WorkWithoutTaxGateway()
    {
        var accountSetId = await _h.CreateAccountSetAsync("未启用报税仍可用");

        // 任务台账与个税报表都在主站本地算，不碰税局服务，未启用时照常返回。
        var tasks = await _h.Client.GetAsync($"/TaxPortal/{accountSetId}/tasks");
        var report = await _h.Client.GetAsync($"/TaxPortal/{accountSetId}/iit/report?period=202601");

        Assert.Equal(HttpStatusCode.OK, tasks.StatusCode);
        Assert.Equal(HttpStatusCode.OK, report.StatusCode);
    }

    private HttpClient GatewayClient(string? internalKey = null)    {
        // 内部接口不走用户 JWT，只带约定头；这里用匿名客户端模拟税局服务。
        var client = _h.Factory.CreateClient();
        client.DefaultRequestHeaders.TryAddWithoutValidation(
            TaxGatewayAuth.HeaderName, internalKey ?? ApiTestFactory.TestTaxGatewayInternalKey);
        return client;
    }

    private static TaxPortalStateLoadRequest LoadRequest(Guid accountSetId) => new()
    {
        AccountSetId = accountSetId,
        UserId = "gateway-test-user",
        Kind = TaxPortalKind.Enterprise,
    };

    private static TaxPortalStateDeleteRequest DeleteRequest(Guid accountSetId) => new()
    {
        AccountSetId = accountSetId,
        UserId = "gateway-test-user",
        Kind = TaxPortalKind.Enterprise,
    };

    private static TaxPortalStateSaveRequest SaveRequest(Guid accountSetId) => new()
    {
        AccountSetId = accountSetId,
        UserId = "gateway-test-user",
        Kind = TaxPortalKind.Enterprise,
        StorageState = StorageState,
        HomeUrl = "https://etax.zhejiang.chinatax.gov.cn:8443/",
    };
}
