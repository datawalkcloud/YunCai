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
/// 财务概要的资金收付口径：必须与首页资金趋势一致，按每个现金科目的期间净额分方向计入；
/// 内部调拨不能在同月同时抬高可用资金收入与资金支付。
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

    private static decimal Amount(FinancialSummaryDto summary, string item)
        => summary.Rows.Single(r => r.Item == item).CurrentAmount;
}
