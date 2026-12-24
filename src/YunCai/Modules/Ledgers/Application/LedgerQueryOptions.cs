using YunCai.Modules.Assist.Domain;

namespace YunCai.Modules.Ledgers.Application
{
    /// <summary>币别口径。一期只有本位币，其余两值为外币核算批次预留（传非 Base 时按 Base 处理并在 DTO 标注）。</summary>
    public enum LedgerCurrencyScope
    {
        /// <summary>综合本位币。</summary>
        Base = 0,

        /// <summary>所有币别。</summary>
        All = 1,

        /// <summary>仅人民币。</summary>
        Rmb = 2,
    }

    /// <summary>账簿排序依据。</summary>
    public enum LedgerSortBy
    {
        /// <summary>按凭证字号（凭证字 → 凭证号 → 日期 → 行号）。</summary>
        VoucherNumber = 0,

        /// <summary>按凭证日期（日期 → 凭证字 → 凭证号 → 行号）。</summary>
        VoucherDate = 1,
    }

    /// <summary>
    /// 账簿查询条件。九张账页共用同一个条件模型，缺省值即「不做额外裁剪」，
    /// 与那张统一的「查询条件」面板一一对应。
    /// </summary>
    public sealed record LedgerQueryOptions
    {
        /// <summary>起始日期；装载时会归一到所在月首日。</summary>
        public DateOnly? StartDate { get; init; }

        /// <summary>截止日期；装载时会归一到所在月末日。</summary>
        public DateOnly? EndDate { get; init; }

        /// <summary>
        /// 科目条件，支持逗号与区间串（如「1001,1122,1501-1503」）；为空表示全部科目。
        /// 命中语义为前缀匹配：选中 1122 即带出 112201 等下级。
        /// </summary>
        public string? AccountFrom { get; init; }

        /// <summary>科目区间终点（与 <see cref="AccountFrom"/> 组合成显式起止时使用）。</summary>
        public string? AccountTo { get; init; }

        /// <summary>科目级次上限；为空表示不限。</summary>
        public int? MaxLevel { get; init; }

        /// <summary>科目级次下限；为空表示不限制。与 <see cref="MaxLevel"/> 共同构成「科目级别」区间。</summary>
        public int? MinLevel { get; init; }

        /// <summary>币别口径。</summary>
        public LedgerCurrencyScope Currency { get; init; } = LedgerCurrencyScope.Base;

        /// <summary>
        /// 指定币种标识（科目余额表「按币种查看」）：非空时账簿只统计该币别的分录，
        /// 期初取该币别启用期初 + 起始日前该币别已过账分录，本位币列为该币别折算额。
        /// 为空即综合本位币口径（全部币种折算合计，无原币列）。
        /// </summary>
        public Guid? CurrencyId { get; init; }

        /// <summary>
        /// 仅人民币（本位币）口径：为真时装载会额外带出「全部外币」的期初（供综合本位币扣减），
        /// 账簿只取未挂外币（CurrencyId 为空）的分录，输出单栏借/贷、无原币列。
        /// 科目余额表选中本位币（人民币）时使用，与 <see cref="CurrencyId"/> 互斥（后者置空）。
        /// </summary>
        public bool RmbOnly { get; init; }

        /// <summary>摘要关键字（包含匹配）。</summary>
        public string? SummaryKeyword { get; init; }

        /// <summary>排序依据。</summary>
        public LedgerSortBy SortBy { get; init; } = LedgerSortBy.VoucherNumber;

        /// <summary>是否显示辅助核算列。</summary>
        public bool ShowAssist { get; init; }

        /// <summary>是否只显示最明细科目。</summary>
        public bool ShowOnlyLeaf { get; init; } = true;

        /// <summary>是否显示对方科目列。</summary>
        public bool ShowCounterAccount { get; init; }

        /// <summary>余额为 0 的科目不显示。</summary>
        public bool HideZeroBalance { get; init; }

