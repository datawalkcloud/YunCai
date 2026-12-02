using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using YunCai.Modules.Accounting.Domain;
using Xunit;

namespace YunCai.Tests.Api;

/// <summary>
/// 费用单据 HTTP 集成测试：锁住控制器边界的承诺——
/// 已入账单据的改 / 删 / 重复出票都是 400 + 可操作中文文案（不是 500）；
/// 改删不存在的单据与跨账套访问返回 404；
/// 导出文件可原样回传导入（真实走 NPOI 表头映射），坏文件与缺文件按 400 友好拒绝且不泄堆栈；
/// 批量删除逐条报跳过原因、已入账单据不受影响。</summary>
public sealed class ExpensesApiTests : IDisposable
{
    private const string XlsxContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private const string Controller = "ExpenseBills";

    private readonly ApiHarness _h = new();
    private readonly HttpClient _client;

    public ExpensesApiTests() => _client = _h.Client;

    public void Dispose() => _h.Dispose();

    private static string Path(Guid accountSetId) => ApiHarness.ResourcePath(accountSetId, Controller);

    private static readonly JsonSerializerOptions JsonWeb = new(JsonSerializerDefaults.Web);

    /// <summary>建一个账套并备好费用科目 / 对方科目 / 进项税额科目，返回账套与三个科目标识。</summary>
    private async Task<(Guid SetId, Guid Expense, Guid Counter, Guid Tax)> SeedBookAsync(string name)
    {
        var id = await _h.CreateAccountSetAsync(name);
        var expense = _h.AddRootAccount(id, "6602", "管理费用", AccountCategory.ProfitAndLoss, BalanceDirection.Debit);
        var counter = _h.AddRootAccount(id, "1002", "银行存款");
        var tax = _h.AddRootAccount(id, "2221", "应交税费", AccountCategory.Liability, BalanceDirection.Credit);
        return (id, expense, counter, tax);
    }

