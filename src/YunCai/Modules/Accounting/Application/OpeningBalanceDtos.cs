using YunCai.Modules.Accounting.Domain;

namespace YunCai.Modules.Accounting.Application
{
    public sealed record ForeignBalanceDto(Guid CurrencyId, decimal ForeignAmount, decimal ExchangeRate, int ConvertType);

    /// <summary>辅助档案引用（维度 + 档案 ID）的传输形态。</summary>
    public sealed class AssistRefDto
    {
        public int Type { get; init; }

        public Guid ItemId { get; init; }
    }

    /// <summary>科目配置的辅助维度（含是否必录），供前端「＋」弹窗渲染动态列。</summary>
    public sealed class AssistDimDto
    {
        public int Type { get; init; }

        public bool IsRequired { get; init; }
    }

    /// <summary>
    /// 科目期初下的辅助明细行（虚拟子行）：展示用编码/名称由前端按科目编码 + 档案编码拼接。
    /// 年初余额由服务端按「借方科目＝期初＋贷方累计－借方累计；贷方科目＝期初＋借方累计－贷方累计」反算，
    /// 累计留空按 0 计；年初启用（1 月）时累计锁定为零，年初余额即期初余额。
    /// </summary>
    public sealed class OpeningAssistRowDto
    {
        public Guid Id { get; init; }

        /// <summary>归一后的档案组合键；空串为「未录入辅助核算」。</summary>
        public string ComboKey { get; init; } = string.Empty;

        /// <summary>该组合展开后的档案引用（供前端显示名称/回显选择）。</summary>
        public IReadOnlyList<AssistRefDto> Assists { get; init; } = Array.Empty<AssistRefDto>();

        /// <summary>币别；本币为 <see cref="OpeningAssistCombo.LocalCurrencyId"/>（空 Guid）。</summary>
        public Guid CurrencyId { get; init; }

        public decimal ForeignAmount { get; init; }

        public decimal ExchangeRate { get; init; }

        public int ConvertType { get; init; }

        /// <summary>期初余额（按科目方向为正）。</summary>
        public decimal OpeningBalance { get; init; }

        public decimal OpeningQuantity { get; init; }

        /// <summary>借方累计；null＝未填写（按 0 参与年初反算）。</summary>
        public decimal? DebitAccum { get; init; }

        /// <summary>贷方累计；null＝未填写（按 0 参与年初反算）。</summary>
        public decimal? CreditAccum { get; init; }

        /// <summary>年初余额（反算）。</summary>
        public decimal? YearOpeningBalance { get; init; }

        /// <summary>乐观并发版本；保存时回传。</summary>
        public int Version { get; init; }
    }

    /// <summary>期初余额表单行：末级科目可录入，非末级科目由下级汇总（只读）。</summary>
    public sealed class OpeningBalanceRowDto
    {
        public IReadOnlyList<Guid> CurrencyIds { get; init; } = [];
        public IReadOnlyList<ForeignBalanceDto> ForeignBalances { get; init; } = [];

        public Guid AccountId { get; init; }

        public string Code { get; init; } = null!;

        public string Name { get; init; } = null!;

        public AccountCategory Category { get; init; }

        public BalanceDirection Direction { get; init; }

        public int Level { get; init; }

        public bool IsLeaf { get; init; }

        /// <summary>该科目是否开启数量核算；为真时期初可录数量、并在数量金额式账页展示。</summary>
        public bool IsQuantityAccounted { get; init; }

        /// <summary>数量核算的计量单位（未开启时为空）。</summary>
        public string? Unit { get; init; }

        /// <summary>该科目是否开启辅助核算。为真时期初以「主表科目行 + 辅助明细子行」形态录入。</summary>
        public bool IsAssistAccounted { get; init; }

        /// <summary>该科目配置的辅助维度（按展示顺序）；未开启辅助核算时为空。</summary>
        public IReadOnlyList<AssistDimDto> AssistDims { get; init; } = Array.Empty<AssistDimDto>();

        /// <summary>科目行借方累计（辅助科目＝各明细行借方累计之和；累计全未知时为 null）。普通科目为 null。</summary>
        public decimal? DebitAccum { get; init; }

        /// <summary>科目行贷方累计（同上）。</summary>
        public decimal? CreditAccum { get; init; }

        /// <summary>辅助明细子行（仅辅助核算末级科目返回；无持久明细时，实际历史数据以未录入辅助核算行返回）。</summary>
        public IReadOnlyList<OpeningAssistRowDto> AssistRows { get; init; } = Array.Empty<OpeningAssistRowDto>();

