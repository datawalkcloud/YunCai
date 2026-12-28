using YunCai.Modules.FixedAssets.Domain;
using Xunit;

namespace YunCai.Tests.FixedAssets;

/// <summary>
/// 资产 v2 纯领域计算策略回归：三种资产属性 × 四种方法、首月/暂停/终止口径、
/// 工作量校验、末期尾差结清与费用分配按分补齐。
/// </summary>
public sealed class FaDepreciationCalculatorTests
{
    private static FaChargeInput Input(
        FixedAssetAttr attr = FixedAssetAttr.Fixed,
        DepreciationMethod method = DepreciationMethod.StraightLine,
        int? totalMonths = 60,
        decimal cost = 12000m,
        decimal residual = 0m,
        decimal accum = 0m,
        int usedMonths = 0,
        decimal? totalQty = null,
        decimal usedQty = 0m,
        decimal? workloadQty = null,
        decimal? yearOpenBookValue = null,
        bool paused = false,
        bool disposedThisMonth = false,
        bool addedThisMonth = false,
        int period = 202601,
        int? firstPeriod = 202601)
        => new(attr, method, 1, firstPeriod, period, totalMonths, residual, cost, accum, 0m,
            usedMonths, usedMonths, totalQty, usedQty, usedQty, workloadQty,
            null, yearOpenBookValue, paused, disposedThisMonth, addedThisMonth);

    [Fact]
    public void StraightLine_LastPeriod_ClearsTailDifference()
    {
        var first = FaDepreciationCalculator.Calculate(Input(totalMonths: 3, cost: 10000m, usedMonths: 0));
        var second = FaDepreciationCalculator.Calculate(Input(totalMonths: 3, cost: 10000m, accum: first.Charge, usedMonths: 1));
        var third = FaDepreciationCalculator.Calculate(Input(totalMonths: 3, cost: 10000m, accum: first.Charge + second.Charge, usedMonths: 2));

        Assert.Equal(3333.33m, first.Charge);
        Assert.Equal(3333.34m, second.Charge);
        Assert.Equal(3333.33m, third.Charge);
        Assert.Equal(10000m, first.Charge + second.Charge + third.Charge);
        Assert.Equal(3, third.UsedMonths);
    }

    [Fact]
    public void FixedAsset_NewThisMonth_And_Paused_DoNotConsumeServiceMonth()
    {
        var added = FaDepreciationCalculator.Calculate(Input(addedThisMonth: true));
        Assert.Equal(0m, added.Charge);
        Assert.Equal(FaZeroReason.NewThisMonth, added.ZeroReason);
        Assert.Equal(0, added.UsedMonths);

        var paused = FaDepreciationCalculator.Calculate(Input(usedMonths: 5, paused: true));
        Assert.Equal(0m, paused.Charge);
        Assert.Equal(FaZeroReason.Paused, paused.ZeroReason);
        Assert.Equal(5, paused.UsedMonths);
    }

    [Theory]
    [InlineData(FixedAssetAttr.Intangible)]
    [InlineData(FixedAssetAttr.LongTermExpense)]
    public void NonFixed_DisposedThisMonth_StopsAmortization(FixedAssetAttr attr)
    {
        var result = FaDepreciationCalculator.Calculate(Input(attr: attr, totalMonths: 12, disposedThisMonth: true, usedMonths: 3));
        Assert.Equal(0m, result.Charge);
        Assert.Equal(FaZeroReason.DisposedThisMonth, result.ZeroReason);
        Assert.Equal(3, result.UsedMonths);

        var normal = FaDepreciationCalculator.Calculate(Input(attr: attr, totalMonths: 12, usedMonths: 3));
        Assert.Equal(1333.33m, normal.Charge);
        Assert.Equal(4, normal.UsedMonths);
    }

    [Fact]
    public void Workload_ValidatesMissingNegativeAndOverRemaining()
    {
        Assert.Throws<InvalidOperationException>(() => FaDepreciationCalculator.Calculate(
            Input(method: DepreciationMethod.Workload, totalMonths: null, totalQty: 100m, workloadQty: null)));
        Assert.Throws<InvalidOperationException>(() => FaDepreciationCalculator.Calculate(
            Input(method: DepreciationMethod.Workload, totalMonths: null, totalQty: 100m, workloadQty: -1m)));
        Assert.Throws<InvalidOperationException>(() => FaDepreciationCalculator.Calculate(
            Input(method: DepreciationMethod.Workload, totalMonths: null, totalQty: 100m, usedQty: 90m, workloadQty: 20m)));

        var partial = FaDepreciationCalculator.Calculate(
            Input(method: DepreciationMethod.Workload, totalMonths: null, cost: 10000m, totalQty: 100m, usedQty: 0m, workloadQty: 25m));
        Assert.Equal(2500m, partial.Charge);
        Assert.Equal(25m, partial.UsedQty);

        var final = FaDepreciationCalculator.Calculate(
            Input(method: DepreciationMethod.Workload, totalMonths: null, cost: 10000m, accum: 2500m,
                totalQty: 100m, usedQty: 25m, workloadQty: 75m));
        Assert.Equal(7500m, final.Charge);
        Assert.Equal(100m, final.UsedQty);
    }

