using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Reports.Application;
using YunCai.Modules.Vouchers.Domain;
using YunCai.Modules.Vouchers.Infrastructure;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Reports;

/// <summary>
/// 现金流量表补充资料（间接法）取数：验证此前固定为 0 的公允价值变动损失、
/// 投资损失、递延所得税资产/负债调节项已按已过账凭证与期初期末余额取数；
/// 无法从科目净额拆分的行仍保持 0 且不参与调节合计。
/// </summary>
public sealed class CashFlowSupplementServiceTests
{
    private static CashFlowSupplementService NewService(LedgerHarness h) => new(
        new AccountSetRepository(h.Context),
        new AccountRepository(h.Context),
        new VoucherRepository(h.Context),
        new CashFlowService(
            new AccountSetRepository(h.Context),
            new AccountRepository(h.Context),
            new VoucherRepository(h.Context),
            new YunCai.Modules.Assist.Infrastructure.AssistItemRepository(h.Context)));

    [Fact]
    public async Task GetPeriodAsync_ReadsFairValueInvestmentAndDeferredTaxLines()
    {
        using var h = new LedgerHarness();
        var bank = h.AddAccount("1002", "银行存款", AccountCategory.Asset, BalanceDirection.Debit, opening: 1000m);
        var fairValue = h.AddAccount("6101", "公允价值变动损益", AccountCategory.ProfitAndLoss, BalanceDirection.Credit);
        var investment = h.AddAccount("6111", "投资收益", AccountCategory.ProfitAndLoss, BalanceDirection.Credit);
        var dta = h.AddAccount("1811", "递延所得税资产", AccountCategory.Asset, BalanceDirection.Debit, opening: 100m);
        var dtl = h.AddAccount("2901", "递延所得税负债", AccountCategory.Liability, BalanceDirection.Credit, opening: 40m);

        // 公允价值变动净损失 30（借方 30）、投资净损失 20（借方 20）；
        // 递延所得税资产本期贷方 25（减少 25）、负债本期贷方 15（增加 15）。
        h.AddVoucher(new DateOnly(2026, 6, 10), VoucherStatus.Posted,
            h.Entry("公允价值变动损失", fairValue.Id, 30m, 0m),
            h.Entry("投资损失", investment.Id, 20m, 0m),
            h.Entry("平衡", bank.Id, 0m, 50m));
        h.AddVoucher(new DateOnly(2026, 6, 11), VoucherStatus.Posted,
            h.Entry("递延所得税负债增加", dtl.Id, 0m, 15m),
            h.Entry("递延所得税资产减少", dta.Id, 0m, 25m),
            h.Entry("平衡", bank.Id, 40m, 0m));

        var dto = await NewService(h).GetPeriodAsync(h.AccountSet.Id, 2026, 6);
        decimal Line(int line) => dto.Lines.Single(l => l.Line == line).Current;
        decimal Ytd(int line) => dto.Lines.Single(l => l.Line == line).YearToDate;

        Assert.Equal(30m, Line(43));  // 公允价值变动损失
        Assert.Equal(20m, Line(45));  // 投资损失
        Assert.Equal(25m, Line(46));  // 递延所得税资产减少
        Assert.Equal(15m, Line(47));  // 递延所得税负债增加
        Assert.Equal(30m, Ytd(43));
        Assert.Equal(20m, Ytd(45));
        Assert.Equal(25m, Ytd(46));
        Assert.Equal(15m, Ytd(47));

        // 无法从科目净额拆分的行仍为 0，且不计入经营活动调节合计。
        Assert.Equal(0m, Line(42));
        Assert.Equal(0m, Line(53));
        Assert.Equal(0m, Line(58));

        // 净利润 = -(30+20) = -50；经营净额 = -50 + 30(43) + 20(45) + 25(46) + 15(47) = 40。
        Assert.Equal(-50m, Line(36));
        Assert.Equal(40m, Line(52));
    }
}
