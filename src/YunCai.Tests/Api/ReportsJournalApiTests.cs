using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Identity.Domain;
using Xunit;

namespace YunCai.Tests.Api;

/// <summary>
/// 凭证派生的现金 / 银行存款日记账 HTTP 契约：
/// 只列已过账凭证分录，反过账后自动消失；银行日记账支持按明细科目筛选；导出返回可下载的 xlsx；
/// 无报表权限的成员被拒绝。
/// </summary>
public sealed class ReportsJournalApiTests : IAsyncLifetime, IDisposable
{
    private readonly ApiHarness _h = new();
    private readonly HttpClient _client;

    private Guid _accountSetId;
    private Guid _cash;
    private Guid _icbc;
    private Guid _ccb;
    private Guid _revenue;
    private Guid _expense;

    public ReportsJournalApiTests() => _client = _h.Client;

    public void Dispose() => _h.Dispose();

    public Task DisposeAsync() => Task.CompletedTask;

    private string Reports(string path) => $"{ApiHarness.ResourcePath(_accountSetId, "Reports")}{path}";

    public async Task InitializeAsync()
    {
        _accountSetId = await _h.CreateAccountSetAsync("日记账联调");
        _cash = _h.AddRootAccount(_accountSetId, "1001", "库存现金");
        var bank = _h.AddRootAccount(_accountSetId, "1002", "银行存款");
        _icbc = _h.AddChildAccount(bank, "100201", "工商银行");
        _ccb = _h.AddChildAccount(bank, "100202", "建设银行");
        _revenue = _h.AddRootAccount(_accountSetId, "6001", "主营业务收入", AccountCategory.ProfitAndLoss, BalanceDirection.Credit);
        _expense = _h.AddRootAccount(_accountSetId, "6602", "管理费用", AccountCategory.ProfitAndLoss, BalanceDirection.Debit);

        await PostVoucherAsync("2026-02-03", [
            ("销售收款", _cash, 500m, 0m),
            ("销售收款", _revenue, 0m, 500m),
        ]);
        await PostVoucherAsync("2026-02-05", [
            ("销售回款", _icbc, 300m, 0m),
            ("销售回款", _revenue, 0m, 300m),
        ]);
        await PostVoucherAsync("2026-02-08", [
            ("银行间划转", _ccb, 400m, 0m),
            ("银行间划转", _icbc, 0m, 400m),
        ]);
    }

    [Fact]
    public async Task CashJournal_DerivesFromPostedVouchersAndFollowsUnpost()
    {
        var journal = await GetAsync<CashJournalResponse>(Reports("/cash-journal?startDate=2026-02-01&endDate=2026-02-28"));
        var only = Assert.Single(journal.Rows);
        Assert.Equal("销售收款", only.Summary);
        Assert.Equal("主营业务收入", only.ContraAccount);
        Assert.Equal(500m, only.Income);
        Assert.Equal(0m, journal.OpeningBalance);
        Assert.Equal(500m, journal.TotalIncome);
        Assert.Equal(500m, journal.ClosingBalance);
        Assert.Equal("2026-02-01", journal.StartDate);
        Assert.Contains(journal.Accounts, a => a.Code == "1001");

        // 反过账退回草稿后，凭证派生的日记账自动不再包含该笔。
        var draftId = await PostVoucherAsync("2026-02-20", [
            ("草稿收款", _cash, 888m, 0m),
            ("草稿收款", _revenue, 0m, 888m),
        ], post: false);
        var withDraft = await GetAsync<CashJournalResponse>(Reports("/cash-journal?startDate=2026-02-01&endDate=2026-02-28"));
        Assert.Single(withDraft.Rows);
        _ = draftId;
    }