    [Fact]
    public void DoubleDeclining_UsesDoubleRate_ThenSwitchesToStraightLineInLast24Months()
    {
        var firstYear = FaDepreciationCalculator.Calculate(
            Input(method: DepreciationMethod.DoubleDecliningBalance, totalMonths: 60, cost: 12000m, usedMonths: 0));
        // 月折旧率 = 2 / 60 / 12，首年基数 12000 → 33.33
        Assert.Equal(33.33m, firstYear.Charge);

        var lastPeriods = FaDepreciationCalculator.Calculate(
            Input(method: DepreciationMethod.DoubleDecliningBalance, totalMonths: 60, cost: 12000m,
                accum: 8000m, usedMonths: 48));
        // 最后 24 个月转直线：剩余 4000 / 12 = 333.33
        Assert.Equal(333.33m, lastPeriods.Charge);

        var final = FaDepreciationCalculator.Calculate(
            Input(method: DepreciationMethod.DoubleDecliningBalance, totalMonths: 60, cost: 12000m,
                accum: 11966.67m, usedMonths: 59));
        Assert.Equal(33.33m, final.Charge);
        Assert.Equal(12000m, 11966.67m + final.Charge);
    }

    [Fact]
    public void SumOfYearsDigits_DecreasesOverTime()
    {
        var early = FaDepreciationCalculator.Calculate(
            Input(method: DepreciationMethod.SumOfYearsDigits, totalMonths: 24, cost: 10000m, usedMonths: 0));
        var late = FaDepreciationCalculator.Calculate(
            Input(method: DepreciationMethod.SumOfYearsDigits, totalMonths: 24, cost: 10000m, accum: 5000m, usedMonths: 18));

        Assert.True(early.Charge > late.Charge);
        // 2 年 life，分母 1+2=3，首年每月 10000 * 2 / 3 / 12
        Assert.Equal(555.56m, early.Charge);
        Assert.Equal(138.89m, late.Charge);
    }

    [Fact]
    public void Allocate_DistributesRemainingCents_ByFractionThenRowOrder()
    {
        var three = FaDepreciationCalculator.Allocate(10m, new[] { 1m, 1m, 1m });
        Assert.Equal(new[] { 3.34m, 3.33m, 3.33m }, three);
        Assert.Equal(10m, three.Sum());

        var penny = FaDepreciationCalculator.Allocate(0.01m, new[] { 1m, 1m, 1m });
        Assert.Equal(new[] { 0.01m, 0m, 0m }, penny);
        Assert.Equal(0.01m, penny.Sum());

        Assert.Throws<InvalidOperationException>(() => FaDepreciationCalculator.Allocate(1m, Array.Empty<decimal>()));
        Assert.Throws<InvalidOperationException>(() => FaDepreciationCalculator.Allocate(1m, new[] { 1m, 0m }));
        Assert.Throws<InvalidOperationException>(() => FaDepreciationCalculator.Allocate(1m, new[] { 1m, -1m }));
    }

    [Theory]
    [InlineData(DepreciationMethod.DoubleDecliningBalance, 4800)]
    [InlineData(DepreciationMethod.SumOfYearsDigits, 4000)]
    public void NewOpeningPolicy_UsesServiceYears_AndSettlesToCent(DepreciationMethod method, int firstYear)
    {
        decimal accum = 0m;
        for (var month = 0; month < 60; month++)
        {
            var input = Input(method: method, usedMonths: month, accum: accum) with { Algorithm = 2 };
            var amount = FaDepreciationCalculator.Calculate(input).Charge;
            if (method == DepreciationMethod.DoubleDecliningBalance)
            {
                if (month == 0) Assert.Equal(400m, amount);
                if (month == 12) Assert.Equal(240m, amount);
                if (month == 36) Assert.Equal(108m, amount);
            }
            accum += amount;
            if (month == 11) Assert.Equal((decimal)firstYear, accum);
        }
        Assert.Equal(12000m, accum);
    }
}
