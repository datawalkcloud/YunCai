using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Reports.Application;
using YunCai.Modules.Vouchers.Domain;
using YunCai.Modules.Vouchers.Infrastructure;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Reports;

/// <summary>
/// 所有者权益变动表：验证本年/上年净利润与利润表同源（收入-费用，剔除结转凭证），
/// 并填入未分配利润/合计；权益四项的期初期末与合计勾稽保持成立。
/// </summary>
public sealed class EquityChangeServiceTests
{
    private static EquityChangeService NewService(LedgerHarness h) => new(
        new AccountSetRepository(h.Context),
        new AccountRepository(h.Context),
        new VoucherRepository(h.Context));

    [Fact]
    public async Task GetAsync_FillsCurrentAndPriorNetProfit_AndKeepsEquityBalanced()
    {
        using var h = new LedgerHarness();
        var bank = h.AddAccount("1002", "银行存款", AccountCategory.Asset, BalanceDirection.Debit, opening: 1000m);
        var capital = h.AddAccount("4001", "实收资本", AccountCategory.Equity, BalanceDirection.Credit, opening: 800m);
        var revenue = h.AddAccount("6001", "主营业务收入", AccountCategory.ProfitAndLoss, BalanceDirection.Credit);
        var cost = h.AddAccount("6401", "主营业务成本", AccountCategory.ProfitAndLoss, BalanceDirection.Debit);

        // 上年：收入 500 - 成本 200 = 净利润 300。
        h.AddVoucher(new DateOnly(2025, 6, 1), VoucherStatus.Posted,
            h.Entry("销售", bank.Id, 500m, 0m), h.Entry("销售", revenue.Id, 0m, 500m));
        h.AddVoucher(new DateOnly(2025, 6, 2), VoucherStatus.Posted,
            h.Entry("成本", cost.Id, 200m, 0m), h.Entry("成本", bank.Id, 0m, 200m));

        // 本年：收入 400 - 成本 150 = 净利润 250。
        h.AddVoucher(new DateOnly(2026, 6, 1), VoucherStatus.Posted,
            h.Entry("销售", bank.Id, 400m, 0m), h.Entry("销售", revenue.Id, 0m, 400m));
        h.AddVoucher(new DateOnly(2026, 6, 2), VoucherStatus.Posted,
            h.Entry("成本", cost.Id, 150m, 0m), h.Entry("成本", bank.Id, 0m, 150m));

        var dto = await NewService(h).GetAsync(h.AccountSet.Id, 2026);

        Assert.Equal(250m, dto.NetProfit);
        Assert.Equal(300m, dto.PriorNetProfit);

        // 未结转损益并入未分配利润；权益是时点余额，累计历年：期末未分配利润 = 上年300 + 本年250 = 550。
        var retained = Assert.Single(dto.Rows, r => r.Item == "未分配利润");
        Assert.Equal(550m, retained.CurrentEnd);
        var total = Assert.Single(dto.Rows, r => r.Item == "所有者权益合计");
        Assert.Equal(800m + 550m, total.CurrentEnd);
        Assert.Equal(800m + 300m, total.PriorEnd);
    }
}
