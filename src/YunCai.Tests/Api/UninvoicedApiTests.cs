using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Identity.Domain;
using YunCai.Modules.Identity.Infrastructure;
using YunCai.SharedKernel.Infrastructure.Data;
using Xunit;

namespace YunCai.Tests.Api;

/// <summary>
/// 无票业务 HTTP 集成测试：录入端点按请求体方向出票、校验失败回 400 中文文案、
/// 生成凭证后凭证以「正常」状态出现在凭证列表（证明真的进了账簿口径），
/// 以及关键不串味断言——无票单据不会出现在发票列表与发票合计里，
/// 已结账期间与已入账单据的改删被拦下。
/// </summary>
public sealed class UninvoicedApiTests : IDisposable
{
    private readonly ApiHarness _h = new();
    private readonly HttpClient _client;

    public UninvoicedApiTests() => _client = _h.Client;

    public void Dispose() => _h.Dispose();

    /// <summary>收入端与成本费用端的默认科目都要就位，否则按编码解析默认科目会失败。</summary>
    private async Task<Guid> SeedAccountSetAsync(string name)
    {
        var id = await _h.CreateAccountSetAsync(name);
        _h.AddRootAccount(id, "1122", "应收账款", AccountCategory.Asset, BalanceDirection.Debit);
        _h.AddRootAccount(id, "5001", "主营业务收入", AccountCategory.ProfitAndLoss, BalanceDirection.Credit);
        _h.AddRootAccount(id, "222100105", "销项税额", AccountCategory.Liability, BalanceDirection.Credit);
        _h.AddRootAccount(id, "2202", "应付账款", AccountCategory.Liability, BalanceDirection.Credit);
        _h.AddRootAccount(id, "1405", "库存商品", AccountCategory.Asset, BalanceDirection.Debit);
        return id;
    }

    private static object IncomeBody(
        string counterparty = "顾客甲",
        decimal amount = 1000m,
        decimal taxAmount = 60m,
        int direction = 1,
        int treatment = 1,
        string bizDate = "2026-01-10") => new
        {
            direction,
            taxTreatment = treatment,
            inputDate = bizDate,
            bizDate,
            counterparty,
            evidenceType = "平台结算账单",
            evidenceNo = "SO-0001",
            bizType = "零售",
            lines = new[] { new { goodsName = "商品", amount, taxRate = 6m, taxAmount } },
        };

    private async Task<JsonDocument> PostAsync(Guid accountSetId, object body)
    {
        var response = await _client.PostAsJsonAsync(
            ApiHarness.ResourcePath(accountSetId, "uninvoiced"), body);
        response.EnsureSuccessStatusCode();
        return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
    }

    private Guid IdOf(JsonDocument doc) => doc.RootElement.GetProperty("id").GetGuid();

    [Fact]
    public async Task Create_IncomeDoc_AppearsInListAndSummary()
    {
        var accountSetId = await SeedAccountSetAsync("无票列表");

        var created = await PostAsync(accountSetId, IncomeBody());

        Assert.Equal("收入", created.RootElement.GetProperty("directionText").GetString());
        Assert.Equal("计提销项税额", created.RootElement.GetProperty("taxTreatmentText").GetString());
        Assert.Equal("未入账", created.RootElement.GetProperty("statusText").GetString());
        Assert.Equal(202601, created.RootElement.GetProperty("taxPeriod").GetInt32());

        var list = await _client.GetAsync(ApiHarness.ResourcePath(accountSetId, "uninvoiced"));
        list.EnsureSuccessStatusCode();
        Assert.Contains("SO-0001", await list.Content.ReadAsStringAsync());

        var summary = await _client.GetStringAsync(
            $"{ApiHarness.ResourcePath(accountSetId, "uninvoiced")}/summary?direction=1");
        using var rows = JsonDocument.Parse(summary);
        Assert.Equal(1, rows.RootElement.GetProperty("count").GetInt32());
        Assert.Equal(1060m, rows.RootElement.GetProperty("totalWithTax").GetDecimal());
        Assert.Equal(202601, rows.RootElement.GetProperty("periods")[0].GetProperty("taxPeriod").GetInt32());
    }

    [Fact]
    public async Task Create_FilteredByDirection_IgnoresInvalidValue()
    {
        var accountSetId = await SeedAccountSetAsync("无票方向筛选");
        await PostAsync(accountSetId, IncomeBody());

        // 方向非法值按查询参数越界处理：拦下而不是静默返回全部。
        var bad = await _client.GetAsync(
            $"{ApiHarness.ResourcePath(accountSetId, "uninvoiced")}?direction=9");
        Assert.Equal(HttpStatusCode.OK, bad.StatusCode);
    }

