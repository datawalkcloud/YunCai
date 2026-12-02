using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Vouchers.Infrastructure;
using YunCai.Modules.Reports.Application;
using YunCai.Modules.Vouchers.Domain;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Reports;

/// <summary>
/// 费用明细表 <see cref="ExpenseDetailService"/> 的口径测试：
/// 借-贷净发生额、剔除含「本年利润」的结转凭证；展示对标主流代账软件——
/// 净发生额 ≤ 0（利息收入等红字借方冲减）不列示（输出 null），所得税费用不进本表。
/// </summary>
public sealed class ExpenseDetailServiceTests : IDisposable
{
    private readonly LedgerHarness _h = new();
    private readonly ExpenseDetailService _service;
    private readonly Account _cash;
    private readonly Account _expense;
    private readonly Account _interest;
    private readonly Account _profit;
    private readonly Account _tax;

    public ExpenseDetailServiceTests()
    {
        _service = new ExpenseDetailService(
            new AccountSetRepository(_h.Context),
            new AccountRepository(_h.Context),
            new VoucherRepository(_h.Context));
        _cash = _h.AddAccount("1001", "库存现金", AccountCategory.Asset, BalanceDirection.Debit);
        _expense = _h.AddAccount("6602", "管理费用", AccountCategory.ProfitAndLoss, BalanceDirection.Debit);
        _interest = _h.AddAccount("6603", "财务费用", AccountCategory.ProfitAndLoss, BalanceDirection.Debit);
        _profit = _h.AddAccount("4103", "本年利润", AccountCategory.ProfitAndLoss, BalanceDirection.Credit);
        _tax = _h.AddAccount("6801", "所得税费用", AccountCategory.ProfitAndLoss, BalanceDirection.Debit);
    }

    public void Dispose() => _h.Dispose();

    private ExpenseDetailRowDto? Row(ExpenseDetailDto dto, string code)
        => dto.Rows.FirstOrDefault(r => r.Code == code);

    [Fact]
    public async Task GetAsync_RedDebitReversal_ShowsRowWithBlankValues()
    {
        // 利息收入按主流代账软件惯例做借方红字：借 银行存款 90 / 借 财务费用 -90
        _h.AddVoucher(new DateOnly(2026, 3, 10), VoucherStatus.Posted,
            _h.Entry("利息收入", _cash.Id, 90m, 0m),
            _h.Entry("利息收入", _interest.Id, -90m, 0m));

        var dto = await _service.GetAsync(_h.AccountSet.Id, 2026, 3);

        var row = Row(dto, "6603");
        Assert.NotNull(row); // 行仍展示（净发生额非零），但数值不列示
        Assert.Null(row!.Current);
        Assert.Null(row.Total);
    }

    [Fact]
    public async Task GetAsync_NormalExpense_ShowsPositiveNet()
    {
        _h.AddVoucher(new DateOnly(2026, 3, 5), VoucherStatus.Posted,
            _h.Entry("报销办公费", _expense.Id, 200m, 0m),
            _h.Entry("报销办公费", _cash.Id, 0m, 200m));
        // 同月红字冲回 50：净发生额 150
        _h.AddVoucher(new DateOnly(2026, 3, 20), VoucherStatus.Posted,
            _h.Entry("冲回", _expense.Id, -50m, 0m),
            _h.Entry("冲回", _cash.Id, 0m, -50m));

        var dto = await _service.GetAsync(_h.AccountSet.Id, 2026, 3);

        var row = Row(dto, "6602");
        Assert.NotNull(row);
        Assert.Equal(150m, row!.Current);
        Assert.Equal(150m, row.Total);
    }

    [Fact]
    public async Task GetAsync_CarryVoucherEntries_AreExcluded()
    {
        // 正常费用 + 期末结转（凭证含 4103 整张剔除）：费用明细表只剩正发生
        _h.AddVoucher(new DateOnly(2026, 3, 5), VoucherStatus.Posted,
            _h.Entry("费用", _expense.Id, 300m, 0m),
            _h.Entry("费用", _cash.Id, 0m, 300m));
        _h.AddVoucher(new DateOnly(2026, 3, 31), VoucherStatus.Posted,
            _h.Entry("结转损益", _profit.Id, 300m, 0m),
            _h.Entry("结转损益", _expense.Id, 0m, 300m));

        var dto = await _service.GetAsync(_h.AccountSet.Id, 2026, 3);

        var row = Row(dto, "6602");
        Assert.NotNull(row);
        Assert.Equal(300m, row!.Current);
        Assert.Equal(300m, row.Total);
    }

    [Fact]
    public async Task GetAsync_IncomeTaxAccount_IsNotListed()
    {
        _h.AddVoucher(new DateOnly(2026, 10, 31), VoucherStatus.Posted,
            _h.Entry("计提所得税", _tax.Id, 2.09m, 0m),
            _h.Entry("计提所得税", _cash.Id, 0m, 2.09m));

        var dto = await _service.GetAsync(_h.AccountSet.Id, 2026, 10);

        Assert.Null(Row(dto, "6801")); // 对标主流代账软件：所得税费用不列入费用明细表
        Assert.DoesNotContain(dto.Rows, r => r.Code == "6801");
    }
}