    [Fact]
    public async Task BankJournal_SupportsAccountFilterAndRejectsOtherPrefix()
    {
        var all = await GetAsync<CashJournalResponse>(Reports("/bank-journal?startDate=2026-02-01&endDate=2026-02-28"));
        Assert.Null(all.AccountId);
        Assert.Equal(3, all.Rows.Length);
        Assert.Equal(700m, all.TotalIncome);
        Assert.Equal(400m, all.TotalExpense);
        Assert.Equal(300m, all.ClosingBalance);
        Assert.Equal(new[] { "100201", "100202" }, all.Accounts.Select(a => a.Code).ToArray());

        var icbc = await GetAsync<CashJournalResponse>(
            Reports($"/bank-journal?startDate=2026-02-01&endDate=2026-02-28&accountId={_icbc}"));
        Assert.Equal(_icbc, icbc.AccountId);
        Assert.Equal(2, icbc.Rows.Length);
        Assert.Equal(300m, icbc.TotalIncome);
        Assert.Equal(400m, icbc.TotalExpense);
        Assert.Equal(-100m, icbc.ClosingBalance);
        Assert.Equal("建设银行", icbc.Rows.Single(r => r.Expense == 400m).ContraAccount);

        var wrongPrefix = await _client.GetAsync(Reports($"/bank-journal?accountId={_cash}"));
        Assert.Equal(HttpStatusCode.BadRequest, wrongPrefix.StatusCode);
        Assert.Contains("所选科目不属于银行存款科目", await wrongPrefix.Content.ReadAsStringAsync());

        var badRange = await _client.GetAsync(Reports("/cash-journal?startDate=2026-03-01&endDate=2026-02-01"));
        Assert.Equal(HttpStatusCode.BadRequest, badRange.StatusCode);
    }

    [Fact]
    public async Task JournalExports_ReturnXlsxAndRequireReportPermission()
    {
        foreach (var kind in new[] { "cash-journal", "bank-journal" })
        {
            var response = await _client.GetAsync(
                Reports($"/{kind}/export?startDate=2026-02-01&endDate=2026-02-28"));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var bytes = await response.Content.ReadAsByteArrayAsync();
            Assert.True(bytes.Length > 100, $"{kind} 导出内容过短：{bytes.Length} 字节");
            Assert.Equal(new byte[] { 0x50, 0x4B }, bytes[..2]);
        }

        var viewer = new User { Id = Guid.NewGuid().ToString(), Username = "journal-outsider", DisplayName = "无权限成员" };
        await using (var db = _h.NewContext())
        {
            db.Users.Add(viewer);
            await db.SaveChangesAsync();
        }

        using var outsider = _h.Factory.CreateAuthenticatedClient(viewer.Id);
        using var forbidden = await outsider.GetAsync(Reports("/cash-journal"));
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        await using (var db = _h.NewContext())
        {
            var role = AccountSetRole.Create(_accountSetId, "报表查看", ["reports.view"]);
            db.AccountSetRoles.Add(role);
            db.AccountSetMembers.Add(AccountSetMember.Create(_accountSetId, viewer.DisplayName, "13900000010", null, role.Id, viewer.Id));
            await db.SaveChangesAsync();
        }

        using var allowed = await outsider.GetAsync(Reports("/bank-journal?startDate=2026-02-01&endDate=2026-02-28"));
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
    }

    private async Task<Guid> PostVoucherAsync(
        string date,
        (string Summary, Guid AccountId, decimal Debit, decimal Credit)[] entries,
        bool post = true)
    {
        var body = JsonSerializer.Serialize(new
        {
            word = "记",
            date,
            entries = entries.Select(e => new
            {
                summary = e.Summary,
                accountId = e.AccountId,
                debit = e.Debit,
                credit = e.Credit,
            }),
        });
        var response = await _client.PostAsync(
            ApiHarness.ResourcePath(_accountSetId, "Vouchers"),
            new StringContent(body, Encoding.UTF8, "application/json"));
        var created = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, created);

        using var doc = JsonDocument.Parse(created);
        var voucherId = doc.RootElement.GetProperty("id").GetGuid();
        if (!post)
        {
            await _h.UnpostVoucherAsync(_accountSetId, voucherId);
        }

        return voucherId;
    }

    private async Task<T> GetAsync<T>(string path)
    {
        var response = await _client.GetAsync(path);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path} → {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private sealed record JournalAccount(Guid Id, string Code, string Name);

    private sealed record JournalRow(string Date, string VoucherNo, string? AccountCode, string? AccountName, string Summary, string ContraAccount, decimal Income, decimal Expense);

    private sealed record CashJournalResponse(
        string StartDate,
        string EndDate,
        string PeriodText,
        Guid? AccountId,
        decimal OpeningBalance,
        decimal TotalIncome,
        decimal TotalExpense,
        decimal ClosingBalance,
        JournalAccount[] Accounts,
        JournalRow[] Rows);
}
