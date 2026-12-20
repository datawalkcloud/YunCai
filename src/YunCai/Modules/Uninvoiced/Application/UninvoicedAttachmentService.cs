using YunCai.Modules.Uninvoiced.Domain;

namespace YunCai.Modules.Uninvoiced.Application
{
    /// <summary>
    /// 无票业务附件应用服务：上传、列举、下载、删除单据留存的记账依据影像。
    /// 附件按单据归属，操作前先校验单据存在且属于当前账套（越权隔离）。
    /// </summary>
    public sealed class UninvoicedAttachmentService
    {
        /// <summary>单个附件上限 20 MB，与录入界面提示及控制器上传上限保持一致。</summary>
        public const long MaxAttachmentBytes = 20 * 1024 * 1024;

        private readonly IUninvoicedDocRepository _docRepository;
        private readonly IUninvoicedAttachmentRepository _attachmentRepository;

        public UninvoicedAttachmentService(IUninvoicedDocRepository docRepository, IUninvoicedAttachmentRepository attachmentRepository)
        {
            _docRepository = docRepository;
            _attachmentRepository = attachmentRepository;
        }

        /// <summary>列出某张单据的附件元数据。</summary>
        public async Task<IReadOnlyList<UninvoicedAttachmentDto>> ListAsync(Guid accountSetId, Guid docId, CancellationToken cancellationToken = default)
        {
            await EnsureDocExistsAsync(accountSetId, docId, cancellationToken);
            var items = await _attachmentRepository.ListByDocAsync(docId, cancellationToken);
            return items.Select(UninvoicedAttachmentDto.FromDomain).ToList();
        }

        /// <summary>上传一个附件；返回落库后的元数据。</summary>
        public async Task<UninvoicedAttachmentDto> UploadAsync(
            Guid accountSetId,
            Guid docId,
            string fileName,
            string? contentType,
            byte[] content,
            CancellationToken cancellationToken = default)
        {
            await EnsureDocExistsAsync(accountSetId, docId, cancellationToken);

            if (content is null || content.Length == 0)
            {
                throw new UninvoicedException("附件内容为空，请重新选择文件。");
            }

            if (content.LongLength > MaxAttachmentBytes)
            {
                throw new UninvoicedException($"附件「{fileName}」超过 20 MB，请压缩后再上传。");
            }

            UninvoicedAttachment attachment;
            try
            {
                attachment = UninvoicedAttachment.Create(docId, fileName, contentType, content);
            }
            catch (ArgumentException ex)
            {
                throw new UninvoicedException(ex.Message);
            }

            await _attachmentRepository.AddAsync(attachment, cancellationToken);
            await _attachmentRepository.SaveChangesAsync(cancellationToken);

            return UninvoicedAttachmentDto.FromDomain(
                new UninvoicedAttachmentInfo(attachment.Id, attachment.DocId, attachment.FileName, attachment.ContentType, attachment.SizeBytes, attachment.UploadedAt));
        }

        /// <summary>下载一个附件，返回文件流与下载所需元信息（可 seek，支持 Range 预览）；不存在时返回 null。</summary>
        public async Task<(UninvoicedAttachment Attachment, Stream Content)?> DownloadAsync(
            Guid accountSetId,
            Guid docId,
            Guid attachmentId,
            CancellationToken cancellationToken = default)
        {
            await EnsureDocExistsAsync(accountSetId, docId, cancellationToken);
            var attachment = await _attachmentRepository.GetAsync(docId, attachmentId, cancellationToken);
            // 交给控制器以 File(stream) 流式写出响应体；byte[] 由 EF 物化，包装成只读流避免再拷贝一份。
            return attachment is null ? null : (attachment, new MemoryStream(attachment.Content, writable: false));
        }

        /// <summary>删除一个附件；不存在时静默返回 false。</summary>
        public async Task<bool> DeleteAsync(Guid accountSetId, Guid docId, Guid attachmentId, CancellationToken cancellationToken = default)
        {
            await EnsureDocExistsAsync(accountSetId, docId, cancellationToken);

            var attachment = await _attachmentRepository.GetAsync(docId, attachmentId, cancellationToken);
            if (attachment is null)
            {
                return false;
            }

            _attachmentRepository.Remove(attachment);
            await _attachmentRepository.SaveChangesAsync(cancellationToken);
            return true;
        }

        private async Task EnsureDocExistsAsync(Guid accountSetId, Guid docId, CancellationToken cancellationToken)
        {
            var doc = await _docRepository.GetByIdAsync(accountSetId, docId, cancellationToken);
            if (doc is null)
            {
                throw new UninvoicedException("无票单据不存在或不属于当前账套。");
            }
        }
    }
}
