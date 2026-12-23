namespace YunCai.Modules.AccountSets.Application
{
    /// <summary>修改启用期间的请求，同时用作影响预览的入参（精确到年月）。</summary>
    public sealed class ChangeStartPeriodRequest
    {
        /// <summary>目标启用年份。</summary>
        public int Year { get; init; }

        /// <summary>目标启用月份（1-12）。</summary>
        public int Month { get; init; }
    }

    /// <summary>启用期间数据检查项的状态：通过 / 需确认 / 阻断。序列化为整数（0 / 1 / 2）。</summary>
    public enum StartPeriodCheckStatus
    {
        Pass = 0,
        Warning = 1,
        Fail = 2,
    }

    /// <summary>数据检查项，对应「修改启用期间」弹窗里的一条检查结果。</summary>
    public sealed class StartPeriodCheck
    {
        /// <summary>检查项稳定标识，供前端定位（如 carry-close / earliest-business / opening-balance）。</summary>
        public string Key { get; init; } = null!;

        /// <summary>检查项标题。</summary>
        public string Label { get; init; } = null!;

        /// <summary>检查状态。</summary>
        public StartPeriodCheckStatus Status { get; init; }

        /// <summary>面向用户的具体说明。</summary>
        public string Detail { get; init; } = null!;
    }

    /// <summary>修改启用期间的影响预览：能否修改、逐项检查、阻断原因。</summary>
    public sealed class StartPeriodPreviewDto
    {
        public int CurrentYear { get; init; }

        public int CurrentMonth { get; init; }

        /// <summary>当前启用期间文本（形如 2026-03）。</summary>
        public string CurrentPeriod { get; init; } = null!;

        public int ProposedYear { get; init; }

        public int ProposedMonth { get; init; }

        /// <summary>目标启用期间文本（形如 2026-01）。</summary>
        public string ProposedPeriod { get; init; } = null!;

        /// <summary>是否存在阻断项；为 false 时不允许提交修改。</summary>
        public bool Allowed { get; init; }

        /// <summary>是否存在需二次确认的告警项（如期初余额）。</summary>
        public bool HasWarning { get; init; }

        /// <summary>逐项检查结果。</summary>
        public IReadOnlyList<StartPeriodCheck> Checks { get; init; } = [];

        /// <summary>阻断时的首要原因说明，可提交时为 null。</summary>
        public string? BlockingReason { get; init; }
    }
}
