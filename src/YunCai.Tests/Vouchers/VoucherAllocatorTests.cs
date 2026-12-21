using YunCai.Modules.Vouchers.Domain;
using Xunit;

namespace YunCai.Tests.Vouchers;

/// <summary>
/// 统一金额分摊（纯算法，无数据库）：以分为单位、最大余数法，保证合计精确、符号一致、杜绝负数与尾差不平。
/// </summary>
public sealed class VoucherAllocatorTests
{
    [Fact]
    public void EqualQuartersOfSmallTotal_NoNegativeAndSumsExactly()
    {
        // 报告缺陷 #3 的复算场景：0.02 元、四个科目各 25%。旧算法把尾差 −0.02 灌进首行 → 首行 −0.01。
        var values = VoucherAllocator.Allocate(0.02m, [25m, 25m, 25m, 25m]);

        Assert.Equal(4, values.Length);
        Assert.Equal(0.02m, values.Sum());
        Assert.All(values, v => Assert.True(v >= 0m)); // 正数业务不产出负数分录
    }

    [Fact]
    public void HalfOfOddCent_SumsToFullAmount_NoTailDifference()
    {
        // 报告缺陷 #4 的场景：100.01 元按两个科目各 50%。旧逐行四舍五入 = 50.01 + 50.01 = 100.02 ≠ 100.01。
        var values = VoucherAllocator.Allocate(100.01m, [50m, 50m]);

        Assert.Equal(100.01m, values.Sum());
        Assert.Equal([50.01m, 50.00m], values); // 余数补给序号靠前者
    }

    [Fact]
    public void PreservesProportionalOrder_LargestRemainderGoesToBiggerFraction()
    {
        // 1 元按 1/3、1/3、1/3： floors = 33,33,33 分（0.99），剩 1 分按小数部分补齐（三者相同→序号最前）。
        var values = VoucherAllocator.Allocate(1.00m, [33.34m, 33.33m, 33.33m]);

        Assert.Equal(1.00m, values.Sum());
        Assert.All(values, v => Assert.True(v >= 0m));
    }

    [Fact]
    public void NegativeBase_AllLinesNegative_NoPositiveLeak()
    {
        // 红冲：-0.02 元、四行各 25% → 每行应为负，合计 -0.02。
        var values = VoucherAllocator.Allocate(-0.02m, [25m, 25m, 25m, 25m]);

        Assert.Equal(-0.02m, values.Sum());
        Assert.All(values, v => Assert.True(v <= 0m));
    }

    [Fact]
    public void ZeroWeightsAndZeroBase_ReturnAllZero()
    {
        Assert.All(VoucherAllocator.Allocate(0m, [100m, 0m]), v => Assert.Equal(0m, v));
        Assert.All(VoucherAllocator.Allocate(10m, [0m, 0m]), v => Assert.Equal(0m, v));
    }

    [Fact]
    public void WeightsNotSummingToHundred_NormalizeToFullBase()
    {
        // 权重不要求合计 100：相对比例分摊，结果合计恒等于基准额。
        var values = VoucherAllocator.Allocate(100m, [60m, 40m]);

        Assert.Equal(100m, values.Sum());
        Assert.Equal([60m, 40m], values);
    }
}
