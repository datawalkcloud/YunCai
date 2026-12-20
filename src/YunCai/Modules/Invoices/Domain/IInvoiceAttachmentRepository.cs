namespace YunCai.Modules.Invoices.Domain
{
    /// <summary>
    /// 发票附件仓储。附件按发票归属，读取时一律带发票标识做越权隔离。
    /// </summary>
    public interface IInvoiceAttachmentRepository
    {
        /// <summary>列出某张发票的全部附件元数据（不含文件内容）。</summary>
        Task<IReadOnlyList<InvoiceAttachmentInfo>> ListByInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken = default);

        /// <summary>按发票标识批量统计附件数量（一次查询，供列表「附件(N)」用）；无附件的发票不出现在结果里。</summary>
        Task<Dictionary<Guid, int>> CountByInvoiceIdsAsync(IReadOnlyCollection<Guid> invoiceIds, CancellationToken cancellationToken = default);

        /// <summary>获取单个附件（含文件内容）。</summary>
        Task<InvoiceAttachment?> GetAsync(Guid invoiceId, Guid attachmentId, CancellationToken cancellationToken = default);

        /// <summary>新增附件。</summary>
        Task AddAsync(InvoiceAttachment attachment, CancellationToken cancellationToken = default);

        /// <summary>删除附件。</summary>
        void Remove(InvoiceAttachment attachment);

        /// <summary>提交工作单元。</summary>
        Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
    }
}
