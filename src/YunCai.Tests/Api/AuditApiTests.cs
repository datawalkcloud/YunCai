using System.Net;
using System.Net.Http.Json;
using MiniExcelLibs;
using Xunit;

namespace YunCai.Tests.Api;

/// <summary>
/// 审计对接接口测试：一键取数包（审计取数 / 账套归档）的页签与列名是审计软件按名解析的，
/// 期间边界（期初 vs 本期）、回收站凭证剔除、非末级科目不入余额表这些口径错了会直接给出错账。
/// </summary>
public sealed class AuditApiTests : IDisposable
{
    private readonly ApiHarness _harness = new();

    public void Dispose() => _harness.Dispose();

    private async Task<(Guid Set, Guid Bank, Guid Receivable)> SeedBookAsync(int startYear = 2026, int startMonth = 1)
    {
        var set = await _harness.CreateAccountSetAsync("审计取数账套", startYear: startYear, startMonth: startMonth);
        var bank = _harness.AddRootAccount(set, "1002", "银行存款");
        var receivable = _harness.AddRootAccount(set, "1122", "应收票据");
        return (set, bank, receivable);
    }

    private async Task<byte[]> ExtractAsync(Guid set, int year, int month)
    {
        var response = await _harness.Client.GetAsync($"/accountsets/{set}/audit/extract?year={year}&month={month}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", response.Content.Headers.ContentType!.ToString());
        return await response.Content.ReadAsByteArrayAsync();
    }

    private static List<string> SheetNames(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        return MiniExcel.GetSheetNames(stream).ToList();
    }

    private static List<Dictionary<string, object?>> ReadSheet(byte[] bytes, string sheet)
    {
        using var stream = new MemoryStream(bytes);
        return stream.Query(sheetName: sheet, useHeaderRow: true, excelType: ExcelType.XLSX)
            .Cast<IDictionary<string, object>>()
            .Select(row => row.ToDictionary(k => k.Key, v => (object?)v.Value))
            .ToList();
    }

    private static decimal Dec(Dictionary<string, object?> row, string column)
        => decimal.Parse(row[column]?.ToString() ?? "0", System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture);

    private static string Text(Dictionary<string, object?> row, string column) => row[column]?.ToString() ?? string.Empty;

    [Fact]
    public async Task Extract_WritesTheFourAuditSheetsAndNamedColumns()
    {
        var (set, bank, receivable) = await SeedBookAsync();
        await _harness.CreatePostedVoucherAsync(set, "2026-03-10", (bank, 100m, 0m), (receivable, 0m, 100m));

        var bytes = await ExtractAsync(set, 2026, 3);

        // 主流审计软件等审计软件按页签名和列名取数，改名等于对接失败
        Assert.Equal(["科目余额表", "凭证清单", "凭证分录", "取数说明"], SheetNames(bytes));
        Assert.Equal(
            ["科目编码", "科目名称", "科目类别", "余额方向", "期初余额", "本期借方", "本期贷方", "期末余额"],
            ReadSheet(bytes, "科目余额表").First().Keys.ToArray());
    }

    [Fact]
    public async Task Extract_SplitsOpeningBalanceFromPeriodActivityOnTheMonthBoundary()
    {
        var (set, bank, receivable) = await SeedBookAsync();
        await _harness.CreatePostedVoucherAsync(set, "2026-02-28", (bank, 100m, 0m), (receivable, 0m, 100m));
        await _harness.CreatePostedVoucherAsync(set, "2026-03-01", (bank, 50m, 0m), (receivable, 0m, 50m));
        await _harness.CreatePostedVoucherAsync(set, "2026-04-01", (bank, 700m, 0m), (receivable, 0m, 700m));

        var bytes = await ExtractAsync(set, 2026, 3);

        var balances = ReadSheet(bytes, "科目余额表");
        var bankRow = balances.Single(r => Text(r, "科目编码") == "1002");
        // 上月末的凭证进期初，本月 1 号的进本期，下月的完全不该出现在这份取数包里
        Assert.Equal(100m, Dec(bankRow, "期初余额"));
        Assert.Equal(50m, Dec(bankRow, "本期借方"));
        Assert.Equal(0m, Dec(bankRow, "本期贷方"));
        Assert.Equal(150m, Dec(bankRow, "期末余额"));
        Assert.Equal("资产", Text(bankRow, "科目类别"));
        Assert.Equal("借", Text(bankRow, "余额方向"));

        var receivableRow = balances.Single(r => Text(r, "科目编码") == "1122");
        Assert.Equal(-100m, Dec(receivableRow, "期初余额"));
        Assert.Equal(-150m, Dec(receivableRow, "期末余额"));

        var total = balances.Single(r => Text(r, "科目编码") == "合计");
        Assert.Equal(0m, Dec(total, "期初余额"));
        Assert.Equal(50m, Dec(total, "本期借方"));
        Assert.Equal(50m, Dec(total, "本期贷方"));
    }