        /// <summary>无发生额且余额为 0 不显示。</summary>
        public bool HideNoActivity { get; init; }

        /// <summary>是否列示全部科目（含本期无发生额的启用科目）。默认假，行为与既有科目余额表一致。</summary>
        public bool IncludeIdleAccounts { get; init; }

        /// <summary>无发生额的月份不输出「本月合计」「本年累计」两行。明细账专用。</summary>
        public bool HideTotalsNoActivity { get; init; }

        /// <summary>核算项目组合表：在明细行上带出科目编码与名称（每个「科目 × 档案对」一行）。</summary>
        public bool ShowAccount { get; init; }

        /// <summary>核算项目余额表按科目横向展开金额列。</summary>
        public bool ShowAccountHorizontal { get; init; }

        /// <summary>核算项目余额表列示截止期末所属年度的累计借贷发生额。</summary>
        public bool ShowYearToDate { get; init; }

        /// <summary>核算项目组合表：每个主档案之后追加一行该主档案的合计。</summary>
        public bool ShowPrimaryTotal { get; init; }

        /// <summary>
        /// 数量金额式：明细账在借/贷/结存各带数量、单价、金额三栏。仅对已设置数量核算的科目产生数量列，
        /// 其余科目数量列为 0。结存单价 = 结存金额 ÷ 结存数量（移动加权平均等计价引擎为后续批次）。
        /// </summary>
        public bool ShowQtyAmount { get; init; }

        /// <summary>核算项目类账页的主维度。</summary>
        public AssistType? AssistType { get; init; }

        /// <summary>核算项目组合表的次维度（与主维度交叉）。</summary>
        public AssistType? SecondaryAssistType { get; init; }

        /// <summary>主维度下限定的具体档案；为空表示该维度全部档案。</summary>
        public Guid? AssistItemId { get; init; }

        /// <summary>多栏账的单科目（其直接下级科目展开成栏）。</summary>
        public Guid? SingleAccountId { get; init; }

        /// <summary>
        /// 账龄分析的档位上限天数（递增正整数，如 30/60/90/180/360/1080）；为空取默认档。
        /// 档数由本列表决定，末档恒为「最后一档以上」。
        /// </summary>
        public IReadOnlyList<int>? AgeingDays { get; init; }

        /// <summary>
        /// 合并成 <see cref="AccountCodeSelector"/> 可解析的条件串。
        /// 起止编码等长时视为闭区间（「1001-1122」）；不等长时视为两个独立前缀条件（起点带下级、终点仅精确匹配）。
        /// </summary>
        public string? AccountExpression
        {
            get
            {
                var from = AccountFrom?.Trim();
                var to = AccountTo?.Trim();
                if (string.IsNullOrEmpty(to))
                {
                    return from;
                }

                if (string.IsNullOrEmpty(from))
                {
                    return to;
                }

                return from.Length == to.Length ? $"{from}-{to}" : $"{from},{to}";
            }
        }

        /// <summary>校验条件本身的合法性，返回错误文案；合法时返回 null。</summary>
        public string? Validate()
        {
            if (StartDate is { } start && EndDate is { } end && start > end)
            {
                return "起始日期不能晚于截止日期。";
            }

            if (MaxLevel is { } level && level < 1)
            {
                return "科目级次必须不小于 1。";
            }

            if (AssistType is { } type && (int)type <= 0)
            {
                return "辅助核算类别不合法。";
            }

            if (SecondaryAssistType is { } secondary && (int)secondary <= 0)
            {
                return "次辅助核算类别不合法。";
            }

            if (SecondaryAssistType is { } second && second == AssistType)
            {
                return "组合表的主、次辅助核算类别不能相同。";
            }

            if (!string.IsNullOrWhiteSpace(AccountTo) && AccountFrom?.Contains('-') == true)
            {
                return "填写了终止科目时，起始科目请只填编码，不要再写区间。";
            }

            return AccountCodeSelector.Validate(AccountExpression);
        }
    }
}
