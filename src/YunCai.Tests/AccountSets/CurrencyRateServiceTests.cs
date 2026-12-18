using YunCai.Modules.AccountSets.Application;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.AccountSets;

/// <summary>
/// 币别期间汇率 <see cref="CurrencyRateService"/> 测试：覆盖「币别 × 期间」建/改/删、按期间取数与回落币别档案默认、
/// 入参校验（汇率正数、期间合法、币别归属）与账套隔离。对齐设计文档 §4.1 / §4.3。
/// </summary>
public sealed class CurrencyRateServiceTests : IDisposable
{
    private readonly LedgerHarness _h = new();
    private readonly CurrencyRateService _service;

    public CurrencyRateServiceTests()
    {
        var ctx = _h.Context;
        _service = new CurrencyRateService(
            new AccountSetRepository(ctx),
            new CurrencyRepository(ctx),
            new CurrencyRateRepository(ctx));
    }

    public void Dispose() => _h.Dispose();

    private SaveCurrencyRateRequest Req(Guid currencyId, int period, decimal rate, CurrencyConvertType? convertType = null)
        => new() { CurrencyId = currencyId, Period = period, Rate = rate, ConvertType = convertType };

    [Fact]
    public async Task Save_CreatesRate_AndListJoinsCurrencyCode()
    {
        var usd = _h.AddCurrency("USD", "美元", 7.1m);

        var dto = await _service.SaveAsync(_h.AccountSet.Id, Req(usd.Id, 202601, 7.12345678m));

        Assert.Equal(usd.Id, dto.CurrencyId);
        Assert.Equal("USD", dto.CurrencyCode);
        Assert.Equal("美元", dto.CurrencyName);
        Assert.Equal(202601, dto.Period);
        Assert.Equal(7.12345678m, dto.Rate);
        Assert.Equal(CurrencyRate.SourceManual, dto.Source);
        Assert.Null(dto.FetchedAt);

        var list = await _service.ListAsync(_h.AccountSet.Id);
        Assert.Single(list);
        Assert.Equal(dto.Id, list[0].Id);
    }

    [Fact]
    public async Task Save_SameCurrencyAndPeriod_UpdatesInPlace()
    {
        var usd = _h.AddCurrency("USD", "美元", 7.1m);

        await _service.SaveAsync(_h.AccountSet.Id, Req(usd.Id, 202601, 7.10m));
        var second = await _service.SaveAsync(_h.AccountSet.Id, Req(usd.Id, 202601, 7.20m));

        var list = await _service.ListAsync(_h.AccountSet.Id);
        Assert.Single(list);
        Assert.Equal(second.Id, list[0].Id);
        Assert.Equal(7.20m, list[0].Rate);
    }

    [Fact]
    public async Task Save_DifferentPeriods_KeptSeparate()
    {
        var usd = _h.AddCurrency("USD", "美元", 7.1m);

        await _service.SaveAsync(_h.AccountSet.Id, Req(usd.Id, 202601, 7.10m));
        await _service.SaveAsync(_h.AccountSet.Id, Req(usd.Id, 202602, 7.30m));

        var list = await _service.ListAsync(_h.AccountSet.Id);
        Assert.Equal(2, list.Count);
        Assert.Equal(202602, list[0].Period); // 期间倒序
    }

    [Fact]
    public async Task Save_NonPositiveRate_Throws()
    {
        var usd = _h.AddCurrency("USD", "美元", 7.1m);
        await Assert.ThrowsAsync<SettingsException>(() => _service.SaveAsync(_h.AccountSet.Id, Req(usd.Id, 202601, 0m)));
        await Assert.ThrowsAsync<SettingsException>(() => _service.SaveAsync(_h.AccountSet.Id, Req(usd.Id, 202601, -1m)));
    }

    [Fact]
    public async Task Save_InvalidPeriod_Throws()
    {
        var usd = _h.AddCurrency("USD", "美元", 7.1m);
        await Assert.ThrowsAsync<SettingsException>(() => _service.SaveAsync(_h.AccountSet.Id, Req(usd.Id, 202613, 7.1m))); // 月份越界
        await Assert.ThrowsAsync<SettingsException>(() => _service.SaveAsync(_h.AccountSet.Id, Req(usd.Id, 202600, 7.1m))); // 月份为 0
    }

    [Fact]
    public async Task Save_CurrencyNotInAccountSet_Throws()
    {
        var otherSet = _h.AddExtraAccountSet("别的账套");
        var foreignCurrency = Currency.Create(otherSet.Id, "USD", "美元", 7.1m, CurrencyConvertType.Multiply, false);
        _h.Context.Currencies.Add(foreignCurrency);
        await _h.Context.SaveChangesAsync();

        await Assert.ThrowsAsync<SettingsException>(() => _service.SaveAsync(_h.AccountSet.Id, Req(foreignCurrency.Id, 202601, 7.1m)));
    }

    [Fact]
    public async Task Resolve_HitsPeriodRate()
    {
        var usd = _h.AddCurrency("USD", "美元", 7.1m);
        await _service.SaveAsync(_h.AccountSet.Id, Req(usd.Id, 202601, 7.15m));

        var resolved = await _service.ResolveAsync(_h.AccountSet.Id, usd.Id, 202601);

        Assert.NotNull(resolved);
        Assert.Equal(7.15m, resolved!.Value.Rate);
    }

    [Fact]
    public async Task Resolve_FallsBackToCurrencyDefault_WhenNoPeriodRate()
    {
        var usd = _h.AddCurrency("USD", "美元", 7.1m, convertType: CurrencyConvertType.Divide);

        var resolved = await _service.ResolveAsync(_h.AccountSet.Id, usd.Id, 202605);

        Assert.NotNull(resolved);
        Assert.Equal(7.1m, resolved!.Value.Rate);
        Assert.Equal(CurrencyConvertType.Divide, resolved.Value.ConvertType);
    }

    [Fact]
    public async Task Resolve_ReturnsNull_WhenCurrencyNotInSet()
    {
        Assert.Null(await _service.ResolveAsync(_h.AccountSet.Id, Guid.NewGuid(), 202601));
    }

    [Fact]
    public async Task Delete_RemovesRecord()
    {
        var usd = _h.AddCurrency("USD", "美元", 7.1m);
        var dto = await _service.SaveAsync(_h.AccountSet.Id, Req(usd.Id, 202601, 7.1m));

        Assert.True(await _service.DeleteAsync(_h.AccountSet.Id, dto.Id));
        Assert.Empty(await _service.ListAsync(_h.AccountSet.Id));
        Assert.False(await _service.DeleteAsync(_h.AccountSet.Id, dto.Id)); // 再删返回 false
    }

    [Fact]
    public async Task List_IsScopedToAccountSet()
    {
        var usd = _h.AddCurrency("USD", "美元", 7.1m);
        await _service.SaveAsync(_h.AccountSet.Id, Req(usd.Id, 202601, 7.1m));

        var otherSet = _h.AddExtraAccountSet("隔离账套");
        Assert.Empty(await _service.ListAsync(otherSet.Id));
    }
}
