namespace YunCai.Modules.AccountSets.Domain
{
    /// <summary>币别期间汇率仓储。按账套隔离。</summary>
    public interface ICurrencyRateRepository
    {
        /// <summary>获取指定币别在指定期间的汇率；不存在返回 null。</summary>
        Task<CurrencyRate?> GetAsync(Guid accountSetId, Guid currencyId, int period, CancellationToken cancellationToken = default);

        /// <summary>获取指定账套的全部期间汇率记录（按期间倒序、币别升序）。</summary>
        Task<IReadOnlyList<CurrencyRate>> GetAllAsync(Guid accountSetId, CancellationToken cancellationToken = default);

        /// <summary>按标识获取期间汇率（限定账套，带跟踪，供删除 / 更新）；不存在返回 null。</summary>
        Task<CurrencyRate?> GetByIdAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default);

        /// <summary>获取指定币别的全部期间汇率记录。</summary>
        Task<IReadOnlyList<CurrencyRate>> GetByCurrencyAsync(Guid accountSetId, Guid currencyId, CancellationToken cancellationToken = default);

        /// <summary>新增期间汇率记录。</summary>
        Task AddAsync(CurrencyRate rate, CancellationToken cancellationToken = default);

        /// <summary>删除期间汇率记录。</summary>
        void Remove(CurrencyRate rate);

        /// <summary>提交工作单元。</summary>
        Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
    }
}