    [Fact]
    public async Task Extract_VoucherSheetsCoverOnlyTheSelectedPeriod()
    {
        var (set, bank, receivable) = await SeedBookAsync();
        await _harness.CreatePostedVoucherAsync(set, "2026-02-28", (bank, 100m, 0m), (receivable, 0m, 100m));
        var march = await _harness.CreatePostedVoucherAsync(set, "2026-03-15", (bank, 60m, 0m), (receivable, 0m, 60m));

        var bytes = await ExtractAsync(set, 2026, 3);

        var list = ReadSheet(bytes, "凭证清单");
        var row = Assert.Single(list);
        Assert.Equal("2026-03-15", Text(row, "凭证日期"));
        Assert.Equal(march.VoucherNo, Text(row, "凭证字号"));
        Assert.Equal("2026-03", Text(row, "会计期间"));
        Assert.Equal("正常", Text(row, "状态"));
        Assert.Equal(2m, Dec(row, "分录数"));
        Assert.Equal(60m, Dec(row, "借方合计"));
        Assert.Equal(60m, Dec(row, "贷方合计"));

        var entries = ReadSheet(bytes, "凭证分录");
        Assert.Equal(2, entries.Count);
        Assert.All(entries, e => Assert.Equal(march.VoucherNo, Text(e, "凭证字号")));
        Assert.Contains(entries, e => Text(e, "科目编码") == "1002" && Dec(e, "借方金额") == 60m);

        var outline = ReadSheet(bytes, "取数说明");
        Assert.Equal("1", Text(outline.Single(r => Text(r, "项目") == "本期凭证数"), "内容"));
        Assert.Contains("2026年03月（2026-03-01 ~ 2026-03-31）", Text(outline.Single(r => Text(r, "项目") == "取数期间"), "内容"));
    }

    [Fact]
    public async Task Extract_DropsVouchersInRecycleBinFromBalancesAndEntries()
    {
        var (set, bank, receivable) = await SeedBookAsync();
        var keep = await _harness.CreatePostedVoucherAsync(set, "2026-03-05", (bank, 80m, 0m), (receivable, 0m, 80m));
        var trashed = await _harness.CreatePostedVoucherAsync(set, "2026-03-06", (bank, 999m, 0m), (receivable, 0m, 999m));

        // 正常状态凭证不能直接删，先反过账退回草稿再删进回收站
        await _harness.UnpostVoucherAsync(set, trashed.Id);
        var delete = await _harness.Client.DeleteAsync($"/accountsets/{set}/Vouchers/{trashed.Id}");
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        var bytes = await ExtractAsync(set, 2026, 3);

        // 回收站里的凭证不能参与余额，否则删除一张错凭证反而让取数包更脏
        var bankRow = ReadSheet(bytes, "科目余额表").Single(r => Text(r, "科目编码") == "1002");
        Assert.Equal(80m, Dec(bankRow, "本期借方"));
        var listed = Assert.Single(ReadSheet(bytes, "凭证清单"));
        Assert.Equal(keep.VoucherNo, Text(listed, "凭证字号"));
        Assert.Equal(2, ReadSheet(bytes, "凭证分录").Count);
    }

    [Fact]
    public async Task Extract_SkipsNonLeafAccountsSoAmountsAreNotDoubleCounted()
    {
        var set = await _harness.CreateAccountSetAsync("审计末级科目");
        var bankParent = _harness.AddRootAccount(set, "1002", "银行存款");
        var bankCn = _harness.AddChildAccount(bankParent, "100201", "人民币户");
        var receivable = _harness.AddRootAccount(set, "1121", "应收票据");
        await _harness.CreatePostedVoucherAsync(set, "2026-05-09", (bankCn, 300m, 0m), (receivable, 0m, 300m));

        var bytes = await ExtractAsync(set, 2026, 5);

        var codes = ReadSheet(bytes, "科目余额表").Select(r => Text(r, "科目编码")).ToArray();
        Assert.Contains("100201", codes);
        Assert.DoesNotContain("1002", codes);
    }

