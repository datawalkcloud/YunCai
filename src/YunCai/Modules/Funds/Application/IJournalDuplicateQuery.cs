using YunCai.Modules.Funds.Domain;

namespace YunCai.Modules.Funds.Application
{
    /// <summary>
    /// 出纳流水重复登记只读查询契约：找出账套内指定账簿类型与科目范围内、未关联凭证的流水，
    /// 与区间内已过账凭证中同科目、同日期、同方向同金额的分录匹配。
    /// 由资金模块基础设施用数据库投影实现，只回传少量匹配结果，不加载全量流水或凭证到内存。
    /// </summary>
    public interface IJournalDuplicateQuery
    {
        Task<IReadOnlyList<JournalDuplicateMatchDto>> FindAsync(
            Guid accountSetId,
            JournalType type,
            IReadOnlyCollection<Guid> accountIds,
            DateOnly? startDate,
            DateOnly? endDate,
            CancellationToken cancellationToken = default);
    }
}
