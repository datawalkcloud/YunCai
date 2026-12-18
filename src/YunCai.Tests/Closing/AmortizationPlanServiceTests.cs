using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.Closing.Application;
using YunCai.Modules.Closing.Domain;
using YunCai.Modules.Closing.Infrastructure;
using YunCai.Modules.Vouchers.Domain;
using YunCai.Modules.Vouchers.Infrastructure;
using YunCai.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace YunCai.Tests.Closing;

/// <summary>
/// 预提 / 摊销计划 <see cref="AmortizationPlanService"/> 测试：等额分期与末期取余、按期生成并过账、
/// 进度与剩余追踪、区间/重复/摊完的拒绝、期间闸门与账套隔离。
/// </summary>
public sealed class AmortizationPlanServiceTests : IDisposable
{
    private readonly LedgerHarness _h = new();
    private readonly AmortizationPlanService _service;

    public AmortizationPlanServiceTests()
    {
        var ctx = _h.Context;
        _service = new AmortizationPlanService(
            new AmortizationPlanRepository(ctx),
            new AccountSetRepository(ctx),
            new AccountRepository(ctx),
            new VoucherRepository(ctx));
    }

    public void Dispose() => _h.Dispose();

    private (Guid Debit, Guid Credit) TwoAccounts()
    {
        var expense = _h.AddAccount("6601", "管理费用", AccountCategory.ProfitAndLoss, BalanceDirection.Debit);
        var prepaid = _h.AddAccount("1801", "长期待摊费用", AccountCategory.Asset, BalanceDirection.Debit);
        return (expense.Id, prepaid.Id);
    }

    private SaveAmortizationPlanRequest Req(Guid debit, Guid credit, decimal total, int count, int start) =>
        new()
        {
            Name = "房租摊销",
            Kind = AmortizationKind.Prepaid,
            DebitAccountId = debit,
            CreditAccountId = credit,
            TotalAmount = total,
            PeriodCount = count,
            StartPeriod = start,
        };

    [Fact]
    public async Task Create_EqualSplitWithRemainderOnLastPeriod()
    {
        var (debit, credit) = TwoAccounts();

        var dto = await _service.CreateAsync(_h.AccountSet.Id, Req(debit, credit, 100.00m, 3, 202601));

        Assert.Equal(33.33m, dto.AmountPerPeriod);
        Assert.Equal(202603, dto.EndPeriod);
        Assert.Equal(3, dto.Periods.Count);
        Assert.Equal(new[] { 202601, 202602, 202603 }, dto.Periods.Select(p => p.Period));
        Assert.Equal(33.33m, dto.Periods[0].Amount);
        Assert.Equal(33.33m, dto.Periods[1].Amount);
        Assert.Equal(33.34m, dto.Periods[2].Amount); // 末期取余
        Assert.Equal(100.00m, dto.Periods.Sum(p => p.Amount));
        Assert.Equal(100.00m, dto.RemainingAmount);
        Assert.False(dto.IsCompleted);
    }

    [Fact]
    public async Task Create_SameAccountRejection()
    {
        var (debit, _) = TwoAccounts();
        await Assert.ThrowsAsync<ClosingException>(() =>
            _service.CreateAsync(_h.AccountSet.Id, Req(debit, debit, 100m, 3, 202601)));
    }

    [Fact]
    public async Task Generate_FirstPeriod_PostsVoucher_AndAdvancesProgress()
    {
        var (debit, credit) = TwoAccounts();
        var plan = await _service.CreateAsync(_h.AccountSet.Id, Req(debit, credit, 100.00m, 3, 202601));

        var result = await _service.GenerateAsync(_h.AccountSet.Id, "张三",
            new GenerateAmortizationRequest { PlanId = plan.Id, Year = 2026, Month = 1 });

        Assert.NotNull(result.Plan);
        Assert.Equal(1, result.Plan!.ExecutedCount);
        Assert.Equal(33.33m, result.Plan.ExecutedAmount);
        Assert.Equal(66.67m, result.Plan.RemainingAmount);
        Assert.True(result.Plan.Periods[0].Done);
        Assert.False(result.Plan.Periods[1].Done);

        var voucher = await _h.Context.Vouchers.Include(v => v.Entries)
            .SingleAsync(v => v.Id == result.Plan.Periods[0].VoucherId!.Value);
        Assert.Equal(VoucherStatus.Posted, voucher.Status);
        Assert.True(voucher.IsBalanced);
        Assert.Contains(voucher.Entries, e => e.AccountId == debit && e.Debit == 33.33m);
        Assert.Contains(voucher.Entries, e => e.AccountId == credit && e.Credit == 33.33m);
    }

