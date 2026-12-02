using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.Funds.Application;
using YunCai.Modules.Funds.Domain;
using YunCai.Modules.Funds.Infrastructure;
using YunCai.Modules.Vouchers.Domain;
using YunCai.Modules.Vouchers.Infrastructure;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Funds;

/// <summary>
/// 资金报表与核对总账（<c>funds/report</c>、<c>funds/reconciliation</c> 两页的后端）。依据 AGENTS.md「出纳闭环」：
/// 报表按 账户/类别/往来/项目/部门 汇总，出纳台账侧为全量流水（含未生成凭证），核对总账的总账侧仅统计已过账凭证 + 科目期初；
/// 内部转账只影响账户余额，不计入收支/往来/项目/部门等业务维度；停用账户历史数据照常进报表。
/// </summary>
public sealed class FundReportServiceTests : IDisposable
{
    private static readonly DateOnly PeriodStart = new(2026, 3, 1);
    private static readonly DateOnly PeriodEnd = new(2026, 3, 31);

    private readonly SqliteTestContext _db = new();
    private readonly AccountSet _accountSet;
    private readonly Account _cashAccount;
    private readonly Account _bankAccount;
    private readonly Account _incomeAccount;
    private readonly Account _expenseAccount;
    private readonly Journal _cash;
    private readonly Journal _bank;
    private readonly FundReportService _service;

    public FundReportServiceTests()
    {
        _accountSet = _db.AddAccountSet("测试账套");
        _cashAccount = _db.AddAccount(_accountSet, "1001", "库存现金");
        _bankAccount = _db.AddAccount(_accountSet, "1002", "银行存款");
        _incomeAccount = _db.AddAccount(_accountSet, "6001", "主营业务收入");
        _expenseAccount = _db.AddAccount(_accountSet, "5602", "管理费用");

        _cash = AddJournal(JournalType.Cash, "现金日记账", _cashAccount.Id, openingBalance: 500m);
        _bank = AddJournal(JournalType.BankDeposit, "工行存款", _bankAccount.Id);

        // 上月一笔：只进期初，不进区间发生额。
        _cash.AddEntry(new DateOnly(2026, 2, 28), "上月收款", 1000m, 0m, "收-销售货款", "甲客户");
        // 区间内：两端日期都要算进来。
        _cash.AddEntry(PeriodStart, "三月首日收款", 300m, 0m, "收-销售货款", "甲客户", "P1", "销售部");
        _cash.AddEntry(new DateOnly(2026, 3, 15), "买办公用品", 0m, 200m, "支-办公费", "乙供应商");
        _cash.AddEntry(PeriodEnd, "三月末日收款", 50m, 0m, "零星退款");
        // 区间外：次月一日不得混入。
        _cash.AddEntry(new DateOnly(2026, 4, 1), "四月支出", 0m, 999m, "支-办公费", "乙供应商");
        // 内部转账：两端各一笔流水，只影响账户余额。
        _cash.AddEntry(new DateOnly(2026, 3, 10), "存现", 0m, 400m, "内部转账", source: "内部转账");
        _bank.AddEntry(new DateOnly(2026, 3, 10), "存现", 400m, 0m, "内部转账", source: "内部转账");
        SaveJournals();

        _service = new FundReportService(
            new AccountSetRepository(_db.Context),
            new JournalRepository(_db.Context),
            new AccountRepository(_db.Context),
            new VoucherRepository(_db.Context),
            new EntryCategoryRepository(_db.Context));
    }

    public void Dispose() => _db.Dispose();

    private Journal AddJournal(JournalType type, string name, Guid accountId, decimal openingBalance = 0m)
    {
        var journal = Journal.Create(_accountSet.Id, type, name, accountId, openingBalance);
        _db.Context.Journals.Add(journal);
        _db.Context.SaveChanges();
        return journal;
    }

    private void SaveJournals()
    {
        _db.Context.SaveChanges();
        _db.DetachAll();
    }

    private void AddCategory(EntryCategoryType type, string name, string code)
    {
        _db.Context.EntryCategories.Add(EntryCategory.Create(_accountSet.Id, type, name, code));
        _db.Context.SaveChanges();
    }

