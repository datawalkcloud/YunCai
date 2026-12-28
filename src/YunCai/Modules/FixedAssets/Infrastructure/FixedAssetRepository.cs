using YunCai.Modules.FixedAssets.Domain;
using YunCai.SharedKernel.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace YunCai.Modules.FixedAssets.Infrastructure
{
    /// <summary>固定资产仓储实现（类别 / 卡片 / 变动记录）。</summary>
    public class FixedAssetRepository : IFixedAssetRepository
    {
        private readonly AppDbContext _context;

        public FixedAssetRepository(AppDbContext context)
        {
            _context = context;
        }

        public Task<FixedAssetCategory?> GetCategoryByIdAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            return _context.FixedAssetCategories.AsNoTracking()
                .FirstOrDefaultAsync(c => c.AccountSetId == accountSetId && c.Id == id, cancellationToken);
        }

        public Task<FixedAssetCategory?> GetCategoryForUpdateAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            return _context.FixedAssetCategories
                .FirstOrDefaultAsync(c => c.AccountSetId == accountSetId && c.Id == id, cancellationToken);
        }

        public async Task<IReadOnlyList<FixedAssetCategory>> GetCategoriesAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            var list = await _context.FixedAssetCategories.AsNoTracking()
                .Where(c => c.AccountSetId == accountSetId)
                .OrderBy(c => c.Code)
                .ToListAsync(cancellationToken);
            return list;
        }

        public Task<bool> CategoryCodeExistsAsync(Guid accountSetId, string code, Guid? excludeId = null, CancellationToken cancellationToken = default)
        {
            return _context.FixedAssetCategories
                .AnyAsync(c => c.AccountSetId == accountSetId && c.Code == code && (excludeId == null || c.Id != excludeId), cancellationToken);
        }

        public async Task AddCategoryAsync(FixedAssetCategory category, CancellationToken cancellationToken = default)
        {
            await _context.FixedAssetCategories.AddAsync(category, cancellationToken);
        }

        public void RemoveCategory(FixedAssetCategory category)
        {
            _context.FixedAssetCategories.Remove(category);
        }

        public Task<FixedAsset?> GetAssetByIdAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            return _context.FixedAssets.AsNoTracking()
                .FirstOrDefaultAsync(a => a.AccountSetId == accountSetId && a.Id == id, cancellationToken);
        }

        public Task<FixedAsset?> GetAssetForUpdateAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            return _context.FixedAssets
                .FirstOrDefaultAsync(a => a.AccountSetId == accountSetId && a.Id == id, cancellationToken);
        }

        public void Update(FixedAsset asset)
        {
            if (_context.Entry(asset).State == EntityState.Detached)
            {
                _context.FixedAssets.Attach(asset);
            }

            _context.Entry(asset).State = EntityState.Modified;
        }

        public async Task<IReadOnlyList<FixedAsset>> GetAssetsAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            var list = await _context.FixedAssets.AsNoTracking()
                .Where(a => a.AccountSetId == accountSetId)
                .OrderBy(a => a.Code)
                .ToListAsync(cancellationToken);
            return list;
        }

        public async Task<IReadOnlyList<FixedAsset>> GetAssetsForUpdateAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            return await _context.FixedAssets
                .Where(a => a.AccountSetId == accountSetId)
                .OrderBy(a => a.Code)
                .ToListAsync(cancellationToken);
        }

        public Task<bool> AssetCodeExistsAsync(Guid accountSetId, string code, Guid? excludeId = null, CancellationToken cancellationToken = default)
        {
            return _context.FixedAssets
                .AnyAsync(a => a.AccountSetId == accountSetId && a.Code == code && (excludeId == null || a.Id != excludeId), cancellationToken);
        }

        public async Task AddAssetAsync(FixedAsset asset, CancellationToken cancellationToken = default)
        {
            await _context.FixedAssets.AddAsync(asset, cancellationToken);
        }

        public void RemoveAsset(FixedAsset asset)
        {
            _context.FixedAssets.Remove(asset);
        }

        public async Task<IReadOnlyList<FixedAssetChange>> GetChangesAsync(Guid accountSetId, Guid? assetId = null, CancellationToken cancellationToken = default)
        {
            var query = _context.FixedAssetChanges.AsNoTracking()
                .Where(c => c.AccountSetId == accountSetId);
            if (assetId is { } aid)
            {
                query = query.Where(c => c.AssetId == aid);
            }

            var list = await query.OrderByDescending(c => c.CreatedAt).ToListAsync(cancellationToken);
            return list;
        }

        public async Task AddChangeAsync(FixedAssetChange change, CancellationToken cancellationToken = default)
        {
            await _context.FixedAssetChanges.AddAsync(change, cancellationToken);
        }

        public async Task<IReadOnlyList<FixedAssetChange>> GetChangesForUpdateAsync(
            Guid accountSetId,
            int? period = null,
            Guid? assetId = null,
            CancellationToken cancellationToken = default)
        {
            var query = _context.FixedAssetChanges
                .Where(c => c.AccountSetId == accountSetId);
            if (period is { } p)
            {
                query = query.Where(c => c.Period == p);
            }

            if (assetId is { } aid)
            {
                query = query.Where(c => c.AssetId == aid);
            }

            return await query.OrderBy(c => c.CreatedAt).ToListAsync(cancellationToken);
        }

        public Task<FixedAssetChange?> GetChangeByIdAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            return _context.FixedAssetChanges.AsNoTracking()
                .FirstOrDefaultAsync(c => c.AccountSetId == accountSetId && c.Id == id, cancellationToken);
        }

        public void Update(FixedAssetChange change)
        {
            if (_context.Entry(change).State == EntityState.Detached)
            {
                _context.FixedAssetChanges.Attach(change);
            }

            _context.Entry(change).State = EntityState.Modified;
        }

        public void RemoveChanges(IEnumerable<FixedAssetChange> changes)
        {
            _context.FixedAssetChanges.RemoveRange(changes);
        }

        public Task<FixedAssetVoucherSetting?> GetVoucherSettingAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            return _context.FixedAssetVoucherSettings
                .FirstOrDefaultAsync(s => s.AccountSetId == accountSetId, cancellationToken);
        }

        public async Task AddVoucherSettingAsync(FixedAssetVoucherSetting setting, CancellationToken cancellationToken = default)
        {
            await _context.FixedAssetVoucherSettings.AddAsync(setting, cancellationToken);
        }

        public Task<bool> CategoryHasAssetsAsync(Guid accountSetId, Guid categoryId, CancellationToken cancellationToken = default)
        {
            return _context.FixedAssets
                .AnyAsync(a => a.AccountSetId == accountSetId && a.CategoryId == categoryId, cancellationToken);
        }

        public async Task AddChangeOrderAsync(FixedAssetChangeOrder order, CancellationToken cancellationToken = default)
        {
            await _context.FixedAssetChangeOrders.AddAsync(order, cancellationToken);
        }

        public async Task<IReadOnlyList<FixedAssetChangeOrder>> GetChangeOrdersAsync(Guid accountSetId, Guid? assetId = null, CancellationToken cancellationToken = default)
        {
            var query = _context.FixedAssetChangeOrders.AsNoTracking()
                .Where(o => o.AccountSetId == accountSetId);
            if (assetId is { } aid)
            {
                query = query.Where(o => o.AssetId == aid);
            }

            var list = await query.OrderByDescending(o => o.CreatedAt).ToListAsync(cancellationToken);
            return list;
        }

        public async Task AddInventoryAsync(AssetInventory inventory, CancellationToken cancellationToken = default)
        {
            await _context.AssetInventories.AddAsync(inventory, cancellationToken);
        }

        public async Task AddInventoryLinesAsync(IEnumerable<AssetInventoryLine> lines, CancellationToken cancellationToken = default)
        {
            await _context.AssetInventoryLines.AddRangeAsync(lines, cancellationToken);
        }

        public async Task<IReadOnlyList<AssetInventory>> GetInventoriesAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            var list = await _context.AssetInventories.AsNoTracking()
                .Where(i => i.AccountSetId == accountSetId)
                .OrderByDescending(i => i.CreatedAt)
                .ToListAsync(cancellationToken);
            return list;
        }

        public Task<AssetInventory?> GetInventoryForUpdateAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            return _context.AssetInventories
                .Include(i => i.Lines)
                .OrderBy(i => i.Id)
                .FirstOrDefaultAsync(i => i.AccountSetId == accountSetId && i.Id == id, cancellationToken);
        }

        public void RemoveInventory(AssetInventory inventory)
        {
            _context.AssetInventories.Remove(inventory);
        }

        public async Task<IReadOnlyList<(Guid Id, string Name)>> GetAssistItemsAsync(Guid accountSetId, int assistType, CancellationToken cancellationToken = default)
        {
            var list = await _context.AssistItems.AsNoTracking()
                .Where(a => a.AccountSetId == accountSetId && (int)a.Type == assistType && a.IsLeaf && a.IsEnabled)
                .OrderBy(a => a.Code)
                .Select(a => new ValueTuple<Guid, string>(a.Id, a.Name))
                .ToListAsync(cancellationToken);
            return list;
        }

        public async Task<IReadOnlyList<FixedAssetExpenseAllocation>> GetExpenseAllocationsAsync(
            Guid accountSetId, Guid? assetId = null, CancellationToken cancellationToken = default)
        {
            var query = _context.FixedAssetExpenseAllocations.AsNoTracking()
                .Where(a => a.AccountSetId == accountSetId);
            if (assetId is { } aid)
            {
                query = query.Where(a => a.AssetId == aid);
            }

            return await query.OrderBy(a => a.AssetId).ThenBy(a => a.LineNo).ToListAsync(cancellationToken);
        }

        public async Task<IReadOnlyList<FixedAssetExpenseAllocation>> GetExpenseAllocationsForUpdateAsync(
            Guid accountSetId, Guid? assetId = null, CancellationToken cancellationToken = default)
        {
            var query = _context.FixedAssetExpenseAllocations
                .Where(a => a.AccountSetId == accountSetId);
            if (assetId is { } aid)
            {
                query = query.Where(a => a.AssetId == aid);
            }

            return await query.OrderBy(a => a.AssetId).ThenBy(a => a.LineNo).ToListAsync(cancellationToken);
        }

        public async Task AddExpenseAllocationsAsync(IEnumerable<FixedAssetExpenseAllocation> allocations, CancellationToken cancellationToken = default)
        {
            await _context.FixedAssetExpenseAllocations.AddRangeAsync(allocations, cancellationToken);
        }

        public void RemoveExpenseAllocations(IEnumerable<FixedAssetExpenseAllocation> allocations)
        {
            _context.FixedAssetExpenseAllocations.RemoveRange(allocations);
        }

        public Task ExecuteInTransactionAsync(Func<Task> action, CancellationToken cancellationToken = default)
            => ExecuteInTransactionAsync<object>(async () =>
            {
                await action();
                return null!;
            }, cancellationToken);

        public async Task<TResult> ExecuteInTransactionAsync<TResult>(Func<Task<TResult>> action, CancellationToken cancellationToken = default)
        {
            // 凭证服务与本模块共用同一 scoped AppDbContext：已有事务时直接内联，避免嵌套 BeginTransaction 抛异常。
            if (_context.Database.CurrentTransaction is not null)
            {
                return await action();
            }

            await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
            try
            {
                var result = await action();
                await transaction.CommitAsync(cancellationToken);
                return result;
            }
            catch
            {
                await transaction.RollbackAsync(cancellationToken);
                throw;
            }
        }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            return _context.SaveChangesAsync(cancellationToken);
        }
    }
}
