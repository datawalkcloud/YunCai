using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.Ledgers.Infrastructure;
using YunCai.Modules.Reports.Application;
using YunCai.Modules.Reports.Domain;
using YunCai.Modules.Vouchers.Domain;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Reports;

/// <summary>
/// 现金 / 银行存款日记账（<see cref="CashJournalService"/>）口径测试：
/// 只统计已过账凭证、按日期逐笔列示；期初 = 科目启用期初 + 起始日之前已过账净额；
/// 银行日记账按 1002 及明细派生，可按明细科目筛选。
/// </summary>
public sealed class CashJournalServiceTests : IDisposable
{
    private readonly LedgerHarness _h = new();
    private readonly CashJournalService _service;
    private readonly Account _cash;
    private readonly Account _bank;
    private readonly Account _revenue;
    private readonly Account _expense;

    public CashJournalServiceTests()
    {
        _service = new CashJournalService(
            new AccountSetRepository(_h.Context),
            new AccountRepository(_h.Context),
            new LedgerSource(_h.Context));
        _cash = _h.AddAccount("1001", "库存现金", AccountCategory.Asset, BalanceDirection.Debit, opening: 100m);
        _bank = _h.AddAccount("1002", "银行存款", AccountCategory.Asset, BalanceDirection.Debit);
        _revenue = _h.AddAccount("6001", "主营业务收入", AccountCategory.ProfitAndLoss, BalanceDirection.Credit);
        _expense = _h.AddAccount("6602", "管理费用", AccountCategory.ProfitAndLoss, BalanceDirection.Debit);
    }

    public void Dispose() => _h.Dispose();

    [Fact]
    public async Task GetAsync_DerivesCashRowsFromPostedVouchersOnly()
    {
        // 期初之前：现金增加 50，计入期初余额。
        _h.AddVoucher(new DateOnly(2026, 1, 15), VoucherStatus.Posted,
            _h.Entry("上年收款", _cash.Id, 50m, 0m),
            _h.Entry("上年收款", _revenue.Id, 0m, 50m));

        _h.AddVoucher(new DateOnly(2026, 2, 3), VoucherStatus.Posted,
            _h.Entry("销售收款", _cash.Id, 200m, 0m),
            _h.Entry("销售收款", _revenue.Id, 0m, 200m));
        _h.AddVoucher(new DateOnly(2026, 2, 10), VoucherStatus.Posted,
            _h.Entry("支付办公费", _expense.Id, 30m, 0m),
            _h.Entry("支付办公费", _cash.Id, 0m, 30m));
        // 草稿凭证不进账簿。
        _h.AddVoucher(new DateOnly(2026, 2, 12), VoucherStatus.Draft,
            _h.Entry("未过账", _cash.Id, 999m, 0m),
            _h.Entry("未过账", _revenue.Id, 0m, 999m));

        var dto = await _service.GetAsync(
            _h.AccountSet.Id, new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28));

        Assert.Equal("2026-02-01", dto.StartDate);
        Assert.Equal("2026-02-28", dto.EndDate);
        Assert.Equal(150m, dto.OpeningBalance); // 100 启用期初 + 50 期初前净额
        Assert.Equal(2, dto.Rows.Count);
        Assert.Equal(200m, dto.TotalIncome);
        Assert.Equal(30m, dto.TotalExpense);
        Assert.Equal(320m, dto.ClosingBalance);

        var income = dto.Rows[0];
        Assert.Equal("2026-02-03", income.Date);
        Assert.Equal("记-002", income.VoucherNo);
        Assert.Equal("1001", income.AccountCode);
        Assert.Equal("销售收款", income.Summary);
        Assert.Equal("主营业务收入", income.ContraAccount);
        Assert.Equal(200m, income.Income);
        Assert.Equal(0m, income.Expense);

        var expense = dto.Rows[1];
        Assert.Equal("2026-02-10", expense.Date);
        Assert.Equal("管理费用", expense.ContraAccount);
        Assert.Equal(0m, expense.Income);
        Assert.Equal(30m, expense.Expense);