        /// <summary>是否存在尚未分配完的辅助余额（必填维度未指定 / 科目总额与明细合差不一致）。</summary>
        public bool HasUnassigned { get; init; }

        /// <summary>期初余额（按科目余额方向为正，反方向为负）。非末级科目为下级汇总值。</summary>
        public decimal OpeningBalance { get; init; }

        /// <summary>期初数量（数量核算科目专用，按科目余额方向为正）。非数量科目为 0。</summary>
        public decimal OpeningQuantity { get; init; }

        /// <summary>借方列示金额（净额为借方时）。</summary>
        public decimal Debit { get; init; }

        /// <summary>贷方列示金额（净额为贷方时）。</summary>
        public decimal Credit { get; init; }

        /// <summary>年初余额（与期初页的「年初余额」列一致；由期初与累计反算，不手工录入）。</summary>
        public decimal YearOpeningBalance { get; init; }
    }

    /// <summary>期初余额总表：含全部科目行与试算平衡合计。</summary>
    public sealed class OpeningBalancesDto
    {
        public IReadOnlyList<OpeningBalanceRowDto> Rows { get; init; } = Array.Empty<OpeningBalanceRowDto>();

        /// <summary>借方期初合计（按末级科目汇总）。</summary>
        public decimal TotalDebit { get; init; }

        /// <summary>贷方期初合计（按末级科目汇总）。</summary>
        public decimal TotalCredit { get; init; }

        /// <summary>是否试算平衡（借方合计 = 贷方合计）。</summary>
        public bool Balanced { get; init; }

        /// <summary>存在未分配辅助余额的科目数（供「待分配科目数」提示）。</summary>
        public int UnassignedAccountCount { get; init; }
    }

    /// <summary>辅助期初明细行的录入项。</summary>
    public sealed class OpeningAssistLineInput
    {
        /// <summary>已有明细行标识；null 表示新增。</summary>
        public Guid? Id { get; init; }

        /// <summary>币别；本币传空 Guid。</summary>
        public Guid CurrencyId { get; init; }

        /// <summary>组合的档案引用；空列表表示「未录入辅助核算」。</summary>
        public IReadOnlyList<AssistRefDto>? Assists { get; init; }

        /// <summary>期初余额（本币，按科目方向为正）。外币行为该行折本后的本币金额。</summary>
        public decimal Amount { get; init; }

        public decimal Quantity { get; init; }

        /// <summary>借方累计；null＝未知。</summary>
        public decimal? DebitAccum { get; init; }

        /// <summary>贷方累计；null＝未知。</summary>
        public decimal? CreditAccum { get; init; }

        /// <summary>外币原币（本币行传 null 或 0）。</summary>
        public decimal? ForeignAmount { get; init; }

        public decimal? ExchangeRate { get; init; }

        public int? ConvertType { get; init; }

        /// <summary>已有行的期望版本；新增行传 null。不一致则拒绝（并发覆盖）。</summary>
        public int? ExpectedVersion { get; init; }

        /// <summary>显式删除已有明细，必须提供该行标识与期望版本。</summary>
        public bool Delete { get; init; }
    }

    /// <summary>批量保存期初余额请求。</summary>
    public sealed class SaveOpeningBalancesRequest
    {
        public IReadOnlyList<OpeningBalanceItem> Items { get; init; } = Array.Empty<OpeningBalanceItem>();
    }

    /// <summary>单个科目的期初余额（按科目余额方向为正，反方向余额用负数）。</summary>
    public sealed class OpeningBalanceItem
    {
        public Guid AccountId { get; init; }

        public IReadOnlyList<ForeignBalanceDto>? ForeignBalances { get; init; }
        public decimal Amount { get; init; }

        /// <summary>期初数量（数量核算科目可选，按余额方向为正）。</summary>
        public decimal Quantity { get; init; }

        /// <summary>普通科目年初累计（借）；null＝未知。辅助科目忽略此字段，按明细行汇总。</summary>
        public decimal? DebitAccum { get; init; }

        /// <summary>普通科目年初累计（贷）；null＝未知。辅助科目忽略此字段。</summary>
        public decimal? CreditAccum { get; init; }

        /// <summary>
        /// 辅助期初明细。null＝本次不改动该科目辅助明细（旧客户端仅改总额的兼容路径，辅助科目会被拒绝）；
        /// 非 null＝以该列表为该科目辅助明细的权威集合（增删改一次到位），总额由明细汇总派生。
        /// </summary>
        public IReadOnlyList<OpeningAssistLineInput>? AssistLines { get; init; }
    }
}
