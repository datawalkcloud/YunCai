using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Closing.Application;
using YunCai.Modules.Closing.Infrastructure;
using YunCai.Modules.FixedAssets.Infrastructure;
using YunCai.Modules.Funds.Infrastructure;
using YunCai.Modules.Assist.Infrastructure;
using YunCai.Modules.Ledgers.Application;
using YunCai.Modules.Ledgers.Infrastructure;
using YunCai.Modules.Reports.Application;
using YunCai.Modules.Salary.Infrastructure;
using YunCai.Modules.Vouchers.Domain;
using YunCai.Modules.Vouchers.Infrastructure;
using YunCai.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace YunCai.Tests.Closing;

/// <summary>
/// 期末调汇（《企业会计准则第19号——外币折算》）：期末把外币货币性科目按期末汇率重估，
/// 差额计入汇兑损益；非货币性科目（存货等）不重估；期末汇率缺失回落币别档案默认；已生成不重复。
/// </summary>
public sealed class ClosingFxRevaluationTests : IDisposable
{
    private readonly LedgerHarness _h = new();
    private readonly ClosingService _service;
    private readonly Currency _usd;

    public ClosingFxRevaluationTests()
    {
        _service = new ClosingService(
            new AccountSetRepository(_h.Context),
            new AccountRepository(_h.Context),
            new VoucherRepository(_h.Context),
            new ClosingTemplateRepository(_h.Context),
            new SalaryRepository(_h.Context),
            new JournalRepository(_h.Context),
            new FixedAssetRepository(_h.Context),
            new CurrencyRepository(_h.Context),
            new CurrencyRateRepository(_h.Context));

        _h.AddCurrency("RMB", "人民币", 1m, isBase: true);
        _usd = _h.AddCurrency("USD", "美元", 7.0m); // 档案默认汇率 7.0
        _h.AddAccount("6603", "汇兑损益", AccountCategory.ProfitAndLoss, BalanceDirection.Debit);
    }

    public void Dispose() => _h.Dispose();

    private void SetPeriodRate(Guid currencyId, int period, decimal rate)
    {
        _h.Context.CurrencyRates.Add(
            CurrencyRate.Create(_h.AccountSet.Id, currencyId, period, rate, CurrencyConvertType.Multiply));
        _h.Context.SaveChanges();
        _h.DetachAll();
    }

    private async Task<PreCloseItemDto> FxItemAsync()
    {
        var list = await _service.GetPreCloseAsync(_h.AccountSet.Id, 2026, 1);
        return list.Items.Single(i => i.Key == "fx-revaluation");
    }

    [Fact]
    public async Task AssetRateUp_RevaluesBaseAndBooksGain()
    {
        var bank = _h.AddAccount("1012", "其他货币资金", AccountCategory.Asset, BalanceDirection.Debit, opening: 700m);
        _h.SetForeignOpening(bank, _usd, 100m, 7.0m); // 100 USD × 7 = 700
        SetPeriodRate(_usd.Id, 202601, 8.0m);         // 期末 100 × 8 = 800 → +100

        var item = await FxItemAsync();
        Assert.True(item.Available);
        Assert.Equal(100m, item.Amount);

        var result = await _service.GeneratePreCloseVoucherAsync(
            _h.AccountSet.Id, "会计", new GeneratePreCloseRequest { Year = 2026, Month = 1, Key = "fx-revaluation" });
        Assert.NotNull(result.Voucher);

        _h.DetachAll();
        var voucher = _h.Context.Vouchers.AsNoTracking().Include(v => v.Entries).Single(v => v.Id == result.Voucher!.Id);
        Assert.Equal(voucher.TotalDebit, voucher.TotalCredit);
        var bankLine = voucher.Entries.Single(e => e.AccountId == bank.Id);
        Assert.Equal(100m, bankLine.Debit);   // 资产升值 → 借记科目
        Assert.Equal(0m, bankLine.Credit);
        var fxLine = voucher.Entries.Single(e => e.AccountId != bank.Id);
        Assert.Equal(100m, fxLine.Credit);    // 贷记汇兑损益 = 收益
    }

    [Fact]
    public async Task LiabilityRateUp_RevaluesBaseAndBooksLoss()
    {
        var payable = _h.AddAccount("2202", "应付账款", AccountCategory.Liability, BalanceDirection.Credit, opening: 700m);
        _h.SetForeignOpening(payable, _usd, 100m, 7.0m); // 贷方向：原币净额 -100，本位币 -700
        SetPeriodRate(_usd.Id, 202601, 8.0m);            // 重估 -800，差额 -100 → 贷记科目、借记汇兑损益

        var item = await FxItemAsync();
        Assert.True(item.Available);
        Assert.Equal(100m, item.Amount);

        var result = await _service.GeneratePreCloseVoucherAsync(
            _h.AccountSet.Id, "会计", new GeneratePreCloseRequest { Year = 2026, Month = 1, Key = "fx-revaluation" });
        _h.DetachAll();
        var voucher = _h.Context.Vouchers.AsNoTracking().Include(v => v.Entries).Single(v => v.Id == result.Voucher!.Id);
        var payableLine = voucher.Entries.Single(e => e.AccountId == payable.Id);
        Assert.Equal(100m, payableLine.Credit); // 负债升值（欠更多本币）→ 贷记科目
        var fxLine = voucher.Entries.Single(e => e.AccountId != payable.Id);
        Assert.Equal(100m, fxLine.Debit);       // 借记汇兑损益 = 损失
    }

