using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.Assist.Infrastructure;
using YunCai.Modules.Ledgers.Application;
using YunCai.Modules.Ledgers.Infrastructure;
using YunCai.Modules.Vouchers.Domain;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Ledgers;

/// <summary>
/// 明细账「按币种查看」：综合本位币只出本位币；选具体币种时逐笔同时滚动原币与本位币两条余额，
/// 期初取该币别口径，期末/合计一致。对齐科目余额表的分币种范式。
/// </summary>
public sealed class SubsidiaryLedgerCurrencyTests : IDisposable
{
    private readonly LedgerHarness _h = new();
    private readonly Currency _usd;
    private readonly Guid _bankId;
    private readonly Guid _revenueId;

    public SubsidiaryLedgerCurrencyTests()
    {
        _usd = _h.AddCurrency("USD", "美元", 7.0m);
        var bank = _h.AddAccount("1012", "其他货币资金", AccountCategory.Asset, BalanceDirection.Debit, opening: 700m);
        _h.SetForeignOpening(bank, _usd, 100m, 7.0m); // 期初 100 USD × 7 = 700
        _bankId = bank.Id;
        var revenue = _h.AddAccount("6001", "主营业务收入", AccountCategory.ProfitAndLoss, BalanceDirection.Credit);
        _revenueId = revenue.Id;

        // 本期再收 100 USD（@7 折 700），收入贷方 700。
        _h.AddVoucher(new DateOnly(2026, 1, 15), VoucherStatus.Posted,
            _h.ForeignEntry("收款", _bankId, 700m, 0m, _usd, 100m, 7.0m),
            _h.Entry("收款", _revenueId, 0m, 700m));
    }

    public void Dispose() => _h.Dispose();

    private SubsidiaryLedgerService Service() => new(_h.NewFactory(), new CurrencyRepository(_h.Context));

    private SubsidiaryLedgerRowDto EntryRow(SubsidiaryLedgerDto dto) =>
        dto.Accounts.Single(a => a.Code == "1012").Rows.Single(r => r.Kind == SubsidiaryRowKind.Entry);

    private SubsidiaryLedgerRowDto OpeningRow(SubsidiaryLedgerDto dto) =>
        dto.Accounts.Single(a => a.Code == "1012").Rows.Single(r => r.Kind == SubsidiaryRowKind.Opening);

    [Fact]
    public async Task BaseCurrency_OnlyLocalColumns()
    {
        var dto = await Service().GetAsync(_h.AccountSet.Id, new LedgerQueryOptions
        {
            StartDate = new DateOnly(2026, 1, 1),
            EndDate = new DateOnly(2026, 1, 31),
        });

        Assert.Null(dto.CurrencyId);
        var entry = EntryRow(dto);
        Assert.Equal(700m, entry.Debit);          // 本位币
        Assert.Equal(0m, entry.DebitForeign);     // 综合本位币不出原币列
        Assert.Equal(1400m, entry.Balance);       // 期初 700 + 本期 700
        Assert.Equal(0m, entry.BalanceForeign);
    }

    [Fact]
    public async Task UsdView_RollsBothForeignAndLocalBalances()
    {
        var dto = await Service().GetAsync(_h.AccountSet.Id, new LedgerQueryOptions
        {
            StartDate = new DateOnly(2026, 1, 1),
            EndDate = new DateOnly(2026, 1, 31),
            CurrencyId = _usd.Id,
        });

        Assert.Equal(_usd.Id, dto.CurrencyId);
        Assert.Equal("USD", dto.CurrencyCode);

        var opening = OpeningRow(dto);
        Assert.Equal(100m, opening.BalanceForeign); // 期初原币 100
        Assert.Equal(700m, opening.Balance);        // 期初本位币 700

        var entry = EntryRow(dto);
        Assert.Equal(100m, entry.DebitForeign);     // 借方原币 100
        Assert.Equal(700m, entry.Debit);            // 借方本位币 700
        Assert.Equal(200m, entry.BalanceForeign);   // 累计原币 200
        Assert.Equal(1400m, entry.Balance);         // 累计本位币 1400
    }

    [Fact]
    public async Task UsdView_ExcludesOtherCurrencyAndBaseEntries()
    {
        // 再建一个欧元科目与一笔本币分录，美元视图不应混入。
        var eur = _h.AddCurrency("EUR", "欧元", 8.0m);
        var cash = _h.AddAccount("1001", "库存现金", AccountCategory.Asset, BalanceDirection.Debit, opening: 50m);
        _h.AddVoucher(new DateOnly(2026, 1, 20), VoucherStatus.Posted,
            _h.Entry("提现", cash.Id, 50m, 0m),
            _h.Entry("提现", _bankId, 0m, 50m)); // 本币贷记 1012，美元视图须排除

        var dto = await Service().GetAsync(_h.AccountSet.Id, new LedgerQueryOptions
        {
            StartDate = new DateOnly(2026, 1, 1),
            EndDate = new DateOnly(2026, 1, 31),
            CurrencyId = _usd.Id,
        });

        var bank = dto.Accounts.Single(a => a.Code == "1012");
        // 只列美元分录（期初 + 一笔收款），本币提现贷记不出现。
        Assert.DoesNotContain(bank.Rows, r => r.Kind == SubsidiaryRowKind.Entry && r.Credit == 50m);
        Assert.Equal(0m, EntryRow(dto).Credit);
    }
}
