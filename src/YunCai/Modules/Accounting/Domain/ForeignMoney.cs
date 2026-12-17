using YunCai.Modules.AccountSets.Domain;

namespace YunCai.Modules.Accounting.Domain;

/// <summary>原币按分录或期初时点的汇率及折算方式换算，逐笔四舍五入到分。</summary>
public sealed record ForeignMoney(Guid CurrencyId, decimal ForeignAmount, decimal ExchangeRate, int ConvertType)
{
    public decimal ToLocal(Account account, IReadOnlyDictionary<Guid, Currency> currencies)
    {
        if (!account.IsForeignCurrencyAccounted || !account.Currencies.Any(c => c.CurrencyId == CurrencyId)
            || !currencies.TryGetValue(CurrencyId, out var currency) || currency.IsBase || currency.AccountSetId != account.AccountSetId)
            throw new InvalidOperationException($"科目 {account.Code} 未启用所选外币。");
        if (ExchangeRate <= 0 || ExchangeRate >= 1_000_000_000_000m || decimal.Round(ExchangeRate, 8) != ExchangeRate
            || ConvertType != (int)currency.ConvertType)
            throw new InvalidOperationException("汇率须为正数且最多八位小数，折算方式须与币别档案一致。");
        if (ForeignAmount == 0 || Math.Abs(ForeignAmount) >= 10_000_000_000_000_000m || decimal.Round(ForeignAmount, 2) != ForeignAmount)
            throw new InvalidOperationException("原币金额不能为零且最多两位小数。");
        var amount = decimal.Round(currency.ConvertType == CurrencyConvertType.Divide
            ? ForeignAmount / ExchangeRate : ForeignAmount * ExchangeRate, 2, MidpointRounding.AwayFromZero);
        if (Math.Abs(amount) >= 10_000_000_000_000_000m)
            throw new InvalidOperationException("折算金额超出范围。");
        return amount;
    }
}
