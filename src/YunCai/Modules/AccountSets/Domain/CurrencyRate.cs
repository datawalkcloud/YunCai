namespace YunCai.Modules.AccountSets.Domain
{
    /// <summary>
    /// 币别期间汇率：账套内「某币别 × 某会计期间」的记账汇率，采用按会计期间维护的浮动汇率范式。
    /// 汇率方向统一为「1 外币 = ? 本位币」（除币别档案折算方式为「除」外）。凭证录入外币时按所属期间取用。
    /// </summary>
    public class CurrencyRate
    {
        /// <summary>汇率来源：手工维护。</summary>
        public const string SourceManual = "manual";

        /// <summary>汇率来源：中国外汇交易中心中间价自动取数。</summary>
        public const string SourceChinamoney = "chinamoney";

        /// <summary>来源标记最大长度。</summary>
        public const int MaxSourceLength = 20;

        private CurrencyRate()
        {
        }

        private CurrencyRate(Guid id, Guid accountSetId, Guid currencyId, int period, decimal rate, CurrencyConvertType convertType, string source, DateTimeOffset? fetchedAt)
        {
            Id = id;
            AccountSetId = accountSetId;
            CurrencyId = currencyId;
            Period = period;
            Rate = rate;
            ConvertType = convertType;
            Source = source;
            FetchedAt = fetchedAt;
        }

        /// <summary>汇率记录标识。</summary>
        public Guid Id { get; private set; }

        /// <summary>所属账套标识。</summary>
        public Guid AccountSetId { get; private set; }

        /// <summary>关联币别标识。</summary>
        public Guid CurrencyId { get; private set; }

        /// <summary>会计期间（yyyyMM 整数），与账套启用 / 结账期间口径一致。</summary>
        public int Period { get; private set; }

        /// <summary>该期间该币别的记账汇率。</summary>
        public decimal Rate { get; private set; }

        /// <summary>折算方式快照（乘 / 除汇率），与币别档案保持一致。</summary>
        public CurrencyConvertType ConvertType { get; private set; } = CurrencyConvertType.Multiply;

        /// <summary>来源标记：manual / chinamoney。</summary>
        public string Source { get; private set; } = SourceManual;

        /// <summary>自动取数时间；手工维护为 null。</summary>
        public DateTimeOffset? FetchedAt { get; private set; }

        /// <summary>新建期间汇率记录。</summary>
        public static CurrencyRate Create(Guid accountSetId, Guid currencyId, int period, decimal rate, CurrencyConvertType convertType, string source = SourceManual, DateTimeOffset? fetchedAt = null)
        {
            GuardPeriod(period);
            GuardRate(rate);

            return new CurrencyRate(
                Guid.NewGuid(),
                accountSetId,
                currencyId,
                period,
                rate,
                NormalizeConvertType(convertType),
                NormalizeSource(source),
                fetchedAt);
        }

        /// <summary>更新汇率取值（同一期间记录就地覆盖）。</summary>
        public void Update(decimal rate, CurrencyConvertType convertType, string source, DateTimeOffset? fetchedAt)
        {
            GuardRate(rate);
            Rate = rate;
            ConvertType = NormalizeConvertType(convertType);
            Source = NormalizeSource(source);
            FetchedAt = fetchedAt;
        }

        private static void GuardRate(decimal rate)
        {
            if (rate <= 0m)
            {
                throw new ArgumentException("汇率必须大于零。");
            }
        }

        private static void GuardPeriod(int period)
        {
            var year = period / 100;
            var month = period % 100;
            if (year < 1900 || year > 9999 || month < 1 || month > 12)
            {
                throw new ArgumentException("会计期间须为合法的 yyyyMM。");
            }
        }

        private static CurrencyConvertType NormalizeConvertType(CurrencyConvertType convertType)
            => convertType == CurrencyConvertType.Divide ? CurrencyConvertType.Divide : CurrencyConvertType.Multiply;

        private static string NormalizeSource(string source)
        {
            if (string.IsNullOrWhiteSpace(source))
            {
                return SourceManual;
            }

            var trimmed = source.Trim().ToLowerInvariant();
            return trimmed.Length > MaxSourceLength ? trimmed[..MaxSourceLength] : trimmed;
        }
    }
}
