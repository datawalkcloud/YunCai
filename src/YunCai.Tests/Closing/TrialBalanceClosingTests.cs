using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.AccountSets.Infrastructure;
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
/// 结账试算平衡防线（工单 01）：单期与批量结账共用同一份前置校验，
/// 期初余额 + 已过账发生额净差不为 0 时一律拒绝（提交时重算，防止检查通过后改数绕过）。
/// </summary>
public sealed class TrialBalanceClosingTests : IDisposable
{
    private readonly LedgerHarness _h = new();
    private readonly ClosingService _service;

    public TrialBalanceClosingTests()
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
    public async Task Close_WithUnbalancedOpening_IsRejected()
    {
        // 期初借方 1000、贷方 0：开账即试算不平（先完成结转，结账校验才走到试算防线）。
        _h.AddAccount("1001", "库存现金", AccountCategory.Asset, BalanceDirection.Debit, opening: 1000m);
        _h.CarryThrough(2026, 1);

        var ex = await Assert.ThrowsAsync<ClosingException>(() => _service.CloseAsync(_h.AccountSet.Id, 2026, 1));
        Assert.Contains("试算不平衡", ex.Message);
        Assert.Contains("期初", ex.Message);

        _h.DetachAll();
        var reloaded = await _h.Context.AccountSets.SingleAsync(s => s.Id == _h.AccountSet.Id);
        Assert.True(reloaded.ClosedPeriod < 202601);
    }

    [Fact]
    public async Task Close_WithUnbalancedTrial_IsRejected_EvenWithPostedVouchers()
    {
        // 期初借 1500 / 贷 1000（差 500），再加一张已过账的平衡凭证（不改变净差）：
        // 提交结账时重算试算，仍须拒绝（检查通过后改数绕不过提交防线）。
        _h.AddAccount("1001", "库存现金", AccountCategory.Asset, BalanceDirection.Debit, opening: 1500m);
        var capital = _h.AddAccount("4001", "实收资本", AccountCategory.Equity, BalanceDirection.Credit, opening: 1000m);
        _h.AddVoucher(new DateOnly(2026, 1, 20), VoucherStatus.Posted,
            _h.Entry("平衡补记", _h.Context.Accounts.First(a => a.Code == "1001").Id, 200m, 0m),
            _h.Entry("平衡补记", capital.Id, 0m, 200m));
        _h.CarryThrough(2026, 1);

        var ex = await Assert.ThrowsAsync<ClosingException>(() => _service.CloseAsync(_h.AccountSet.Id, 2026, 1));
        Assert.Contains("试算不平衡", ex.Message);
        Assert.Contains("500", ex.Message);

        _h.DetachAll();
        var reloaded = await _h.Context.AccountSets.SingleAsync(s => s.Id == _h.AccountSet.Id);
        Assert.True(reloaded.ClosedPeriod < 202601);
    }

    [Fact]
    public async Task CloseBatch_StopsOnFirstUnbalancedPeriod()
    {
        _h.AddAccount("1001", "库存现金", AccountCategory.Asset, BalanceDirection.Debit, opening: 1000m);
        _h.CarryThrough(2026, 1);

        var ex = await Assert.ThrowsAsync<ClosingException>(() => _service.CloseBatchAsync(_h.AccountSet.Id));
        Assert.Contains("试算不平衡", ex.Message);

        _h.DetachAll();
        var reloaded = await _h.Context.AccountSets.SingleAsync(s => s.Id == _h.AccountSet.Id);
        Assert.True(reloaded.ClosedPeriod < 202601);
    }

    [Fact]
    public async Task Close_BalancedPeriod_StillSucceeds()
    {
        // 试算平衡且损益清零：结账不受新防线影响（防线只拦不平数据）。
        var cash = _h.AddAccount("1001", "库存现金", AccountCategory.Asset, BalanceDirection.Debit);
        var revenue = _h.AddAccount("6001", "主营业务收入", AccountCategory.ProfitAndLoss, BalanceDirection.Credit);
        var profit = _h.AddAccount("4103", "本年利润", AccountCategory.Equity, BalanceDirection.Credit);

        _h.AddVoucher(new DateOnly(2026, 1, 15), VoucherStatus.Posted,
            _h.Entry("收款", cash.Id, 800m, 0m),
            _h.Entry("收入", revenue.Id, 0m, 800m));
        _h.AddVoucher(new DateOnly(2026, 1, 31), VoucherStatus.Posted,
            _h.Entry("结转", revenue.Id, 800m, 0m),
            _h.Entry("结转", profit.Id, 0m, 800m));
        _h.CarryThrough(2026, 1);

        var status = await _service.CloseAsync(_h.AccountSet.Id, 2026, 1);
        Assert.NotNull(status);

        _h.DetachAll();
        var reloaded = await _h.Context.AccountSets.SingleAsync(s => s.Id == _h.AccountSet.Id);
        Assert.Equal(202601, reloaded.ClosedPeriod);
    }
}
