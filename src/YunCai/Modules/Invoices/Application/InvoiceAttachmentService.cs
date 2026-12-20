using YunCai.Modules.Invoices.Domain;

namespace YunCai.Modules.Invoices.Application
{
    /// <summary>
    /// 发票附件应用服务：上传、列举、下载、删除发票留存单据影像。
    /// 附件按发票归属，操作前先校验发票存在且属于当前账套（越权隔离）。
    /// </summary>
    public sealed class InvoiceAttachmentService
    {
        /// <summary>单个附件上限 20 MB，与录入界面提示及控制器上传上限保持一致。</summary>
        public const long MaxAttachmentBytes = 20 * 1024 * 1024;

        private readonly IInvoiceRepository _invoiceRepository;
        private readonly IInvoiceAttachmentRepository _attachmentRepository;

        public InvoiceAttachmentService(IInvoiceRepository invoiceRepository, IInvoiceAttachmentRepository attachmentRepository)
        {
            _invoiceRepository = invoiceRepository;
            _attachmentRepository = attachmentRepository;
        }

        /// <summary>列出某张发票的附件元数据。</summary>
        public async Task<IReadOnlyList<InvoiceAttachmentDto>> ListAsync(Guid accountSetId, Guid invoiceId, CancellationToken cancellationToken = default)
        {
            await EnsureInvoiceExistsAsync(accountSetId, invoiceId, cancellationToken);
            var items = await _attachmentRepository.ListByInvoiceAsync(invoiceId, cancellationToken);
            return items.Select(InvoiceAttachmentDto.FromDomain).ToList();
        }

        /// <summary>上传一个附件；返回落库后的元数据。</summary>
        public async Task<InvoiceAttachmentDto> UploadAsync(
            Guid accountSetId,
            Guid invoiceId,
            string fileName,
            string? contentType,
            byte[] content,
            CancellationToken cancellationToken = default)
        {
            await EnsureInvoiceExistsAsync(accountSetId, invoiceId, cancellationToken);

            if (content is null || content.Length == 0)
            {
                throw new InvoiceException("附件内容为空，请重新选择文件。");
            }

            if (content.LongLength > MaxAttachmentBytes)
            {
                throw new InvoiceException($"附件「{fileName}」超过 20 MB，请压缩后再上传。");
            }

            InvoiceAttachment attachment;
            try
            {
                attachment = InvoiceAttachment.Create(invoiceId, fileName, contentType, content);
            }
            catch (ArgumentException ex)
            {
                throw new InvoiceException(ex.Message);
            }

            await _attachmentRepository.AddAsync(attachment, cancellationToken);
            await _attachmentRepository.SaveChangesAsync(cancellationToken);

            return InvoiceAttachmentDto.FromDomain(
                new InvoiceAttachmentInfo(attachment.Id, attachment.InvoiceId, attachment.FileName, attachment.ContentType, attachment.SizeBytes, attachment.UploadedAt));
        }

        /// <summary>下载一个附件，返回文件流与下载所需元信息（可 seek，支持 Range 预览）；不存在时返回 null。</summary>
        public async Task<(InvoiceAttachment Attachment, Stream Content)?> DownloadAsync(
            Guid accountSetId,
            Guid invoiceId,
            Guid attachmentId,
            CancellationToken cancellationToken = default)
        {
            await EnsureInvoiceExistsAsync(accountSetId, invoiceId, cancellationToken);
            var attachment = await _attachmentRepository.GetAsync(invoiceId, attachmentId, cancellationToken);
            // 交给控制器以 File(stream) 流式写出响应体；byte[] 由 EF 物化，包装成只读流避免再拷贝一份。
            return attachment is null ? null : (attachment, new MemoryStream(attachment.Content, writable: false));
        }

        /// <summary>删除一个附件；不存在时静默返回 false。</summary>
        public async Task<bool> DeleteAsync(Guid accountSetId, Guid invoiceId, Guid attachmentId, CancellationToken cancellationToken = default)
        {
            await EnsureInvoiceExistsAsync(accountSetId, invoiceId, cancellationToken);

            var attachment = await _attachmentRepository.GetAsync(invoiceId, attachmentId, cancellationToken);
            if (attachment is null)
            {
                return false;
            }

            _attachmentRepository.Remove(attachment);
            await _attachmentRepository.SaveChangesAsync(cancellationToken);
            return true;
        }

        private async Task EnsureInvoiceExistsAsync(Guid accountSetId, Guid invoiceId, CancellationToken cancellationToken)
        {
            var invoice = await _invoiceRepository.GetByIdAsync(accountSetId, invoiceId, cancellationToken);
            if (invoice is null)
            {
                throw new InvoiceException("发票不存在或不属于当前账套。");
            }
        }
    }
}
