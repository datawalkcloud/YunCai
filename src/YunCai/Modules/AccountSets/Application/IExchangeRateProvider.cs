namespace YunCai.Modules.AccountSets.Application
{
    /// <summary>
    /// 某一 fixing 日的汇率快照：键为外币 ISO 三字码（如 USD / JPY），值为「1 外币 = ? 人民币」的归一汇率。
    /// 解析层已把直接标价（USD/CNY）、百单位（100JPY/CNY）与间接标价（CNY/XXX，取倒数）统一成该口径。
    /// </summary>
    /// <param name="Date">该组数据对应的中间价公布日。</param>
    /// <param name="CnyPerUnit">外币三字码 → 1 外币折合人民币。</param>
    public sealed record ExchangeRateFixing(DateOnly Date, IReadOnlyDictionary<string, decimal> CnyPerUnit);

    /// <summary>
    /// 外部汇率提供者：按日期区间返回中间价 fixing 序列（按日期倒序）。
    /// 生产实现走中国外汇交易中心；测试可注入离线样本，避免打真网络。
    /// </summary>
    public interface IExchangeRateProvider
    {
        /// <summary>获取 [from, to] 区间内的中间价 fixing，按日期倒序；无数据返回空集合。</summary>
        Task<IReadOnlyList<ExchangeRateFixing>> GetFixingsAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default);
    }
}
