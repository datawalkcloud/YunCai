using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using YunCai.Modules.Tax.Application;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Api;

public sealed class TaxBrowserSnapshotsApiTests : IDisposable
{
    private const string TaxpayerNumber = "000000000000000001";
    private readonly ApiHarness _h = new();

    public void Dispose() => _h.Dispose();

    [Fact]
    public async Task 年度结果保存后可重开读取_重复同步覆盖本年_保留其他期间和账套()
    {
        var account = await CreateTaxAccountAsync("同步账套");
        var otherAccount = await CreateTaxAccountAsync("另一账套");
        string PathFor(Guid id) => $"/accountsets/{id}/tax-browser-snapshots/declarations";
        var path = PathFor(account);

        Assert.Empty(await ReadAsync(_h.Client, path, "2025,2026"));
        (await _h.Client.PutAsJsonAsync(path, Payload(
            Snapshot("2025", Declaration("prior", 12)),
            Snapshot("2026", Declaration("current", 23))))).EnsureSuccessStatusCode();

        using var reopened = _h.Factory.CreateAuthenticatedClient();
        var saved = await ReadAsync(reopened, path, "2025,2026");
        Assert.Equal(2, saved.Length);
        Assert.Equal(23, saved[1].Rows[0].GetProperty("payable").GetDecimal());
        Assert.False(saved[1].Rows[0].TryGetProperty("raw", out _));
        Assert.NotEqual(default, saved[1].SavedAt);
        Assert.Empty(await ReadAsync(reopened, PathFor(otherAccount), "2025,2026"));

        // 成功查无记录也应落库，覆盖同年旧记录。
        for (var attempt = 0; attempt < 2; attempt++)
            (await reopened.PutAsJsonAsync(path, Payload(Snapshot("2026")))).EnsureSuccessStatusCode();
        var current = await ReadAsync(reopened, path, "2025,2026");
        Assert.Single(current[0].Rows);
        Assert.Empty(current[1].Rows);
        using var db = _h.NewContext();
        Assert.Equal(2, db.TaxBrowserSnapshots.Count(item => item.AccountSetId == account));
    }

    [Fact]
    public async Task 财报按录入年保存_拒绝错年异常日期及税款_不覆盖旧数据()
    {
        var account = await CreateTaxAccountAsync("财报测试账套");
        var path = $"/accountsets/{account}/tax-browser-snapshots/financialReports";
        static JsonElement Report(string date, decimal amount = 0, string form = "财务报表") =>
            JsonSerializer.SerializeToElement(new
            {
                key = "report", declareKind = form, periodStart = "2025-01-01", periodEnd = "2025-12-31",
                status = "已申报", declareDate = date, payable = amount
            });
        (await _h.Client.PutAsJsonAsync(path, Payload(Snapshot("2026", Report("2026-03-11"))))).EnsureSuccessStatusCode();
        foreach (var invalid in new[] { Report("2025-12-31"), Report("2026-02-30"), Report("2026-03-11", 1), Report("2026-03-11", 0, "其他") })
            Assert.Equal(HttpStatusCode.BadRequest, (await _h.Client.PutAsJsonAsync(path, Payload(Snapshot("2026", invalid)))).StatusCode);
        var saved = Assert.Single(await ReadAsync(_h.Client, path, "2025,2026"));
        Assert.Equal("2026", saved.Scope);
        Assert.Equal("2026-03-11", Assert.Single(saved.Rows).GetProperty("declareDate").GetString());
    }

    [Fact]
    public async Task 拒绝错误税号和不完整批次_保留既有结果_变更税号后隐藏旧结果()
    {
        var account = await CreateTaxAccountAsync("批次账套");
        var path = $"/accountsets/{account}/tax-browser-snapshots/declarations";
        (await _h.Client.PutAsJsonAsync(path, Payload(Snapshot("2026", Declaration("original", 11))))).EnsureSuccessStatusCode();
        var malformed = Payload(Snapshot("2026", Declaration("new", 22)),
            Snapshot("2025", JsonSerializer.SerializeToElement(new { key = "" })));
        Assert.Equal(HttpStatusCode.BadRequest, (await _h.Client.PutAsJsonAsync(path, malformed)).StatusCode);

        var changed = Payload(Snapshot("2026", Declaration("wrong-taxpayer", 33))) with { TaxpayerNumber = "000000000000000002" };
        Assert.Equal(HttpStatusCode.BadRequest, (await _h.Client.PutAsJsonAsync(path, changed)).StatusCode);
        var existing = Assert.Single(await ReadAsync(_h.Client, path, "2025,2026"));
        Assert.Equal("original", Assert.Single(existing.Rows).GetProperty("key").GetString());

        using (var db = _h.NewContext())
        {
            db.AccountSets.Single(item => item.Id == account).UpdateTaxInfo(changed.TaxpayerNumber, 13m, 25m);
            await db.SaveChangesAsync();
        }
        Assert.Empty(await ReadAsync(_h.Client, path, "2026"));
    }

