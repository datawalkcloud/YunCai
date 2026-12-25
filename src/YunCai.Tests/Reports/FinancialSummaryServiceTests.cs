using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Reports.Application;
using YunCai.Modules.Reports.Domain;
using YunCai.Modules.Vouchers.Domain;
using YunCai.Modules.Vouchers.Infrastructure;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Reports;

/// <summary>
/// 财务概要先在单张凭证内抵销现金分录，再按现金净额方向累计收付。
/// </summary>
public sealed class FinancialSummaryServiceTests : IDisposable
{
    private readonly LedgerHarness _h = new();
    private readonly FinancialSummaryService _service;

    public FinancialSummaryServiceTests()
    {
        _service = new FinancialSummaryService(
            new AccountSetRepository(_h.Context),
            new AccountRepository(_h.Context),
            new VoucherRepository(_h.Context));
    }

    public void Dispose() => _h.Dispose();

    [Fact]
    public async Task GetAsync_ExternalReceiptAndInternalTransfer_ExcludesTransferFromBothSides()
    {
        var bank = _h.AddAccount("1002", "银行存款", AccountCategory.Asset, BalanceDirection.Debit);
        var cash = _h.AddAccount("1001", "库存现金", AccountCategory.Asset, BalanceDirection.Debit);
        var revenue = _h.AddAccount("5001", "主营业务收入", AccountCategory.ProfitAndLoss, BalanceDirection.Credit);
        var date = new DateOnly(2026, 12, 5);

        // 对外收款 10,000（借银行 / 贷收入）+ 银行转现金 250（借现金 / 贷银行）。
        _h.AddVoucher(date, VoucherStatus.Posted,
            _h.Entry("对外收款", bank.Id, 10_000m, 0m),
            _h.Entry("对外收款", revenue.Id, 0m, 10_000m));
        _h.AddVoucher(date, VoucherStatus.Posted,
            _h.Entry("内部调拨", cash.Id, 250m, 0m),
            _h.Entry("内部调拨", bank.Id, 0m, 250m));

        var summary = await _service.GetAsync(_h.AccountSet.Id, 2026, 12);

        Assert.Equal(10_000m, Amount(summary, "资金收入"));
        Assert.Equal(0m, Amount(summary, "资金支付"));
        Assert.Equal(10_000m, Amount(summary, "资金收支"));
    }

    [Fact]
    public async Task GetAsync_ExternalPayment_StillCountsAsOutflow()
    {
        var bank = _h.AddAccount("1002", "银行存款", AccountCategory.Asset, BalanceDirection.Debit);
        var expense = _h.AddAccount("5602", "管理费用", AccountCategory.ProfitAndLoss, BalanceDirection.Debit);

        _h.AddVoucher(new DateOnly(2026, 12, 6), VoucherStatus.Posted,
            _h.Entry("对外付款", expense.Id, 300m, 0m),
            _h.Entry("对外付款", bank.Id, 0m, 300m));

        var summary = await _service.GetAsync(_h.AccountSet.Id, 2026, 12);

        Assert.Equal(0m, Amount(summary, "资金收入"));
        Assert.Equal(300m, Amount(summary, "资金支付"));
    }

    [Fact]
    public async Task GetAsync_同月收款付工资并调拨_分别累计对外收付()
    {
        var bank = _h.AddAccount("1002", "银行存款", AccountCategory.Asset, BalanceDirection.Debit);
        var cash = _h.AddAccount("1001", "库存现金", AccountCategory.Asset, BalanceDirection.Debit);
        var capital = _h.AddAccount("3001", "实收资本", AccountCategory.Equity, BalanceDirection.Credit);
        var salary = _h.AddAccount("2211", "应付职工薪酬", AccountCategory.Liability, BalanceDirection.Credit);
        var date = new DateOnly(2026, 12, 24);
        _h.AddVoucher(date, VoucherStatus.Posted,
            _h.Entry("收到投资", bank.Id, 10_000m, 0m), _h.Entry("收到投资", capital.Id, 0m, 10_000m));
        _h.AddVoucher(date, VoucherStatus.Posted,
            _h.Entry("发放工资", salary.Id, 6_000m, 0m), _h.Entry("发放工资", bank.Id, 0m, 6_000m));
        _h.AddVoucher(date, VoucherStatus.Posted,
            _h.Entry("内部调拨", cash.Id, 200m, 0m), _h.Entry("内部调拨", bank.Id, 0m, 200m));
        _h.AddVoucher(date, VoucherStatus.Draft,
            _h.Entry("暂存现金收款", cash.Id, 800m, 0m), _h.Entry("暂存现金收款", capital.Id, 0m, 800m));

        var removed = _h.AddVoucher(date, VoucherStatus.Posted,
            _h.Entry("已删除收款", bank.Id, 20m, 0m), _h.Entry("已删除收款", capital.Id, 0m, 20m));
        removed.SoftDelete(DateTimeOffset.UtcNow);
        _h.Context.Vouchers.Update(removed);
        await _h.Context.SaveChangesAsync();

        var summary = await _service.GetAsync(_h.AccountSet.Id, 2026, 12);
        Assert.Equal(10_000m, Amount(summary, "资金收入"));
        Assert.Equal(6_000m, Amount(summary, "资金支付"));
        Assert.Equal(4_000m, Amount(summary, "资金收支"));
    }

    private static decimal Amount(FinancialSummaryDto summary, string item)
        => summary.Rows.Single(r => r.Item == item).CurrentAmount;
}