    private Voucher AddVoucher(Account cashAccount, DateOnly date, decimal amount, VoucherStatus status)
    {
        var voucher = Voucher.Create(_accountSet.Id, "记", _db.Context.Vouchers.Count() + 1, date, "测试制单人");
        voucher.AddEntry("收款", cashAccount.Id, amount, 0m);
        voucher.AddEntry("收款", _incomeAccount.Id, 0m, amount);
        if (status == VoucherStatus.Posted)
        {
            voucher.Post();
        }
        _db.Context.Vouchers.Add(voucher);
        _db.Context.SaveChanges();
        return voucher;
    }

    private async Task<FundReportDto> ReportAsync(string dimension) =>
        await _service.GetReportAsync(_accountSet.Id, dimension, PeriodStart, PeriodEnd);

    private static FundReportRowDto RowOf(FundReportDto report, string sectionName, string rowName) =>
        report.Sections.Single(s => s.Name == sectionName).Rows.Single(r => r.Name == rowName);

    /* ---------------- 账户维度 ---------------- */

    [Fact]
    public async Task AccountDimension_RangeIsInclusiveAndOpeningCarriesHistory()
    {
        var report = await ReportAsync("account");

        var cash = RowOf(report, "现金账户", "现金日记账");
        // 期初 = 账户期初 500 + 2 月结余 1000；区间发生额只取 3/1 与 3/31（含端点）与 3/10 转账。
        Assert.Equal(1500m, cash.OpeningBalance);
        Assert.Equal(350m, cash.TotalIncome);
        Assert.Equal(600m, cash.TotalExpense);
        Assert.Equal(1250m, cash.Balance);
        Assert.Equal(2, cash.IncomeCount);
        Assert.Equal(2, cash.ExpenseCount);

        Assert.Equal("account", report.Dimension);
        Assert.Equal(PeriodStart, report.StartDate);
        Assert.Equal(PeriodEnd, report.EndDate);
        // 账户维度本身即按账户分段，不再提供「按账户筛选」。
        Assert.False(report.SupportsAccountFilter);
        Assert.Null(report.Note);
    }

    [Fact]
    public async Task AccountDimension_IncludesInternalTransfersInBothJournals()
    {
        var report = await ReportAsync("account");

        // 转账在账户维度必须计入：否则账户余额与日记账对不上。
        Assert.Equal(400m, RowOf(report, "银行账户", "工行存款").TotalIncome);
        Assert.Equal(600m, RowOf(report, "现金账户", "现金日记账").TotalExpense); // 200 办公费 + 400 存现
        Assert.Equal(1650m, report.Total.Balance);
    }

    [Fact]
    public async Task AccountDimension_KeepsDisabledJournalInReport()
    {
        // 停用只拦新流水，历史数据与报表照常（AGENTS.md 出纳闭环）。
        _cash.SetEnabled(false);
        _db.Context.SaveChanges();
        _db.DetachAll();

        var report = await ReportAsync("account");

        Assert.Contains(report.Sections.Single(s => s.Name == "现金账户").Rows, r => r.Name == "现金日记账");
    }

    /* ---------------- 业务维度：内部转账剔除 ---------------- */

    [Fact]
    public async Task CategoryDimension_ExcludesInternalTransfersAndSplitsByArchiveType()
    {
        AddCategory(EntryCategoryType.Income, "收-销售货款", "01");
        AddCategory(EntryCategoryType.Expense, "支-办公费", "02");

        var report = await ReportAsync("category");

        Assert.All(report.Sections, s => Assert.DoesNotContain(s.Rows, r => r.Name == "内部转账"));
        Assert.Equal(350m, report.Total.TotalIncome);
        Assert.Equal("内部转账，不计入收支", report.Note);

        // 档案存在时取档案编码，且「收-/支-」方向前缀不显示给报表；档案缺失的桶按金额方向回落、编码用行序。
        var sales = RowOf(report, "收入类别", "销售货款");
        Assert.Equal("01", sales.Code);
        Assert.Equal(300m, sales.TotalIncome);
        var office = RowOf(report, "支出类别", "办公费");
        Assert.Equal("02", office.Code);
        Assert.Equal(200m, office.TotalExpense);
        var adhoc = RowOf(report, "收入类别", "零星退款");
        // 无档案可取编码时回落到段内行序（收入段按金额降序：销售货款 300 在前，零星退款 50 在后）。
        Assert.Equal("2", adhoc.Code);
        Assert.Equal(50m, adhoc.TotalIncome);
    }

