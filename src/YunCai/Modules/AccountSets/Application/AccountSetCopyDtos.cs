using YunCai.Modules.AccountSets.Domain;

namespace YunCai.Modules.AccountSets.Application
{
    /// <summary>账套复制请求。</summary>
    public sealed class CopyAccountSetRequest
    {
        /// <summary>新账套名称（必填，在当前用户参与的账套范围内查重）。</summary>
        public string Name { get; init; } = null!;

        /// <summary>单位名称；留空沿用源账套。</summary>
        public string? CompanyName { get; init; }

        /// <summary>复制模式。</summary>
        public AccountSetCopyMode Mode { get; init; } = AccountSetCopyMode.Basic;

        /// <summary>目标启用年份。仅基础资料模式生效；带期初与完整模式强制沿用源账套启用期间。</summary>
        public int? StartYear { get; init; }

        /// <summary>目标启用月份（1-12）。仅基础资料模式生效。</summary>
        public int? StartMonth { get; init; }

        /// <summary>是否复制客户 / 供应商等往来辅助核算档案（默认不复制）。</summary>
        public bool IncludePartners { get; init; }

        /// <summary>是否复制人员档案（默认不复制）。</summary>
        public bool IncludeEmployees { get; init; }
    }

    /// <summary>复制影响预览：各范围将复制的行数与口径说明。</summary>
    public sealed class CopyPreviewDto
    {
        public string SourceName { get; init; } = null!;
        public string SourcePeriod { get; init; } = null!;

        /// <summary>是否可以执行（源账套存在等）。</summary>
        public bool Allowed { get; init; }

        /// <summary>不可执行的原因；可执行时为 null。</summary>
        public string? BlockingReason { get; init; }

        /// <summary>按业务模块统计将复制的行数（如 accounts、vouchers……），供弹窗展示规模。</summary>
        public IReadOnlyDictionary<string, int> Counts { get; init; } = new Dictionary<string, int>();

        /// <summary>本次将锁定的启用期间。</summary>
        public string EffectivePeriod { get; init; } = null!;

        /// <summary>是否沿用源账套启用期间（带期初 / 完整）。</summary>
        public bool PeriodLocked { get; init; }
    }

    /// <summary>复制结果。</summary>
    public sealed class CopyAccountSetResultDto
    {
        public AccountSetDto AccountSet { get; init; } = null!;
        public AccountSetCopyMode Mode { get; init; }

        /// <summary>各表实际复制行数。</summary>
        public IReadOnlyDictionary<string, int> Copied { get; init; } = new Dictionary<string, int>();

        /// <summary>复制总行数。</summary>
        public int TotalRows { get; init; }
    }

    /// <summary>复制进度：逐表推进，供异步作业轮询展示。</summary>
    public sealed class CopyProgress
    {
        /// <summary>本次要复制的表总数。</summary>
        public int TotalTables { get; init; }

        /// <summary>已完成的表数。</summary>
        public int DoneTables { get; init; }

        /// <summary>刚完成的表名；起始上报为 null。</summary>
        public string? Table { get; init; }

        /// <summary>该表复制的行数。</summary>
        public int Rows { get; init; }

        /// <summary>累计复制行数。</summary>
        public int TotalRows { get; init; }
    }
}
