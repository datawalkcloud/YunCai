using Microsoft.EntityFrameworkCore;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Vouchers.Domain;

namespace YunCai.SharedKernel.Infrastructure.Data
{
    /// <summary>
    /// 首次有凭证过账即永久关闭资产端反写科目期初的资格。统一放在 DbContext 保存出口，
    /// 覆盖手工制单、审核过账、导入以及资产自动制证等全部写入路径；反过账/反结账不恢复。
    /// </summary>
    public partial class AppDbContext
    {
        // 期初两端共用同一账套行锁。SQLite 的写事务本身已串行化。
        internal async Task LockOpeningAsync(Guid accountSetId, CancellationToken ct)
        {
            if (Database.IsNpgsql())
            {
                await Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT id FROM account_sets WHERE id = {accountSetId} FOR UPDATE", ct);
                var tracked = AccountSets.Local.FirstOrDefault(s => s.Id == accountSetId);
                if (tracked != null && Entry(tracked).State == EntityState.Unchanged)
                    await Entry(tracked).ReloadAsync(ct);
            }
        }

        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            var postedSetIds = CollectPostedVoucherSets();
            CloseTrackedEligibility(postedSetIds);
            var result = base.SaveChanges(acceptAllChangesOnSuccess);
            CloseUntrackedEligibility(postedSetIds);
            return result;
        }

        public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess,
            CancellationToken cancellationToken = default)
        {
            var postedSetIds = CollectPostedVoucherSets();
            CloseTrackedEligibility(postedSetIds);
            var result = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
            await CloseUntrackedEligibilityAsync(postedSetIds, cancellationToken);
            return result;
        }

        private List<Guid> CollectPostedVoucherSets()
            => ChangeTracker.Entries<Voucher>()
                .Where(e => e.State is EntityState.Added or EntityState.Modified
                            && e.Entity.Status == VoucherStatus.Posted)
                .Select(e => e.Entity.AccountSetId)
                .Distinct()
                .ToList();

        private void CloseTrackedEligibility(IReadOnlyCollection<Guid> postedSetIds)
        {
            if (postedSetIds.Count == 0)
            {
                return;
            }

            var tracked = ChangeTracker.Entries<AccountSet>()
                .Where(e => postedSetIds.Contains(e.Entity.Id))
                .Select(e => e.Entity)
                .ToList();
            foreach (var set in tracked)
            {
                set.CloseOpeningWriteEligibility();
            }
        }

        private void CloseUntrackedEligibility(IReadOnlyCollection<Guid> postedSetIds)
        {
            if (postedSetIds.Count == 0)
            {
                return;
            }

            var trackedIds = ChangeTracker.Entries<AccountSet>()
                .Select(e => e.Entity.Id)
                .ToHashSet();
            var untracked = postedSetIds.Where(id => !trackedIds.Contains(id)).ToList();
            if (untracked.Count == 0)
            {
                return;
            }

            var now = DateTime.UtcNow;
            AccountSets
                .Where(s => untracked.Contains(s.Id) && s.OpeningWriteClosedAt == null)
                .ExecuteUpdate(s => s.SetProperty(x => x.OpeningWriteClosedAt, now));
        }

        private async Task CloseUntrackedEligibilityAsync(IReadOnlyCollection<Guid> postedSetIds,
            CancellationToken cancellationToken)
        {
            if (postedSetIds.Count == 0)
            {
                return;
            }

            var trackedIds = ChangeTracker.Entries<AccountSet>()
                .Select(e => e.Entity.Id)
                .ToHashSet();
            var untracked = postedSetIds.Where(id => !trackedIds.Contains(id)).ToList();
            if (untracked.Count == 0)
            {
                return;
            }

            var now = DateTime.UtcNow;
            await AccountSets
                .Where(s => untracked.Contains(s.Id) && s.OpeningWriteClosedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.OpeningWriteClosedAt, now), cancellationToken);
        }
    }
}
