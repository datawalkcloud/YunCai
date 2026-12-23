using YunCai.Modules.AccountSets.Application;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.Auditing.Application;
using YunCai.Modules.Auditing.Infrastructure;
using YunCai.Modules.Funds.Infrastructure;
using YunCai.Modules.Vouchers.Domain;
using YunCai.Modules.Vouchers.Infrastructure;
using YunCai.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace YunCai.Tests.AccountSets;

/// <summary>
/// 修改启用期间服务：数据检查与落库口径。
/// 锁住三条硬约束——已结转 / 已结账必须先撤销；新启用期不得晚于最早业务记录；期初余额只告警不自动重算。
/// </summary>
public sealed class AccountSetStartPeriodServiceTests : IDisposable
{
    private readonly SqliteTestContext _db = new();
    private readonly AccountSetPeriodService _service;
    private readonly AccountSetRepository _accountSets;

    public AccountSetStartPeriodServiceTests()
    {
        _accountSets = new AccountSetRepository(_db.Context);
        _service = new AccountSetPeriodService(
            _accountSets,
            new AccountRepository(_db.Context),
            new VoucherRepository(_db.Context),
            new JournalRepository(_db.Context),
            new OperationLogService(new OperationLogRepository(_db.Context)));
    }

    public void Dispose() => _db.Dispose();

    private (Guid Cash, Guid Counter) TwoAccounts(AccountSet set)
    {
        var cash = _db.AddAccount(set, "1001", "库存现金");
        var counter = _db.AddAccount(set, "6001", "主营业务收入");
        return (cash.Id, counter.Id);
    }

    [Fact]
    public async Task Preview_MovingEarlier_IsAllowed()
    {
        var set = _db.AddAccountSet("年中账套", startMonth: 3);
        var (cash, counter) = TwoAccounts(set);
        _db.AddVoucher(set.Id, "记", 1, new DateOnly(2026, 3, 5), cash, counter);
        _db.DetachAll();

        var preview = await _service.PreviewAsync(set.Id, 2026, 1);

        Assert.True(preview.Allowed);
        Assert.Equal("2026-03", preview.CurrentPeriod);
        Assert.Equal("2026-01", preview.ProposedPeriod);
    }

    [Fact]
    public async Task Preview_MovingLater_PastEarliestVoucher_IsBlocked()
    {
        var set = _db.AddAccountSet("有三月凭证");
        var (cash, counter) = TwoAccounts(set);
        _db.AddVoucher(set.Id, "记", 1, new DateOnly(2026, 3, 5), cash, counter);
        _db.DetachAll();

        // 推到 5 月，会把 3 月的凭证甩到启用期外。
        var preview = await _service.PreviewAsync(set.Id, 2026, 5);

        Assert.False(preview.Allowed);
        Assert.Contains("最早业务记录", preview.BlockingReason);
        Assert.Contains("1 笔", preview.BlockingReason);
    }

    [Fact]
    public async Task Preview_MovingLater_ExactlyAtEarliestMonth_IsAllowed()
    {
        var set = _db.AddAccountSet("有三月凭证");
        var (cash, counter) = TwoAccounts(set);
        _db.AddVoucher(set.Id, "记", 1, new DateOnly(2026, 3, 5), cash, counter);
        _db.DetachAll();

        // 最早凭证在 3 月，允许推到 3 月。
        var preview = await _service.PreviewAsync(set.Id, 2026, 3);

        Assert.True(preview.Allowed);
    }

    [Fact]
    public async Task Preview_AfterCarry_IsBlocked()
    {
        var set = _db.AddAccountSet("已结转", startMonth: 1);
        set.MarkCarried(2026, 1);
        await _accountSets.SaveChangesAsync();
        _db.DetachAll();

        var preview = await _service.PreviewAsync(set.Id, 2026, 4);

        Assert.False(preview.Allowed);
        Assert.Contains("撤销结转", preview.BlockingReason);
    }

    [Fact]
    public async Task Preview_WithOpeningBalance_WarnsButAllowed()
    {
        var set = _db.AddAccountSet("有期初", startMonth: 3);
        _db.AddAccount(set, "1001", "库存现金");
        _db.Context.Accounts
            .Where(a => a.AccountSetId == set.Id && a.Code == "1001")
            .ExecuteUpdate(s => s.SetProperty(a => a.OpeningBalance, 500m));
        _db.DetachAll();

        var preview = await _service.PreviewAsync(set.Id, 2026, 1);

        Assert.True(preview.Allowed);
        Assert.True(preview.HasWarning);
        Assert.Contains(preview.Checks, c => c.Key == "opening-balance" && c.Status == StartPeriodCheckStatus.Warning);
    }

    [Fact]
    public async Task Change_BlockedByEarliestVoucher_ThrowsAndKeepsPeriod()
    {
        var set = _db.AddAccountSet("拒绝推迟");
        var (cash, counter) = TwoAccounts(set);
        _db.AddVoucher(set.Id, "记", 1, new DateOnly(2026, 3, 5), cash, counter);
        _db.DetachAll();

        await Assert.ThrowsAsync<AccountSetPeriodException>(() => _service.ChangeAsync(set.Id, 2026, 5, "u1", "测试员"));
        _db.DetachAll();

        var reloaded = await _accountSets.GetByIdAsync(set.Id);
        Assert.Equal(1, reloaded!.StartMonth);
    }

    [Fact]
    public async Task Change_Allowed_PersistsNewStartPeriod()
    {
        var set = _db.AddAccountSet("可修改", startMonth: 3);
        var (cash, counter) = TwoAccounts(set);
        _db.AddVoucher(set.Id, "记", 1, new DateOnly(2026, 3, 5), cash, counter);
        _db.DetachAll();

        var dto = await _service.ChangeAsync(set.Id, 2026, 1, "u1", "测试员");
        Assert.Equal("2026-01", dto.StartPeriod);

        _db.DetachAll();
        var reloaded = await _accountSets.GetByIdAsync(set.Id);
        Assert.Equal(1, reloaded!.StartMonth);
    }
}
