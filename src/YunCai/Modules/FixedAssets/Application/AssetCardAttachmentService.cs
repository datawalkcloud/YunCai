using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using YunCai.Modules.FixedAssets.Domain;

namespace YunCai.Modules.FixedAssets.Application
{
    public sealed record AssetCardAttachmentDto(Guid Id, string FileName, long Size, string ContentType, DateTime UploadedAt);

    public sealed record AssetCardAttachmentContent(string FileName, byte[] Content);

    public sealed class AssetCardAttachmentService(IAssetV2Store store)
    {
        private IQueryable<AssetCardAttachment> ForCard(Guid accountSetId, Guid assetId)
            => store.Query<AssetCardAttachment>()
                .Where(item => item.AccountSetId == accountSetId && item.AssetId == assetId && item.DeletedAt == null
                    && store.Query<FixedAsset>().Any(card => card.Id == assetId && card.AccountSetId == accountSetId));

        public async Task<IReadOnlyList<AssetCardAttachmentDto>> ListAsync(Guid accountSetId, Guid assetId, CancellationToken ct)
        {
            await DemandCardAsync(accountSetId, assetId, ct);
            return await ForCard(accountSetId, assetId).AsNoTracking()
                .OrderBy(item => item.UploadedAt).ThenBy(item => item.Id)
                .Select(item => new AssetCardAttachmentDto(item.Id, item.FileName, item.Size, item.ContentType, item.UploadedAt))
                .ToListAsync(ct);
        }

        public async Task<AssetCardAttachmentDto> AddAsync(
            Guid accountSetId, Guid assetId, string name, byte[] content, CancellationToken ct)
        {
            var fileName = Path.GetFileName(name.Replace('\\', '/')).Trim();
            if (fileName.Length is 0 or > 255 || fileName is "." or ".." || fileName.Any(char.IsControl)
                || content.Length is 0 or > AssetCardAttachment.MaxBytes)
                throw new FaV2Exception("请上传有内容且不超过 10 MB 的文件，文件名最多 255 个字符。", "ASSET_ATTACHMENT_INVALID");

            var hash = Convert.ToHexString(SHA256.HashData(content));
            return await store.ExecuteInTransactionAsync(async () =>
            {
                await store.LockOpeningAsync(accountSetId, ct);
                await DemandCardAsync(accountSetId, assetId, ct);
                var existing = await ForCard(accountSetId, assetId).AsNoTracking()
                    .Where(item => item.FileName == fileName && item.ContentHash == hash)
                    .Select(item => new AssetCardAttachmentDto(item.Id, item.FileName, item.Size, item.ContentType, item.UploadedAt))
                    .FirstOrDefaultAsync(ct);
                if (existing is not null) return existing;
                var attachment = AssetCardAttachment.Create(accountSetId, assetId, fileName, hash, content);
                await store.AddAsync(attachment, ct);
                return new AssetCardAttachmentDto(attachment.Id, attachment.FileName, attachment.Size,
                    attachment.ContentType, attachment.UploadedAt);
            }, ct);
        }

        public Task<AssetCardAttachmentContent?> ReadAsync(Guid accountSetId, Guid assetId, Guid id, CancellationToken ct)
            => ForCard(accountSetId, assetId).AsNoTracking().Where(item => item.Id == id)
                .Select(item => new AssetCardAttachmentContent(item.FileName, item.Content)).SingleOrDefaultAsync(ct);

        public Task<bool> DeleteAsync(Guid accountSetId, Guid assetId, Guid id, CancellationToken ct)
            => store.ExecuteInTransactionAsync(async () =>
            {
                await store.LockOpeningAsync(accountSetId, ct);
                var attachment = await ForCard(accountSetId, assetId).SingleOrDefaultAsync(item => item.Id == id, ct);
                if (attachment is null) return false;
                attachment.Delete();
                return true;
            }, ct);

        private async Task DemandCardAsync(Guid accountSetId, Guid assetId, CancellationToken ct)
        {
            if (!await store.Query<FixedAsset>().AnyAsync(card => card.AccountSetId == accountSetId && card.Id == assetId, ct))
                throw new FaV2Exception("资产卡片不存在。", "ASSET_CARD_NOT_FOUND", 404);
        }
    }
}
