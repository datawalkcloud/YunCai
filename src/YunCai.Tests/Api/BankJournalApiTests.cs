using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using YunCai.Modules.Funds.Application;
using YunCai.Modules.Funds.Domain;
using Xunit;

namespace YunCai.Tests.Api;

public sealed class BankJournalApiTests : IDisposable
{
    private const string AccountNo = "0001234567890123456";
    private readonly ApiHarness _h = new();
    public void Dispose() => _h.Dispose();

    private async Task<(Guid SetId, Guid JournalId, string Root)> Setup(string name, string? bank = BankCatalog.Hangzhou)
    {
        var id = await _h.CreateAccountSetAsync(name, startYear: 2025, startMonth: 11);
        var account = _h.AddRootAccount(id, "1002", "银行存款");
        var root = $"/accountsets/{id}/Journals";
        var created = await _h.Client.PostAsJsonAsync(root, new CreateJournalRequest
        {
            Type = 2, Name = "测试资金账户", AccountId = account, BankCode = bank, BankAccountNo = AccountNo, OpeningBalance = 100m,
        });
        created.EnsureSuccessStatusCode();
        var journal = (await created.Content.ReadFromJsonAsync<JournalDetailDto>())!;
        Assert.Equal(bank, journal.BankCode);
        return (id, journal.Id, root);
    }

    private static BankStatementRow Row(string serial, decimal income = 0, decimal expense = 0) =>
        new(serial, AccountNo, "人民币", new DateOnly(2025, 11, 12), "测试银行业务", "测试往来单位", income, expense, "测试附言");
    private static BankImportRequest Request(params BankStatementRow[] rows) => new(BankCatalog.Hangzhou, AccountNo, rows);

