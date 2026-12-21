using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.Assist.Infrastructure;
using YunCai.Modules.Closing.Application;
using YunCai.Modules.Closing.Infrastructure;
using YunCai.Modules.FixedAssets.Infrastructure;
using YunCai.Modules.Funds.Infrastructure;
using YunCai.Modules.Salary.Infrastructure;
using YunCai.Modules.Vouchers.Domain;
using YunCai.Modules.Vouchers.Infrastructure;
using YunCai.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace YunCai.Tests.Closing;

/// <summary>
/// 结账一致性（缺陷 #1）：结转损益标记之后又补录 / 修改了影响损益的凭证时，
/// 正式结账须复核「期末损益科目余额归零」这一硬不变量，否则本年利润会少结转。
/// </summary>
public sealed class ClosingConsistencyTests : IDisposable
{
    private readonly LedgerHarness _h = new();
    private readonly ClosingService _service;

    public ClosingConsistencyTests()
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
    }

    public void Dispose() => _h.Dispose();

    [Fact]
    public async Task CloseAfterLateProfitLossVoucher_IsBlockedUntilRecarry()
    {
        var cash = _h.AddAccount("1001", "库存现金", AccountCategory.Asset, BalanceDirection.Debit);
        var revenue = _h.AddAccount("6001", "主营业务收入", AccountCategory.ProfitAndLoss, BalanceDirection.Credit);
        var profit = _h.AddAccount("4103", "本年利润", AccountCategory.Equity, BalanceDirection.Credit);
        var jan1 = new DateOnly(2026, 1, 15);

        // 1 月确认收入 1000。
        _h.AddVoucher(jan1, VoucherStatus.Posted,
            _h.Entry("收款", cash.Id, 1000m, 0m),
            _h.Entry("收入", revenue.Id, 0m, 1000m));
        // 结转损益：收入清零、转入本年利润。
        _h.AddVoucher(new DateOnly(2026, 1, 31), VoucherStatus.Posted,
            _h.Entry("结转", revenue.Id, 1000m, 0m),
            _h.Entry("结转", profit.Id, 0m, 1000m));

        var set = await _h.Context.AccountSets.SingleAsync(s => s.Id == _h.AccountSet.Id);
        set.MarkCarried(2026, 1);
        await _h.Context.SaveChangesAsync();
        _h.DetachAll();

        // 结转后补录一张 2 万元收入凭证（损益科目重新出现余额）。
        _h.AddVoucher(new DateOnly(2026, 1, 20), VoucherStatus.Posted,
            _h.Entry("补录收款", cash.Id, 20000m, 0m),
            _h.Entry("补录收入", revenue.Id, 0m, 20000m));

        var ex = await Assert.ThrowsAsync<ClosingException>(() => _service.CloseAsync(_h.AccountSet.Id, 2026, 1));
        Assert.Contains("撤销结转", ex.Message);
        Assert.Contains("结转", ex.Message);

        // 关键：结账结果未被改写，仍处于未结账状态。
        _h.DetachAll();
        var reloaded = await _h.Context.AccountSets.SingleAsync(s => s.Id == _h.AccountSet.Id);
        Assert.True(reloaded.ClosedPeriod < 202601);
    }

    [Fact]
    public async Task CloseAfterRecarry_Succeeds()
    {
        var cash = _h.AddAccount("1001", "库存现金", AccountCategory.Asset, BalanceDirection.Debit);
        var revenue = _h.AddAccount("6001", "主营业务收入", AccountCategory.ProfitAndLoss, BalanceDirection.Credit);
        var profit = _h.AddAccount("4103", "本年利润", AccountCategory.Equity, BalanceDirection.Credit);
        var jan1 = new DateOnly(2026, 1, 15);

        _h.AddVoucher(jan1, VoucherStatus.Posted,
            _h.Entry("收款", cash.Id, 1000m, 0m),
            _h.Entry("收入", revenue.Id, 0m, 1000m));
        var set = await _h.Context.AccountSets.SingleAsync(s => s.Id == _h.AccountSet.Id);
        set.MarkCarried(2026, 1);
        await _h.Context.SaveChangesAsync();
        _h.DetachAll();

        // 撤销结转 → 重新结转（含一笔 500 收入），损益清零后再结账。
        _h.DetachAll();
        set = await _h.Context.AccountSets.SingleAsync(s => s.Id == _h.AccountSet.Id);
        set.ClearCarried();
        await _h.Context.SaveChangesAsync();

        _h.AddVoucher(new DateOnly(2026, 1, 20), VoucherStatus.Posted,
            _h.Entry("补录收款", cash.Id, 500m, 0m),
            _h.Entry("补录收入", revenue.Id, 0m, 500m));
        _h.AddVoucher(new DateOnly(2026, 1, 31), VoucherStatus.Posted,
            _h.Entry("结转", revenue.Id, 1500m, 0m),
            _h.Entry("结转", profit.Id, 0m, 1500m));

        set = await _h.Context.AccountSets.SingleAsync(s => s.Id == _h.AccountSet.Id);
        set.MarkCarried(2026, 1);
        await _h.Context.SaveChangesAsync();
        _h.DetachAll();

        var status = await _service.CloseAsync(_h.AccountSet.Id, 2026, 1);
        Assert.NotNull(status);
        _h.DetachAll();
        var reloaded = await _h.Context.AccountSets.SingleAsync(s => s.Id == _h.AccountSet.Id);
        Assert.Equal(202601, reloaded.ClosedPeriod);
    }

    /// <summary>
    /// P0 回归：批量结账必须与单月结账同一份前置校验——结转后又补录了影响损益的凭证时，
    /// 批量结账不得绕过损益余额检查把错误的 202601 真正写入结账水位（此前已复现失败）。
    /// </summary>
    [Fact]
    public async Task CloseBatchAfterLateProfitLossVoucher_IsBlockedAndNotPersisted()
    {
        var cash = _h.AddAccount("1001", "库存现金", AccountCategory.Asset, BalanceDirection.Debit);
        var revenue = _h.AddAccount("6001", "主营业务收入", AccountCategory.ProfitAndLoss, BalanceDirection.Credit);
        var profit = _h.AddAccount("4103", "本年利润", AccountCategory.Equity, BalanceDirection.Credit);
        var jan1 = new DateOnly(2026, 1, 15);

        // 1 月确认收入 1000。
        _h.AddVoucher(jan1, VoucherStatus.Posted,
            _h.Entry("收款", cash.Id, 1000m, 0m),
            _h.Entry("收入", revenue.Id, 0m, 1000m));
        // 结转损益：收入清零、转入本年利润。
        _h.AddVoucher(new DateOnly(2026, 1, 31), VoucherStatus.Posted,
            _h.Entry("结转", revenue.Id, 1000m, 0m),
            _h.Entry("结转", profit.Id, 0m, 1000m));

        var set = await _h.Context.AccountSets.SingleAsync(s => s.Id == _h.AccountSet.Id);
        set.MarkCarried(2026, 1);
        await _h.Context.SaveChangesAsync();
        _h.DetachAll();

        // 结转后补录一张 2 万元收入凭证：损益科目重新出现余额，须拦住结账。
        _h.AddVoucher(new DateOnly(2026, 1, 20), VoucherStatus.Posted,
            _h.Entry("补录收款", cash.Id, 20000m, 0m),
            _h.Entry("补录收入", revenue.Id, 0m, 20000m));

        var ex = await Assert.ThrowsAsync<ClosingException>(() => _service.CloseBatchAsync(_h.AccountSet.Id));
        Assert.Contains("撤销结转", ex.Message);

        // 关键断言：数据库未被写入错误的结账状态（此前批量结账会成功并把 ClosedPeriod 落成 202601）。
        _h.DetachAll();
        var reloaded = await _h.Context.AccountSets.SingleAsync(s => s.Id == _h.AccountSet.Id);
        Assert.True(reloaded.ClosedPeriod < 202601);
    }
}
