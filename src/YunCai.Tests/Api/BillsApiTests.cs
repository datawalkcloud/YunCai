using System.Net;
using System.Net.Http.Json;
using MiniExcelLibs;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Api;

/// <summary>
/// 票据台账接口测试：锁定 HTTP 边界才有的行为——日期区间查询串的绑定、导出列与导入读表严格对齐
/// （导出原样回传到新账套必须全量成功）、票面附件的 multipart 往返、以及批量出票按命中数返回。
/// </summary>
public sealed class BillsApiTests : IDisposable
{
    private const string Controller = "Bills";
    private readonly ApiHarness _harness = new();

    public void Dispose() => _harness.Dispose();

    private static string Path(Guid id) => ApiHarness.ResourcePath(id, Controller);

    private async Task<BillStub> CreateAsync(Guid set, string billNo, string issueDate = "2026-01-05", decimal amount = 11300m, int kind = 1, bool transferable = true, string? dueDate = "2026-07-05")
    {
        var response = await _harness.Client.PostAsJsonAsync(Path(set), new
        {
            category = "销售收款",
            issueDate,
            billNo,
            amount,
            kind,
            dueDate,
            drawer = "杭州示例出票有限公司",
            payee = "杭州示例科技有限公司",
            acceptor = "中国工商银行杭州分行",
            transferable,
            remark = "台账测试",
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<BillStub>())!;
    }

    private async Task<List<BillStub>> GetBillsAsync(Guid set, string query = "")
    {
        var response = await _harness.Client.GetAsync($"{Path(set)}{query}");
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<List<BillStub>>())!;
    }

    [Fact]
    public async Task Create_ThenList_CarriesTheTextColumnsTheTableRenders()
    {
        var set = await _harness.CreateAccountSetAsync("票据列表");

        var bill = await CreateAsync(set, "31000001", kind: 3, transferable: false);

        var row = Assert.Single(await GetBillsAsync(set));
        Assert.Equal(bill.Id, row.Id);
        // 页面直接渲染这三列文案，后端漏映射就是空白格
        Assert.Equal("支票", row.KindText);
        Assert.Equal("提示收票已签收", row.StatusText);
        Assert.False(row.Transferable);
        Assert.Equal(0, row.AttachmentCount);
        Assert.Null(row.VoucherNo);
        Assert.Equal(new DateOnly(2026, 7, 5), row.DueDate);
    }

    [Fact]
    public async Task GetRange_DateFilter_CutsByIssueDateInclusive()
    {
        var set = await _harness.CreateAccountSetAsync("票据区间");
        await CreateAsync(set, "一月票", issueDate: "2026-01-05");
        await CreateAsync(set, "二月票", issueDate: "2026-02-05");
        await CreateAsync(set, "三月票", issueDate: "2026-03-05");

        var jan = await GetBillsAsync(set, "?startDate=2026-01-01&endDate=2026-01-31");
        var through = await GetBillsAsync(set, "?startDate=2026-02-05&endDate=2026-03-05");

        // 边界日必须含在内：截止日写成当天却查不到当天的票，是最常见的区间off-by-one
        Assert.Equal(["一月票"], jan.Select(b => b.BillNo).ToArray());
        Assert.Equal(["三月票", "二月票"], through.Select(b => b.BillNo).ToArray());
    }

