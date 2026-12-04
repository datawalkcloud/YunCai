using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Assist.Domain;
using YunCai.Modules.Ledgers.Application;
using YunCai.Modules.Vouchers.Domain;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Ledgers;

/// <summary>
/// 总账「期初余额」行的口径测试（对齐主流代账软件）：
/// 借 / 贷两栏列的是本年 1 月至起始期之前的累计发生额（红字冲销原样保留），
/// 方向与余额仍取期初净额（借 - 贷），不受主查询窗口是否覆盖年初影响。
/// </summary>
public sealed class GeneralLedgerServiceTests : IDisposable
{
    private readonly LedgerHarness _h = new();
    private readonly GeneralLedgerService _service;
    private readonly Account _cash;
    private readonly Account _expense;

    public GeneralLedgerServiceTests()
    {
        _service = new GeneralLedgerService(_h.NewFactory());
        _cash = _h.AddAccount("1001", "库存现金", AccountCategory.Asset, BalanceDirection.Debit);
        _expense = _h.AddAccount("5602", "管理费用", AccountCategory.ProfitAndLoss, BalanceDirection.Debit);
    }

    public void Dispose() => _h.Dispose();

    private Task<GeneralLedgerDto> GeneralAsync(int startMonth, int endMonth) =>
        _service.GetAsync(_h.AccountSet.Id, new LedgerQueryOptions
        {
            StartDate = new DateOnly(2026, startMonth, 1),
            EndDate = new DateOnly(2026, endMonth, 28),
            // 总账按科目层级汇总，页面默认展示上级科目。
            ShowOnlyLeaf = false,
        });

    [Fact]
    public async Task OpeningRow_ShowsPriorYearFlows_AfterCarryForwardNetsBalanceOut()
    {
        _h.AddVoucher(new DateOnly(2026, 1, 10), VoucherStatus.Posted,
            _h.Entry("办公费", _expense.Id, 100m, 0m), _h.Entry("办公费", _cash.Id, 0m, 100m));
        // 2 月做 1 月的损益结转：费用科目净额被冲平，只看余额已看不出年内动过账
        var profit = _h.AddAccount("3103", "本年利润", AccountCategory.ProfitAndLoss, BalanceDirection.Credit);
        _h.AddVoucher(new DateOnly(2026, 2, 28), VoucherStatus.Posted,
            _h.Entry("期末结转损益", profit.Id, 100m, 0m), _h.Entry("期末结转损益", _expense.Id, 0m, 100m));

        var ledger = await GeneralAsync(2, 2);

        var expense = ledger.Accounts.Single(a => a.Code == "5602");
        // 1 月的发生额不进本期合计，但要按期初累计列在「期初余额」行
        Assert.Equal(100m, expense.OpeningDebit);
        Assert.Equal(0m, expense.OpeningCredit);
        Assert.Equal(0m, expense.TotalDebit);
        Assert.Equal(100m, expense.TotalCredit);

        var cash = ledger.Accounts.Single(a => a.Code == "1001");
        Assert.Equal(0m, cash.OpeningDebit);
        Assert.Equal(100m, cash.OpeningCredit);

        // 结转后净额为零：方向与余额按净额给出，不受期初累计落在借栏的影响
        Assert.Equal(0m, expense.Rows[0].EndingDebit);
        Assert.Equal(0m, expense.Rows[0].EndingCredit);
        Assert.Equal("平", expense.Rows[0].Direction);
    }

    [Fact]
    public async Task OpeningRow_KeepsRedInkFlows_AndStaysNetZeroWhenOnlyCurrentMonthHasActivity()
    {
        _h.AddVoucher(new DateOnly(2026, 1, 10), VoucherStatus.Posted,
            _h.Entry("红字冲销", _expense.Id, -100m, 0m), _h.Entry("红字冲销", _cash.Id, 0m, -100m));
        _h.AddVoucher(new DateOnly(2026, 2, 10), VoucherStatus.Posted,
            _h.Entry("本期发生", _cash.Id, 50m, 0m), _h.Entry("本期发生", _expense.Id, 0m, 50m));

        var ledger = await GeneralAsync(2, 2);

        var expense = ledger.Accounts.Single(a => a.Code == "5602");
        Assert.Equal(-100m, expense.OpeningDebit);
        Assert.Equal(0m, expense.OpeningCredit);

        var cash = ledger.Accounts.Single(a => a.Code == "1001");
        Assert.Equal(0m, cash.OpeningDebit);
        Assert.Equal(-100m, cash.OpeningCredit);
    }

