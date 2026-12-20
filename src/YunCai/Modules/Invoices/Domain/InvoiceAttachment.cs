namespace YunCai.Modules.Invoices.Domain
{
    /// <summary>
    /// 发票附件：随发票留存的原始单据影像（发票本身、回单、合同等）。
    /// 内容以二进制形式随发票存储，删除发票时级联清理。
    /// </summary>
    public class InvoiceAttachment
    {
        private InvoiceAttachment()
        {
        }

        private InvoiceAttachment(Guid id, Guid invoiceId, string fileName, string contentType, long sizeBytes, byte[] content)
        {
            Id = id;
            InvoiceId = invoiceId;
            FileName = fileName;
            ContentType = contentType;
            SizeBytes = sizeBytes;
            Content = content;
            UploadedAt = DateTimeOffset.UtcNow;
        }

        /// <summary>附件标识。</summary>
        public Guid Id { get; private set; }

        /// <summary>所属发票标识。</summary>
        public Guid InvoiceId { get; private set; }

        /// <summary>原始文件名（含扩展名）。</summary>
        public string FileName { get; private set; } = null!;

        /// <summary>MIME 类型，下载时回写响应头。</summary>
        public string ContentType { get; private set; } = null!;

        /// <summary>文件字节数。</summary>
        public long SizeBytes { get; private set; }

        /// <summary>上传时间（UTC）。</summary>
        public DateTimeOffset UploadedAt { get; private set; }

        /// <summary>文件内容。</summary>
        public byte[] Content { get; private set; } = [];

        /// <summary>创建附件。文件名做长度截断，空内容直接拒绝。</summary>
        public static InvoiceAttachment Create(Guid invoiceId, string fileName, string? contentType, byte[] content)
        {
            if (invoiceId == Guid.Empty)
            {
                throw new ArgumentException("附件必须归属某张发票。");
            }

            if (content is null || content.Length == 0)
            {
                throw new ArgumentException("附件内容为空。");
            }

            var name = string.IsNullOrWhiteSpace(fileName) ? "未命名附件" : fileName.Trim();
            if (name.Length > 200)
            {
                name = name[^200..];
            }

            return new InvoiceAttachment(
                Guid.NewGuid(),
                invoiceId,
                name,
                string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType,
                content.LongLength,
                content);
        }
    }
}
