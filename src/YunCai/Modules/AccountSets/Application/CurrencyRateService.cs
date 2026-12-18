using YunCai.Modules.AccountSets.Domain;

namespace YunCai.Modules.AccountSets.Application
{
    /// <summary>
    /// 币别期间汇率应用服务：列表 / 按期间查询 / 覆盖式保存 / 删除 / 为凭证按期间取汇率。
    /// 汇率按「币别 × 期间」维护，凭证录入外币时取所属期间值，取不到回落币别档案的默认汇率。
    /// </summary>
    public sealed class CurrencyRateService
    {
        private readonly IAccountSetRepository _accountSetRepository;
        private readonly ICurrencyRepository _currencyRepository;
        private readonly ICurrencyRateRepository _currencyRateRepository;

        public CurrencyRateService(
            IAccountSetRepository accountSetRepository,
            ICurrencyRepository currencyRepository,
            ICurrencyRateRepository currencyRateRepository)
        {
            _accountSetRepository = accountSetRepository;
            _currencyRepository = currencyRepository;
            _currencyRateRepository = currencyRateRepository;
        }

        /// <summary>获取账套全部期间汇率（附币别代码 / 名称）。</summary>
        public async Task<IReadOnlyList<CurrencyRateDto>> ListAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            await EnsureAccountSetExistsAsync(accountSetId, cancellationToken);
            var currencies = (await _currencyRepository.GetAllAsync(accountSetId, cancellationToken))
                .ToDictionary(c => c.Id);
            var rates = await _currencyRateRepository.GetAllAsync(accountSetId, cancellationToken);
            return rates
                .Select(r => ToDto(r, currencies.GetValueOrDefault(r.CurrencyId)))
                .ToList();
        }

        /// <summary>
        /// 按「币别 + 期间」覆盖式保存汇率。币别须属于本账套；折算方式不传时取币别档案口径。
        /// </summary>
        public async Task<CurrencyRateDto> SaveAsync(Guid accountSetId, SaveCurrencyRateRequest request, CancellationToken cancellationToken = default)
        {
            await EnsureAccountSetExistsAsync(accountSetId, cancellationToken);
            var currency = await _currencyRepository.GetByIdAsync(accountSetId, request.CurrencyId, cancellationToken)
                ?? throw new SettingsException("指定的币别不存在或不属于本账套。");

            var convertType = request.ConvertType ?? currency.ConvertType;
            var rate = request.Rate;

            var existing = await _currencyRateRepository.GetAsync(accountSetId, currency.Id, request.Period, cancellationToken);
            if (existing is null)
            {
                CurrencyRate created;
                try
                {
                    created = CurrencyRate.Create(accountSetId, currency.Id, request.Period, rate, convertType, CurrencyRate.SourceManual);
                }
                catch (ArgumentException ex)
                {
                    throw new SettingsException(ex.Message);
                }

                await _currencyRateRepository.AddAsync(created, cancellationToken);
                await _currencyRateRepository.SaveChangesAsync(cancellationToken);
                return ToDto(created, currency);
            }

            try
            {
                existing.Update(rate, convertType, CurrencyRate.SourceManual, null);
            }
            catch (ArgumentException ex)
            {
                throw new SettingsException(ex.Message);
            }

            await _currencyRateRepository.SaveChangesAsync(cancellationToken);
            return ToDto(existing, currency);
        }

        /// <summary>删除期间汇率记录；不存在时返回 false。</summary>
        public async Task<bool> DeleteAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            var target = await _currencyRateRepository.GetByIdAsync(accountSetId, id, cancellationToken);
            if (target is null)
            {
                return false;
            }

            _currencyRateRepository.Remove(target);
            await _currencyRateRepository.SaveChangesAsync(cancellationToken);
            return true;
        }

        /// <summary>
        /// 为凭证按期间取汇率：命中期间汇率表则返回其值，否则回落币别档案默认汇率。
        /// 币别不属于本账套时返回 null（调用方按「本币」处理）。
        /// </summary>
        public async Task<(decimal Rate, CurrencyConvertType ConvertType)?> ResolveAsync(Guid accountSetId, Guid currencyId, int period, CancellationToken cancellationToken = default)
        {
            var currency = await _currencyRepository.GetByIdAsync(accountSetId, currencyId, cancellationToken);
            if (currency is null)
            {
                return null;
            }

            var rate = await _currencyRateRepository.GetAsync(accountSetId, currencyId, period, cancellationToken);
            return rate is null
                ? (currency.Rate, currency.ConvertType)
                : (rate.Rate, rate.ConvertType);
        }

        private static CurrencyRateDto ToDto(CurrencyRate rate, Currency? currency) => new()
        {
            Id = rate.Id,
            CurrencyId = rate.CurrencyId,
            CurrencyCode = currency?.Code ?? string.Empty,
            CurrencyName = currency?.Name ?? string.Empty,
            Period = rate.Period,
            Rate = rate.Rate,
            ConvertType = rate.ConvertType,
            Source = rate.Source,
            FetchedAt = rate.FetchedAt,
        };

        private async Task EnsureAccountSetExistsAsync(Guid accountSetId, CancellationToken cancellationToken)
        {
            if (accountSetId == Guid.Empty || await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken) is null)
            {
                throw new SettingsException("指定的账套不存在。");
            }
        }
    }
}