    [Fact]
    public async Task CounterpartyDimension_ExcludesTransfersAndEntriesWithoutCounterparty()
    {
        var report = await ReportAsync("counterparty");

        Assert.Equal("内部转账，不计入往来", report.Note);
        Assert.Equal(new[] { "甲客户", "乙供应商" }, report.Sections[0].Rows.Select(r => r.Name).ToArray());
        // 未挂往来单位的流水（三月末日收款、内部转账）不出现在辅助维度里。
        Assert.Equal(500m, report.Sections[0].Subtotal.TotalIncome + report.Sections[0].Subtotal.TotalExpense);
        Assert.True(report.SupportsAccountFilter);
    }

    [Fact]
    public async Task ProjectAndDepartmentDimensions_OnlyListEntriesCarryingThatValue()
    {
        var project = await ReportAsync("project");
        var department = await ReportAsync("department");

        var only = Assert.Single(project.Sections[0].Rows);
        Assert.Equal("P1", only.Name);
        Assert.Equal(300m, only.TotalIncome);
        Assert.Equal("内部转账，不计入项目", project.Note);

        Assert.Equal("销售部", Assert.Single(department.Sections[0].Rows).Name);
        Assert.Equal("内部转账，不计入部门", department.Note);
    }

    [Fact]
    public async Task AnyDimension_FiltersByKeywordCaseInsensitively()
    {
        var report = await _service.GetReportAsync(
            _accountSet.Id, "counterparty", PeriodStart, PeriodEnd, keyword: "甲客");

        Assert.Equal("甲客户", Assert.Single(report.Sections[0].Rows).Name);
    }

    [Fact]
    public async Task UnknownDimensionAndSecondary_FallBackToDefaults()
    {
        // 页面参数来自 URL，脏值不能把接口打成 500。
        var report = await ReportAsync("nonsense");
        Assert.Equal("account", report.Dimension);

        var combo = await _service.GetReportAsync(
            _accountSet.Id, "combo", PeriodStart, PeriodEnd, secondary: "whatever");
        Assert.Equal("项目", combo.SecondaryText);
        Assert.Equal("收支类别", combo.PrimaryText);
    }

    [Fact]
    public async Task ReversedRange_IsRejectedWithChineseMessage()
    {
        var ex = await Assert.ThrowsAsync<FundReportException>(() =>
            _service.GetReportAsync(_accountSet.Id, "account", PeriodEnd, PeriodStart));

        Assert.Equal("起始日期不能晚于截止日期。", ex.Message);
    }

    [Fact]
    public async Task JournalFilter_NarrowsToSingleAccount()
    {
        var report = await _service.GetReportAsync(
            _accountSet.Id, "counterparty", PeriodStart, PeriodEnd, journalId: _bank.Id);

        Assert.Empty(report.Sections[0].Rows);
    }

    /* ---------------- 核对总账 ---------------- */

    [Fact]
    public async Task Reconciliation_LedgerSideCountsPostedVouchersOnly()
    {
        // 独立一本账，避免与上面报表场景的流水互相污染。
        var misc = _db.AddAccount(_accountSet, "1012", "其他货币资金");
        var journal = AddJournal(JournalType.BankDeposit, "核对专户", misc.Id);
        journal.AddEntry(PeriodStart, "收款", 350m, 0m, "收-销售货款", "甲客户");
        SaveJournals();
        AddVoucher(misc, new DateOnly(2026, 3, 10), 350m, VoucherStatus.Posted);
        AddVoucher(misc, new DateOnly(2026, 3, 12), 700m, VoucherStatus.Draft);

        var result = await _service.GetReconciliationAsync(_accountSet.Id, PeriodEnd);

        var row = Assert.Single(result.Rows, r => r.JournalName == "核对专户");
        Assert.Equal(350m, row.Debit);
        Assert.Equal(350m, row.LedgerBalance);
        Assert.Equal(0m, row.Difference);
        Assert.True(row.Balanced);
        // 草稿若被算进账面侧，这里会出现 700 的差异——正是「账簿与报表只统计已过账凭证」的口径。
        Assert.Equal(2, _db.Context.Vouchers.Count());
    }