    [Fact]
    public async Task Extract_ForMonthOutsideTwelve_Returns400WithChineseReason()
    {
        var (set, _, _) = await SeedBookAsync();

        var response = await _harness.Client.GetAsync($"/accountsets/{set}/audit/extract?year=2026&month=13");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("会计期间月份需在 1 ~ 12 之间", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Extract_AndArchive_ForUnknownAccountSet_Return400Not500()
    {
        var missing = Guid.NewGuid();

        var extract = await _harness.Client.GetAsync($"/accountsets/{missing}/audit/extract?year=2026&month=1");
        var excel = await _harness.Client.GetAsync($"/accountsets/{missing}/audit/archive/excel");
        var pdf = await _harness.Client.GetAsync($"/accountsets/{missing}/audit/archive/pdf");

        foreach (var response in new[] { extract, excel, pdf })
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains("账套不存在", await response.Content.ReadAsStringAsync());
        }
    }

    [Fact]
    public async Task ArchiveExcel_CoversTheWholeBookWithItsOwnSheetsAndCounts()
    {
        var (set, bank, receivable) = await SeedBookAsync(startYear: 2025);
        await _harness.CreatePostedVoucherAsync(set, "2025-12-31", (bank, 1000m, 0m), (receivable, 0m, 1000m));
        await _harness.CreatePostedVoucherAsync(set, "2026-03-02", (bank, 20m, 0m), (receivable, 0m, 20m));

        var response = await _harness.Client.GetAsync($"/accountsets/{set}/audit/archive/excel");
        response.EnsureSuccessStatusCode();
        var bytes = await response.Content.ReadAsByteArrayAsync();

        // 归档不带期间，整账套累计；页签名与取数包不同，前端与审计模板都按这个名字找
        Assert.Equal(["归档说明", "科目余额表", "凭证清单", "凭证分录"], SheetNames(bytes));
        Assert.Equal("2", Text(ReadSheet(bytes, "归档说明").Single(r => Text(r, "项目") == "凭证数"), "内容"));
        Assert.Equal("4", Text(ReadSheet(bytes, "归档说明").Single(r => Text(r, "项目") == "分录数"), "内容"));

        // 整账套归档没有期间切分：期初只能取科目建档期初，凭证发生额全部落在累计借/贷方，
        // 期末 = 期初 + 累计借 - 累计贷；把发生额再垫进期初就会翻倍
        var bankRow = ReadSheet(bytes, "科目余额表").Single(r => Text(r, "科目编码") == "1002");
        Assert.Equal(0m, Dec(bankRow, "期初余额"));
        Assert.Equal(1020m, Dec(bankRow, "累计借方"));
        Assert.Equal(1020m, Dec(bankRow, "期末余额"));
    }

    [Fact]
    public async Task ArchivePdf_ReturnsAnActualPdfDocument()
    {
        var (set, bank, receivable) = await SeedBookAsync();
        await _harness.CreatePostedVoucherAsync(set, "2026-03-02", (bank, 20m, 0m), (receivable, 0m, 20m));

        var response = await _harness.Client.GetAsync($"/accountsets/{set}/audit/archive/pdf");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType!.ToString());
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(bytes.Take(5).ToArray()));
        Assert.Contains("账套归档_", response.Content.Headers.ContentDisposition!.FileNameStar!);
    }

    [Fact]
    public async Task DraftVouchers_AreStillCarriedIntoTheAuditPackageMarkedAsDraft()
    {
        var (set, bank, receivable) = await SeedBookAsync();
        await _harness.CreateDraftVoucherAsync(set, "2026-03-03", (bank, 30m, 0m), (receivable, 0m, 30m));

        var bytes = await ExtractAsync(set, 2026, 3);

        var row = Assert.Single(ReadSheet(bytes, "凭证清单"));
        Assert.Equal("暂存", Text(row, "状态"));
        // 审计口径与账簿报表不同：草稿凭证也进取数包，但金额同样计入本期发生额，
        // 这一点必须显式锁住——若日后改成只取已过账，这里会先红。
        var bankRow = ReadSheet(bytes, "科目余额表").Single(r => Text(r, "科目编码") == "1002");
        Assert.Equal(30m, Dec(bankRow, "本期借方"));
    }
}