    [Fact]
    public async Task IncludesPeriodForeignEntries()
    {
        var bank = _h.AddAccount("1012", "其他货币资金", AccountCategory.Asset, BalanceDirection.Debit, opening: 700m);
        _h.SetForeignOpening(bank, _usd, 100m, 7.0m);
        var revenue = _h.AddAccount("6001", "主营业务收入", AccountCategory.ProfitAndLoss, BalanceDirection.Credit);
        // 本期再收 100 USD（@7 折 700 借方），原币累计 200、本位币账面 1400。
        _h.AddVoucher(new DateOnly(2026, 1, 15), VoucherStatus.Posted,
            _h.ForeignEntry("收款", bank.Id, 700m, 0m, _usd, 100m, 7.0m),
            _h.Entry("收款", revenue.Id, 0m, 700m));
        SetPeriodRate(_usd.Id, 202601, 8.0m); // 重估 200×8=1600，差额 +200

        var item = await FxItemAsync();
        Assert.True(item.Available);
        Assert.Equal(200m, item.Amount);
    }

    [Fact]
    public async Task NonMonetaryInventory_IsExcluded()
    {
        var inventory = _h.AddAccount("1405", "库存商品", AccountCategory.Asset, BalanceDirection.Debit, opening: 700m);
        _h.SetForeignOpening(inventory, _usd, 100m, 7.0m);
        SetPeriodRate(_usd.Id, 202601, 8.0m); // 存货非货币性，不应重估

        var item = await FxItemAsync();
        Assert.False(item.Available);
    }

    [Fact]
    public async Task MissingPeriodRate_FallsBackToDefault_NoAdjustment()
    {
        var bank = _h.AddAccount("1012", "其他货币资金", AccountCategory.Asset, BalanceDirection.Debit, opening: 700m);
        _h.SetForeignOpening(bank, _usd, 100m, 7.0m); // 档案默认 7.0，未设本期汇率 → 回落 7.0，重估=700，无差额

        var item = await FxItemAsync();
        Assert.False(item.Available);
        // 有外币余额但缺本期汇率时，提示应引导去币别页取该期中间价（而非含糊的「无余额」）。
        Assert.Contains("期末汇率", item.Hint);
        Assert.Contains("币别", item.Hint);
    }

    [Fact]
    public async Task NoForeignBalance_HintSaysNoNeed()
    {
        _h.AddAccount("1001", "库存现金", AccountCategory.Asset, BalanceDirection.Debit, opening: 500m); // 纯本币，无外币

        var item = await FxItemAsync();
        Assert.False(item.Available);
        Assert.Contains("无需期末调汇", item.Hint);
    }

    [Fact]
    public async Task GenerateTwice_BlockedAndMarkedGenerated()
    {
        var bank = _h.AddAccount("1012", "其他货币资金", AccountCategory.Asset, BalanceDirection.Debit, opening: 700m);
        _h.SetForeignOpening(bank, _usd, 100m, 7.0m);
        SetPeriodRate(_usd.Id, 202601, 8.0m);

        await _service.GeneratePreCloseVoucherAsync(
            _h.AccountSet.Id, "会计", new GeneratePreCloseRequest { Year = 2026, Month = 1, Key = "fx-revaluation" });

        var item = await FxItemAsync();
        Assert.True(item.Generated);
        Assert.False(item.Available);

        await Assert.ThrowsAsync<ClosingException>(() => _service.GeneratePreCloseVoucherAsync(
            _h.AccountSet.Id, "会计", new GeneratePreCloseRequest { Year = 2026, Month = 1, Key = "fx-revaluation" }));
    }

    [Fact]
    public async Task TrialBalanceCurrencyView_ReflectsRevaluedBase()
    {
        var bank = _h.AddAccount("1012", "其他货币资金", AccountCategory.Asset, BalanceDirection.Debit, opening: 700m);
        _h.SetForeignOpening(bank, _usd, 100m, 7.0m);
        SetPeriodRate(_usd.Id, 202601, 8.0m);
        await _service.GeneratePreCloseVoucherAsync(
            _h.AccountSet.Id, "会计", new GeneratePreCloseRequest { Year = 2026, Month = 1, Key = "fx-revaluation" });

        var factory = new LedgerDataSetFactory(
            new AccountSetRepository(_h.Context),
            new AccountRepository(_h.Context),
            new AssistItemRepository(_h.Context),
            new LedgerSource(_h.Context));
        var trial = new TrialBalanceService(factory, new CurrencyRepository(_h.Context));
        var dto = await trial.GetAsync(_h.AccountSet.Id, new LedgerQueryOptions
        {
            StartDate = new DateOnly(2026, 1, 1),
            EndDate = new DateOnly(2026, 1, 31),
            CurrencyId = _usd.Id,
        });

        var row = dto.Rows.Single(r => r.Code == "1012");
        Assert.Equal(100m, row.EndingDebitForeign); // 原币不变
        Assert.Equal(800m, row.EndingDebit);        // 本位币 = 重估后 100×8
    }
}
