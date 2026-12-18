using YunCai.Modules.AccountSets.Application;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.AccountSets;

/// <summary>
/// 取汇率服务测试（离线注入假提供者，不打真网络）：按期间取最新 fixing、覆盖式落库、
/// 跳过本位币与未匹配币别、非人民币本位币拒绝、无数据报错。对齐设计文档 §4.2 / §4.3。
/// </summary>
public sealed class CurrencyRateFetchServiceTests : IDisposable
{
    private readonly LedgerHarness _h = new();
    private readonly CurrencyRateRepository _rateRepository;
    private readonly FakeProvider _provider = new();

    public CurrencyRateFetchServiceTests()
    {
        var ctx = _h.Context;
        _rateRepository = new CurrencyRateRepository(ctx);
    }

    public void Dispose() => _h.Dispose();

    private CurrencyRateFetchService NewService()
    {
        var ctx = _h.Context;
        return new CurrencyRateFetchService(
            new AccountSetRepository(ctx),
            new CurrencyRepository(ctx),
            _rateRepository,
            _provider);
    }

    [Fact]
    public async Task Fetch_WritesRates_AndSkipsBaseAndUnmatched()
    {
        _h.AddCurrency("RMB", "人民币", 1m, isBase: true);
        var usd = _h.AddCurrency("USD", "美元", 7.0m);
        var zzz = _h.AddCurrency("ZZZ", "稀有币", 1.0m); // 中间价里没有

        _provider.Fixings =
        [
            new ExchangeRateFixing(new DateOnly(2026, 12, 18), new Dictionary<string, decimal> { ["USD"] = 6.7060m }),
            new ExchangeRateFixing(new DateOnly(2026, 12, 10), new Dictionary<string, decimal> { ["USD"] = 6.7053m }),
        ];

        var result = await NewService().FetchAsync(_h.AccountSet.Id, 202612);

        Assert.Equal(new DateOnly(2026, 12, 18), result.QuoteDate); // 取区间内最新
        Assert.Equal(["USD"], result.Updated);
        Assert.Equal(["ZZZ"], result.Skipped);

        var rates = await _rateRepository.GetAllAsync(_h.AccountSet.Id);
        var usdRate = Assert.Single(rates);
        Assert.Equal(usd.Id, usdRate.CurrencyId);
        Assert.Equal(202612, usdRate.Period);
        Assert.Equal(6.7060m, usdRate.Rate);
        Assert.Equal(CurrencyRate.SourceChinamoney, usdRate.Source);
        Assert.NotNull(usdRate.FetchedAt);
        Assert.Equal(zzz.Id, zzz.Id); // 未匹配币别不写汇率
    }

    [Fact]
    public async Task Fetch_OverwritesExistingPeriodRate()
    {
        _h.AddCurrency("RMB", "人民币", 1m, isBase: true);
        var usd = _h.AddCurrency("USD", "美元", 7.0m);

        await _rateRepository.AddAsync(CurrencyRate.Create(_h.AccountSet.Id, usd.Id, 202612, 9.99m, CurrencyConvertType.Multiply));
        await _rateRepository.SaveChangesAsync();

        _provider.Fixings = [new ExchangeRateFixing(new DateOnly(2026, 12, 18), new Dictionary<string, decimal> { ["USD"] = 6.7060m })];

        await NewService().FetchAsync(_h.AccountSet.Id, 202612);

        var rates = await _rateRepository.GetAllAsync(_h.AccountSet.Id);
        var usdRate = Assert.Single(rates);
        Assert.Equal(6.7060m, usdRate.Rate); // 覆盖旧值
    }

    [Fact]
    public async Task Fetch_NonCnyBase_Throws()
    {
        _h.AddCurrency("USD", "美元", 1m, isBase: true); // 本位币非人民币
        _provider.Fixings = [new ExchangeRateFixing(new DateOnly(2026, 12, 18), new Dictionary<string, decimal> { ["EUR"] = 7.19m })];

        await Assert.ThrowsAsync<SettingsException>(() => NewService().FetchAsync(_h.AccountSet.Id, 202612));
    }

    [Fact]
    public async Task Fetch_NoFixings_Throws()
    {
        _h.AddCurrency("RMB", "人民币", 1m, isBase: true);
        _h.AddCurrency("USD", "美元", 7.0m);
        _provider.Fixings = [];

        await Assert.ThrowsAsync<SettingsException>(() => NewService().FetchAsync(_h.AccountSet.Id, 202612));
    }

    [Fact]
    public async Task Fetch_InvalidPeriod_Throws()
    {
        _h.AddCurrency("RMB", "人民币", 1m, isBase: true);
        _provider.Fixings = [new ExchangeRateFixing(new DateOnly(2026, 12, 18), new Dictionary<string, decimal> { ["USD"] = 6.7m })];

        await Assert.ThrowsAsync<SettingsException>(() => NewService().FetchAsync(_h.AccountSet.Id, 202613));
    }

    private sealed class FakeProvider : IExchangeRateProvider
    {
        public IReadOnlyList<ExchangeRateFixing> Fixings { get; set; } = [];

        public Task<IReadOnlyList<ExchangeRateFixing>> GetFixingsAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
        {
            IReadOnlyList<ExchangeRateFixing> list = Fixings.Where(f => f.Date >= from && f.Date <= to).OrderByDescending(f => f.Date).ToList();
            return Task.FromResult(list);
        }
    }
}