    [Fact]
    public async Task Reconciliation_VouchersAfterAsOfDateAreExcluded()
    {
        var misc = _db.AddAccount(_accountSet, "1012", "其他货币资金");
        var journal = AddJournal(JournalType.BankDeposit, "核对专户", misc.Id);
        journal.AddEntry(PeriodStart, "收款", 300m, 0m, "收-销售货款", "甲客户");
        SaveJournals();
        AddVoucher(misc, new DateOnly(2026, 3, 20), 300m, VoucherStatus.Posted);

        var result = await _service.GetReconciliationAsync(_accountSet.Id, new DateOnly(2026, 3, 10));

        var row = Assert.Single(result.Rows, r => r.JournalName == "核对专户");
        // 凭证在核对日之后才做，账面侧不应提前反映，否则差异会被这笔时间差掩盖。
        Assert.Equal(300m, row.Balance);
        Assert.Equal(0m, row.LedgerBalance);
        Assert.Equal(300m, row.Difference);
        Assert.False(row.Balanced);
    }

    [Fact]
    public async Task Reconciliation_PeriodIsMonthOfAsOfDate_AndEarlierEntriesBecomeOpening()
    {
        var result = await _service.GetReconciliationAsync(_accountSet.Id, new DateOnly(2026, 3, 10));

        Assert.Equal(PeriodStart, result.StartDate);
        var cash = Assert.Single(result.Rows, r => r.JournalName == "现金日记账");
        // 期初含 2 月流水，借贷只统计核对日当天及之前（3/1 的 300 与 3/10 的存现）。
        Assert.Equal(1500m, cash.OpeningBalance);
        Assert.Equal(300m, cash.Debit);
        Assert.Equal(400m, cash.Credit);
        // 3/15、3/31、4/1 的流水都还没发生，不进余额。
        Assert.Equal(1400m, cash.Balance);
        Assert.Equal("现金", cash.ProjectText);
    }

    [Fact]
    public async Task Reconciliation_UnlinkedAccount_IsFlaggedInsteadOfSilentlyZero()
    {
        // 科目被删或从未关联时必须点名，否则差异会被当成「不平」去查账。
        var orphan = Journal.Create(_accountSet.Id, JournalType.BankDeposit, "已失联账户", Guid.NewGuid());
        _db.Context.Journals.Add(orphan);
        _db.Context.SaveChanges();
        _db.DetachAll();

        var result = await _service.GetReconciliationAsync(_accountSet.Id, PeriodEnd);

        var row = Assert.Single(result.Rows, r => r.JournalName == "已失联账户");
        Assert.Equal("未关联科目，请到「账户设置」中重新关联。", row.Note);
        Assert.False(row.Balanced);
        Assert.True(result.HasUnlinkedAccounts);
        Assert.False(result.AllBalanced);
    }

    [Fact]
    public async Task Reconciliation_JournalFilter_KeepsOnlyThatRow()
    {
        var result = await _service.GetReconciliationAsync(_accountSet.Id, PeriodEnd, _bank.Id);

        Assert.Equal("工行存款", Assert.Single(result.Rows).JournalName);
    }

    [Fact]
    public async Task MissingAccountSet_IsRejectedWithChineseMessage()
    {
        var ex = await Assert.ThrowsAsync<FundReportException>(() =>
            _service.GetReportAsync(Guid.NewGuid(), "account", PeriodStart, PeriodEnd));

        Assert.Contains("账套", ex.Message);
    }
}
