using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Ledgers.Application;
using YunCai.Modules.Reports.Application;
using YunCai.Modules.Vouchers.Domain;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Reports;

/// <summary>
/// 科目余额表对「本期有发生额、但期初期末净额都是 0」的科目的处理——
/// 生产上最典型的就是所得税费用：计提一笔借、结转一笔贷，净额归零。
/// 这类科目必须照常出行，否则本期发生额合计比主流代账软件少一截（2.09 对 4.18）。
/// 数据照「杭州数从科技有限公司 2025 账套 2026 年 10 月」的三张已过账凭证复刻。
/// </summary>
public sealed class TrialBalanceZeroNetActivityTests : IDisposable
{
    private readonly LedgerHarness _h = new();
    private readonly TrialBalanceService _service;
    private readonly Account _cash;
    private readonly Account _bank;
    private readonly Account _tax;
    private readonly Account _taxIncome;
    private readonly Account _currentYearProfit;
    private readonly Account _incomeTax;

    public TrialBalanceZeroNetActivityTests()
    {
        _service = new TrialBalanceService(_h.NewFactory());
        _cash = _h.AddAccount("1001", "库存现金", AccountCategory.Asset, BalanceDirection.Debit);
        _bank = _h.AddAccount("1002", "银行存款", AccountCategory.Asset, BalanceDirection.Debit);
        _tax = _h.AddAccount("2221", "应交税费", AccountCategory.Liability, BalanceDirection.Credit);
        _taxIncome = _h.AddChild(_tax, "222111", "应交所得税");
        _currentYearProfit = _h.AddAccount("3103", "本年利润", AccountCategory.Equity, BalanceDirection.Credit);
        _incomeTax = _h.AddAccount("5801", "所得税费用", AccountCategory.ProfitAndLoss, BalanceDirection.Debit);
    }

    public void Dispose() => _h.Dispose();

    [Fact]
    public async Task GetAsync_AccountThatNetsToZeroWithinPeriod_StillListed()
    {
        // 10-13：现金红字转走；10-31：计提所得税、再结转本年利润——5801 借贷各 2.09，净额归零
        _h.AddVoucher(new DateOnly(2026, 10, 13), VoucherStatus.Posted,
            _h.Entry("提现", _bank.Id, 20010.18m, 0m),
            _h.Entry("提现", _cash.Id, -20010.18m, 0m));
        _h.AddVoucher(new DateOnly(2026, 10, 31), VoucherStatus.Posted,
            _h.Entry("计提所得税", _incomeTax.Id, 2.09m, 0m),
            _h.Entry("计提所得税", _taxIncome.Id, 0m, 2.09m));
        _h.AddVoucher(new DateOnly(2026, 10, 31), VoucherStatus.Posted,
            _h.Entry("结转本年利润", _currentYearProfit.Id, 2.09m, 0m),
            _h.Entry("结转本年利润", _incomeTax.Id, 0m, 2.09m));

        var dto = await _service.GetAsync(_h.AccountSet.Id, new LedgerQueryOptions
        {
            StartDate = new DateOnly(2026, 10, 1),
            EndDate = new DateOnly(2026, 10, 31),
        });

        var row = Assert.Single(dto.Rows, r => r.Code == "5801");
        Assert.Equal(2.09m, row.PeriodDebit);
        Assert.Equal(2.09m, row.PeriodCredit);
        Assert.Equal(0m, row.OpeningDebit);
        Assert.Equal(0m, row.OpeningCredit);
        Assert.Equal(0m, row.EndingDebit);
        Assert.Equal(0m, row.EndingCredit);
        // 合计只累加一级科目；本期发生额把两笔 2.09 都算进去，与主流代账软件的 4.18 对齐
        Assert.Equal(4.18m, dto.Rows.Where(r => r.Level == 1).Sum(r => r.PeriodDebit));
        Assert.Equal(4.18m, dto.Rows.Where(r => r.Level == 1).Sum(r => r.PeriodCredit));
    }

    [Fact]
    public async Task GetAsync_ZeroBalanceSwitches_SplitByWhetherThereWasActivity()
    {
        _h.AddVoucher(new DateOnly(2026, 10, 31), VoucherStatus.Posted,
            _h.Entry("计提所得税", _incomeTax.Id, 2.09m, 0m),
            _h.Entry("计提所得税", _taxIncome.Id, 0m, 2.09m));
        _h.AddVoucher(new DateOnly(2026, 10, 31), VoucherStatus.Posted,
            _h.Entry("结转本年利润", _currentYearProfit.Id, 2.09m, 0m),
            _h.Entry("结转本年利润", _incomeTax.Id, 0m, 2.09m));

        var options = new LedgerQueryOptions
        {
            StartDate = new DateOnly(2026, 10, 1),
            EndDate = new DateOnly(2026, 10, 31),
        };

        // 「余额为0不显示」按字面只管余额：期初期末皆零就隐藏，哪怕本期发生过——
        // 它与下一个开关的分工正在于此，否则两个开关会重复。
        var hideZero = await _service.GetAsync(_h.AccountSet.Id, options with { HideZeroBalance = true });
        Assert.DoesNotContain(hideZero.Rows, r => r.Code == "5801");
        Assert.Contains(hideZero.Rows, r => r.Code == "2221");

        // 「无发生额且余额为0不显示」要求两者同时为零，5801 本期有发生额，必须留着。
        var hideIdle = await _service.GetAsync(_h.AccountSet.Id, options with { HideNoActivity = true });
        Assert.Contains(hideIdle.Rows, r => r.Code == "5801");
    }
}
