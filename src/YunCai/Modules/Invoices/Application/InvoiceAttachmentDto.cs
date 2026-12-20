using YunCai.Modules.Invoices.Domain;

namespace YunCai.Modules.Invoices.Application
{
    /// <summary>发票附件的展示信息。</summary>
    public sealed class InvoiceAttachmentDto
    {
        public Guid Id { get; init; }

        public string FileName { get; init; } = null!;

        public string ContentType { get; init; } = null!;

        public long SizeBytes { get; init; }

        public DateTimeOffset UploadedAt { get; init; }

        public static InvoiceAttachmentDto FromDomain(InvoiceAttachmentInfo info) => new()
        {
            Id = info.Id,
            FileName = info.FileName,
            ContentType = info.ContentType,
            SizeBytes = info.SizeBytes,
            UploadedAt = info.UploadedAt,
        };
    }
}
