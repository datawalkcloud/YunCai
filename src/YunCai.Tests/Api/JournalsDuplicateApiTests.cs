using System.Net;
using System.Net.Http.Json;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Funds.Domain;
using Xunit;

namespace YunCai.Tests.Api;

/// <summary>
/// 出纳流水重复登记提示接口契约：
/// GET /Journals/duplicate-check 返回未关联凭证但与已过账凭证同科目、同日期、同金额同方向的流水；
/// 类型 / 科目不合法时返回中文 400；无 funds.view 权限的成员被拒绝。
/// </summary>
public sealed class JournalsDuplicateApiTests : IAsyncLifetime, IDisposable
{
    private readonly ApiHarness _h = new();
    private readonly HttpClient _client;
    private Guid _accountSetId;
    private Guid _cash;
    private Guid _revenue;
    private Guid _journalId;

    public JournalsDuplicateApiTests() => _client = _h.Client;

    public void Dispose() => _h.Dispose();

    public Task DisposeAsync() => Task.CompletedTask;

    private string Journals(string path) => $"{ApiHarness.ResourcePath(_accountSetId, "Journals")}{path}";

    public async Task InitializeAsync()
    {
        _accountSetId = await _h.CreateAccountSetAsync("重复提示接口");
        _cash = _h.AddRootAccount(_accountSetId, "1001", "库存现金");
        _revenue = _h.AddRootAccount(_accountSetId, "6001", "主营业务收入", AccountCategory.ProfitAndLoss, BalanceDirection.Credit);
        await _h.CreatePostedVoucherAsync(_accountSetId, "2026-02-05", (_cash, 500m, 0m), (_revenue, 0m, 500m));

        await using var db = _h.NewContext();
        var journal = Journal.Create(_accountSetId, JournalType.Cash, "001 现金", _cash, 0m, "001");
        journal.AddEntry(new DateOnly(2026, 2, 5), "手工重复收款", 500m, 0m);
        journal.AddEntry(new DateOnly(2026, 2, 6), "正常支出", 0m, 10m);
        db.Journals.Add(journal);
        await db.SaveChangesAsync();
        _journalId = journal.Id;
    }

    [Fact]
    public async Task DuplicateCheck_ReturnsMatchingUnlinkedEntries()
    {
        var response = await _client.GetAsync(Journals("/duplicate-check?type=1&startDate=2026-02-01&endDate=2026-02-28"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<DuplicateCheckResponse>();
        Assert.NotNull(body);
        Assert.Equal(1, body!.Count);
        var match = Assert.Single(body.Matches);
        Assert.Equal(_journalId, match.JournalId);
        Assert.Equal("手工重复收款", match.Summary);
        Assert.Equal(500m, match.Income);
        Assert.Equal("记-001", match.VoucherNo);
    }

    [Fact]
    public async Task DuplicateCheck_InvalidInputsReturnChineseBadRequest()
    {
        var badType = await _client.GetAsync(Journals("/duplicate-check?type=9"));
        Assert.Equal(HttpStatusCode.BadRequest, badType.StatusCode);
        Assert.Contains("账簿类型无效", await badType.Content.ReadAsStringAsync());

        var badAccount = await _client.GetAsync(Journals($"/duplicate-check?type=1&accountId={_revenue}"));
        Assert.Equal(HttpStatusCode.BadRequest, badAccount.StatusCode);
        Assert.Contains("所选科目不属于库存现金科目", await badAccount.Content.ReadAsStringAsync());

        var badRange = await _client.GetAsync(Journals("/duplicate-check?type=1&startDate=2026-03-01&endDate=2026-02-01"));
        Assert.Equal(HttpStatusCode.BadRequest, badRange.StatusCode);
        Assert.Contains("起始日期不能晚于截止日期", await badRange.Content.ReadAsStringAsync());
    }

    private sealed record DuplicateMatch(Guid JournalId, Guid EntryId, string Summary, decimal Income, decimal Expense, Guid VoucherId, string VoucherNo);

    private sealed record DuplicateCheckResponse(int Count, DuplicateMatch[] Matches);
}
