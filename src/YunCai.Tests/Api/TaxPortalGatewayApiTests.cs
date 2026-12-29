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

    [Theory]
    [InlineData("浙江省")]
    [InlineData("江苏省")]
    [InlineData(null)]
    public async Task CertificateIssue_核对预览并授权_同一原凭证只允许开具一次(string? region)
    {
        const string taxpayerNumber = "000000000000000001";
        const string voucherNo = "000000000000000123";
        var accountSetId = await _h.CreateAccountSetAsync("完税证明授权测试");
        using (var db = _h.NewContext())
        {
            var account = db.AccountSets.Single(item => item.Id == accountSetId);
            account.UpdateTaxInfo(taxpayerNumber, 13m, 25m);
            account.UpdateTaxLoginInfo(region, null, null, null, null);
            await db.SaveChangesAsync();
        }

        var path = $"/TaxPortal/{accountSetId}/certificates/issue-grant";
        var previewId = Guid.NewGuid();
        using var plain = _h.Factory.CreateAuthenticatedClient();
        var unconfirmed = await plain.PostAsJsonAsync(path, new { previewId, voucherNo });
        Assert.Equal((HttpStatusCode)428, unconfirmed.StatusCode);

        async Task<string> IssueGrant(Guid id)
        {
            var response = await _h.Client.PostAsJsonAsync(path, new { previewId = id, voucherNo });
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<YunCai.Modules.Tax.Api.TaxCertificateIssueGrantDto>())!.Grant;
        }

        using var browser = _h.Factory.CreateClient();
        const string consumePath = "/TaxPortal/certificates/consume-issue-grant";
        const string completePath = "/TaxPortal/certificates/complete-issue-grant";
        var request = new { previewId, voucherNo, taxpayerNumber, grant = await IssueGrant(previewId), succeeded = true };
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await browser.PostAsJsonAsync(consumePath, request with { voucherNo = "000000000000000124" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await browser.PostAsJsonAsync(consumePath, request)).StatusCode);
        var retryPreviewId = Guid.NewGuid();
        var retry = request with { previewId = retryPreviewId, grant = await IssueGrant(retryPreviewId) };
        Assert.Equal(HttpStatusCode.Conflict, (await browser.PostAsJsonAsync(consumePath, retry)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await browser.PostAsJsonAsync(completePath, retry)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await browser.PostAsJsonAsync(completePath, request)).StatusCode);

        var tasks = await _h.Client.GetFromJsonAsync<TaxTasksResultDto>($"/TaxPortal/{accountSetId}/tasks");
        var record = Assert.Single(tasks!.Rows);
        Assert.Equal("浏览器开具完税证明", record.Title);
        Assert.Equal("success", record.Status);
    }

    [Fact]
    public async Task BrowserQuery_重复回报_仅保存本账套一条查询任务()
    {
        var accountSetId = await _h.CreateAccountSetAsync("浏览器税局查询");
        var path = $"/TaxPortal/{accountSetId}/tasks/browser-query";
        var requestId = Guid.NewGuid();
        var request = new { requestId, operation = "declarations", succeeded = true, elapsedMs = 100 };
        Assert.Equal(HttpStatusCode.NoContent, (await _h.Client.PostAsJsonAsync(path, request)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _h.Client.PostAsJsonAsync(path, request with { succeeded = false })).StatusCode);

        using var db = _h.NewContext();
        var record = Assert.Single(db.TaxTasks.Where(task => task.AccountSetId == accountSetId));
        Assert.Equal(requestId, record.Id);
        Assert.Equal("浏览器查询申报记录", record.Title);
        Assert.Equal("Success", record.Status.ToString());
        Assert.Equal(ApiHarness.TokenDisplayName, record.UserName);
    }

    [Fact]
    public async Task BrowserQuery_未成功_不登记任务中心记录()
    {
        var accountSetId = await _h.CreateAccountSetAsync("浏览器税局查询未成功");
        var request = new { requestId = Guid.NewGuid(), operation = "declarations", succeeded = false, elapsedMs = 100 };
        Assert.Equal(HttpStatusCode.NoContent, (await _h.Client.PostAsJsonAsync($"/TaxPortal/{accountSetId}/tasks/browser-query", request)).StatusCode);

        using var db = _h.NewContext();
        Assert.DoesNotContain(db.TaxTasks, task => task.AccountSetId == accountSetId);
    }

    [Fact]
    public async Task BrowserQuery_账套不存在_不登记任务()
    {
        var accountSetId = Guid.NewGuid();
        var request = new { requestId = Guid.NewGuid(), operation = "certificates", succeeded = true, elapsedMs = 100 };
        var reply = await _h.Client.PostAsJsonAsync($"/TaxPortal/{accountSetId}/tasks/browser-query", request);
        Assert.Equal(HttpStatusCode.NotFound, reply.StatusCode);

        using var db = _h.NewContext();
        Assert.DoesNotContain(db.TaxTasks, task => task.AccountSetId == accountSetId);
    }

    [Fact]
    public async Task TaxCreditGrade_插件同步保存_规范化并拒绝非法等级()
    {
        var accountSetId = await _h.CreateAccountSetAsync("纳税信用等级账套");
        var path = $"/TaxPortal/{accountSetId}/tax-credit-grade";

        var saved = await _h.Client.PutAsJsonAsync(path, new { taxCreditGrade = " b " });
        saved.EnsureSuccessStatusCode();
        var savedBody = await saved.Content.ReadFromJsonAsync<YunCai.Modules.Tax.Api.TaxCreditGradeDto>();
        Assert.Equal("B", savedBody!.TaxCreditGrade);
        using (var db = _h.NewContext())
        {
            Assert.Equal("B", db.AccountSets.Single(item => item.Id == accountSetId).TaxCreditGrade);
        }

        var invalid = await _h.Client.PutAsJsonAsync(path, new { taxCreditGrade = "E" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using (var db = _h.NewContext())
        {
            Assert.Equal("B", db.AccountSets.Single(item => item.Id == accountSetId).TaxCreditGrade);
        }

        var cleared = await _h.Client.PutAsJsonAsync(path, new { taxCreditGrade = "" });
        cleared.EnsureSuccessStatusCode();
        using (var db = _h.NewContext())
        {
            Assert.Null(db.AccountSets.Single(item => item.Id == accountSetId).TaxCreditGrade);
        }

        Assert.Equal(HttpStatusCode.NotFound,
            (await _h.Client.PutAsJsonAsync($"/TaxPortal/{Guid.NewGuid()}/tax-credit-grade", new { taxCreditGrade = "A" })).StatusCode);
    }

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
