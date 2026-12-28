using Microsoft.EntityFrameworkCore;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.FixedAssets.Application;
using YunCai.Modules.FixedAssets.Domain;
using YunCai.SharedKernel.Infrastructure.Data;

namespace YunCai.Modules.FixedAssets.Infrastructure
{
    /// <summary>资产 v2 存储实现：所有读写均强制账套隔离，事务与 AppDbContext 工作单元一致。</summary>
    public sealed class AssetV2Store : IAssetV2Store
    {
        private readonly AppDbContext _db;

        public AssetV2Store(AppDbContext db) => _db = db;

        public IQueryable<T> Query<T>() where T : class
            => _db.Set<T>().AsQueryable();

        public Task<T?> FindAsync<T>(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
            where T : class
            => _db.Set<T>().FirstOrDefaultAsync(
                e => EF.Property<Guid>(e, "AccountSetId") == accountSetId && EF.Property<Guid>(e, "Id") == id,
                cancellationToken);

        public Task<AccountSet?> FindAccountSetAsync(Guid accountSetId, CancellationToken cancellationToken = default)
            => _db.AccountSets.FirstOrDefaultAsync(s => s.Id == accountSetId, cancellationToken);

        public async Task AddAsync<T>(T entity, CancellationToken cancellationToken = default) where T : class
            => await _db.Set<T>().AddAsync(entity, cancellationToken);

        public async Task LockOpeningAsync(Guid accountSetId, CancellationToken ct)
        {
            await _db.LockOpeningAsync(accountSetId, ct);
            foreach (var batch in _db.FaOpeningBatches.Local.Where(b => b.AccountSetId == accountSetId).ToList())
                await _db.Entry(batch).ReloadAsync(ct);
        }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
            => _db.SaveChangesAsync(cancellationToken);

        public async Task<TResult> ExecuteInTransactionAsync<TResult>(
            Func<Task<TResult>> action, CancellationToken cancellationToken = default)
        {
            await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
            try
            {
                var result = await action();
                await _db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return result;
            }
            catch
            {
                await transaction.RollbackAsync(cancellationToken);
                throw;
            }
        }
    }
}