        Assert.Single(dto.Accounts);
        Assert.Equal("1001", dto.Accounts[0].Code);
    }

    [Fact]
    public async Task GetAsync_DefaultRangeUsesVoucherBoundsAndKeepsOpeningSeparate()
    {
        _h.AddVoucher(new DateOnly(2026, 1, 15), VoucherStatus.Posted,
            _h.Entry("收款", _cash.Id, 50m, 0m),
            _h.Entry("收款", _revenue.Id, 0m, 50m));
        _h.AddVoucher(new DateOnly(2026, 2, 3), VoucherStatus.Posted,
            _h.Entry("收款", _cash.Id, 20m, 0m),
            _h.Entry("收款", _revenue.Id, 0m, 20m));

        var dto = await _service.GetAsync(_h.AccountSet.Id, null, null);

        Assert.Equal("2026-01-15", dto.StartDate);
        Assert.Equal("2026-02-03", dto.EndDate);
        Assert.Equal(100m, dto.OpeningBalance);
        Assert.Equal(2, dto.Rows.Count);
        Assert.Equal(70m, dto.TotalIncome);
        Assert.Equal(170m, dto.ClosingBalance);
    }

    [Fact]
    public async Task GetAsync_ReversedDateRange_Throws()
    {
        var ex = await Assert.ThrowsAsync<ReportException>(() => _service.GetAsync(
            _h.AccountSet.Id, new DateOnly(2026, 2, 10), new DateOnly(2026, 2, 1)));
        Assert.Equal("起始日期不能晚于截止日期。", ex.Message);
    }

    [Fact]
    public async Task GetAsync_MissingAccountSet_Throws()
    {
        var ex = await Assert.ThrowsAsync<ReportException>(() => _service.GetAsync(
            Guid.NewGuid(), new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28)));
        Assert.Equal("指定的账套不存在。", ex.Message);
    }

    [Fact]
    public async Task GetBankAsync_Uses1002AndSupportsAccountFilter()
    {
        var icbc = _h.AddChild(_bank, "100201", "工商银行", opening: 1000m);
        var ccb = _h.AddChild(_bank, "100202", "建设银行", opening: 500m);

        _h.AddVoucher(new DateOnly(2026, 2, 5), VoucherStatus.Posted,
            _h.Entry("销售回款", icbc.Id, 300m, 0m),
            _h.Entry("销售回款", _revenue.Id, 0m, 300m));
        _h.AddVoucher(new DateOnly(2026, 2, 6), VoucherStatus.Posted,
            _h.Entry("支付办公费", _expense.Id, 100m, 0m),
            _h.Entry("支付办公费", ccb.Id, 0m, 100m));
        _h.AddVoucher(new DateOnly(2026, 2, 8), VoucherStatus.Posted,
            _h.Entry("银行间划转", ccb.Id, 400m, 0m),
            _h.Entry("银行间划转", icbc.Id, 0m, 400m));
        // 现金凭证不应出现在银行日记账里。
        _h.AddVoucher(new DateOnly(2026, 2, 9), VoucherStatus.Posted,
            _h.Entry("现金收款", _cash.Id, 80m, 0m),
            _h.Entry("现金收款", _revenue.Id, 0m, 80m));

        // 全部银行科目合并列示：期初 1000 + 500，借方/贷方差额为正。
        var all = await _service.GetBankAsync(
            _h.AccountSet.Id, new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28));
        Assert.Null(all.AccountId);
        Assert.Equal(1500m, all.OpeningBalance);
        Assert.Equal(4, all.Rows.Count);
        Assert.Equal(700m, all.TotalIncome);
        Assert.Equal(500m, all.TotalExpense);
        Assert.Equal(1700m, all.ClosingBalance);
        Assert.Equal(new[] { "100201", "100202" }, all.Accounts.Select(a => a.Code).ToArray());

        // 只看工商银行：期初只算本科目，划转的对方科目是建设银行。
        var icbcOnly = await _service.GetBankAsync(
            _h.AccountSet.Id, new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28), icbc.Id);
        Assert.Equal(icbc.Id, icbcOnly.AccountId);
        Assert.Equal(1000m, icbcOnly.OpeningBalance);
        Assert.Equal(2, icbcOnly.Rows.Count);
        Assert.Equal("2026-02-05", icbcOnly.Rows[0].Date);
        Assert.Equal("主营业务收入", icbcOnly.Rows[0].ContraAccount);
        Assert.Equal(300m, icbcOnly.Rows[0].Income);
        Assert.Equal("2026-02-08", icbcOnly.Rows[1].Date);
        Assert.Equal("建设银行", icbcOnly.Rows[1].ContraAccount);
        Assert.Equal(400m, icbcOnly.Rows[1].Expense);
        Assert.Equal(300m, icbcOnly.TotalIncome);
        Assert.Equal(400m, icbcOnly.TotalExpense);
        Assert.Equal(900m, icbcOnly.ClosingBalance);

        // 只看建设银行：划转的对方科目是工商银行。
        var ccbOnly = await _service.GetBankAsync(
            _h.AccountSet.Id, new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28), ccb.Id);
        Assert.Equal(500m, ccbOnly.OpeningBalance);
        Assert.Equal(2, ccbOnly.Rows.Count);
        Assert.Equal(100m, ccbOnly.Rows[0].Expense);
        Assert.Equal("管理费用", ccbOnly.Rows[0].ContraAccount);
        Assert.Equal(400m, ccbOnly.Rows[1].Income);
        Assert.Equal("工商银行", ccbOnly.Rows[1].ContraAccount);
        Assert.Equal(800m, ccbOnly.ClosingBalance);
    }

    [Fact]
    public async Task GetBankAsync_SelectingParent_IncludesChildren()
    {
        var icbc = _h.AddChild(_bank, "100201", "工商银行", opening: 100m);
        var ccb = _h.AddChild(_bank, "100202", "建设银行", opening: 200m);
        _h.AddVoucher(new DateOnly(2026, 2, 5), VoucherStatus.Posted,
            _h.Entry("收款", icbc.Id, 30m, 0m),
            _h.Entry("收款", _revenue.Id, 0m, 30m));

        var dto = await _service.GetBankAsync(
            _h.AccountSet.Id, new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28), _bank.Id);

        Assert.Equal(300m, dto.OpeningBalance);
        Assert.Single(dto.Rows);
        Assert.Equal(330m, dto.ClosingBalance);
        _ = ccb;
    }

    [Fact]
    public async Task GetBankAsync_NonBankAccountFilter_Throws()
    {
        var ex = await Assert.ThrowsAsync<ReportException>(() => _service.GetBankAsync(
            _h.AccountSet.Id, new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28), _cash.Id));
        Assert.Equal("所选科目不属于银行存款科目。", ex.Message);

        var cashEx = await Assert.ThrowsAsync<ReportException>(() => _service.GetAsync(
            _h.AccountSet.Id, new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28), _bank.Id));
        Assert.Equal("所选科目不属于库存现金科目。", cashEx.Message);
    }

    [Fact]
    public async Task ExportAsync_WritesWorkbookAndKeepsPeriodInFileName()
    {
        _h.AddVoucher(new DateOnly(2026, 2, 3), VoucherStatus.Posted,
            _h.Entry("销售收款", _cash.Id, 200m, 0m),
            _h.Entry("销售收款", _revenue.Id, 0m, 200m));

        var exporter = new CashJournalExportService(
            new AccountSetRepository(_h.Context),
            new AccountRepository(_h.Context),
            _service);

        var (content, fileName) = await exporter.ExportAsync(
            _h.AccountSet.Id, bank: false, new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28), null);

        Assert.NotEmpty(content);
        Assert.StartsWith("现金日记账_", fileName);
        Assert.Contains("2026-02-01_2026-02-28", fileName);
        Assert.EndsWith(".xlsx", fileName);
    }
}
