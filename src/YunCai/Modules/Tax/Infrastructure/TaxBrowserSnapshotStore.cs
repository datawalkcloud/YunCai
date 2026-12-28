using Microsoft.EntityFrameworkCore;
using YunCai.Modules.Tax.Application;
using YunCai.Modules.Tax.Domain;
using YunCai.SharedKernel.Infrastructure.Data;

namespace YunCai.Modules.Tax.Infrastructure;

public sealed class TaxBrowserSnapshotStore(AppDbContext db) : ITaxBrowserSnapshotStore
{
    public async Task<IReadOnlyList<TaxBrowserSnapshot>> ListAsync(
        Guid accountSetId, string taxpayerNumber, string dataset, string[] scopes, CancellationToken cancellationToken)
        => await db.TaxBrowserSnapshots.AsNoTracking()
            .Where(item => item.AccountSetId == accountSetId && item.TaxpayerNumber == taxpayerNumber &&
                item.Dataset == dataset && scopes.Contains(item.Scope))
            .OrderBy(item => item.Scope)
            .ToListAsync(cancellationToken);

    public async Task SaveAsync(IReadOnlyList<TaxBrowserSnapshot> snapshots, CancellationToken cancellationToken)
    {
        // PostgreSQL 与 SQLite 均支持原子 upsert。相同账套、税号、类型、期间仅保留最新同步。
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        foreach (var item in snapshots)
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO tax_browser_snapshots (account_set_id, taxpayer_number, dataset, scope, payload, saved_at)
                VALUES ({item.AccountSetId}, {item.TaxpayerNumber}, {item.Dataset}, {item.Scope}, {item.Payload}, {item.SavedAt})
                ON CONFLICT (account_set_id, taxpayer_number, dataset, scope)
                DO UPDATE SET payload = excluded.payload, saved_at = excluded.saved_at
                WHERE excluded.saved_at >= tax_browser_snapshots.saved_at
                """, cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
    }
}
