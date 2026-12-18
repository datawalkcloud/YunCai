using YunCai.Modules.AccountSets.Domain;

namespace YunCai.Modules.AccountSets.Application
{
    /// <summary>币别期间汇率 DTO（列表 / 详情）。</summary>
    public sealed class CurrencyRateDto
    {
        public Guid Id { get; init; }

        public Guid CurrencyId { get; init; }

        /// <summary>币别代码（如 USD），便于前端展示。</summary>
        public string CurrencyCode { get; init; } = null!;

        /// <summary>币别名称（如 美元）。</summary>
        public string CurrencyName { get; init; } = null!;

        /// <summary>会计期间（yyyyMM）。</summary>
        public int Period { get; init; }

        /// <summary>记账汇率。</summary>
        public decimal Rate { get; init; }

        /// <summary>折算方式：1 = 原币*汇率=本位币，2 = 原币/汇率=本位币。</summary>
        public CurrencyConvertType ConvertType { get; init; }

        /// <summary>来源标记：manual / chinamoney。</summary>
        public string Source { get; init; } = null!;

        /// <summary>自动取数时间；手工维护为 null。</summary>
        public DateTimeOffset? FetchedAt { get; init; }
    }

    /// <summary>新建 / 修改期间汇率请求（按「币别 + 期间」定位，存在即覆盖）。</summary>
    public sealed class SaveCurrencyRateRequest
    {
        public Guid CurrencyId { get; init; }

        /// <summary>会计期间（yyyyMM）。</summary>
        public int Period { get; init; }

        public decimal Rate { get; init; }

        /// <summary>折算方式；不传按币别档案的折算方式。</summary>
        public CurrencyConvertType? ConvertType { get; init; }
    }
}