    [Fact]
    public async Task 查看成员可读但不可同步_非成员不可读取()
    {
        const string phone = "13900000092";
        var account = await CreateTaxAccountAsync("权限账套");
        var inaccessible = await CreateTaxAccountAsync("外部账套");
        var path = $"/accountsets/{account}/tax-browser-snapshots/todos";
        var todo = JsonSerializer.SerializeToElement(new { name = "测试待办", dueDate = "", status = "" });
        (await _h.Client.PutAsJsonAsync(path, Payload(Snapshot("current", todo)))).EnsureSuccessStatusCode();

        var user = await _h.Client.PostAsJsonAsync("/users", new { displayName = "税务观察员", phone });
        user.EnsureSuccessStatusCode();
        var member = (await user.Content.ReadFromJsonAsync<UserStub>())!;
        var role = await _h.Client.PostAsJsonAsync($"/accountsets/{account}/roles",
            new { name = "税务查看", permissions = new[] { "tax.view" } });
        role.EnsureSuccessStatusCode();
        var reader = (await role.Content.ReadFromJsonAsync<RoleStub>())!;
        var added = await _h.Client.PostAsJsonAsync($"/accountsets/{account}/members",
            new { name = "税务观察员", phone, roleId = reader.Id });
        added.EnsureSuccessStatusCode();

        using var client = _h.Factory.CreateAuthenticatedClient(member.Id);
        var saved = Assert.Single(await ReadAsync(client, path, "current"));
        Assert.False(Assert.Single(saved.Rows).TryGetProperty("canCorrect", out _));
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PutAsJsonAsync(path, Payload(Snapshot("current")))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.GetAsync($"/accountsets/{inaccessible}/tax-browser-snapshots/todos?scopes=current")).StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("江苏省")]
    public async Task 企业查询按税号保存_不依赖账套地区(string? region)
    {
        var account = await CreateTaxAccountAsync("更正清单账套");
        using (var db = _h.NewContext())
        {
            db.AccountSets.Single(item => item.Id == account).UpdateTaxLoginInfo(region, null, null, null, null);
            await db.SaveChangesAsync();
        }

        var path = $"/accountsets/{account}/tax-browser-snapshots/corrections";
        var row = JsonSerializer.SerializeToElement(new
        {
            position = 1, form = "测试申报表", periodStart = "2026-01-01", periodEnd = "2026-01-31",
            declaredOn = "2026-02-15", amount = "0", actions = new[] { "更正" }
        });
        var payload = Payload(Snapshot("current", row));

        Assert.Equal(HttpStatusCode.BadRequest, (await _h.Client.PutAsJsonAsync(path,
            payload with { TaxpayerNumber = "000000000000000002" })).StatusCode);
        (await _h.Client.PutAsJsonAsync(path, payload)).EnsureSuccessStatusCode();
        Assert.Equal("测试申报表", Assert.Single(Assert.Single(await ReadAsync(_h.Client, path, "current")).Rows)
            .GetProperty("form").GetString());

        var ordinaryQuery = $"/accountsets/{account}/tax-browser-snapshots/declarations";
        (await _h.Client.PutAsJsonAsync(ordinaryQuery, Payload(Snapshot("2026", Declaration("ordinary", 0))))).EnsureSuccessStatusCode();
        Assert.Single(Assert.Single(await ReadAsync(_h.Client, ordinaryQuery, "2026")).Rows);
    }

    private async Task<Guid> CreateTaxAccountAsync(string name)
    {
        var id = await _h.CreateAccountSetAsync(name);
        using var db = _h.NewContext();
        var account = db.AccountSets.Single(item => item.Id == id);
        account.UpdateTaxInfo(TaxpayerNumber, 13m, 25m);
        account.UpdateTaxLoginInfo("浙江省", null, null, null, null);
        await db.SaveChangesAsync();
        return id;
    }

    private static async Task<TaxBrowserSnapshotResult[]> ReadAsync(HttpClient client, string path, string scopes)
        => (await client.GetFromJsonAsync<TaxBrowserSnapshotResult[]>(path + "?scopes=" + scopes))!;

    private static TaxBrowserSnapshotInput Snapshot(string scope, params JsonElement[] rows) => new(scope, rows, null, null);
    private static SavePayload Payload(params TaxBrowserSnapshotInput[] snapshots) => new(TaxpayerNumber, snapshots);

    private static JsonElement Declaration(string key, decimal amount) => JsonSerializer.SerializeToElement(new
    {
        key, declareKind = "测试税种", periodStart = "2026-01-01", periodEnd = "2026-01-31",
        status = "已申报", payable = amount, declareDate = "2026-02-15", feedback = "", raw = "原始内容不会入库"
    });

    [Fact]
    public async Task 缴款记录保存后可回读_含入退库日期且旧行无入库日仍可读取()
    {
        var account = await CreateTaxAccountAsync("缴款账套");
        var path = $"/accountsets/{account}/tax-browser-snapshots/payments";
        (await _h.Client.PutAsJsonAsync(path, Payload(Snapshot("2026",
            Payment("paid-1", "2026-03-10", "2026-03-12"),
            Payment("paid-2", "2026-04-01"))))).EnsureSuccessStatusCode();

        using var reopened = _h.Factory.CreateAuthenticatedClient();
        var saved = Assert.Single(await ReadAsync(reopened, path, "2026"));
        Assert.Equal(2, saved.Rows.Length);
        var first = saved.Rows[0];
        Assert.Equal("paid-1", first.GetProperty("key").GetString());
        Assert.Equal("2026-03-10", first.GetProperty("paidOn").GetString());
        Assert.Equal("2026-03-12", first.GetProperty("treasuryDate").GetString());
        Assert.False(first.TryGetProperty("raw", out _));
        // 旧结构行不含入退库日期，仍应正常读取。
        var legacy = saved.Rows[1];
        Assert.Equal("paid-2", legacy.GetProperty("key").GetString());
        Assert.Equal("2026-04-01", legacy.GetProperty("paidOn").GetString());
        Assert.False(legacy.TryGetProperty("treasuryDate", out _));
    }

    [Fact]
    public async Task 缴款记录非法入退库日期整批拒绝_原数据不变()
    {
        var account = await CreateTaxAccountAsync("缴款批次账套");
        var path = $"/accountsets/{account}/tax-browser-snapshots/payments";
        (await _h.Client.PutAsJsonAsync(path, Payload(Snapshot("2026",
            Payment("original", "2026-05-10", "2026-05-11"))))).EnsureSuccessStatusCode();

        var malformed = Payload(Snapshot("2026",
            Payment("keep", "2026-06-01", "2026-06-02"),
            Payment("bad", "2026-06-05", "2026-13-45")));
        Assert.Equal(HttpStatusCode.BadRequest, (await _h.Client.PutAsJsonAsync(path, malformed)).StatusCode);

        var existing = Assert.Single(await ReadAsync(_h.Client, path, "2026"));
        Assert.Equal("original", Assert.Single(existing.Rows).GetProperty("key").GetString());
    }

    [Fact]
    public async Task 完税证明_开具日和入库日不同_分别保存()
    {
        var account = await CreateTaxAccountAsync("证明测试账套");
        var path = $"/accountsets/{account}/tax-browser-snapshots/certificates";
        var row = JsonSerializer.SerializeToElement(new
        {
            key = "test-cert", issuedOn = "2024-04-16", treasuryDate = "2024-04-12", raw = "不保存"
        });
        (await _h.Client.PutAsJsonAsync(path, Payload(Snapshot("2024", row)))).EnsureSuccessStatusCode();
        var saved = Assert.Single(Assert.Single(await ReadAsync(_h.Client, path, "2024")).Rows);
        Assert.Equal("2024-04-16", saved.GetProperty("issuedOn").GetString());
        Assert.Equal("2024-04-12", saved.GetProperty("treasuryDate").GetString());
        Assert.False(saved.TryGetProperty("raw", out _));
    }

    private static JsonElement Payment(string key, string paidOn, string treasuryDate) =>
        JsonSerializer.SerializeToElement(new { key, paidOn, treasuryDate, raw = "原始内容不会入库" });

    // 旧结构行不带 treasuryDate 属性，而非序列化为 null。
    private static JsonElement Payment(string key, string paidOn) =>
        JsonSerializer.SerializeToElement(new { key, paidOn, raw = "原始内容不会入库" });

    private sealed record SavePayload(string TaxpayerNumber, TaxBrowserSnapshotInput[] Snapshots);
    private sealed record UserStub(string Id);
    private sealed record RoleStub(Guid Id);
}
