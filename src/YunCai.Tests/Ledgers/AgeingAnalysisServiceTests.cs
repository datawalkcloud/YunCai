using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Assist.Domain;
using YunCai.Modules.Ledgers.Application;
using YunCai.Modules.Vouchers.Domain;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Ledgers;

/// <summary>
/// 账龄分析档位口径测试：档位文案与主流代账软件一致（「30天以内」「30-60天」…「1080天以上」），
/// 档位上限天数可由查询条件指定，余额按「截至期末的天数」归档；档位非法直接拒绝，
/// 不能静默退回默认档——用户会以为自定义档位生效了。
/// </summary>
public sealed class AgeingAnalysisServiceTests : IDisposable
{
    private readonly LedgerHarness _h = new();
    private readonly AgeingAnalysisService _service;
    private readonly Account _cash;
    private readonly Account _ar;
    private readonly AssistItem _custA;

    public AgeingAnalysisServiceTests()
    {
        _service = new AgeingAnalysisService(_h.NewFactory());
        _cash = _h.AddAccount("1001", "库存现金", AccountCategory.Asset, BalanceDirection.Debit);
        _ar = _h.AddAccount("1122", "应收账款", AccountCategory.Asset, BalanceDirection.Debit);
        _custA = _h.AddAssistItem(AssistType.Customer, "0001", "甲公司");
    }

    public void Dispose() => _h.Dispose();

    /// <summary>三笔挂同一客户档案的应收：相隔 0 / 46 / 183 天，正好落在不同档位。</summary>
    private void SeedEntries()
    {
        _h.AddVoucher(new DateOnly(2026, 10, 31), VoucherStatus.Posted,
            _h.Entry("十月货款", _ar.Id, 100m, 0m, _h.Ref(AssistType.Customer, _custA)),
            _h.Entry("十月货款", _cash.Id, 0m, 100m));
        _h.AddVoucher(new DateOnly(2026, 9, 15), VoucherStatus.Posted,
            _h.Entry("九月货款", _ar.Id, 200m, 0m, _h.Ref(AssistType.Customer, _custA)),
            _h.Entry("九月货款", _cash.Id, 0m, 200m));
        _h.AddVoucher(new DateOnly(2026, 5, 1), VoucherStatus.Posted,
            _h.Entry("五月货款", _ar.Id, 300m, 0m, _h.Ref(AssistType.Customer, _custA)),
            _h.Entry("五月货款", _cash.Id, 0m, 300m));
    }

    private Task<AgeingAnalysisDto> GetAsync(int[]? days) => _service.GetAsync(
        _h.AccountSet.Id,
        new LedgerQueryOptions
        {
            StartDate = new DateOnly(2026, 5, 1),
            EndDate = new DateOnly(2026, 10, 31),
            AssistType = AssistType.Customer,
            AgeingDays = days,
        });

    [Fact]
    public async Task GetAsync_NoDaysGiven_UsesDefaultBucketsWithLegacyLabels()
    {
        SeedEntries();

        var dto = await GetAsync(null);

        Assert.Equal(
            ["30天以内", "30-60天", "60-90天", "90-180天", "180-360天", "360-1080天", "1080天以上"],
            dto.BucketLabels.ToArray());

        var item = Assert.Single(dto.Accounts.SelectMany(a => a.Items));
        Assert.Equal([100m, 200m, 0m, 0m, 300m, 0m, 0m], item.Buckets.Select(b => b.Amount).ToArray());
        // 比例按该档案未核销总额（600）分摊，不是按档
        Assert.Equal(0.1667m, item.Buckets[0].Ratio);
        Assert.Equal(600m, dto.Total);
    }

    [Fact]
    public async Task GetAsync_CustomDays_RedistributesAcrossGivenBuckets()
    {
        SeedEntries();

        var dto = await GetAsync([10, 20]);

        Assert.Equal(["10天以内", "10-20天", "20天以上"], dto.BucketLabels.ToArray());
        var item = Assert.Single(dto.Accounts.SelectMany(a => a.Items));
        // 46 天与 183 天都超过 20 天，一并落到「20天以上」
        Assert.Equal([100m, 0m, 500m], item.Buckets.Select(b => b.Amount).ToArray());
    }

    [Fact]
    public async Task GetAsync_DaysNotAscending_Rejected()
    {
        SeedEntries();

        var error = await Assert.ThrowsAsync<LedgerException>(() => GetAsync([60, 30]));
        Assert.Equal("账龄档位需要是递增的正整数天数，最多 12 档。", error.Message);
    }

    [Fact]
    public async Task GetAsync_QueryRejectsNonNumericDays()
    {
        var error = Assert.Throws<LedgerException>(() => LedgerPageQuery.ParseAgeingDays("30,abc"));
        Assert.Equal("账龄档位「abc」不是整数天数。", error.Message);
        Assert.Null(LedgerPageQuery.ParseAgeingDays(""));
    }
}
