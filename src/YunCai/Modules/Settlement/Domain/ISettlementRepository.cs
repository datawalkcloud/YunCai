namespace YunCai.Modules.Settlement.Domain
{
    /// <summary>核销单仓储，以聚合根 <see cref="SettlementRecord"/> 为单位（含分摊明细）。</summary>
    public interface ISettlementRepository
    {
        /// <summary>按标识获取核销单（含分摊，限定账套，带跟踪以便编辑）。</summary>
        Task<SettlementRecord?> GetByIdAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default);

        /// <summary>获取指定账套的全部核销单（含分摊，按日期倒序）。</summary>
        Task<IReadOnlyList<SettlementRecord>> GetAllAsync(Guid accountSetId, CancellationToken cancellationToken = default);

        /// <summary>新增核销单。</summary>
        Task AddAsync(SettlementRecord record, CancellationToken cancellationToken = default);

        /// <summary>删除核销单（含分摊，级联清除）。</summary>
        void Remove(SettlementRecord record);

        /// <summary>提交工作单元。</summary>
        Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
    }
}
