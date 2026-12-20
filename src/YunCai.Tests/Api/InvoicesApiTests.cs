using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;
using YunCai.Modules.Accounting.Domain;

namespace YunCai.Tests.Api;

/// <summary>
/// 发票 HTTP 集成测试：?direction= 是查询串里的裸 int，缺省时模型绑定给 0，
/// 而 InvoiceDirection 只有 1（销项）/ 2（进项）——0 落库后两侧列表都查不到，
/// 生成凭证还会静默按进项模板走（借贷方向与销项相反）。写入口必须直接拒掉。
/// </summary>
public sealed class InvoicesApiTests : IDisposable
{
    private readonly ApiHarness _h = new();
    private readonly HttpClient _client;

    public InvoicesApiTests() => _client = _h.Client;

    public void Dispose() => _h.Dispose();

    private static object SalesInvoiceBody(string invoiceNo) => new
    {
        invoiceType = "增值税专用发票",
        inputDate = "2026-01-10",
        issueDate = "2026-01-10",
        invoiceNo,
        partnerName = "甲公司",
        lines = new[] { new { goodsName = "服务", amount = 1000m, taxRate = 6m, taxAmount = 60m } },
    };

    [Fact]
    public async Task Create_MissingDirection_IsRejected()
    {
        var accountSetId = await _h.CreateAccountSetAsync("发票方向缺省");
        var response = await _client.PostAsJsonAsync(
            ApiHarness.ResourcePath(accountSetId, "invoices"), SalesInvoiceBody("NO-DIR"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("发票方向", await response.Content.ReadAsStringAsync());

        // 被拒的那张不得半落库：按两个方向都查不到它
        foreach (var direction in new[] { 1, 2 })
        {
            var list = await _client.GetAsync(
                $"{ApiHarness.ResourcePath(accountSetId, "invoices")}?direction={direction}");
            list.EnsureSuccessStatusCode();
            Assert.DoesNotContain("NO-DIR", await list.Content.ReadAsStringAsync());
        }
    }

    [Fact]
    public async Task Create_UnknownDirection_IsRejected()
    {
        var accountSetId = await _h.CreateAccountSetAsync("发票方向越界");
        var response = await _client.PostAsJsonAsync(
            $"{ApiHarness.ResourcePath(accountSetId, "invoices")}?direction=9", SalesInvoiceBody("NO-NINE"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("发票方向", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Create_SalesDirection_AppearsOnlyInSalesList()
    {
        var accountSetId = await _h.CreateAccountSetAsync("发票销项");
        var created = await _client.PostAsJsonAsync(
            $"{ApiHarness.ResourcePath(accountSetId, "invoices")}?direction=1", SalesInvoiceBody("SALES-01"));
        Assert.True(created.StatusCode is HttpStatusCode.OK or HttpStatusCode.Created,
            await created.Content.ReadAsStringAsync());

        var sales = await _client.GetStringAsync(
            $"{ApiHarness.ResourcePath(accountSetId, "invoices")}?direction=1");
        Assert.Contains("SALES-01", sales);
        var purchase = await _client.GetStringAsync(
            $"{ApiHarness.ResourcePath(accountSetId, "invoices")}?direction=2");
        Assert.DoesNotContain("SALES-01", purchase);

        // 反向对照：删除后两张列表都不该再出现，否则上面的 Contains 可能只是恒真
        var body = await created.Content.ReadAsStringAsync();
        var id = System.Text.Json.JsonSerializer.Deserialize<InvoiceStub>(body, JsonWeb)!.Id;
        await _client.DeleteAsync($"{ApiHarness.ResourcePath(accountSetId, "invoices")}/{id}");
        Assert.DoesNotContain("SALES-01", await _client.GetStringAsync(
            $"{ApiHarness.ResourcePath(accountSetId, "invoices")}?direction=1"));
    }

    private static readonly System.Text.Json.JsonSerializerOptions JsonWeb =
        new(System.Text.Json.JsonSerializerDefaults.Web);

    private sealed record InvoiceStub(Guid Id);

    // —— 补票冲销：HTTP 端到端（路由 + 序列化 + 落库状态）——

    private static object UninvoicedBody(string partner, decimal amount, decimal tax) => new
    {
        invoiceType = "未开具发票",
        inputDate = "2026-01-10",
        issueDate = "2026-01-10",
        invoiceNo = "",
        partnerName = partner,
        lines = new[] { new { goodsName = "虚拟产品服务", amount, taxRate = 13m, taxAmount = tax } },
    };

    private static object RealBody(string invoiceNo, string partner, decimal amount, decimal tax) => new
    {
        invoiceType = "增值税专用发票",
        inputDate = "2026-01-10",
        issueDate = "2026-01-10",
        invoiceNo,
        partnerName = partner,
        lines = new[] { new { goodsName = "商品", amount, taxRate = 13m, taxAmount = tax } },
    };

    [Fact]
    public async Task OffsetSuggestion_And_Offset_EndToEnd()
    {
        var accountSetId = await _h.CreateAccountSetAsync("补票冲销");
        var invoices = ApiHarness.ResourcePath(accountSetId, "invoices");

        // 同客户 + 同月 + 同价税合计的未开票收入与真实发票。
        var wkResp = await _client.PostAsJsonAsync($"{invoices}?direction=1", UninvoicedBody("顾客", 1000m, 130m));
        wkResp.EnsureSuccessStatusCode();
        var realResp = await _client.PostAsJsonAsync($"{invoices}?direction=1", RealBody("REAL-API-01", "顾客", 1000m, 130m));
        realResp.EnsureSuccessStatusCode();

        // 建议端点应把两者配对。
        var suggestions = await _client.GetStringAsync($"{invoices}/offset-suggestions");
        Assert.Contains("REAL-API-01", suggestions);
        Assert.Contains("WK202601-1", suggestions);

        var wkId = System.Text.Json.JsonSerializer.Deserialize<InvoiceStub>(
            await wkResp.Content.ReadAsStringAsync(), JsonWeb)!.Id;
        var realId = System.Text.Json.JsonSerializer.Deserialize<InvoiceStub>(
            await realResp.Content.ReadAsStringAsync(), JsonWeb)!.Id;

        // 执行冲销。
        var offset = await _client.PostAsJsonAsync($"{invoices}/offset",
            new { realInvoiceId = realId, uninvoicedIds = new[] { wkId } });
        offset.EnsureSuccessStatusCode();

        // 未开票行状态变为「已补票」。
        var list = await _client.GetStringAsync($"{invoices}?direction=1");
        Assert.Contains("已补票", list);
    }

    // —— 智能生成凭证：HTTP 端到端（预览返回建议与标识 → 携标识批量出票 → 状态回写）——

    [Fact]
    public async Task VoucherPreview_ThenSmartGenerate_EndToEnd()
    {
        var accountSetId = await _h.CreateAccountSetAsync("发票智能出票");
        _h.AddRootAccount(accountSetId, "1122", "应收账款");
        _h.AddRootAccount(accountSetId, "5001", "主营业务收入", AccountCategory.ProfitAndLoss, BalanceDirection.Credit);
        var taxParent = _h.AddRootAccount(accountSetId, "2221", "应交税费", AccountCategory.Liability, BalanceDirection.Credit);
        var vat = _h.AddChildAccount(taxParent, "222101", "应交增值税");
        _h.AddChildAccount(vat, "22210101", "销项税额");

        var invoices = ApiHarness.ResourcePath(accountSetId, "invoices");
        var created = await _client.PostAsJsonAsync($"{invoices}?direction=1", SalesInvoiceBody("SMART-01"));
        created.EnsureSuccessStatusCode();
        var invoiceId = JsonSerializer.Deserialize<InvoiceStub>(
            await created.Content.ReadAsStringAsync(), JsonWeb)!.Id;

        var previewResp = await _client.PostAsJsonAsync($"{invoices}/voucher-preview", new { ids = new[] { invoiceId } });
        previewResp.EnsureSuccessStatusCode();
        using var previewDoc = JsonDocument.Parse(await previewResp.Content.ReadAsStringAsync());
        var token = previewDoc.RootElement.GetProperty("token").GetString()!;
        Assert.NotEmpty(token);
        var row = previewDoc.RootElement.GetProperty("suggestions")[0];
        Assert.True(row.GetProperty("eligible").GetBoolean());
        Assert.Contains("销项税额", row.GetProperty("taxAccountText").GetString());
        Assert.True(previewDoc.RootElement.GetProperty("accounts").GetArrayLength() >= 3);

        // 预览后再用相同内容生成：携预览标识逐张出票成功，返回凭证字号并回写发票为已入账。
        var generated = await _client.PostAsJsonAsync($"{invoices}/vouchers", new
        {
            ids = new[] { invoiceId },
            previewToken = token,
            options = new { word = "记" },
        });
        generated.EnsureSuccessStatusCode();
        using var genDoc = JsonDocument.Parse(await generated.Content.ReadAsStringAsync());
        Assert.Equal(1, genDoc.RootElement.GetProperty("created").GetInt32());
        Assert.Equal("记-1", genDoc.RootElement.GetProperty("vouchers")[0].GetProperty("voucherNo").GetString());
        Assert.Contains("已入账", await _client.GetStringAsync($"{invoices}?direction=1"));

        // 已变更的预览标识（发票已入账）必须被拒绝，不得重复出票。
        var stale = await _client.PostAsJsonAsync($"{invoices}/vouchers", new
        {
            ids = new[] { invoiceId },
            previewToken = token,
        });
        Assert.Equal(HttpStatusCode.BadRequest, stale.StatusCode);
        Assert.Contains("重新预览", await stale.Content.ReadAsStringAsync());
    }

    // —— 发票附件：HTTP 端到端（上传落库 → 列举 → 下载回原字节 → 删除）——

    [Fact]
    public async Task Attachments_Invoice_CanBeAddedDownloadedAndRemoved()
    {
        var accountSetId = await _h.CreateAccountSetAsync("发票附件");
        var invoices = ApiHarness.ResourcePath(accountSetId, "invoices");

        var created = await _client.PostAsJsonAsync($"{invoices}?direction=1", SalesInvoiceBody("ATTACH-01"));
        created.EnsureSuccessStatusCode();
        var invoiceId = System.Text.Json.JsonSerializer.Deserialize<InvoiceStub>(
            await created.Content.ReadAsStringAsync(), JsonWeb)!.Id;

        // 上传前列表为空。
        Assert.Empty(await ListAttachmentsAsync(invoices, invoiceId));

        var payload = System.Text.Encoding.UTF8.GetBytes("发票留存单据影像");
        using (var form = new MultipartFormDataContent())
        {
            var file = new ByteArrayContent(payload);
            file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
            form.Add(file, "file", "发票.png");
            var uploaded = await _client.PostAsync($"{invoices}/{invoiceId}/attachments", form);
            Assert.Equal(HttpStatusCode.OK, uploaded.StatusCode);
            var attachment = await uploaded.Content.ReadFromJsonAsync<AttachmentStub>();
            Assert.Equal("发票.png", attachment!.FileName);

            var listed = await ListAttachmentsAsync(invoices, invoiceId);
            var saved = Assert.Single(listed);
            Assert.Equal(attachment.Id, saved.Id);

            // 下载应原样取回字节（真实落库，非内存回带）。
            var fetched = await _client.GetAsync($"{invoices}/{invoiceId}/attachments/{attachment.Id}/file");
            Assert.Equal(HttpStatusCode.OK, fetched.StatusCode);
            Assert.Equal("image/png", fetched.Content.Headers.ContentType?.MediaType);
            Assert.Equal(payload, await fetched.Content.ReadAsByteArrayAsync());

            // 删除后列表为空。
            var deleted = await _client.DeleteAsync($"{invoices}/{invoiceId}/attachments/{attachment.Id}");
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
            Assert.Empty(await ListAttachmentsAsync(invoices, invoiceId));
        }
    }

    [Fact]
    public async Task Attachments_EmptyFile_IsRejected()
    {
        var accountSetId = await _h.CreateAccountSetAsync("发票空附件");
        var invoices = ApiHarness.ResourcePath(accountSetId, "invoices");
        var created = await _client.PostAsJsonAsync($"{invoices}?direction=1", SalesInvoiceBody("ATTACH-EMPTY"));
        created.EnsureSuccessStatusCode();
        var invoiceId = System.Text.Json.JsonSerializer.Deserialize<InvoiceStub>(
            await created.Content.ReadAsStringAsync(), JsonWeb)!.Id;

        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent([]), "file", "空.png");
        var uploaded = await _client.PostAsync($"{invoices}/{invoiceId}/attachments", form);
        Assert.Equal(HttpStatusCode.BadRequest, uploaded.StatusCode);
    }

    private async Task<List<AttachmentStub>> ListAttachmentsAsync(string invoices, Guid invoiceId)
    {
        var resp = await _client.GetAsync($"{invoices}/{invoiceId}/attachments");
        resp.EnsureSuccessStatusCode();
        return (await resp.Content.ReadFromJsonAsync<List<AttachmentStub>>(JsonWeb))!;
    }

    private sealed record AttachmentStub(Guid Id, string FileName, string ContentType, long SizeBytes);
}