    [Fact]
    public async Task OpeningRow_YearStartWindow_IsZeroBecauseNothingPrecedesTheRange()
    {
        _h.AddVoucher(new DateOnly(2026, 1, 10), VoucherStatus.Posted,
            _h.Entry("办公费", _expense.Id, 100m, 0m), _h.Entry("办公费", _cash.Id, 0m, 100m));

        var ledger = await GeneralAsync(1, 2);

        var expense = ledger.Accounts.Single(a => a.Code == "5602");
        Assert.Equal(0m, expense.OpeningDebit);
        Assert.Equal(0m, expense.OpeningCredit);
        Assert.Equal(100m, expense.TotalDebit);
    }

    [Fact]
    public async Task OpeningRow_ParentEqualsSumOfChildren()
    {
        var child = _h.AddChild(_expense, "5602001", "办公费");
        _h.AddVoucher(new DateOnly(2026, 1, 10), VoucherStatus.Posted,
            _h.Entry("办公费", child.Id, 70m, 0m), _h.Entry("办公费", _cash.Id, 0m, 70m));
        _h.AddVoucher(new DateOnly(2026, 2, 10), VoucherStatus.Posted,
            _h.Entry("本期发生", child.Id, 0m, 70m), _h.Entry("本期发生", _cash.Id, 70m, 0m));

        var ledger = await GeneralAsync(2, 2);

        Assert.Equal(70m, ledger.Accounts.Single(a => a.Code == "5602").OpeningDebit);
        Assert.Equal(70m, ledger.Accounts.Single(a => a.Code == "5602001").OpeningDebit);
    }

    [Fact]
    public async Task OpeningRow_PriorYearFlows_AreNotCountedAsThisYearsActivity()
    {
        _h.AddVoucher(new DateOnly(2025, 12, 20), VoucherStatus.Posted,
            _h.Entry("上年发生", _expense.Id, 400m, 0m), _h.Entry("上年发生", _cash.Id, 0m, 400m));
        _h.AddVoucher(new DateOnly(2026, 2, 10), VoucherStatus.Posted,
            _h.Entry("本期发生", _expense.Id, 60m, 0m), _h.Entry("本期发生", _cash.Id, 0m, 60m));

        var ledger = await GeneralAsync(2, 2);

        // 上年 12 月只进期初净额，不进本年 1 月起的累计发生额
        var expense = ledger.Accounts.Single(a => a.Code == "5602");
        Assert.Equal(0m, expense.OpeningDebit);
        Assert.Equal(0m, expense.OpeningCredit);
        Assert.Equal(400m, expense.Rows[0].OpeningDebit);
        Assert.Equal(60m, expense.TotalDebit);
    }

    [Fact]
    public async Task IdleAccount_WithPriorYearFlows_IsStillListed_AsLegacySoftwareDoes()
    {
        // 1 月现金付 100，2 月红字冲回：2 月起科目余额轧平、之后区间内再无发生
        _h.AddVoucher(new DateOnly(2026, 1, 10), VoucherStatus.Posted,
            _h.Entry("办公费", _expense.Id, 100m, 0m), _h.Entry("办公费", _cash.Id, 0m, 100m));
        _h.AddVoucher(new DateOnly(2026, 2, 10), VoucherStatus.Posted,
            _h.Entry("红字冲回", _expense.Id, 0m, 100m), _h.Entry("红字冲回", _cash.Id, 100m, 0m));

        var ledger = await GeneralAsync(3, 3);

        // 本年累计非 0（含红字）的科目即使区间内无发生、余额已轧平也要列出，才能与「本年累计」行对上
        Assert.Contains(ledger.Accounts, a => a.Code == "5602" && a.OpeningDebit == 100m && a.OpeningCredit == 100m);
        Assert.Contains(ledger.Accounts, a => a.Code == "1001" && a.OpeningDebit == 100m && a.OpeningCredit == 100m);

        // 从未动过账的科目仍不出现
        Assert.DoesNotContain(ledger.Accounts, a => a.Code == "1002");
    }
}
