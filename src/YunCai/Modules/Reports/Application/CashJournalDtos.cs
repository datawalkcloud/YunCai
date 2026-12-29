namespace YunCai.Modules.Reports.Application
{
    /// <summary>现金 / 银行存款日记账的一条流水（由涉及对应货币资金科目的已过账凭证分录派生）。</summary>
    public sealed class CashJournalRowDto
    {
        /// <summary>业务日期（凭证日期），形如 2026-07-03。</summary>
        public string Date { get; init; } = null!;

        /// <summary>关联凭证号，形如 记-002。</summary>
        public string VoucherNo { get; init; } = null!;

        /// <summary>关联凭证标识，供前端下钻查看凭证。</summary>
        public Guid? VoucherId { get; init; }

        /// <summary>发生分录的明细科目编码（如 1001 / 100201）。</summary>
        public string AccountCode { get; init; } = "";

        /// <summary>发生分录的明细科目名称。</summary>
        public string AccountName { get; init; } = "";

        /// <summary>摘要。</summary>
        public string Summary { get; init; } = null!;

        /// <summary>对方科目（同一凭证中不在本账簿范围内的其他科目名称，多个以顿号连接）。</summary>
        public string ContraAccount { get; init; } = null!;

        /// <summary>收入金额（借方发生额）。</summary>
        public decimal Income { get; init; }

        /// <summary>支出金额（贷方发生额）。</summary>
        public decimal Expense { get; init; }
    }

    /// <summary>日记账可选的明细科目（库存现金 / 银行存款下的末级科目）。</summary>
    public sealed class CashJournalAccountDto
    {
        /// <summary>科目标识。</summary>
        public Guid Id { get; init; }

        /// <summary>科目编码。</summary>
        public string Code { get; init; } = null!;

        /// <summary>科目名称。</summary>
        public string Name { get; init; } = null!;
    }

    /// <summary>现金 / 银行存款日记账：选定日期范围、期初余额与按日期排序的流水明细。</summary>
    public sealed class CashJournalDto
    {
        /// <summary>起始日期（含），形如 2026-07-01。</summary>
        public string StartDate { get; init; } = null!;

        /// <summary>截止日期（含），形如 2026-07-31。</summary>
        public string EndDate { get; init; } = null!;

        /// <summary>期间显示文本，形如 2026-07-01 至 2026-07-31。</summary>
        public string PeriodText { get; init; } = null!;

        /// <summary>当前筛选的科目；为空表示该账簿下的全部明细科目合并列示。</summary>
        public Guid? AccountId { get; init; }

        /// <summary>当前筛选科目的编码；未按科目筛选时为空。</summary>
        public string? AccountCode { get; init; }

        /// <summary>当前筛选科目的名称；未按科目筛选时为空。</summary>
        public string? AccountName { get; init; }

        /// <summary>期初余额（科目启用期初 + 起始日之前已过账分录的净额，借 - 贷）。</summary>
        public decimal OpeningBalance { get; init; }

        /// <summary>本期收入合计（借方发生额）。</summary>
        public decimal TotalIncome { get; init; }

        /// <summary>本期支出合计（贷方发生额）。</summary>
        public decimal TotalExpense { get; init; }

        /// <summary>期末余额（期初 + 本期收入 - 本期支出）。</summary>
        public decimal ClosingBalance { get; init; }

        /// <summary>可选的明细科目列表（按编码排序）。</summary>
        public IReadOnlyList<CashJournalAccountDto> Accounts { get; init; } = [];

        /// <summary>本期流水明细（按日期、凭证号、行号排序；逐行余额由前端累计得出）。</summary>
        public IReadOnlyList<CashJournalRowDto> Rows { get; init; } = [];
    }
}
