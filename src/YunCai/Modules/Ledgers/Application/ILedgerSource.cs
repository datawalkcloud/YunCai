using YunCai.Modules.Assist.Domain;

namespace YunCai.Modules.Ledgers.Application
{
    /// <summary>
    /// 账簿取数端口。以投影查询直出扁平事实与期初聚合，不物化 <see cref="Domain.Vouchers.Voucher"/> 聚合根。
    /// <para>
    /// 口径约定（设计文档 §0.1）：三个取数方法一律只统计**已过账**凭证。
    /// 账簿是法定账册，反过账退回的草稿不得入账；因此各账页与既有报表的取数范围以此为准。
    /// </para>
    /// </summary>
    public interface ILedgerSource
    {
        /// <summary>获取账套内辅助核算类别的显示名称，包含改名及自定义类别。</summary>
        Task<string?> GetAssistCategoryNameAsync(Guid accountSetId, AssistType type, CancellationToken cancellationToken = default);

        /// <summary>取指定日期区间（含端点）内的已过账分录事实，凭证头信息已展平。</summary>
        Task<IReadOnlyList<LedgerFact>> GetFactsAsync(Guid accountSetId, DateOnly startDate, DateOnly endDate, CancellationToken cancellationToken = default);

        /// <summary>起始日之前的已过账分录按科目累计净额（借 - 贷），由数据库端聚合。</summary>
        Task<IReadOnlyDictionary<Guid, decimal>> GetOpeningNetByAccountAsync(Guid accountSetId, DateOnly beforeDate, CancellationToken cancellationToken = default);

        /// <summary>
        /// 起始日之前的已过账分录按「科目 × 币别」累计净额，供科目余额表按币种口径的期初。
        /// 值含两笔：原币净额（借方分录为正、贷方分录为负）与本位币净额（借 - 贷），仅外币核算分录（币别非空）有键。
        /// </summary>
        Task<IReadOnlyDictionary<CurrencyBalanceKey, ForeignNet>> GetOpeningNetByAccountCurrencyAsync(Guid accountSetId, DateOnly beforeDate, CancellationToken cancellationToken = default);

        /// <summary>
        /// 科目启用期初的外币金额（<c>account_currencies</c>），按科目余额方向换算为「借 - 贷」净额，
        /// 本位币按登记汇率与折算方式折算。键为「明细科目 × 币别」，仅外币期初非零的科目有值。
        /// </summary>
        Task<IReadOnlyDictionary<CurrencyBalanceKey, ForeignNet>> GetEnabledForeignOpeningAsync(Guid accountSetId, CancellationToken cancellationToken = default);

        /// <summary>起始日之前的已过账分录按科目累计净数量（借方分录为正、贷方分录为负），供数量金额式账页期初数量。</summary>
        Task<IReadOnlyDictionary<Guid, decimal>> GetOpeningNetQtyByAccountAsync(Guid accountSetId, DateOnly beforeDate, CancellationToken cancellationToken = default);

        /// <summary>起始日之前的已过账分录按「科目 × 辅助核算档案」累计净额（借 - 贷），由数据库端聚合。</summary>
        Task<IReadOnlyDictionary<BalanceKey, decimal>> GetOpeningNetByAssistAsync(Guid accountSetId, DateOnly beforeDate, CancellationToken cancellationToken = default);

        /// <summary>起始日之前的已过账分录按「科目 × 辅助核算档案」累计净数量（借方分录数量为正、贷方为负），供核算项目数量金额式期初。</summary>
        Task<IReadOnlyDictionary<BalanceKey, decimal>> GetOpeningNetQtyByAssistAsync(Guid accountSetId, DateOnly beforeDate, CancellationToken cancellationToken = default);

        /// <summary>
        /// 起始日之前的已过账分录按「科目 × 主档案 × 次档案」累计净额（借 - 贷），由数据库端聚合。
        /// 核算项目组合表的期初专用：<see cref="GetOpeningNetByAssistAsync"/> 的键只有单维度档案，交叉不出组合期初。
        /// </summary>
        Task<IReadOnlyDictionary<AssistPairKey, decimal>> GetOpeningNetByAssistPairAsync(
            Guid accountSetId, AssistType primaryType, AssistType secondaryType, DateOnly beforeDate, CancellationToken cancellationToken = default);

        /// <summary>起始日之前的已过账分录按「科目 × 主档案 × 次档案」累计净数量（借方正、贷方负），供组合表数量金额式期初。</summary>
        Task<IReadOnlyDictionary<AssistPairKey, decimal>> GetOpeningNetQtyByAssistPairAsync(
            Guid accountSetId, AssistType primaryType, AssistType secondaryType, DateOnly beforeDate, CancellationToken cancellationToken = default);

        /// <summary>
        /// 「启用期初」辅助明细行中，科目下组合键与正规化后的 <paramref name="comboKey"/> 完全匹配的行合计，
        /// 按科目余额方向换算为「借 - 贷」净额（借方向为正、贷方向为负）。
        /// </summary>
        Task<decimal?> GetVoucherAssistEnabledOpeningNetAsync(Guid accountSetId, Guid accountId, string comboKey, CancellationToken cancellationToken = default);

        /// <summary>
        /// 截至 endDate 所在自然月末的已过账分录中，科目下辅助档案组合与 <paramref name="comboRefs"/>
        /// 完全一致（组合内各档案均在、且分录未多挂其他档案）的本位币累计净额（借 - 贷），由数据库端聚合。
        /// </summary>
        Task<decimal> GetVoucherAssistPostedNetAsync(
            Guid accountSetId, Guid accountId, IReadOnlyList<AssistRef> comboRefs, DateOnly endDate, CancellationToken cancellationToken = default);

        /// <summary>指定区间内未过账（草稿）的凭证张数，供账页页头提示。</summary>
        Task<int> CountUnpostedAsync(Guid accountSetId, DateOnly startDate, DateOnly endDate, CancellationToken cancellationToken = default);

        /// <summary>账套内凭证的最早/最晚日期（无凭证时两项均为 null），用于缺省查询区间。</summary>
        Task<(DateOnly? First, DateOnly? Last)> GetVoucherDateBoundsAsync(Guid accountSetId, CancellationToken cancellationToken = default);
    }
}
