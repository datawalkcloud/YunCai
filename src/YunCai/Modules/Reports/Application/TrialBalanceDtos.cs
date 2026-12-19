namespace YunCai.Modules.Reports.Application
{
    /// <summary>科目余额表的一行：某科目在选定会计期间的期初、本期发生额与期末余额（各含借/贷）。</summary>
    public sealed class TrialBalanceRowDto
    {
        /// <summary>科目编码。</summary>
        public string Code { get; init; } = null!;

        /// <summary>科目名称。</summary>
        public string Name { get; init; } = null!;

        /// <summary>科目级次，从 1 开始（顶级为 1）。前端据此缩进并构建树。</summary>
        public int Level { get; init; }

        /// <summary>上级科目编码；一级科目为 null。前端按它把平表挂成树。</summary>
        public string? ParentCode { get; init; }

        /// <summary>期初余额（借方）。</summary>
        public decimal OpeningDebit { get; init; }

        /// <summary>期初余额（贷方）。</summary>
        public decimal OpeningCredit { get; init; }

        /// <summary>本期发生额（借方）。</summary>
        public decimal PeriodDebit { get; init; }

        /// <summary>本期发生额（贷方）。</summary>
        public decimal PeriodCredit { get; init; }

        /// <summary>期末余额（借方）。</summary>
        public decimal EndingDebit { get; init; }

        /// <summary>期末余额（贷方）。</summary>
        public decimal EndingCredit { get; init; }

        /// <summary>本年累计发生额（借方，本位币）。</summary>
        public decimal YearDebit { get; init; }

        /// <summary>本年累计发生额（贷方，本位币）。</summary>
        public decimal YearCredit { get; init; }

        /// <summary>期初余额（借方，原币）。仅按具体币种查看时有值。</summary>
        public decimal OpeningDebitForeign { get; init; }

        /// <summary>期初余额（贷方，原币）。仅按具体币种查看时有值。</summary>
        public decimal OpeningCreditForeign { get; init; }

        /// <summary>本期发生额（借方，原币）。仅按具体币种查看时有值。</summary>
        public decimal PeriodDebitForeign { get; init; }

        /// <summary>本期发生额（贷方，原币）。仅按具体币种查看时有值。</summary>
        public decimal PeriodCreditForeign { get; init; }

        /// <summary>本年累计发生额（借方，原币）。仅按具体币种查看时有值。</summary>
        public decimal YearDebitForeign { get; init; }

        /// <summary>本年累计发生额（贷方，原币）。仅按具体币种查看时有值。</summary>
        public decimal YearCreditForeign { get; init; }

        /// <summary>期末余额（借方，原币）。仅按具体币种查看时有值。</summary>
        public decimal EndingDebitForeign { get; init; }

        /// <summary>期末余额（贷方，原币）。仅按具体币种查看时有值。</summary>
        public decimal EndingCreditForeign { get; init; }

        /// <summary>该科目是否数量核算（上级只要子树含数量科目即为真）。</summary>
        public bool IsQuantityAccounted { get; init; }

        /// <summary>计量单位（子树单位唯一时给出，跨单位为空）。</summary>
        public string? Unit { get; init; }

        /// <summary>期初数量（按科目余额方向为正；数量金额式专用）。</summary>
        public decimal OpeningQty { get; init; }

        /// <summary>本期收入数量（借方发生数量合计）。</summary>
        public decimal PeriodInQty { get; init; }

        /// <summary>本期发出数量（贷方发生数量合计）。</summary>
        public decimal PeriodOutQty { get; init; }

        /// <summary>结存数量（期初 + 收入 - 发出，按科目余额方向为正）。</summary>
        public decimal EndingQty { get; init; }
    }

    /// <summary>科目余额表：选定日期范围及其各科目余额行。</summary>
    public sealed class TrialBalanceDto
    {
        /// <summary>起始日期（含），形如 2026-07-01。</summary>
        public string StartDate { get; init; } = null!;

        /// <summary>截止日期（含），形如 2026-07-31。</summary>
        public string EndDate { get; init; } = null!;

        /// <summary>期间显示文本，形如 2026-07-01 至 2026-07-31。</summary>
        public string PeriodText { get; init; } = null!;

        /// <summary>查看币种标识；为空表示综合本位币口径（全部币种折算合计，无原币列）。</summary>
        public Guid? CurrencyId { get; init; }

        /// <summary>
        /// 是否为「具体外币」视图：为真时每组展开借方(原币)/借方(本位币)/贷方(原币)/贷方(本位币)四列。
        /// 综合本位币与仅人民币（本位币）视图均为假——后者虽带 <see cref="CurrencyId"/>（本位币标识），
        /// 但只输出单栏借/贷、无原币列，故页面与打印/导出据此判定列式而非看 <see cref="CurrencyId"/> 是否非空。
        /// </summary>
        public bool IsForeignView { get; init; }

        /// <summary>查看币种代码（如 USD）；综合本位币时为空。</summary>
        public string? CurrencyCode { get; init; }

        /// <summary>查看币种名称（如 美元）；综合本位币时为空。</summary>
        public string? CurrencyName { get; init; }

        /// <summary>
        /// 各科目余额行（按科目编码排序）。含余额或本期发生额的科目及其全部上级科目，
        /// 上级行的金额是其下级科目合计；只有明细科目才有自身直接挂账的发生额。
        /// </summary>
        public IReadOnlyList<TrialBalanceRowDto> Rows { get; init; } = [];
    }
}