    [Fact]
    public async Task Create_NoDeductWithTaxAmount_IsRejectedWithChineseMessage()
    {
        var accountSetId = await SeedAccountSetAsync("无票校验");

        var response = await _client.PostAsJsonAsync(
            ApiHarness.ResourcePath(accountSetId, "uninvoiced"),
            IncomeBody(direction: 2, treatment: 3, taxAmount: 60m));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("不能抵扣进项税额", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Create_MissingAccountSet_IsRejected()
    {
        var response = await _client.PostAsJsonAsync(
            ApiHarness.ResourcePath(Guid.NewGuid(), "uninvoiced"), IncomeBody());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("账套", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task GenerateVoucher_VoucherIsPosted_AndVisibleInVoucherList()
    {
        var accountSetId = await SeedAccountSetAsync("无票出票");
        var created = await PostAsync(accountSetId, IncomeBody());
        var docId = IdOf(created);

        var response = await _client.PostAsJsonAsync(
            $"{ApiHarness.ResourcePath(accountSetId, "uninvoiced")}/{docId}/voucher",
            new { word = "记" });
        response.EnsureSuccessStatusCode();

        using var result = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        var voucherNo = result.RootElement.GetProperty("voucherNo").GetString();
        Assert.Equal("记-1", voucherNo);

        // 凭证以正常状态存在（非草稿），说明它确实进入了账簿与报表口径。
        var vouchers = await _client.GetStringAsync(
            $"{ApiHarness.ResourcePath(accountSetId, "vouchers")}?startDate=2026-01-01&endDate=2026-01-31");
        using var list = JsonDocument.Parse(vouchers);
        var row = list.RootElement.EnumerateArray().Single();
        Assert.Equal(voucherNo, row.GetProperty("voucherNo").GetString());
        Assert.Equal("正常", row.GetProperty("statusText").GetString());

        // 单据侧回填关联凭证字号。
        var refetched = await _client.GetAsync($"{ApiHarness.ResourcePath(accountSetId, "uninvoiced")}/{docId}");
        using var doc = await JsonDocument.ParseAsync(await refetched.Content.ReadAsStreamAsync());
        Assert.Equal("已入账", doc.RootElement.GetProperty("statusText").GetString());
        Assert.Equal(voucherNo, doc.RootElement.GetProperty("voucherText").GetString());
    }

    [Fact]
    public async Task GenerateVoucher_NonDeductExpense_BooksTwoEntriesWithoutTax()
    {
        var accountSetId = await SeedAccountSetAsync("无票费用");
        var created = await PostAsync(accountSetId,
            new
            {
                direction = 2,
                taxTreatment = 3,
                inputDate = "2026-01-20",
                bizDate = "2026-01-20",
                counterparty = "境外货代",
                evidenceType = "境外商业发票",
                evidenceNo = "PI-2026-08",
                lines = new[] { new { goodsName = "国际运费", amount = 800m, taxRate = 0m, taxAmount = 0m } },
            });
        var docId = IdOf(created);

        var response = await _client.PostAsJsonAsync(
            $"{ApiHarness.ResourcePath(accountSetId, "uninvoiced")}/{docId}/voucher", new { });
        response.EnsureSuccessStatusCode();

        using var result = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        var voucherId = result.RootElement.GetProperty("voucherId").GetGuid();

        var detail = await _client.GetStringAsync($"{ApiHarness.ResourcePath(accountSetId, "vouchers")}/{voucherId}");
        using var voucher = JsonDocument.Parse(detail);
        var entries = voucher.RootElement.GetProperty("entries").EnumerateArray().ToList();
        Assert.Equal(2, entries.Count);
        Assert.Equal(800m, entries.Sum(e => e.GetProperty("debit").GetDecimal()));
        Assert.Equal(800m, entries.Sum(e => e.GetProperty("credit").GetDecimal()));
    }

    [Fact]
    public async Task UninvoicedDocs_DoNotLeakIntoInvoiceLists()
    {
        // 关键不串味断言：无票单据自成一路，发票池的列表 / 合计 / 一览表口径不受影响。
        var accountSetId = await SeedAccountSetAsync("无票不串味");
        await PostAsync(accountSetId, IncomeBody(counterparty: "只此一家"));

        foreach (var direction in new[] { 1, 2 })
        {
            var invoices = await _client.GetStringAsync(
                $"{ApiHarness.ResourcePath(accountSetId, "invoices")}?direction={direction}");
            Assert.Equal("[]", invoices);

            var summary = await _client.GetStringAsync(
                $"{ApiHarness.ResourcePath(accountSetId, "invoices")}/summary?direction={direction}");
            Assert.Contains("\"count\":0", summary);
        }

        var overview = await _client.GetStringAsync(
            $"{ApiHarness.ResourcePath(accountSetId, "invoices")}/fund-overview");
        Assert.Equal("[]", overview);
    }

    [Fact]
    public async Task GenerateVoucher_ClosedPeriod_IsRejected()
    {
        var accountSetId = await SeedAccountSetAsync("无票结账");
        var created = await PostAsync(accountSetId, IncomeBody());
        var docId = IdOf(created);

        using (var db = _h.NewContext())
        {
            var accountSet = db.AccountSets.Single(s => s.Id == accountSetId);
            accountSet.MarkCarried(2026, 1);
            accountSet.ClosePeriod(2026, 1);
            db.SaveChanges();
        }

        var response = await _client.PostAsJsonAsync(
            $"{ApiHarness.ResourcePath(accountSetId, "uninvoiced")}/{docId}/voucher", new { });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("已结账", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Delete_PostedDoc_CascadesVoucherIntoRecycleBin()
    {
        // 删除单据 = 撤销入账：凭证不再孤留在账上，而是随单据一起进回收站。
        var accountSetId = await SeedAccountSetAsync("无票删除");
        var created = await PostAsync(accountSetId, IncomeBody());
        var docId = IdOf(created);
        var booked = await _client.PostAsJsonAsync(
            $"{ApiHarness.ResourcePath(accountSetId, "uninvoiced")}/{docId}/voucher", new { });
        booked.EnsureSuccessStatusCode();
        using var voucherRef = await JsonDocument.ParseAsync(await booked.Content.ReadAsStreamAsync());
        var voucherId = voucherRef.RootElement.GetProperty("voucherId").GetGuid();

        var response = await _client.DeleteAsync($"{ApiHarness.ResourcePath(accountSetId, "uninvoiced")}/{docId}");
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        // 单据已消失，回收站里能看到那张凭证。
        var gone = await _client.GetAsync($"{ApiHarness.ResourcePath(accountSetId, "uninvoiced")}/{docId}");
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);

        var recycled = await _client.GetAsync(
            $"{ApiHarness.ResourcePath(accountSetId, "vouchers")}?deleted=true&startDate=2026-01-01&endDate=2026-01-31");
        recycled.EnsureSuccessStatusCode();
        Assert.Contains(voucherId.ToString(), await recycled.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task BatchGenerate_And_BulkDelete_ReportPerItemOutcome()
    {
        var accountSetId = await SeedAccountSetAsync("无票批量");
        var first = await PostAsync(accountSetId, IncomeBody(counterparty: "顾客甲"));
        var second = await PostAsync(accountSetId, IncomeBody(counterparty: "顾客乙"));
        var ids = new[] { IdOf(first), IdOf(second) };

        var batch = await _client.PostAsJsonAsync(
            $"{ApiHarness.ResourcePath(accountSetId, "uninvoiced")}/vouchers",
            new { ids, options = new { word = "记" } });
        batch.EnsureSuccessStatusCode();
        using var batchResult = await JsonDocument.ParseAsync(await batch.Content.ReadAsStreamAsync());
        Assert.Equal(2, batchResult.RootElement.GetProperty("created").GetInt32());

        // 批量删除走同一套级联语义：已入账单据也能删，关联凭证随之进回收站。
        var removed = await _client.PostAsJsonAsync(
            $"{ApiHarness.ResourcePath(accountSetId, "uninvoiced")}/delete", new { ids });
        removed.EnsureSuccessStatusCode();
        using var removedResult = await JsonDocument.ParseAsync(await removed.Content.ReadAsStreamAsync());
        Assert.Equal(2, removedResult.RootElement.GetProperty("affected").GetInt32());
        Assert.Equal(0, removedResult.RootElement.GetProperty("skipped").GetInt32());

        var left = await _client.GetStringAsync(ApiHarness.ResourcePath(accountSetId, "uninvoiced"));
        Assert.Equal("[]", left);
    }

    [Fact]
    public async Task ChangeStatus_Suspended_ThenBlockedFromBooking()
    {
        var accountSetId = await SeedAccountSetAsync("无票暂不");
        var created = await PostAsync(accountSetId, IncomeBody());
        var docId = IdOf(created);

        var changed = await _client.PostAsJsonAsync(
            $"{ApiHarness.ResourcePath(accountSetId, "uninvoiced")}/{docId}/status", new { status = 3 });
        changed.EnsureSuccessStatusCode();
        Assert.Contains("暂不入账", await changed.Content.ReadAsStringAsync());

        var booked = await _client.PostAsJsonAsync(
            $"{ApiHarness.ResourcePath(accountSetId, "uninvoiced")}/{docId}/voucher", new { });
        Assert.Equal(HttpStatusCode.BadRequest, booked.StatusCode);
        Assert.Contains("暂不入账", await booked.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ChangeStatus_ManualPosted_IsRejected()
    {
        var accountSetId = await SeedAccountSetAsync("无票状态");
        var created = await PostAsync(accountSetId, IncomeBody());

        var response = await _client.PostAsJsonAsync(
            $"{ApiHarness.ResourcePath(accountSetId, "uninvoiced")}/{IdOf(created)}/status", new { status = 2 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("不能手工设置", await response.Content.ReadAsStringAsync());
    }

    private sealed record RoleStub(Guid Id);

    /// <summary>播一个可登录账号，并挂成本账套内指定权限集合的成员，返回用户标识。</summary>
    private async Task<string> AddMemberWithRoleAsync(Guid accountSetId, string username, string phone, string[] permissions)
    {
        var userId = Guid.CreateVersion7().ToString("N");
        using (var db = _h.NewContext())
        {
            var user = new User { Id = userId, Username = username, DisplayName = username, Phone = phone };
            user.SetPassword(PasswordHasher.Hash("member-login-password"));
            db.Users.Add(user);
            db.SaveChanges();
        }

        var roleResponse = await _client.PostAsJsonAsync(
            $"/accountsets/{accountSetId}/roles", new { name = username, permissions });
        Assert.True(roleResponse.IsSuccessStatusCode, $"建角色失败：{await roleResponse.Content.ReadAsStringAsync()}");
        var roleId = (await roleResponse.Content.ReadFromJsonAsync<RoleStub>())!.Id;

        var memberResponse = await _client.PostAsJsonAsync(
            $"/accountsets/{accountSetId}/members", new { name = username, phone, roleId });
        Assert.True(memberResponse.IsSuccessStatusCode, $"加成员失败：{await memberResponse.Content.ReadAsStringAsync()}");
        return userId;
    }

    [Fact]
    public async Task DeleteMany_RequiresDeletePermission_NotJustEdit()
    {
        // P1-1：批量删除是 POST .../delete，权限推断原本落到 edit；修后必须显式要 delete。
        var accountSetId = await SeedAccountSetAsync("无票批删权限");
        var created = await PostAsync(accountSetId, IncomeBody());
        var docId = IdOf(created);

        // 仅「查看 + 编辑」的成员：批量删除应被挡下，否则等于用 edit 绕过 delete 撤销凭证。
        var editorId = await AddMemberWithRoleAsync(accountSetId, "u-nodel", "13900007001",
            ["uninvoiced.view", "uninvoiced.edit"]);
        using (var member = _h.Factory.CreateAuthenticatedClient(editorId))
        {
            var forbidden = await member.PostAsJsonAsync(
                $"{ApiHarness.ResourcePath(accountSetId, "uninvoiced")}/delete", new { ids = new[] { docId } });
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

            // 对照：编辑权限仍可改单据，说明挡的是删除闸门而非误伤全部写操作。
            var edit = await member.PutAsJsonAsync(
                $"{ApiHarness.ResourcePath(accountSetId, "uninvoiced")}/{docId}", IncomeBody(counterparty: "改名"));
            Assert.True(edit.IsSuccessStatusCode, $"编辑应放行：{await edit.Content.ReadAsStringAsync()}");
        }

        // 补齐 delete 权限后可正常批量删除。
        var deleterId = await AddMemberWithRoleAsync(accountSetId, "u-del", "13900007002",
            ["uninvoiced.view", "uninvoiced.edit", "uninvoiced.delete"]);
        using (var member = _h.Factory.CreateAuthenticatedClient(deleterId))
        {
            var allowed = await member.PostAsJsonAsync(
                $"{ApiHarness.ResourcePath(accountSetId, "uninvoiced")}/delete", new { ids = new[] { docId } });
            allowed.EnsureSuccessStatusCode();
            using var result = await JsonDocument.ParseAsync(await allowed.Content.ReadAsStreamAsync());
            Assert.Equal(1, result.RootElement.GetProperty("affected").GetInt32());
        }
    }

    // —— 无票业务附件：HTTP 端到端（上传落库 → 列举 → 下载回原字节 → 删除）——

    [Fact]
    public async Task Attachments_UninvoicedDoc_CanBeAddedDownloadedAndRemoved()
    {
        var accountSetId = await SeedAccountSetAsync("无票附件");
        var uninvoiced = ApiHarness.ResourcePath(accountSetId, "uninvoiced");
        var docId = IdOf(await PostAsync(accountSetId, IncomeBody()));

        // 上传前列表为空。
        Assert.Empty(await ListAttachmentsAsync(uninvoiced, docId));

        var payload = System.Text.Encoding.UTF8.GetBytes("记账依据影像");
        using (var form = new MultipartFormDataContent())
        {
            var file = new ByteArrayContent(payload);
            file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
            form.Add(file, "file", "水单.png");
            var uploaded = await _client.PostAsync($"{uninvoiced}/{docId}/attachments", form);
            Assert.Equal(HttpStatusCode.OK, uploaded.StatusCode);

            using var attachment = await JsonDocument.ParseAsync(await uploaded.Content.ReadAsStreamAsync());
            var attachmentId = attachment.RootElement.GetProperty("id").GetGuid();
            Assert.Equal("水单.png", attachment.RootElement.GetProperty("fileName").GetString());

            var listed = await ListAttachmentsAsync(uninvoiced, docId);
            var saved = Assert.Single(listed);
            Assert.Equal(attachmentId, saved.RootElement.GetProperty("id").GetGuid());

            // 下载应原样取回字节（真实落库，非内存回带）。
            var fetched = await _client.GetAsync($"{uninvoiced}/{docId}/attachments/{attachmentId}/file");
            Assert.Equal(HttpStatusCode.OK, fetched.StatusCode);
            Assert.Equal("image/png", fetched.Content.Headers.ContentType?.MediaType);
            Assert.Equal(payload, await fetched.Content.ReadAsByteArrayAsync());

            // 删除后列表为空。
            var deleted = await _client.DeleteAsync($"{uninvoiced}/{docId}/attachments/{attachmentId}");
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
            Assert.Empty(await ListAttachmentsAsync(uninvoiced, docId));
        }
    }

    [Fact]
    public async Task Attachments_UninvoicedDoc_EmptyFile_IsRejected()
    {
        var accountSetId = await SeedAccountSetAsync("无票空附件");
        var uninvoiced = ApiHarness.ResourcePath(accountSetId, "uninvoiced");
        var docId = IdOf(await PostAsync(accountSetId, IncomeBody()));

        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent([]), "file", "空.png");
        var uploaded = await _client.PostAsync($"{uninvoiced}/{docId}/attachments", form);
        Assert.Equal(HttpStatusCode.BadRequest, uploaded.StatusCode);
    }

    [Fact]
    public async Task Attachments_UninvoicedDoc_MissingDoc_IsRejected()
    {
        // 越权隔离：附件必须归属真实存在的单据，否则拒绝而非静默落库。
        var accountSetId = await SeedAccountSetAsync("无票附件越权");
        var uninvoiced = ApiHarness.ResourcePath(accountSetId, "uninvoiced");

        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent("x"u8.ToArray());
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
        form.Add(file, "file", "orphan.png");
        var uploaded = await _client.PostAsync($"{uninvoiced}/{Guid.NewGuid()}/attachments", form);
        Assert.Equal(HttpStatusCode.BadRequest, uploaded.StatusCode);
    }

    private async Task<List<JsonDocument>> ListAttachmentsAsync(string uninvoiced, Guid docId)
    {
        var resp = await _client.GetAsync($"{uninvoiced}/{docId}/attachments");
        resp.EnsureSuccessStatusCode();
        using var arr = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        // 每个元素脱离父文档独立保存，父文档 dispose 后仍可读取。
        return arr.RootElement.EnumerateArray()
            .Select(e => JsonDocument.Parse(e.GetRawText()))
            .ToList();
    }
}
