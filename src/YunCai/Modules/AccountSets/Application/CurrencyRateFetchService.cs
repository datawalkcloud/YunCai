using YunCai.Modules.AccountSets.Domain;

namespace YunCai.Modules.AccountSets.Application
{
    /// <summary>取汇率结果摘要：实际取用的中间价日期、更新与未匹配的币别。</summary>
    public sealed class FetchRatesResult
    {
        /// <summary>会计期间（yyyyMM）。</summary>
        public int Period { get; init; }

        /// <summary>实际取用的中间价公布日（区间内最近一个有效交易日）。</summary>
        public DateOnly QuoteDate { get; init; }

        /// <summary>已写入汇率表的外币代码。</summary>
        public IReadOnlyList<string> Updated { get; init; } = [];

        /// <summary>账套里有、但中间价未覆盖（或本位币）而跳过的币别代码。</summary>
        public IReadOnlyList<string> Skipped { get; init; } = [];
    }

    /// <summary>
    /// 币别期间汇率取数服务：调用 <see cref="IExchangeRateProvider"/> 拉取央行中间价，
    /// 按「币别 × 期间」覆盖写入汇率表。第一版仅支持本位币为人民币的账套（设计文档 §6）。
    /// </summary>
    public sealed class CurrencyRateFetchService
    {
        private readonly IAccountSetRepository _accountSetRepository;
        private readonly ICurrencyRepository _currencyRepository;
        private readonly ICurrencyRateRepository _currencyRateRepository;
        private readonly IExchangeRateProvider _provider;

        public CurrencyRateFetchService(
            IAccountSetRepository accountSetRepository,
            ICurrencyRepository currencyRepository,
            ICurrencyRateRepository currencyRateRepository,
            IExchangeRateProvider provider)
        {
            _accountSetRepository = accountSetRepository;
            _currencyRepository = currencyRepository;
            _currencyRateRepository = currencyRateRepository;
            _provider = provider;
        }

        /// <summary>取指定期间的中间价并落库。</summary>
        public async Task<FetchRatesResult> FetchAsync(Guid accountSetId, int period, CancellationToken cancellationToken = default)
        {
            var accountSet = await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken)
                ?? throw new SettingsException("指定的账套不存在。");

            var baseCurrency = (await _currencyRepository.GetAllAsync(accountSetId, cancellationToken))
                .FirstOrDefault(c => c.IsBase);
            if (baseCurrency is null || !IsCnyBase(baseCurrency))
            {
                throw new SettingsException("当前取汇率仅支持本位币为人民币的账套，请先在币别档案设置人民币为本位币。");
            }

            var (from, to) = PeriodRange(period);
            var fixings = await _provider.GetFixingsAsync(from, to, cancellationToken);
            var latest = fixings.FirstOrDefault(f => f.Date <= to && f.CnyPerUnit.Count > 0)
                ?? throw new SettingsException($"{period / 100:D4}-{period % 100:D2} 期间暂无可用的人民币中间价数据。");

            var currencies = await _currencyRepository.GetAllAsync(accountSetId, cancellationToken);
            var updated = new List<string>();
            var skipped = new List<string>();
            var now = DateTimeOffset.UtcNow;

            foreach (var currency in currencies)
            {
                if (currency.IsBase)
                {
                    continue; // 本位币无需汇率。
                }

                if (!latest.CnyPerUnit.TryGetValue(currency.Code, out var rate) || rate <= 0m)
                {
                    skipped.Add(currency.Code);
                    continue;
                }

                var existing = await _currencyRateRepository.GetAsync(accountSetId, currency.Id, period, cancellationToken);
                if (existing is null)
                {
                    await _currencyRateRepository.AddAsync(
                        CurrencyRate.Create(accountSetId, currency.Id, period, rate, CurrencyConvertType.Multiply, CurrencyRate.SourceChinamoney, now),
                        cancellationToken);
                }
                else
                {
                    existing.Update(rate, CurrencyConvertType.Multiply, CurrencyRate.SourceChinamoney, now);
                }

                updated.Add(currency.Code);
            }

            await _currencyRateRepository.SaveChangesAsync(cancellationToken);
            return new FetchRatesResult { Period = period, QuoteDate = latest.Date, Updated = updated, Skipped = skipped };
        }

        private static bool IsCnyBase(Currency baseCurrency)
        {
            var code = baseCurrency.Code.Trim().ToUpperInvariant();
            return code is "CNY" or "RMB" || baseCurrency.Name.Contains("人民币");
        }

        private static (DateOnly From, DateOnly To) PeriodRange(int period)
        {
            try
            {
                var year = period / 100;
                var month = period % 100;
                var first = new DateOnly(year, month, 1);
                var last = first.AddMonths(1).AddDays(-1);
                return (first, last);
            }
            catch (ArgumentOutOfRangeException)
            {
                throw new SettingsException("会计期间须为合法的 yyyyMM。");
            }
        }
    }
}
