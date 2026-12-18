namespace YunCai.Modules.Closing.Domain
{
    /// <summary>
    /// 预提 / 摊销计划仓储。以聚合根 <see cref="AmortizationPlan"/> 为单位持久化（含其每期生成记录）。
    /// </summary>
    public interface IAmortizationPlanRepository
    {
        /// <summary>按标识获取计划（含生成记录，限定账套）。</summary>
        Task<AmortizationPlan?> GetByIdAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default);

        /// <summary>获取指定账套的全部计划（含生成记录，按名称排序）。</summary>
        Task<IReadOnlyList<AmortizationPlan>> GetAllAsync(Guid accountSetId, CancellationToken cancellationToken = default);

        /// <summary>判断同一账套内计划名称是否已存在；编辑时用 excludeId 排除自身。</summary>
        Task<bool> ExistsByNameAsync(Guid accountSetId, string name, Guid? excludeId = null, CancellationToken cancellationToken = default);

        /// <summary>新增计划。</summary>
        Task AddAsync(AmortizationPlan plan, CancellationToken cancellationToken = default);

        /// <summary>删除计划（含其生成记录，级联清除）。</summary>
        void Remove(AmortizationPlan plan);

        /// <summary>提交工作单元。</summary>
        Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
    }
}
