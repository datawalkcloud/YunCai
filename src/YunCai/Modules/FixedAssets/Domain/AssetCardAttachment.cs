namespace YunCai.Modules.FixedAssets.Domain
{
    public sealed class AssetCardAttachment
    {
        public const int MaxBytes = 10 * 1024 * 1024;
        private AssetCardAttachment() { }

        public Guid Id { get; private set; }
        public Guid AccountSetId { get; private set; }
        public Guid AssetId { get; private set; }
        public string FileName { get; private set; } = null!;
        public string ContentType { get; private set; } = "application/octet-stream";
        public long Size { get; private set; }
        public string ContentHash { get; private set; } = null!;
        public byte[] Content { get; private set; } = [];
        public DateTime UploadedAt { get; private set; }
        public DateTime? DeletedAt { get; private set; }

        public static AssetCardAttachment Create(Guid accountSetId, Guid assetId, string fileName, string hash, byte[] content)
            => new()
            {
                Id = Guid.NewGuid(),
                AccountSetId = accountSetId,
                AssetId = assetId,
                FileName = fileName,
                ContentHash = hash,
                Content = content,
                Size = content.LongLength,
                UploadedAt = DateTime.UtcNow,
            };

        public void Delete()
        {
            DeletedAt = DateTime.UtcNow;
            Content = [];
        }
    }
}
