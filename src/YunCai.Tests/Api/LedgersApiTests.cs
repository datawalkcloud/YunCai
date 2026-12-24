using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Assist.Domain;
using YunCai.Modules.Assist.Application;
using YunCai.Modules.Identity.Domain;
using YunCai.Modules.Ledgers.Application;
using Xunit;

namespace YunCai.Tests.Api;

/// <summary>
/// 账簿 HTTP 集成测试：一套「两级科目 + 双辅助核算 + 跨两个自然月」的数据，把九个账页与导出跑齐。
/// 断言盯住会计口径本身，而不是只要求 200：
/// - 明细账期初/本月合计/本年累计行齐备，滚动余额等于逐笔借贷累加；
/// - 上级科目（showOnlyLeaf=false）的发生额恒等于其下级之和；
/// - 序时账与凭证汇总表的借贷合计相等，且只认已过账凭证；
/// - 核算项目余额表按档案分别计全额，组合表主次类别交叉，账龄按七档归集；
/// - 每种账页都能导出非空 xlsx。
/// </summary>
public sealed class LedgersApiTests : IAsyncLifetime, IDisposable
{
    private readonly ApiHarness _h = new();
    private readonly HttpClient _client;

    private Guid _accountSetId;
    private Guid _cash;
    private Guid _ar;
    private Guid _arA;
    private Guid _arB;
    private Guid _exp;
    private Guid _expWage;
    private Guid _rev;
    private Guid _cap;
    private Guid _customerA;
    private Guid _vendorB;

    public LedgersApiTests() => _client = _h.Client;

    public void Dispose() => _h.Dispose();

    private string Ledgers(string path) => $"{ApiHarness.ResourcePath(_accountSetId, "Ledgers")}{path}";