    [Fact]
    public async Task Generate_SamePeriodTwice_Rejected()
    {
        var (debit, credit) = TwoAccounts();
        var plan = await _service.CreateAsync(_h.AccountSet.Id, Req(debit, credit, 100.00m, 3, 202601));
        await _service.GenerateAsync(_h.AccountSet.Id, "张三",
            new GenerateAmortizationRequest { PlanId = plan.Id, Year = 2026, Month = 1 });

        await Assert.ThrowsAsync<ClosingException>(() => _service.GenerateAsync(_h.AccountSet.Id, "张三",
            new GenerateAmortizationRequest { PlanId = plan.Id, Year = 2026, Month = 1 }));
    }

    [Fact]
    public async Task Generate_OutOfRangePeriod_Rejected()
    {
        var (debit, credit) = TwoAccounts();
        var plan = await _service.CreateAsync(_h.AccountSet.Id, Req(debit, credit, 100.00m, 3, 202601));

        await Assert.ThrowsAsync<ClosingException>(() => _service.GenerateAsync(_h.AccountSet.Id, "张三",
            new GenerateAmortizationRequest { PlanId = plan.Id, Year = 2026, Month = 5 }));
    }

    [Fact]
    public async Task Generate_AllPeriods_LastUsesRemainder_AndCompletes()
    {
        var (debit, credit) = TwoAccounts();
        var plan = await _service.CreateAsync(_h.AccountSet.Id, Req(debit, credit, 100.00m, 3, 202601));

        await _service.GenerateAsync(_h.AccountSet.Id, "张三", new GenerateAmortizationRequest { PlanId = plan.Id, Year = 2026, Month = 1 });
        await _service.GenerateAsync(_h.AccountSet.Id, "张三", new GenerateAmortizationRequest { PlanId = plan.Id, Year = 2026, Month = 2 });
        var third = await _service.GenerateAsync(_h.AccountSet.Id, "张三", new GenerateAmortizationRequest { PlanId = plan.Id, Year = 2026, Month = 3 });

        Assert.True(third.Plan!.IsCompleted);
        Assert.Equal(0m, third.Plan.RemainingAmount);
        Assert.Equal(100.00m, third.Plan.ExecutedAmount);

        await Assert.ThrowsAsync<ClosingException>(() => _service.GenerateAsync(_h.AccountSet.Id, "张三",
            new GenerateAmortizationRequest { PlanId = plan.Id, Year = 2026, Month = 3 }));
    }

    [Fact]
    public async Task Generate_AfterCarried_Rejected()
    {
        var (debit, credit) = TwoAccounts();
        var plan = await _service.CreateAsync(_h.AccountSet.Id, Req(debit, credit, 100.00m, 3, 202601));

        // 经同一仓储取回被跟踪的账套实例，标记已结转 2026-01 并落库（服务随后读到同一实例的结转进度）。
        var setRepo = new AccountSetRepository(_h.Context);
        var target = await setRepo.GetByIdAsync(_h.AccountSet.Id);
        target!.MarkCarried(2026, 1);
        await setRepo.SaveChangesAsync();

        await Assert.ThrowsAsync<ClosingException>(() => _service.GenerateAsync(_h.AccountSet.Id, "张三",
            new GenerateAmortizationRequest { PlanId = plan.Id, Year = 2026, Month = 1 }));
    }

    [Fact]
    public async Task Delete_RemovesPlan()
    {
        var (debit, credit) = TwoAccounts();
        var plan = await _service.CreateAsync(_h.AccountSet.Id, Req(debit, credit, 100.00m, 3, 202601));

        Assert.True(await _service.DeleteAsync(_h.AccountSet.Id, plan.Id));
        Assert.Empty(await _service.ListAsync(_h.AccountSet.Id));
    }
}