    [Fact]
    public async Task 银企互联_银行目录和查询参数_杭州银行唯一支持且从账套启用月开始()
    {
        var (_, journal, root) = await Setup("目录测试");
        var banks = (await _h.Client.GetFromJsonAsync<BankOption[]>($"{root}/banks"))!;
        Assert.True(banks.Length > 3500);
        Assert.Equal(BankCatalog.Hangzhou, Assert.Single(banks, b => b.SupportsConnection).Code);
        Assert.Equal(banks.Length, banks.Select(b => b.Code).Distinct().Count());
        var info = (await _h.Client.GetFromJsonAsync<BankConnectionInfo>($"{root}/{journal}/bank-connection"))!;
        Assert.Equal(new DateOnly(2025, 11, 1), info.From);
        Assert.Equal(DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8)), info.To);
    }

    [Fact]
    public async Task 银企互联_自定义查询范围_回显所选日期并拒绝越界或倒置区间()
    {
        var (_, journal, root) = await Setup("范围测试");
        var url = $"{root}/{journal}/bank-connection";
        var from = new DateOnly(2025, 12, 1);
        var to = new DateOnly(2025, 12, 31);
        var fromText = from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var toText = to.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var info = (await _h.Client.GetFromJsonAsync<BankConnectionInfo>($"{url}?from={fromText}&to={toText}"))!;
        Assert.Equal(from, info.From);
        Assert.Equal(to, info.To);
        var tomorrow = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8)).AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        foreach (var query in new[] { "from=2025-10-01&to=2025-12-31", $"from=2025-11-01&to={tomorrow}", "from=2025-12-31&to=2025-12-01" })
            Assert.Equal(HttpStatusCode.BadRequest, (await _h.Client.GetAsync($"{url}?{query}")).StatusCode);

        // 预览与导入沿用所选范围，范围外日期整批拒绝且不落库。
        var outside = Row("FAKE-OUT", income: 1m) with { Date = new DateOnly(2025, 11, 30) };
        var outsideRequest = new BankImportRequest(BankCatalog.Hangzhou, AccountNo, new[] { outside }, from, to);
        Assert.Equal(HttpStatusCode.BadRequest, (await _h.Client.PostAsJsonAsync(url + "/preview", outsideRequest)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _h.Client.PostAsJsonAsync(url + "/import", outsideRequest)).StatusCode);
        Assert.Empty((await _h.Client.GetFromJsonAsync<JournalDetailDto>($"{root}/{journal}"))!.Entries);

        var inside = Row("FAKE-IN", income: 1m) with { Date = new DateOnly(2025, 12, 15) };
        var insideRequest = new BankImportRequest(BankCatalog.Hangzhou, AccountNo, new[] { inside }, from, to);
        var preview = await _h.Client.PostAsJsonAsync(url + "/preview", insideRequest);
        preview.EnsureSuccessStatusCode();
        Assert.Single((await preview.Content.ReadFromJsonAsync<BankPreviewRow[]>())!);
        (await _h.Client.PostAsJsonAsync(url + "/import", insideRequest)).EnsureSuccessStatusCode();
        Assert.Single((await _h.Client.GetFromJsonAsync<JournalDetailDto>($"{root}/{journal}"))!.Entries);
    }

    [Fact]
    public async Task 银企互联_预览确认和重复导入_仅登记一次并正确重算余额()
    {
        var (_, journal, root) = await Setup("确认测试");
        var url = $"{root}/{journal}/bank-connection";
        var request = Request(Row("FAKE-001", income: 21.25m), Row("FAKE-002", expense: 2.50m));
        var preview = await _h.Client.PostAsJsonAsync(url + "/preview", request);
        preview.EnsureSuccessStatusCode();
        Assert.All((await preview.Content.ReadFromJsonAsync<BankPreviewRow[]>())!, p => Assert.False(p.AlreadyImported));
        var before = (await _h.Client.GetFromJsonAsync<JournalDetailDto>($"{root}/{journal}"))!;
        Assert.Empty(before.Entries);
        var imported = await _h.Client.PostAsJsonAsync(url + "/import", request);
        imported.EnsureSuccessStatusCode();
        Assert.Equal(2, (await imported.Content.ReadFromJsonAsync<BankImportResult>())!.Imported);
        var retry = await _h.Client.PostAsJsonAsync(url + "/import", request);
        retry.EnsureSuccessStatusCode();
        Assert.Equal(new BankImportResult(0, 2), await retry.Content.ReadFromJsonAsync<BankImportResult>());
        var after = (await _h.Client.GetFromJsonAsync<JournalDetailDto>($"{root}/{journal}"))!;
        Assert.Equal(118.75m, after.ClosingBalance);
        Assert.Equal(2, after.Entries.Count);
        Assert.All(after.Entries, entry => { Assert.Equal("银企互联", entry.Source); Assert.Null(entry.VoucherId); });
        var repeatedPreview = await _h.Client.PostAsJsonAsync(url + "/preview", request);
        Assert.All((await repeatedPreview.Content.ReadFromJsonAsync<BankPreviewRow[]>())!, p => Assert.True(p.AlreadyImported));
    }

    [Fact]
    public async Task 银企互联_整批存在错误账号或错误金额_拒绝全部流水()
    {
        var (_, journal, root) = await Setup("整批拒绝测试");
        var url = $"{root}/{journal}/bank-connection";
        var good = Row("FAKE-OK", income: 21.25m);
        var wrong = Row("FAKE-WRONG", expense: 1m) with { AccountNo = "0009876543210123456" };
        foreach (var bad in new[] { wrong, Row("FAKE-WRONG", income: 1m, expense: 1m), Row("FAKE-WRONG", income: 0.001m), Row("FAKE-WRONG", income: 1m) with { Date = new DateOnly(2025, 10, 31) } })
        {
            var response = await _h.Client.PostAsJsonAsync(url + "/import", Request(good, bad));
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
        var after = (await _h.Client.GetFromJsonAsync<JournalDetailDto>($"{root}/{journal}"))!;
        Assert.Empty(after.Entries);
        Assert.Equal(100m, after.ClosingBalance);
    }

    [Fact]
    public async Task 银企互联_第二笔保存失败_整个数据库事务回滚()
    {
        var (_, journal, root) = await Setup("数据库回滚测试");
        using (var db = _h.NewContext())
        {
            // 第一笔先成功插入，第二笔模拟数据库写入异常，验证事务而不只验证预校验。
            await db.Database.ExecuteSqlRawAsync("""
                CREATE TRIGGER fail_second_bank_row BEFORE INSERT ON journal_entries
                WHEN (SELECT COUNT(*) FROM journal_entries WHERE journal_id = NEW.journal_id) > 0
                BEGIN SELECT RAISE(ABORT, 'test bank insert failure'); END;
                """);
        }
        var response = await _h.Client.PostAsJsonAsync($"{root}/{journal}/bank-connection/import",
            Request(Row("FAKE-DB-01", income: 10m), Row("FAKE-DB-02", expense: 1m)));
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        using var verification = _h.NewContext();
        Assert.Empty(await verification.Set<JournalEntry>().Where(e => e.JournalId == journal).ToListAsync());
    }

    [Fact]
    public async Task 银企互联_未设置银行其他银行停用和跨账套_均拒绝取数()
    {
        var (_, otherJournal, otherRoot) = await Setup("其他银行测试", BankCatalog.Other);
        Assert.Equal(HttpStatusCode.BadRequest, (await _h.Client.GetAsync($"{otherRoot}/{otherJournal}/bank-connection")).StatusCode);
        var (_, journal, root) = await Setup("停用测试");
        Assert.Equal(HttpStatusCode.BadRequest, (await _h.Client.PostAsJsonAsync($"{otherRoot}/{journal}/bank-connection/import", Request(Row("FAKE-1", 1m)))).StatusCode);
        var disabled = await _h.Client.PatchAsJsonAsync($"{root}/{journal}/enabled", new { enabled = false });
        disabled.EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await _h.Client.PostAsJsonAsync($"{root}/{journal}/bank-connection/import", Request(Row("FAKE-1", 1m)))).StatusCode);
    }
}
