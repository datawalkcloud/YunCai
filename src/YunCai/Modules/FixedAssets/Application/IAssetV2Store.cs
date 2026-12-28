using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.FixedAssets.Domain;

namespace YunCai.Modules.FixedAssets.Application
{
    /// <summary>
    /// 资产 v2 的存储抽象：Application 只依赖本抽象与 Domain 契约，
    /// 查询统一经 IQueryable 下推数据库，事务边界由 ExecuteInTransactionAsync 控制。
    /// </summary>
    public interface IAssetV2Store
    {
        IQueryable<T> Query<T>() where T : class;

        Task<T?> FindAsync<T>(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
            where T : class;

        /// <summary>账套是根聚合，主键即 AccountSetId，不走统一的账套字段过滤。</summary>
        Task<AccountSet?> FindAccountSetAsync(Guid accountSetId, CancellationToken cancellationToken = default);

        Task AddAsync<T>(T entity, CancellationToken cancellationToken = default) where T : class;

        Task LockOpeningAsync(Guid accountSetId, CancellationToken ct);

        Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

        Task<TResult> ExecuteInTransactionAsync<TResult>(
            Func<Task<TResult>> action, CancellationToken cancellationToken = default);
    }
}
