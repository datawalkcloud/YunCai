using YunCai.Modules.Assist.Domain;

namespace YunCai.Modules.Ledgers.Application
{
    /// <summary>
    /// 余额聚合主键：科目，或「科目 × 某类别下的单个档案」。
    /// 科目余额表用 <c>(accountId, null, null)</c>，核算项目三表用 <c>(accountId, type, itemId)</c>，
    /// 两级共用同一个累加器，因此「核算项目余额表按科目合计 == 科目余额表该科目」恒成立（前提：该维度必录）。
    /// </summary>
    public readonly record struct BalanceKey(Guid AccountId, AssistType? AssistType, Guid? AssistItemId);

    /// <summary>
    /// 组合表（主 × 次两个辅助核算维度）的聚合主键。
    /// <see cref="BalanceKey"/> 只登记单维度档案，给不出「客户 × 项目」这类组合的期初，故单列一个键。
    /// </summary>
    public readonly record struct AssistPairKey(Guid AccountId, Guid PrimaryItemId, Guid SecondaryItemId);

    /// <summary>按币种口径聚合的主键：科目 × 币别。科目余额表选具体外币时用。</summary>
    public readonly record struct CurrencyBalanceKey(Guid AccountId, Guid CurrencyId);

    /// <summary>某「科目 × 币别」的原币净额与本位币净额（均为借 - 贷视角）。</summary>
    public readonly record struct ForeignNet(decimal Foreign, decimal Local);

    /// <summary>
    /// 某科目在指定币别口径下的余额：期初（原币净额 / 本位币净额）与本期发生（原币借/贷、本位币借/贷）。
    /// 期末净额 = 期初 + 本期借 - 本期贷；只在输出层按正负拆回借/贷两栏。
    /// </summary>
    public readonly record struct CurrencyBalance(
        decimal OpeningForeignNet,
        decimal OpeningLocalNet,
        decimal PeriodForeignDebit,
        decimal PeriodForeignCredit,
        decimal PeriodLocalDebit,
        decimal PeriodLocalCredit)
    {
        /// <summary>期末原币净额（借 - 贷）。</summary>
        public decimal EndingForeignNet => OpeningForeignNet + PeriodForeignDebit - PeriodForeignCredit;

        /// <summary>期末本位币净额（借 - 贷）。</summary>
        public decimal EndingLocalNet => OpeningLocalNet + PeriodLocalDebit - PeriodLocalCredit;
    }

    /// <summary>
    /// 一个聚合键在选定期间内的余额三要素。内部一律使用「净额 = 借 - 贷」口径，
    /// 只在输出层（DTO）按正负拆回借/贷两栏。
    /// </summary>
    public readonly record struct BalanceAmounts(decimal OpeningNet, decimal PeriodDebit, decimal PeriodCredit)
    {
        /// <summary>期末净额（借 - 贷）。</summary>
        public decimal EndingNet => OpeningNet + PeriodDebit - PeriodCredit;

        /// <summary>本期净额（借 - 贷）。</summary>
        public decimal PeriodNet => PeriodDebit - PeriodCredit;

        /// <summary>是否整期间无发生额且期初期末皆零（用于「无发生额且余额为 0 不显示」）。</summary>
        public bool IsEmpty => OpeningNet == 0m && PeriodDebit == 0m && PeriodCredit == 0m;

        /// <summary>把净额按正负拆入借/贷方：非负记借方，负数取绝对值记贷方。</summary>
        public static (decimal Debit, decimal Credit) SplitBySign(decimal net)
            => net >= 0m ? (net, 0m) : (0m, -net);
    }

    /// <summary>
    /// 一次聚合的产物：科目级与科目×档案级两级余额。
    /// 阶段二的物化表 <c>account_period_balances</c> 主键即 <see cref="BalanceKey"/>，列即本结构的三个字段。
    /// </summary>
    public sealed class LedgerBalances
    {
        /// <summary>科目级余额（键为 <c>(accountId, null, null)</c>）。</summary>
        public required IReadOnlyDictionary<Guid, BalanceAmounts> ByAccount { get; init; }

        /// <summary>科目 × 档案级余额。</summary>
        public required IReadOnlyDictionary<BalanceKey, BalanceAmounts> ByAccountAssist { get; init; }

        /// <summary>科目级本期发生数量（借方分录数量为正、贷方分录数量为负，仅数量核算分录有值）。</summary>
        public IReadOnlyDictionary<Guid, BalanceQty> ByAccountQty { get; init; } = new Dictionary<Guid, BalanceQty>();

        /// <summary>科目 × 档案级本期发生数量（收入=借方分录数量、发出=贷方分录数量），供核算项目数量金额式。</summary>
        public IReadOnlyDictionary<BalanceKey, BalanceQty> ByAccountAssistQty { get; init; } = new Dictionary<BalanceKey, BalanceQty>();
    }

    /// <summary>一个科目在选定期间内的本期发生数量（收入=借方数量、发出=贷方数量，均取分录登记的正值）。</summary>
    public readonly record struct BalanceQty(decimal PeriodIn, decimal PeriodOut)
    {
        /// <summary>本期净数量（收入 - 发出）。</summary>
        public decimal Net => PeriodIn - PeriodOut;
    }
}