    private async Task<BillStub> CreateBillAsync(
        Guid accountSetId,
        decimal amount = 113m,
        decimal tax = 13m,
        string billNo = "FY-0001",
        string date = "2026-02-10")
    {
        var response = await _client.PostAsJsonAsync(Path(accountSetId), new
        {
            billNo,
            billDate = date,
            reason = "办公费报销",
            expenseType = "办公费",
            payee = "张三",
            settleMethod = "银行转账",
            amount,
            deductibleTax = tax,
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<BillStub>())!;
    }

    [Fact]
    public async Task CreateBill_ReturnsNetAmountAndStatusTextForRegisteredBill()
    {
        var (id, _, _, _) = await SeedBookAsync("费用边界");

        var bill = await CreateBillAsync(id);

        Assert.Equal("FY-0001", bill.BillNo);
        // 前端列表直接显示这两列，口径必须由后端算好
        Assert.Equal(100m, bill.NetAmount);
        Assert.Equal("已登记", bill.StatusText);
        Assert.Null(bill.VoucherText);
    }

    [Fact]
    public async Task CreateBill_TaxNotLessThanAmount_Returns400WithChineseReason()
    {
        var (id, _, _, _) = await SeedBookAsync("费用校验");

        var response = await _client.PostAsJsonAsync(Path(id), new
        {
            billNo = "FY-0001",
            billDate = "2026-02-10",
            reason = "办公费报销",
            expenseType = "办公费",
            amount = 100m,
            deductibleTax = 100m,
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("可抵扣税额必须小于单据金额", body);
        Assert.DoesNotContain("at YunCai", body);
    }

    [Fact]
    public async Task GenerateVoucher_ReturnsVoucherTextAndFlipsBillToPosted()
    {
        var (id, expense, counter, tax) = await SeedBookAsync("费用出票");
        var bill = await CreateBillAsync(id);

        var response = await _client.PostAsJsonAsync($"{Path(id)}/{bill.Id}/voucher", new
        {
            expenseAccountId = expense,
            counterAccountId = counter,
            taxAccountId = tax,
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<VoucherResultStub>();
        Assert.Equal("记-1", result!.VoucherText);

        var listedRows = (await _client.GetFromJsonAsync<List<BillStub>>(Path(id)))!;
        var listed = Assert.Single(listedRows);
        Assert.Equal("已入账", listed.StatusText);
        Assert.Equal("记-1", listed.VoucherText);
    }

    [Fact]
    public async Task GenerateVoucher_TwiceForSameBill_Returns400Not500()
    {
        var (id, expense, counter, tax) = await SeedBookAsync("费用重复出票");
        var bill = await CreateBillAsync(id);
        await _client.PostAsJsonAsync($"{Path(id)}/{bill.Id}/voucher", new
        {
            expenseAccountId = expense,
            counterAccountId = counter,
            taxAccountId = tax,
        });

        var second = await _client.PostAsJsonAsync($"{Path(id)}/{bill.Id}/voucher", new
        {
            expenseAccountId = expense,
            counterAccountId = counter,
            taxAccountId = tax,
        });

        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
        Assert.Contains("请勿重复生成", await second.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task UpdateBill_AfterVoucherGenerated_Returns400TellingToDeleteVoucherFirst()
    {
        var (id, expense, counter, tax) = await SeedBookAsync("费用入账后改单");
        var bill = await CreateBillAsync(id);
        await _client.PostAsJsonAsync($"{Path(id)}/{bill.Id}/voucher", new
        {
            expenseAccountId = expense,
            counterAccountId = counter,
            taxAccountId = tax,
        });

        var update = await _client.PutAsJsonAsync($"{Path(id)}/{bill.Id}", new
        {
            billNo = "FY-0001",
            billDate = "2026-02-10",
            reason = "改后的事由",
            expenseType = "办公费",
            amount = 999m,
            deductibleTax = 0m,
        });
        var delete = await _client.DeleteAsync($"{Path(id)}/{bill.Id}");

        Assert.Equal(HttpStatusCode.BadRequest, update.StatusCode);
        Assert.Contains("请先删除凭证再修改", await update.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, delete.StatusCode);
        var rejectedMessage = await delete.Content.ReadAsStringAsync();
        Assert.Contains("请先删除凭证再删除单据", rejectedMessage);
        // 被拦下的请求不能留下半成品：单据仍是原金额
        var listedRows = (await _client.GetFromJsonAsync<List<BillStub>>(Path(id)))!;
        var listed = Assert.Single(listedRows);
        Assert.Equal(113m, listed.Amount);
    }

    [Fact]
    public async Task UpdateAndDelete_MissingBill_Return404()
    {
        var (id, _, _, _) = await SeedBookAsync("费用缺失单据");
        var body = new
        {
            billNo = "FY-0009",
            billDate = "2026-02-10",
            reason = "不存在",
            expenseType = "办公费",
            amount = 10m,
            deductibleTax = 0m,
        };

        var update = await _client.PutAsJsonAsync($"{Path(id)}/{Guid.NewGuid()}", body);
        var delete = await _client.DeleteAsync($"{Path(id)}/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, update.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
    }

    [Fact]
    public async Task BillFromAnotherAccountSet_IsNotReachableByPath()
    {
        var (a, _, _, _) = await SeedBookAsync("账套A费用");
        var (b, _, _, _) = await SeedBookAsync("账套B费用");
        var bill = await CreateBillAsync(a);

        var crossDelete = await _client.DeleteAsync($"{Path(b)}/{bill.Id}");
        var crossUpdate = await _client.PutAsJsonAsync($"{Path(b)}/{bill.Id}", new
        {
            billNo = "FY-0001",
            billDate = "2026-02-10",
            reason = "跨账套改单",
            expenseType = "办公费",
            amount = 10m,
            deductibleTax = 0m,
        });

        Assert.Equal(HttpStatusCode.NotFound, crossDelete.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, crossUpdate.StatusCode);
        Assert.Empty(await _client.GetFromJsonAsync<List<BillStub>>(Path(b)));
        Assert.Single(await _client.GetFromJsonAsync<List<BillStub>>(Path(a)));
    }

    [Fact]
    public async Task BulkDelete_MixedIds_ReportsSkippedPostedBillAndKeepsIt()
    {
        var (id, expense, counter, tax) = await SeedBookAsync("费用批量删除");
        var posted = await CreateBillAsync(id, billNo: "FY-0001");
        var registered = await CreateBillAsync(id, billNo: "FY-0002");
        await _client.PostAsJsonAsync($"{Path(id)}/{posted.Id}/voucher", new
        {
            expenseAccountId = expense,
            counterAccountId = counter,
            taxAccountId = tax,
        });

        var response = await _client.PostAsJsonAsync($"{Path(id)}/bulk-delete", new
        {
            ids = new[] { posted.Id, registered.Id, Guid.NewGuid() },
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<BulkResultStub>();
        Assert.Equal(1, result!.Affected);
        Assert.Equal(2, result.Skipped);
        var message = Assert.Single(result.Messages);
        Assert.Contains("请先删除凭证再删除单据", message);
        Assert.Equal("已入账", (await _client.GetFromJsonAsync<List<BillStub>>(Path(id)))!.Single().StatusText);
    }

    [Fact]
    public async Task Export_ThenUploadSameFile_IsIdempotentThroughTheRealExcelReader()
    {
        var (id, _, _, _) = await SeedBookAsync("费用导出回传");
        await CreateBillAsync(id, billNo: "FY-0001", amount: 226m, tax: 26m);
        await CreateBillAsync(id, billNo: "FY-0002", amount: 113m, tax: 13m);

        var export = await _client.GetAsync($"{Path(id)}/export");
        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
        Assert.Equal(XlsxContentType, export.Content.Headers.ContentType!.MediaType);
        var xlsx = await export.Content.ReadAsByteArrayAsync();

        var upload = new MultipartFormDataContent { { new ByteArrayContent(xlsx), "file", "费用单据.xlsx" } };
        var reimported = await _client.PostAsync($"{Path(id)}/import", upload);

        Assert.Equal(HttpStatusCode.OK, reimported.StatusCode);
        var result = await reimported.Content.ReadFromJsonAsync<ImportResultStub>(JsonWeb);
        // 导出文件原样回传：既不新建也不报错，说明导出的列名与日期格式真能被导入侧读回去
        Assert.Equal(0, result!.Imported);
        Assert.Equal(2, result.Updated);
        Assert.Empty(result.Failures);
        var bills = (await _client.GetFromJsonAsync<List<BillStub>>(Path(id)))!;
        Assert.Equal(2, bills!.Count);
        Assert.Equal(226m, bills.Single(b => b.BillNo == "FY-0001").Amount);
        Assert.Equal(113m, bills.Single(b => b.BillNo == "FY-0002").Amount);
    }

    [Fact]
    public async Task ImportTemplate_EndpointProducesReadableWorkbook()
    {
        var (id, _, _, _) = await SeedBookAsync("费用导入模板");

        var response = await _client.GetAsync($"{Path(id)}/import-template");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(XlsxContentType, response.Content.Headers.ContentType!.MediaType);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.True(bytes.Length > 1024, "模板文件过小，不像真实的 xlsx");
    }

    [Fact]
    public async Task Import_ZeroLengthOrGarbageFile_Returns400WithoutLeakingStack()
    {
        var (id, _, _, _) = await SeedBookAsync("费用导入拦截");

        var empty = await _client.PostAsync($"{Path(id)}/import",
            new MultipartFormDataContent { { new ByteArrayContent([]), "file", "空.xlsx" } });
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        Assert.Contains("请选择要导入的文件", await empty.Content.ReadAsStringAsync());

        var garbage = await _client.PostAsync($"{Path(id)}/import",
            new MultipartFormDataContent { { new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes("这不是 Excel")), "file", "坏文件.xlsx" } });
        var garbageBody = await garbage.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.BadRequest, garbage.StatusCode);
        Assert.Contains("文件读取失败", garbageBody);
        Assert.DoesNotContain("at YunCai", garbageBody);

        Assert.Empty(await _client.GetFromJsonAsync<List<BillStub>>(Path(id)));
    }

    [Fact]
    public async Task Summary_EndpointTotalsOverpostedAndRegisteredBills()
    {
        var (id, expense, counter, tax) = await SeedBookAsync("费用合计");
        await CreateBillAsync(id, billNo: "FY-0001", amount: 226m, tax: 26m);
        var second = await CreateBillAsync(id, billNo: "FY-0002", amount: 113m, tax: 13m);
        await _client.PostAsJsonAsync($"{Path(id)}/{second.Id}/voucher", new
        {
            expenseAccountId = expense,
            counterAccountId = counter,
            taxAccountId = tax,
        });

        var summary = await _client.GetFromJsonAsync<SummaryStub>($"{Path(id)}/summary");

        Assert.Equal(2, summary!.Count);
        Assert.Equal(339m, summary.TotalAmount);
        Assert.Equal(39m, summary.TotalDeductibleTax);
    }

    private sealed record BillStub(
        Guid Id,
        string BillNo,
        DateOnly BillDate,
        string Reason,
        string ExpenseType,
        decimal Amount,
        decimal DeductibleTax,
        decimal NetAmount,
        string StatusText,
        Guid? VoucherId,
        string? VoucherText);

    private sealed record VoucherResultStub(string VoucherText);

    private sealed record BulkResultStub(int Affected, int Skipped, List<string> Messages);

    private sealed record ImportResultStub(int Imported, int Updated, List<ImportFailureStub> Failures);

    private sealed record ImportFailureStub(int Row, string Reason);

    private sealed record SummaryStub(int Count, decimal TotalAmount, decimal TotalDeductibleTax);
}
