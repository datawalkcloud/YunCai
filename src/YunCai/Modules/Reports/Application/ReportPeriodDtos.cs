namespace YunCai.Modules.Reports.Application
{
    /// <summary>报表默认期间解析结果（最近有凭证的月份）。</summary>
    public sealed class ReportPeriodDto
    {
        /// <summary>年份。</summary>
        public int Year { get; init; }

        /// <summary>月份（1-12）。</summary>
        public int Month { get; init; }
    }
}
