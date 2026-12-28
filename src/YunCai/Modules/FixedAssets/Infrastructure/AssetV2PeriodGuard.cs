using Microsoft.EntityFrameworkCore;
using YunCai.Modules.FixedAssets.Domain;
using YunCai.SharedKernel.Infrastructure.Data;

namespace YunCai.Modules.FixedAssets.Infrastructure
{
    /// <summary>
    /// 资产期间守卫实现：已启用资产账簿的账套，期间必须先在资产端封存，
    /// 才能继续总账的损益结转、结账与批量结转/结账。
    /// </summary>
    public sealed class AssetV2PeriodGuard : IAssetPeriodGuard
    {
        private readonly AppDbContext _db;

        public AssetV2PeriodGuard(AppDbContext db) => _db = db;

        public async Task EnsurePeriodWritableAsync(Guid accountSetId, int period, CancellationToken cancellationToken = default)
        {
            var book = await _db.FaBooks.AsNoTracking()
                .FirstOrDefaultAsync(b => b.AccountSetId == accountSetId, cancellationToken);
            if (book is null || book.State != FaBookState.Active)
            {
                return; // 未启用资产账簿的账套保持原流程。
            }

            var assetPeriod = await _db.FaPeriods.AsNoTracking()
                .FirstOrDefaultAsync(p => p.AccountSetId == accountSetId && p.Period == period, cancellationToken);
            if (assetPeriod is null)
            {
                throw new InvalidOperationException($"{period / 100}-{period % 100:00} 资产期间尚未计提封存，请先在资产管理完成月末核算并封存");
            }

            if (assetPeriod.State != FaPeriodState.Sealed)
            {
                throw new InvalidOperationException($"{period / 100}-{period % 100:00} 资产期间尚未封存，请先在资产管理完成月末核算并封存");
            }
        }
    }
}