    public async Task InitializeAsync()
    {
        _accountSetId = await _h.CreateAccountSetAsync("账簿联调");
        _cash = _h.AddRootAccount(_accountSetId, "1001", "库存现金");
        _ar = _h.AddRootAccount(_accountSetId, "1122", "应收账款");
        _arA = _h.AddChildAccount(_ar, "112201", "应收账款—甲");
        _arB = _h.AddChildAccount(_ar, "112202", "应收账款—乙");
        _exp = _h.AddRootAccount(_accountSetId, "6602", "管理费用", AccountCategory.ProfitAndLoss, BalanceDirection.Debit);
        _expWage = _h.AddChildAccount(_exp, "660201", "工资");
        _rev = _h.AddRootAccount(_accountSetId, "6001", "主营业务收入", AccountCategory.ProfitAndLoss, BalanceDirection.Credit);
        _cap = _h.AddRootAccount(_accountSetId, "4001", "实收资本", AccountCategory.Equity, BalanceDirection.Credit);

        await PutJsonAsync($"/AccountSets/{_accountSetId}/assist-types", new[] { (int)AssistType.Customer, (int)AssistType.Vendor });
        _customerA = await CreateAssistItemAsync(AssistType.Customer, "0001", "甲公司");
        _vendorB = await CreateAssistItemAsync(AssistType.Vendor, "0002", "乙工厂");
        await PutJsonAsync($"{ApiHarness.ResourcePath(_accountSetId, "Accounts")}/{_arA}/assist-types", new[]
        {
            new { type = (int)AssistType.Customer, isRequired = false },
            new { type = (int)AssistType.Vendor, isRequired = false },
        });

        // 1 月：赊销挂客户+供应商；收款冲销
        await PostVoucherAsync("2026-01-05", new[]
        {
            ("赊销甲公司产品", _arA, 1000m, 0m, new[] { (_customerA, (int)AssistType.Customer), (_vendorB, (int)AssistType.Vendor) }),
            ("赊销甲公司产品", _rev, 0m, 1000m, Array.Empty<(Guid, int)>()),
        });
        await PostVoucherAsync("2026-01-31", new[]
        {
            ("收到甲公司货款", _cash, 500m, 0m, Array.Empty<(Guid, int)>()),
            ("收到甲公司货款", _arA, 0m, 500m, new[] { (_customerA, (int)AssistType.Customer) }),
        });
        // 2 月：费用 + 投入资本
        await PostVoucherAsync("2026-02-10", new[]
        {
            ("发放工资", _expWage, 300m, 0m, Array.Empty<(Guid, int)>()),
            ("发放工资", _cash, 0m, 300m, Array.Empty<(Guid, int)>()),
        });
        await PostVoucherAsync("2026-02-20", new[]
        {
            ("股东投入", _cash, 2000m, 0m, Array.Empty<(Guid, int)>()),
            ("股东投入", _cap, 0m, 2000m, Array.Empty<(Guid, int)>()),
        });
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task AssistSubsidiary_CustomCategory_FiltersByItemAndExports()
    {
        using var created = await _client.PostAsJsonAsync(ApiHarness.ResourcePath(_accountSetId, "assist-categories"),
            new { name = "经营渠道", hierarchical = false });
        created.EnsureSuccessStatusCode();
        var category = (await created.Content.ReadFromJsonAsync<AssistCategoryDto>())!;
        var type = (AssistType)category.Type;
        await PutJsonAsync($"/AccountSets/{_accountSetId}/assist-types",
            new[] { (int)AssistType.Customer, (int)AssistType.Vendor, category.Type });
        var item = await CreateAssistItemAsync(type, "0001", "直营网点");
        var otherItem = await CreateAssistItemAsync(type, "0002", "线上渠道");
        var account = _h.AddRootAccount(_accountSetId, "1221", "渠道往来");
        await PutJsonAsync($"{ApiHarness.ResourcePath(_accountSetId, "Accounts")}/{account}/assist-types",
            new[] { new { type = category.Type, isRequired = false } });
        await PostVoucherAsync("2026-02-23",
        [
            ("渠道款", account, 120m, 0m, [(item, category.Type)]),
            ("渠道款", _rev, 0m, 120m, []),
        ]);
        await PostVoucherAsync("2026-02-24",
        [
            ("另一渠道", account, 80m, 0m, [(otherItem, category.Type)]),
            ("另一渠道", _rev, 0m, 80m, []),
        ]);

        var lookup = ApiHarness.ResourcePath(_accountSetId, "AssistItems");
        var categories = await GetAsync<LedgerAssistCategoryDto[]>($"{lookup}/ledger-categories");
        Assert.Contains(categories, c => c.Type == category.Type && c.Name == "经营渠道");
        var items = await GetAsync<LedgerAssistItemDto[]>($"{lookup}/ledger-items?type={category.Type}");
        Assert.Equal(new[] { item, otherItem }, items.Select(row => row.Id));
        var viewer = new User { Id = Guid.NewGuid().ToString(), Username = "ledger-reader", DisplayName = "账簿查看人" };
        await using var db = _h.NewContext();
        db.Users.Add(viewer);
        await db.SaveChangesAsync();
        using var reader = _h.Factory.CreateAuthenticatedClient(viewer.Id);
        using var forbidden = await reader.GetAsync($"{lookup}/ledger-items?type={category.Type}");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        var role = AccountSetRole.Create(_accountSetId, "查看账簿", ["ledgers.view"]);
        db.AccountSetRoles.Add(role);
        db.AccountSetMembers.Add(AccountSetMember.Create(_accountSetId, viewer.DisplayName, "13900000009", null, role.Id, viewer.Id));
        await db.SaveChangesAsync();
        using var actualOptions = await reader.GetAsync($"{lookup}/ledger-items?type={category.Type}");
        using var fullArchive = await reader.GetAsync($"{lookup}?type={category.Type}");
        Assert.Equal(HttpStatusCode.OK, actualOptions.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, fullArchive.StatusCode);

        var filters = $"?assistType={category.Type}&assistItemId={item}&startDate=2026-02-01&endDate=2026-02-28";
        var ledger = await GetAsync<AssistSubsidiary>(Ledgers($"/assist-subsidiary{filters}"));
        Assert.Equal("经营渠道", ledger.AssistTypeText);
        var section = Assert.Single(Assert.Single(ledger.Accounts).Items);
        Assert.Equal("直营网点", section.Name);
        Assert.Equal(120m, section.TotalDebit);
        Assert.Equal(120m, Assert.Single(section.Rows, row => row.Kind == 0).Balance);
        using var exported = await _client.GetAsync(Ledgers($"/assist-subsidiary/export{filters}"));
        using var printed = await _client.GetAsync(Ledgers($"/assist-subsidiary/pdf{filters}"));
        exported.EnsureSuccessStatusCode();
        printed.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task VoucherAssistBalance_MatchesCompleteSelectionAndAccountSet()
    {
        var customer = $"{(int)AssistType.Customer}:{_customerA:N}";
        var vendor = $"{(int)AssistType.Vendor}:{_vendorB:N}";
        string Url(Guid accountId, string combo)
            => Ledgers($"/voucher-assist-balance?accountId={accountId}&endDate=2026-01-01&comboKey={Uri.EscapeDataString(combo)}");

        var pair = await GetAsync<VoucherAssistBalanceDto>(Url(_arA, $"{vendor};{customer}"));
        var single = await GetAsync<VoucherAssistBalanceDto>(Url(_arA, customer));
        Assert.Equal(1000m, pair.Net);
        Assert.Equal(-500m, single.Net);

        var other = await _h.CreateAccountSetAsync("另一账套");
        var otherAccount = _h.AddRootAccount(other, "1122", "应收账款");
        using var missing = await _client.GetAsync(Url(otherAccount, customer));
        using var invalid = await _client.GetAsync(Url(_arA, "无效组合"));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Fact]
    public async Task Subsidiary_RollsBalanceAndInsertsMonthAndYearTotals()
    {
        var ledger = await GetAsync<SubsidiaryLedger>(Ledgers("/subsidiary?startDate=2026-01-01&endDate=2026-02-28&accountFrom=1001&accountTo=1122"));

        // 应收账款只有 1 月发生额（1122 上级取其下级 112201）：1、2 月各一组合计行，2 月合计为 0
        var ar = ledger.Accounts.Single(a => a.Code == "112201");
        Assert.Equal(1000m, ar.TotalDebit);
        Assert.Equal(500m, ar.TotalCredit);
        Assert.Single(ar.Rows, r => r.Kind == 1);
        Assert.Equal(2, ar.Rows.Count(r => r.Kind == 0));
        Assert.Equal(2, ar.Rows.Count(r => r.Kind == 2));
        Assert.Equal(2, ar.Rows.Count(r => r.Kind == 3));
        var febMonth = ar.Rows.Last(r => r.Kind == 2);
        Assert.Equal("2026-02-28", febMonth.Date);
        Assert.Equal(0m, febMonth.Debit);
        Assert.Equal(500m, febMonth.Balance);

        // 滚动余额必须等于逐笔借贷的净额累加
        var running = 0m;
        foreach (var row in ar.Rows.Where(r => r.Kind == 0))
        {
            running += row.Debit - row.Credit;
            Assert.Equal(running, row.Balance!.Value);
        }
        Assert.Equal(500m, running);

        // 库存现金跨两个月：每月一组「本月合计 + 本年累计」，末组累计等于全区间发生额
        var cash = ledger.Accounts.Single(a => a.Code == "1001");
        Assert.Equal(2, cash.Rows.Count(r => r.Kind == 2));
        Assert.Equal(2, cash.Rows.Count(r => r.Kind == 3));
        var cashYear = cash.Rows.Last(r => r.Kind == 3);
        Assert.Equal(2500m, cash.Rows.Where(r => r.Kind == 0).Sum(r => r.Debit));
        Assert.Equal(2500m, cashYear.Debit);
        Assert.Equal(300m, cashYear.Credit);
        Assert.Equal("本年累计", cashYear.Summary);
        Assert.Equal("本月合计", cash.Rows.Last(r => r.Kind == 2).Summary);
    }

    [Fact]
    public async Task Subsidiary_RangeStartingMidYearRollsOpeningAndYearTotal()
    {
        // 区间从年中开始时：期初已含之前月份的余额，本年累计仍从 1 月起算
        var ledger = await GetAsync<SubsidiaryLedger>(
            Ledgers("/subsidiary?startDate=2026-02-01&endDate=2026-02-28&accountFrom=1001&accountTo=1001"));
        var cash = ledger.Accounts.Single(a => a.Code == "1001");

        var opening = cash.Rows.Single(r => r.Kind == 1);
        Assert.Equal("2026-02-01", opening.Date);
        Assert.Equal(500m, opening.Balance);
        // 期初行借贷两栏是年初至期初的累计发生额（1 月收到货款 500）
        Assert.Equal(500m, opening.Debit);
        Assert.Equal(0m, opening.Credit);

        var entries = cash.Rows.Where(r => r.Kind == 0).ToList();
        Assert.Equal(2, entries.Count);
        Assert.Equal(200m, entries[0].Balance);
        Assert.Equal(2200m, entries[1].Balance);

        var month = cash.Rows.Single(r => r.Kind == 2);
        Assert.Equal(2000m, month.Debit);
        Assert.Equal(300m, month.Credit);
        Assert.Equal(2200m, month.Balance);

        var year = cash.Rows.Single(r => r.Kind == 3);
        Assert.Equal(2500m, year.Debit);
        Assert.Equal(300m, year.Credit);
        Assert.Equal(2200m, year.Balance);
        Assert.Equal("2026-02-28", year.Date);
    }

    [Fact]
    public async Task Subsidiary_SummaryKeywordKeepsBalanceButFiltersRows()
    {
        // 摘要关键字只影响列示行，不改变发生额合计与余额（会计口径的硬要求）
        var all = await GetAsync<SubsidiaryLedger>(Ledgers("/subsidiary?startDate=2026-01-01&endDate=2026-01-31&accountFrom=1122&accountTo=1122"));
        var filtered = await GetAsync<SubsidiaryLedger>(
            Ledgers("/subsidiary?startDate=2026-01-01&endDate=2026-01-31&accountFrom=1122&accountTo=1122&summaryKeyword=赊销"));

        Assert.Equal(all.Accounts[0].TotalDebit, filtered.Accounts[0].TotalDebit);
        Assert.Single(filtered.Accounts[0].Rows, r => r.Kind == 0);
        Assert.Equal(2, all.Accounts[0].Rows.Count(r => r.Kind == 0));
    }

    [Fact]
    public async Task General_ParentEqualsSumOfChildren()
    {
        var ledger = await GetAsync<GeneralLedger>(Ledgers("/general?startDate=2026-01-01&endDate=2026-02-28&showOnlyLeaf=false"));
        var parent = ledger.Accounts.Single(a => a.Code == "1122");
        var child = ledger.Accounts.Single(a => a.Code == "112201");

        Assert.Equal(child.TotalDebit, parent.TotalDebit);
        Assert.Equal(child.TotalCredit, parent.TotalCredit);

        // 1122 只有 1 月发生额：2 月仍占一行且期末延续上月，保证余额连续
        Assert.Equal(2, parent.Rows.Length);
        Assert.Equal(parent.Rows[0].EndingDebit, parent.Rows[1].OpeningDebit);
        Assert.Equal(500m, parent.Rows[1].EndingDebit);
    }

    [Fact]
    public async Task Journal_AndVoucherSummary_AreBalancedAndPostedOnly()
    {
        var journal = await GetAsync<JsonElement>(Ledgers("/journal?startDate=2026-01-01&endDate=2026-02-28"));
        Assert.Equal(journal.GetProperty("totalDebit").GetDecimal(), journal.GetProperty("totalCredit").GetDecimal());
        Assert.Equal(3800m, journal.GetProperty("totalDebit").GetDecimal());
        Assert.Equal(4, journal.GetProperty("voucherCount").GetInt32());

        // 凭证汇总表默认只列末级科目，借贷合计必然相等
        var leaf = await GetAsync<VoucherSummary>(Ledgers("/voucher-summary?startDate=2026-01-01&endDate=2026-02-28"));
        Assert.Equal(leaf.Rows.Sum(r => r.Debit), leaf.Rows.Sum(r => r.Credit));
        Assert.Equal(4, leaf.VoucherCount);
        Assert.Equal(2500m, leaf.Rows.Single(r => r.Code == "1001").Debit);
        Assert.Equal(300m, leaf.Rows.Single(r => r.Code == "1001").Credit);

        // showOnlyLeaf=false 时上级科目汇总其全部下级的发生额
        var rolled = await GetAsync<VoucherSummary>(Ledgers("/voucher-summary?startDate=2026-01-01&endDate=2026-02-28&showOnlyLeaf=false"));
        Assert.Equal(1000m, rolled.Rows.Single(r => r.Code == "1122").Debit);
        Assert.Equal(500m, rolled.Rows.Single(r => r.Code == "1122").Credit);
        // 页面按 parentCode 把平表挂成树：下级指向上级，一级科目为空
        Assert.Equal("1122", rolled.Rows.Single(r => r.Code == "112201").ParentCode);
        Assert.Null(rolled.Rows.Single(r => r.Code == "1122").ParentCode);
    }

    [Fact]
    public async Task Journal_AccountFilter_ListsWholeVoucherNotOnlyMatchingEntries()
    {
        // 序时账是凭证流水：科目条件只决定哪些凭证出现，命中后整张列示，否则借贷合计不再自平
        var journal = await GetAsync<JsonElement>(Ledgers("/journal?startDate=2026-01-01&endDate=2026-01-31&accountFrom=1001&accountTo=1001"));
        var codes = journal.GetProperty("rows").EnumerateArray()
            .Select(r => r.GetProperty("accountCode").GetString()).ToList();

        Assert.Contains("1001", codes);
        Assert.Contains("112201", codes);
        Assert.Equal(journal.GetProperty("totalDebit").GetDecimal(), journal.GetProperty("totalCredit").GetDecimal());
    }

    [Fact]
    public async Task UnpostedDraftIsReportedInMetaAndExcludedFromRows()
    {
        // 再制一张不过账的草稿：账页不列它，但 meta 要把未过账张数透出给页面提示
        await PostVoucherAsync("2026-02-25", new[]
        {
            ("草稿不提", _cash, 777m, 0m, Array.Empty<(Guid, int)>()),
            ("草稿不提", _cap, 0m, 777m, Array.Empty<(Guid, int)>()),
        }, post: false);

        var ledger = await GetAsync<SubsidiaryLedger>(Ledgers("/subsidiary?startDate=2026-02-01&endDate=2026-02-28&accountFrom=1001&accountTo=1001"));
        Assert.Equal(1, ledger.Meta.UnpostedVoucherCount);
        Assert.DoesNotContain(ledger.Accounts[0].Rows, r => r.Summary == "草稿不提");
    }

    [Fact]
    public async Task SoftDeletedDraftIsNotReportedInUnpostedMeta()
    {
        // 回收站里的草稿不算「未入账草稿」：提示只应指向仍可打开保存的凭证，
        // 否则用户按提示跳过去看不到任何待处理单据。
        var draftId = await PostVoucherAsync("2026-02-26", new[]
        {
            ("已删草稿", _cash, 888m, 0m, Array.Empty<(Guid, int)>()),
            ("已删草稿", _cap, 0m, 888m, Array.Empty<(Guid, int)>()),
        }, post: false);

        var before = await GetAsync<SubsidiaryLedger>(Ledgers("/subsidiary?startDate=2026-02-01&endDate=2026-02-28&accountFrom=1001&accountTo=1001"));
        Assert.Equal(1, before.Meta.UnpostedVoucherCount);

        var deleted = await _client.DeleteAsync($"{ApiHarness.ResourcePath(_accountSetId, "Vouchers")}/{draftId}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        var after = await GetAsync<SubsidiaryLedger>(Ledgers("/subsidiary?startDate=2026-02-01&endDate=2026-02-28&accountFrom=1001&accountTo=1001"));
        Assert.Equal(0, after.Meta.UnpostedVoucherCount);
    }

    [Fact]
    public async Task AssistBalance_PerItemCarriesFullAmount()
    {
        var balance = await GetAsync<AssistBalance>(
            Ledgers($"/assist-balance?assistType={(int)AssistType.Customer}&startDate=2026-01-01&endDate=2026-02-28"));
        Assert.Equal("客户", balance.AssistTypeText);
        var row = balance.Accounts.Single(a => a.Code == "112201").Rows.Single(r => r.Name.Contains("甲公司"));
        Assert.Equal(1000m, row.PeriodDebit);
        Assert.Equal(500m, row.PeriodCredit);
        Assert.Equal(500m, row.EndingDebit);
    }

    [Fact]
    public async Task AssistBalance_SummarizesAnItemAcrossAccountsAndCanExpandAccounts()
    {
        await PutJsonAsync($"{ApiHarness.ResourcePath(_accountSetId, "Accounts")}/{_arB}/assist-types",
            new[] { new { type = (int)AssistType.Customer, isRequired = true } });
        await PostVoucherAsync("2026-01-18",
        [
            ("客户预收款", _cash, 100m, 0m, []),
            ("客户预收款", _arB, 0m, 100m, [(_customerA, (int)AssistType.Customer)]),
        ]);

        var path = Ledgers($"/assist-balance?assistType={(int)AssistType.Customer}&startDate=2026-02-01&endDate=2026-02-28&showYearToDate=true");
        var result = await GetAsync<AssistBalanceDto>(path);
        var view = Assert.IsType<AssistBalanceViewDto>(result.View);
        Assert.Equal(2, view.Rows.Count);
        Assert.True(view.Rows[1].IsTotal);
        Assert.Equal("甲公司", view.Rows[0].Cells[1].Text);
        var opening = view.Columns.Select((column, index) => (column, index))
            .Single(pair => pair.column.Group == "期初余额" && pair.column.Title == "借方").index;
        Assert.Equal(400m, view.Rows[0].Cells[opening].Amount);
        Assert.Equal(400m, view.Rows[1].Cells[opening].Amount);
        var accountRows = await GetAsync<AssistBalanceDto>(path + "&showAccount=true");
        Assert.Equal(3, accountRows.View!.Rows.Count);
        var horizontal = await GetAsync<AssistBalanceDto>(path + "&showAccount=true&showAccountHorizontal=true");
        var expanded = Assert.IsType<AssistBalanceViewDto>(horizontal.View);
        Assert.Equal(2, expanded.Rows.Count);
        Assert.Contains(expanded.Columns, column => column.Group?.StartsWith("112201") == true);
        Assert.Contains(expanded.Columns, column => column.Group?.StartsWith("112202") == true);
        var yearDebit = expanded.Columns.Select((column, index) => (column, index))
            .Single(pair => pair.column.Group?.StartsWith("112201") == true
                            && pair.column.SubGroup == "本年累计" && pair.column.Title == "借方").index;
        Assert.Equal(1000m, expanded.Rows[0].Cells[yearDebit].Amount);
    }

    [Fact]
    public async Task AssistSubsidiaryAndCombine_CrossReferenceBothTypes()
    {
        var subsidiary = await GetAsync<AssistSubsidiary>(
            Ledgers($"/assist-subsidiary?assistType={(int)AssistType.Customer}&startDate=2026-01-01&endDate=2026-02-28"));
        var customerItem = subsidiary.Accounts
            .Single(a => a.Code == "112201")
            .Items
            .Single(i => i.Name.Contains("甲公司"));
        Assert.Equal(1000m, customerItem.TotalDebit);
        Assert.Equal(500m, customerItem.TotalCredit);
        // 档案段复用明细账的行结构：期初 + 两笔逐行（均在 1 月）+ 1、2 月各一组「本月合计 + 本年累计」
        Assert.Single(customerItem.Rows, r => r.Kind == 1);
        Assert.Equal(2, customerItem.Rows.Count(r => r.Kind == 0));
        Assert.Equal(2, customerItem.Rows.Count(r => r.Kind == 2));
        Assert.Equal(2, customerItem.Rows.Count(r => r.Kind == 3));
        // 末笔余额等于「借 - 贷」净额，与明细账同一口径
        Assert.Equal(500m, customerItem.Rows.Single(r => r.Kind == 0 && r.Debit == 0m).Balance);

        var combine = await GetAsync<AssistCombine>(
            Ledgers($"/assist-combine?assistType={(int)AssistType.Customer}&secondaryAssistType={(int)AssistType.Vendor}"
                + "&startDate=2026-01-01&endDate=2026-02-28"));
        Assert.Equal("客户", combine.AssistTypeText);
        Assert.Equal("供应商", combine.SecondaryAssistTypeText);
        // 唯一同时挂客户与供应商的分录：甲公司 × 乙工厂 = 1000 借方
        var pair = Assert.Single(combine.Rows);
        Assert.Equal(0, pair.Kind);
        Assert.Contains("甲公司", pair.PrimaryName);
        Assert.Contains("乙工厂", pair.SecondaryName);
        Assert.Equal(0m, pair.OpeningDebit);
        Assert.Equal(1000m, pair.PeriodDebit);
        Assert.Equal(0m, pair.PeriodCredit);
        Assert.Equal(1000m, pair.EndingDebit);
        // 不拆科目时行上不带科目列，勾选后才带出
        Assert.False(combine.ShowAccount);
        Assert.Null(pair.AccountCode);
        // 只有同时挂主、次两类档案的分录才进组合表：贷方那笔没挂供应商，因此不进表
        Assert.Equal(1000m, combine.TotalPeriodDebit);
        Assert.Equal(0m, combine.TotalPeriodCredit);
        Assert.Equal(1000m, combine.TotalEndingDebit);
    }

    [Fact]
    public async Task AssistCombine_CarriesOpeningFromPriorEntriesAndHonorsToggles()
    {
        var baseUrl = $"/assist-combine?assistType={(int)AssistType.Customer}&secondaryAssistType={(int)AssistType.Vendor}";

        // 区间起点落在 2 月：1 月那笔「甲公司 × 乙工厂」变成期初余额，本期无发生额也照样出行
        var feb = await GetAsync<AssistCombine>(Ledgers($"{baseUrl}&startDate=2026-02-01&endDate=2026-02-28"));
        var row = Assert.Single(feb.Rows);
        Assert.Equal(1000m, row.OpeningDebit);
        Assert.Equal(0m, row.PeriodDebit);
        Assert.Equal(1000m, row.EndingDebit);
        Assert.Equal(1000m, feb.TotalOpeningDebit);

        // 「显示科目」：明细行按科目再拆一层，带出挂档案的科目
        var byAccount = await GetAsync<AssistCombine>(
            Ledgers($"{baseUrl}&startDate=2026-01-01&endDate=2026-02-28&showAccount=true"));
        var detail = Assert.Single(byAccount.Rows);
        Assert.True(byAccount.ShowAccount);
        Assert.Equal("112201", detail.AccountCode);
        Assert.Equal("应收账款—甲", detail.AccountName);

        // 「显示主辅助类别合计」：每个主档案之后追加一行合计，次档案名称列写「合计」
        var withTotal = await GetAsync<AssistCombine>(
            Ledgers($"{baseUrl}&startDate=2026-01-01&endDate=2026-02-28&showPrimaryTotal=true"));
        Assert.Equal(2, withTotal.Rows.Length);
        Assert.Equal(0, withTotal.Rows[0].Kind);
        var primaryTotal = withTotal.Rows[1];
        Assert.Equal(1, primaryTotal.Kind);
        Assert.Equal("合计", primaryTotal.SecondaryName);
        Assert.Equal(1000m, primaryTotal.PeriodDebit);
        // 合计行只是明细行的汇总，表脚总计仍只按明细行累加，不重复计入
        Assert.Equal(1000m, withTotal.TotalPeriodDebit);
    }

    [Fact]
    public async Task AssistCombinePdf_RendersSheetWithBothTogglesOn()
    {
        // 组合表的打印版式后补：勾选两个开关后仍要出横版 PDF，而不是「暂不支持打印」
        var response = await _client.GetAsync(
            Ledgers($"/assist-combine/pdf?assistType={(int)AssistType.Customer}&secondaryAssistType={(int)AssistType.Vendor}"
                + "&startDate=2026-01-01&endDate=2026-02-28&showAccount=true&showPrimaryTotal=true"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
        Assert.True(bytes.Length > 1_000, $"组合表打印稿体积异常偏小：{bytes.Length} 字节");
    }

    [Fact]
    public async Task AssistCombine_CustomSecondaryCategory_BindsAndShowsRealName()
    {
        // 自定义类别编号（8+）不是 AssistType 的具名成员：次类别若直接绑定枚举，会被模型校验拦成
        // 「One or more validation errors occurred」，且表头会兜底成数字串。这里锁死两处修复。
        using var created = await _client.PostAsJsonAsync(ApiHarness.ResourcePath(_accountSetId, "assist-categories"),
            new { name = "经营渠道", hierarchical = false });
        created.EnsureSuccessStatusCode();
        var category = (await created.Content.ReadFromJsonAsync<AssistCategoryDto>())!;
        var customType = category.Type;
        await PutJsonAsync($"/AccountSets/{_accountSetId}/assist-types",
            new[] { (int)AssistType.Customer, (int)AssistType.Vendor, customType });
        var channelItem = await CreateAssistItemAsync((AssistType)customType, "0001", "直营网点");
        var channelAccount = _h.AddRootAccount(_accountSetId, "1123", "渠道应收");
        await PutJsonAsync($"{ApiHarness.ResourcePath(_accountSetId, "Accounts")}/{channelAccount}/assist-types",
            new[]
            {
                new { type = (int)AssistType.Customer, isRequired = false },
                new { type = customType, isRequired = false },
            });
        // 一条分录同时挂客户与自定义渠道档案 → 组合表应出现「甲公司 × 直营网点」
        await PostVoucherAsync("2026-01-15", new[]
        {
            ("渠道赊销", channelAccount, 600m, 0m, new[] { (_customerA, (int)AssistType.Customer), (channelItem, customType) }),
            ("渠道赊销", _rev, 0m, 600m, Array.Empty<(Guid, int)>()),
        });

        var combine = await GetAsync<AssistCombine>(
            Ledgers($"/assist-combine?assistType={(int)AssistType.Customer}&secondaryAssistType={customType}"
                + "&startDate=2026-01-01&endDate=2026-02-28"));
        // 表头用真实类别名，而不是 AssistTypeText.Of 兜底的数字串
        Assert.Equal("经营渠道", combine.SecondaryAssistTypeText);
        var pair = Assert.Single(combine.Rows);
        Assert.Contains("甲公司", pair.PrimaryName);
        Assert.Contains("直营网点", pair.SecondaryName);
        Assert.Equal(600m, pair.PeriodDebit);

        // 导出走 LedgerPageQuery 的次类别绑定，同样要能吃下自定义类别编号
        var exported = await _client.GetAsync(
            Ledgers($"/assist-combine/export?assistType={(int)AssistType.Customer}&secondaryAssistType={customType}"
                + "&startDate=2026-01-01&endDate=2026-02-28"));
        Assert.Equal(HttpStatusCode.OK, exported.StatusCode);
        var bytes = await exported.Content.ReadAsByteArrayAsync();
        Assert.Equal(new byte[] { 0x50, 0x4B }, bytes[..2]);
    }

    [Fact]
    public async Task MultiColumn_SpreadsChildAccountsIntoColumns()
    {
        var multi = await GetAsync<MultiColumn>(
            Ledgers($"/multi-column?accountId={_exp}&startDate=2026-01-01&endDate=2026-02-28"));
        Assert.Equal("6602", multi.Code);
        Assert.Equal("借方", multi.ColumnDirection);
        Assert.Contains("工资", multi.Columns.Select(c => c.Name));
        var entry = Assert.Single(multi.Rows, row => row.Kind == 0);
        Assert.Equal(300m, entry.Debit);
        Assert.Equal([300m], entry.Amounts);
        Assert.Contains(multi.Rows, row => row.Kind == 4 && row.Summary == "期末余额");
    }

    [Fact]
    public async Task Ageing_ReturnsSevenBucketsAndCarriesTheWarningNote()
    {
        var ageing = await GetAsync<Ageing>(
            Ledgers($"/ageing?assistType={(int)AssistType.Customer}&startDate=2026-01-01&endDate=2026-02-28"));
        Assert.Equal(7, ageing.BucketLabels.Length);
        Assert.False(string.IsNullOrWhiteSpace(ageing.Note));
        Assert.Equal("2026-02-28", ageing.AsOfDate);
    }

    [Fact]
    public async Task Ageing_CustomDaysViaQuery_ChangeBucketHeaders()
    {
        // 「账龄设置」把档位天数以逗号串传进来，表头档数随之变化
        var ageing = await GetAsync<Ageing>(
            Ledgers($"/ageing?assistType={(int)AssistType.Customer}&startDate=2026-01-01&endDate=2026-02-28&ageingDays=10,20"));
        Assert.Equal(["10天以内", "10-20天", "20天以上"], ageing.BucketLabels);
    }

    [Fact]
    public async Task AgeingExport_CustomDaysBindsSameCondition()
    {
        var response = await _client.GetAsync(
            Ledgers($"/ageing/export?assistType={(int)AssistType.Customer}&startDate=2026-01-01&endDate=2026-02-28&ageingDays=10,20"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.Equal(new byte[] { 0x50, 0x4B }, bytes[..2]);
    }

    [Fact]
    public async Task Ageing_NonNumericDaysReturnsChineseMessage()
    {
        var response = await _client.GetAsync(
            Ledgers($"/ageing?assistType={(int)AssistType.Customer}&startDate=2026-01-01&endDate=2026-02-28&ageingDays=30,abc"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("不是整数天数", body);
    }

    [Theory]
    [InlineData("subsidiary")]
    [InlineData("general")]
    [InlineData("journal")]
    [InlineData("voucher-summary")]
    [InlineData("assist-balance")]
    [InlineData("assist-subsidiary")]
    [InlineData("assist-combine")]
    [InlineData("multi-column")]
    [InlineData("ageing")]
    public async Task Export_ProducesNonEmptyWorkbook(string kind)
    {
        var assist = kind.StartsWith("assist") || kind == "ageing" ? $"&assistType={(int)AssistType.Customer}&secondaryAssistType={(int)AssistType.Vendor}" : string.Empty;
        var column = kind == "multi-column" ? $"&accountId={_exp}" : string.Empty;
        var response = await _client.GetAsync(
            Ledgers($"/{kind}/export?startDate=2026-01-01&endDate=2026-02-28{assist}{column}"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        // xlsx 是 zip 容器，头两字节固定为 PK
        Assert.True(bytes.Length > 100, $"{kind} 导出内容过短：{bytes.Length} 字节");
        Assert.Equal(new byte[] { 0x50, 0x4B }, bytes[..2]);
    }

    [Fact]
    public async Task Ledger_InvalidDateRangeReturnsChineseMessage()
    {
        var response = await _client.GetAsync(Ledgers("/subsidiary?startDate=2026-03-01&endDate=2026-01-01"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Parameter '", body);
    }

    private async Task PutJsonAsync(string path, object body)
    {
        var response = await _client.PutAsJsonAsync(path, body);
        Assert.True(response.IsSuccessStatusCode, $"{path} → {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
    }

    private async Task<Guid> CreateAssistItemAsync(AssistType type, string code, string name)
    {
        var response = await _client.PostAsJsonAsync(
            ApiHarness.ResourcePath(_accountSetId, "AssistItems"),
            new { type = (int)type, code, name });
        response.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("id").GetGuid();
    }

    /// <summary>制单（可带辅助核算）；post=false 时反过账退回草稿，用于验证账簿只认已过账凭证。</summary>
    private async Task<Guid> PostVoucherAsync(
        string date,
        (string Summary, Guid AccountId, decimal Debit, decimal Credit, (Guid ItemId, int Type)[] Assists)[] entries,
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
                assists = e.Assists.Select(a => new { type = a.Type, itemId = a.ItemId }).ToArray(),
            }),
        });
        var response = await _client.PostAsync(
            ApiHarness.ResourcePath(_accountSetId, "Vouchers"),
            new StringContent(body, System.Text.Encoding.UTF8, "application/json"));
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

    private sealed record LedgerMeta(string StartDate, string EndDate, int UnpostedVoucherCount);

    private sealed record SubsidiaryRow(int Kind, string? Date, string? Summary, decimal Debit, decimal Credit, decimal? Balance);

    private sealed record SubsidiaryAccount(string Code, string Name, decimal TotalDebit, decimal TotalCredit, SubsidiaryRow[] Rows);

    private sealed record SubsidiaryLedger(LedgerMeta Meta, SubsidiaryAccount[] Accounts);

    private sealed record GeneralRow(string PeriodText, decimal OpeningDebit, decimal Debit, decimal Credit, decimal EndingDebit, decimal EndingCredit);

    private sealed record GeneralAccount(string Code, string Name, decimal TotalDebit, decimal TotalCredit, GeneralRow[] Rows);

    private sealed record GeneralLedger(LedgerMeta Meta, GeneralAccount[] Accounts);

    private sealed record SummaryRow(string Code, string Name, string? ParentCode, decimal Debit, decimal Credit);

    private sealed record VoucherSummary(LedgerMeta Meta, int VoucherCount, SummaryRow[] Rows);

    private sealed record ItemRow(string Name, decimal PeriodDebit, decimal PeriodCredit, decimal EndingDebit, decimal EndingCredit);

    private sealed record ItemAccount(string Code, string Name, ItemRow[] Rows);

    private sealed record AssistBalance(LedgerMeta Meta, string AssistTypeText, ItemAccount[] Accounts);

    private sealed record AssistSubsidiaryItem(string Code, string Name, decimal TotalDebit, decimal TotalCredit, SubsidiaryRow[] Rows);

    private sealed record AssistSubsidiaryAccount(string Code, string Name, AssistSubsidiaryItem[] Items);

    private sealed record AssistSubsidiary(LedgerMeta Meta, string AssistTypeText, AssistSubsidiaryAccount[] Accounts);

    private sealed record CombineRow(
        int Kind, string? AccountCode, string? AccountName,
        string PrimaryCode, string PrimaryName, string? SecondaryCode, string? SecondaryName,
        decimal OpeningDebit, decimal OpeningCredit, decimal PeriodDebit, decimal PeriodCredit,
        decimal EndingDebit, decimal EndingCredit);

    private sealed record AssistCombine(
        LedgerMeta Meta, string AssistTypeText, string SecondaryAssistTypeText,
        bool ShowAccount, bool ShowPrimaryTotal, CombineRow[] Rows,
        decimal TotalOpeningDebit, decimal TotalOpeningCredit, decimal TotalPeriodDebit, decimal TotalPeriodCredit,
        decimal TotalEndingDebit, decimal TotalEndingCredit);

    private sealed record Column(string Code, string Name);

    private sealed record MultiColumnRow(int Kind, string Summary, decimal Debit, decimal Credit, decimal[] Amounts);

    private sealed record MultiColumn(LedgerMeta Meta, string Code, string Name, string ColumnDirection, Column[] Columns, MultiColumnRow[] Rows);

    private sealed record Ageing(LedgerMeta Meta, string AssistTypeText, string AsOfDate, string[] BucketLabels, string Note);
}
