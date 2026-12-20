using YunCai.Modules.Uninvoiced.Domain;

namespace YunCai.Modules.Uninvoiced.Application
{
    /// <summary>无票业务附件的展示信息。</summary>
    public sealed class UninvoicedAttachmentDto
    {
        public Guid Id { get; init; }

        public string FileName { get; init; } = null!;

        public string ContentType { get; init; } = null!;

        public long SizeBytes { get; init; }

        public DateTimeOffset UploadedAt { get; init; }

        public static UninvoicedAttachmentDto FromDomain(UninvoicedAttachmentInfo info) => new()
        {
            Id = info.Id,
            FileName = info.FileName,
            ContentType = info.ContentType,
            SizeBytes = info.SizeBytes,
            UploadedAt = info.UploadedAt,
        };
    }
}