    [Fact]
    public async Task Create_DuplicateBillNo_Returns400NamingTheNumber()
    {
        var set = await _harness.CreateAccountSetAsync("票据重号");
        await CreateAsync(set, "31000002");

        var response = await _harness.Client.PostAsJsonAsync(Path(set), new { issueDate = "2026-01-06", billNo = "31000002", amount = 100m });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("「31000002」已存在", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Create_DueDateBeforeIssueDate_Returns400WithChineseReason()
    {
        var set = await _harness.CreateAccountSetAsync("票据到期日倒挂");

        var response = await _harness.Client.PostAsJsonAsync(Path(set), new { issueDate = "2026-05-10", billNo = "31000003", amount = 100m, dueDate = "2026-05-01" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        Assert.Contains("到期日", text);
        Assert.DoesNotContain("StackTrace", text);
    }

    [Fact]
    public async Task Update_ForMissingOrForeignBill_IsNotSilentlyApplied()
    {
        var owner = await _harness.CreateAccountSetAsync("票据甲账套");
        var other = await _harness.CreateAccountSetAsync("票据乙账套");
        var bill = await CreateAsync(owner, "归属甲的票");

        var missing = await _harness.Client.PutAsJsonAsync($"{Path(owner)}/{Guid.NewGuid()}", new { issueDate = "2026-01-05", billNo = "任意", amount = 1m });
        var foreign = await _harness.Client.PutAsJsonAsync($"{Path(other)}/{bill.Id}", new { issueDate = "2026-01-05", billNo = "归属甲的票", amount = 999m });

        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        // 跨账套的票据 id 在本账套改不到，且不能被当成 400 的服务器错误
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.Equal(11300m, (await GetBillsAsync(owner)).Single().Amount);
    }

    [Fact]
    public async Task Void_IsTerminal_AndFurtherChangeOrDeleteIsRejected()
    {
        var set = await _harness.CreateAccountSetAsync("票据作废");
        var bill = await CreateAsync(set, "待作废的票");

        var voided = await _harness.Client.PostAsJsonAsync($"{Path(set)}/{bill.Id}/status", new { status = 6 });
        voided.EnsureSuccessStatusCode();

        var again = await _harness.Client.PostAsJsonAsync($"{Path(set)}/{bill.Id}/status", new { status = 1 });
        var endorse = await _harness.Client.PostAsync($"{Path(set)}/{bill.Id}/endorse", null);

        Assert.Equal("已作废", (await voided.Content.ReadFromJsonAsync<BillStub>())!.StatusText);
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, endorse.StatusCode);
    }

    [Fact]
    public async Task Collect_Endpoint_FlipsToListStatusCleared()
    {
        var set = await _harness.CreateAccountSetAsync("票据收款");
        var bill = await CreateAsync(set, "已收款的票");

        var response = await _harness.Client.PostAsync($"{Path(set)}/{bill.Id}/collect", null);
        response.EnsureSuccessStatusCode();

        var collected = await response.Content.ReadFromJsonAsync<BillStub>();
        Assert.Equal("票据已结清", collected!.StatusText);
        Assert.Equal(5, collected.Status);

        // 重复收款要在页面上报错，不能静默返回成功
        var repeat = await _harness.Client.PostAsync($"{Path(set)}/{bill.Id}/collect", null);
        Assert.Equal(HttpStatusCode.BadRequest, repeat.StatusCode);
    }

    [Fact]
    public async Task Endorse_NonTransferableBill_IsRejectedWithReason()
    {
        var set = await _harness.CreateAccountSetAsync("票据不可转让");
        var bill = await CreateAsync(set, "标注不得转让的票", transferable: false);

        var response = await _harness.Client.PostAsync($"{Path(set)}/{bill.Id}/endorse", null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("转让", await response.Content.ReadAsStringAsync());
        Assert.Equal("提示收票已签收", (await GetBillsAsync(set)).Single().StatusText);
    }

    [Fact]
    public async Task GenerateVouchers_ReturnsCreatedAndSkippedCountsAndFillsVoucherNo()
    {
        var set = await _harness.CreateAccountSetAsync("票据出票");
        _harness.AddRootAccount(set, "1002", "银行存款");
        _harness.AddRootAccount(set, "1121", "应收票据");
        var a = await CreateAsync(set, "出票A");
        var b = await CreateAsync(set, "出票B");
        var voided = await CreateAsync(set, "已作废的票");
        await _harness.Client.PostAsJsonAsync($"{Path(set)}/{voided.Id}/status", new { status = 6 });

        var response = await _harness.Client.PostAsJsonAsync($"{Path(set)}/vouchers", new { ids = new[] { a.Id, b.Id, voided.Id, Guid.NewGuid() } });
        response.EnsureSuccessStatusCode();

        var result = await response.Content.ReadFromJsonAsync<BulkStub>();
        Assert.Equal(2, result!.Created);
        Assert.Equal(2, result.Skipped);

        var rows = await GetBillsAsync(set);
        Assert.Equal(2, rows.Count(r => r.VoucherNo == "记-1" || r.VoucherNo == "记-2"));
        Assert.Null(rows.Single(r => r.BillNo == "已作废的票").VoucherNo);
    }

    [Fact]
    public async Task GenerateVouchers_WithoutRequiredAccounts_Returns400NamingTheMissingCode()
    {
        var set = await _harness.CreateAccountSetAsync("票据缺科目");
        _harness.AddRootAccount(set, "1002", "银行存款");
        var bill = await CreateAsync(set, "缺应收票据科目的票");

        var response = await _harness.Client.PostAsJsonAsync($"{Path(set)}/vouchers", new { ids = new[] { bill.Id } });

        // 报错要点名缺哪个编码，且不能半张凭证都没建还回 200
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("1121", await response.Content.ReadAsStringAsync());
        var vouchers = await _harness.Client.GetFromJsonAsync<List<VoucherStub>>($"/accountsets/{set}/Vouchers");
        Assert.Empty(vouchers!);
        Assert.Null((await GetBillsAsync(set)).Single().VoucherNo);
    }

    [Fact]
    public async Task Delete_AfterVoucherGenerated_Returns400UntilVoucherRemoved()
    {
        var set = await _harness.CreateAccountSetAsync("票据删不掉");
        _harness.AddRootAccount(set, "1002", "银行存款");
        _harness.AddRootAccount(set, "1121", "应收票据");
        var bill = await CreateAsync(set, "已出票的票");
        await _harness.Client.PostAsJsonAsync($"{Path(set)}/vouchers", new { ids = new[] { bill.Id } });

        var single = await _harness.Client.DeleteAsync($"{Path(set)}/{bill.Id}");
        var bulk = await _harness.Client.PostAsJsonAsync($"{Path(set)}/bulk-delete", new { ids = new[] { bill.Id } });

        Assert.Equal(HttpStatusCode.BadRequest, single.StatusCode);
        Assert.Contains("凭证", await single.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, bulk.StatusCode);
        Assert.Single(await GetBillsAsync(set));
    }

    [Fact]
    public async Task BulkDelete_RemovesSelectableRowsAndReturnsCount()
    {
        var set = await _harness.CreateAccountSetAsync("票据批量删");
        var a = await CreateAsync(set, "删掉A");
        var b = await CreateAsync(set, "删掉B");

        var response = await _harness.Client.PostAsJsonAsync($"{Path(set)}/bulk-delete", new { ids = new[] { a.Id, b.Id, Guid.NewGuid() } });
        response.EnsureSuccessStatusCode();

        Assert.Equal(2, await response.Content.ReadFromJsonAsync<int>());
        Assert.Empty(await GetBillsAsync(set));
    }

    [Fact]
    public async Task ImportTemplate_Endpoint_IsReadableAndCarriesTheSampleRow()
    {
        var response = await _harness.Client.GetAsync($"{Path(Guid.NewGuid())}/import/template");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        var rows = ReadSheet(bytes);
        Assert.Equal(["收支类别", "出票日", "票据号", "票据金额", "票据种类", "汇票到期日"], rows[0].Take(6).ToArray());
        Assert.Equal("3100000001", rows[1][2]);
    }

    [Fact]
    public async Task Export_ThenUploadIntoAnotherBook_RecreatesEveryBillFaithfully()
    {
        var source = await _harness.CreateAccountSetAsync("票据导出源");
        await CreateAsync(source, "导出票一", issueDate: "2026-01-05", amount: 11300m, kind: 2);
        await CreateAsync(source, "导出票二", issueDate: "2026-02-06", amount: 500m, kind: 3, transferable: false, dueDate: null);
        // 先流转到非默认状态，验证导出的状态文案能被导入读回
        var rows = await GetBillsAsync(source);
        await _harness.Client.PostAsync($"{Path(source)}/{rows.Single(b => b.BillNo == "导出票一").Id}/collect", null);

        var export = await _harness.Client.GetAsync($"{Path(source)}/export");
        export.EnsureSuccessStatusCode();
        var bytes = await export.Content.ReadAsByteArrayAsync();

        var target = await _harness.CreateAccountSetAsync("票据导入目标");
        var imported = await UploadAsync(target, bytes, "票据台账.xlsx");
        imported.EnsureSuccessStatusCode();
        var result = await imported.Content.ReadFromJsonAsync<ImportStub>();

        Assert.Equal(2, result!.Imported);
        Assert.Equal(0, result.Skipped);
        Assert.Empty(result.Warnings);

        var restored = await GetBillsAsync(target);
        var first = restored.Single(b => b.BillNo == "导出票一");
        Assert.Equal("票据已结清", first.StatusText);
        Assert.Equal(11300m, first.Amount);
        Assert.Equal("商业汇票", first.KindText);
        var second = restored.Single(b => b.BillNo == "导出票二");
        Assert.False(second.Transferable);
        Assert.Null(second.DueDate);
    }

    [Fact]
    public async Task Export_ForDateWindow_OnlyCarriesRowsInsideTheWindow()
    {
        var set = await _harness.CreateAccountSetAsync("票据按期间导出");
        await CreateAsync(set, "窗口内", issueDate: "2026-01-15");
        await CreateAsync(set, "窗口外", issueDate: "2026-03-15");

        var export = await _harness.Client.GetAsync($"{Path(set)}/export?startDate=2026-01-01&endDate=2026-01-31");
        export.EnsureSuccessStatusCode();

        var rows = ReadSheet(await export.Content.ReadAsByteArrayAsync());
        Assert.Equal(2, rows.Count);
        Assert.Equal("窗口内", rows[1][2]);
    }

    [Fact]
    public async Task Reimport_SameBillNo_SkipsWithRowLevelWarningInsteadOfFailing()
    {
        var set = await _harness.CreateAccountSetAsync("票据重复导入");
        await CreateAsync(set, "已存在的票");

        var response = await UploadAsync(set, TemplateWith(new[]
        {
            new[] { "收支类别", "出票日", "票据号", "票据金额", "票据种类", "汇票到期日" },
            new[] { "销售收款", "2026-04-01", "已存在的票", "800", "支票", "" },
            new[] { "销售收款", "2026-04-02", "新票", "900", "支票", "" },
        }), "dup.xlsx");
        response.EnsureSuccessStatusCode();

        var result = await response.Content.ReadFromJsonAsync<ImportStub>();
        Assert.Equal(1, result!.Imported);
        Assert.Equal(1, result.Skipped);
        Assert.Contains("第 2 行", result.Warnings.Single());
        Assert.Contains("已存在", result.Warnings.Single());
    }

    [Fact]
    public async Task Import_BlankBillNoRow_ReportsThatRowAsSkipped()
    {
        var set = await _harness.CreateAccountSetAsync("票据空号");

        var response = await UploadAsync(set, TemplateWith(new[]
        {
            new[] { "收支类别", "出票日", "票据号", "票据金额", "票据种类", "汇票到期日" },
            new[] { "销售收款", "2026-04-01", "", "800", "支票", "" },
            new[] { "销售收款", "2026-04-02", "有号的票", "900", "支票", "" },
        }), "blank.xlsx");
        response.EnsureSuccessStatusCode();

        var result = await response.Content.ReadFromJsonAsync<ImportStub>();
        Assert.Equal(2, result!.TotalRows);
        Assert.Equal(1, result.Imported);
        Assert.Equal(1, result.Skipped);
        Assert.Contains("票据号为空", result.Warnings.Single());
    }

    [Fact]
    public async Task Import_BadDateOrAmount_WarnsPerRowAndKeepsTheGoodOnes()
    {
        var set = await _harness.CreateAccountSetAsync("票据坏行");

        var response = await UploadAsync(set, TemplateWith(new[]
        {
            new[] { "收支类别", "出票日", "票据号", "票据金额", "票据种类", "汇票到期日" },
            new[] { "销售收款", "不是日期", "坏日期票", "100", "支票", "" },
            new[] { "销售收款", "2026-04-02", "零金额票", "0", "支票", "" },
            new[] { "销售收款", "2026-04-03", "好票", "￥1,234.00", "商业汇票", "" },
        }), "bad.xlsx");
        response.EnsureSuccessStatusCode();

        var result = await response.Content.ReadFromJsonAsync<ImportStub>();
        Assert.Equal(1, result!.Imported);
        Assert.Equal(2, result.Skipped);
        Assert.Contains("第 2 行", result.Warnings[0]);
        Assert.Contains("出票日", result.Warnings[0]);
        Assert.Contains("第 3 行", result.Warnings[1]);

        // 千分位与货币符号要能吃下，种类文案要能还原成枚举
        var bill = Assert.Single(await GetBillsAsync(set));
        Assert.Equal(1234m, bill.Amount);
        Assert.Equal("商业汇票", bill.KindText);
    }

    [Fact]
    public async Task Import_MissingRequiredColumn_Returns400NamingTheColumn()
    {
        var set = await _harness.CreateAccountSetAsync("票据缺列");

        var response = await UploadAsync(set, TemplateWith(new[]
        {
            new[] { "收支类别", "票据号", "票据金额" },
            new[] { "销售收款", "缺日期", "100" },
        }), "missing.xlsx");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        Assert.Contains("表头缺少必要列「出票日」", text);
        Assert.DoesNotContain("NPOI", text);
    }

    [Fact]
    public async Task Import_EmptyOrNonSpreadsheetFile_Returns400Not500()
    {
        var set = await _harness.CreateAccountSetAsync("票据坏文件");

        var empty = await UploadAsync(set, [], "empty.xlsx");
        var garbage = await UploadAsync(set, System.Text.Encoding.UTF8.GetBytes("这不是表格"), "readme.txt");

        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        Assert.Contains("请选择要导入的文件", await empty.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, garbage.StatusCode);
        Assert.Contains("无法识别的表格文件", await garbage.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task AttachmentUpload_ListDownloadDelete_RoundTripsThroughTheRealMultipartPath()
    {
        var set = await _harness.CreateAccountSetAsync("票据附件");
        var bill = await CreateAsync(set, "带附件的票");
        var content = System.Text.Encoding.UTF8.GetBytes("票面影像-正反面");

        var upload = await UploadAsync(set, content, "票面正面.jpg", $"{Path(set)}/{bill.Id}/attachments", contentType: "image/jpeg");
        upload.EnsureSuccessStatusCode();
        var info = await upload.Content.ReadFromJsonAsync<AttachmentStub>();

        Assert.Equal("票面正面.jpg", info!.FileName);
        Assert.Equal(content.LongLength, info.SizeBytes);

        // 按票列附件的接口按 UploadedAt（DateTimeOffset）排序，SQLite 翻译不了（生产 PostgreSQL 正常），
        // 所以这里用台账行的「附件数」角标做等价断言，它来自批量计数而不是单独查附件表
        Assert.Equal(1, (await GetBillsAsync(set)).Single().AttachmentCount);

        var download = await _harness.Client.GetAsync($"{Path(set)}/{bill.Id}/attachments/{info.Id}");
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal(content, await download.Content.ReadAsByteArrayAsync());
        Assert.Equal("image/jpeg", download.Content.Headers.ContentType!.ToString());
        Assert.Equal("票面正面.jpg", Uri.UnescapeDataString(download.Content.Headers.ContentDisposition!.FileNameStar!.Trim('"')));

        var delete = await _harness.Client.DeleteAsync($"{Path(set)}/{bill.Id}/attachments/{info.Id}");
        var again = await _harness.Client.DeleteAsync($"{Path(set)}/{bill.Id}/attachments/{info.Id}");

        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
        Assert.Equal(0, (await GetBillsAsync(set)).Single().AttachmentCount);
    }

    [Fact]
    public async Task AttachmentUpload_EmptyFileOrUnknownBill_Returns400WithReason()
    {
        var set = await _harness.CreateAccountSetAsync("票据附件拒绝");
        var bill = await CreateAsync(set, "干净的票");

        var empty = await UploadAsync(set, [], "空文件.pdf", $"{Path(set)}/{bill.Id}/attachments");
        var foreign = await UploadAsync(set, new byte[] { 1 }, "别人的.pdf", $"{Path(set)}/{Guid.NewGuid()}/attachments");
        var downloadForeign = await _harness.Client.GetAsync($"{Path(set)}/{Guid.NewGuid()}/attachments/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        Assert.Contains("请选择要上传的文件", await empty.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, foreign.StatusCode);
        Assert.Contains("指定的票据不存在", await foreign.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, downloadForeign.StatusCode);
        Assert.Equal(0, (await GetBillsAsync(set)).Single().AttachmentCount);
    }

    private async Task<HttpResponseMessage> UploadAsync(Guid set, byte[] content, string fileName, string? url = null, string contentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
        form.Add(file, "file", fileName);
        return await _harness.Client.PostAsync(url ?? $"{Path(set)}/import", form);
    }

    /// <summary>用 MiniExcel 现场拼一份表头可控的 .xlsx，模拟用户自己整理的表格。</summary>
    private static byte[] TemplateWith(string[][] rows)
    {
        var header = rows[0];
        var data = rows.Skip(1).Select(r =>
        {
            var row = new Dictionary<string, object?>();
            for (var i = 0; i < header.Length; i++)
            {
                row[header[i]] = i < r.Length ? r[i] : string.Empty;
            }

            return row;
        }).ToList();

        using var stream = new MemoryStream();
        MiniExcel.SaveAs(stream, new Dictionary<string, object> { ["票据台账"] = data }, excelType: ExcelType.XLSX);
        return stream.ToArray();
    }

    private static List<string[]> ReadSheet(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        return stream.Query(excelType: ExcelType.XLSX)
            .Cast<IDictionary<string, object>>()
            .Select(row => row.Values.Select(v => v?.ToString() ?? string.Empty).ToArray())
            .ToList();
    }

    private sealed record BillStub(Guid Id, string BillNo, string Category, DateOnly IssueDate, decimal Amount, int Kind, string KindText, DateOnly? DueDate, int Status, string StatusText, bool Transferable, string? VoucherNo, int AttachmentCount);

    private sealed record BulkStub(int Created, int Skipped);

    private sealed record ImportStub(int TotalRows, int Imported, int Skipped, List<string> Warnings);

    private sealed record AttachmentStub(Guid Id, string FileName, string ContentType, long SizeBytes);

    private sealed record VoucherStub(Guid Id, string VoucherNo);
}
