namespace YunCai.Modules.Uninvoiced.Domain
{
    /// <summary>
    /// 无票业务附件仓储。附件按单据归属，读取时一律带单据标识做越权隔离。
    /// </summary>
    public interface IUninvoicedAttachmentRepository
    {
        /// <summary>列出某张单据的全部附件元数据（不含文件内容）。</summary>
        Task<IReadOnlyList<UninvoicedAttachmentInfo>> ListByDocAsync(Guid docId, CancellationToken cancellationToken = default);

        /// <summary>按单据标识批量统计附件数量（一次查询，供列表「附件(N)」用）；无附件的单据不出现在结果里。</summary>
        Task<Dictionary<Guid, int>> CountByDocIdsAsync(IReadOnlyCollection<Guid> docIds, CancellationToken cancellationToken = default);

        /// <summary>获取单个附件（含文件内容）。</summary>
        Task<UninvoicedAttachment?> GetAsync(Guid docId, Guid attachmentId, CancellationToken cancellationToken = default);

        /// <summary>新增附件。</summary>
        Task AddAsync(UninvoicedAttachment attachment, CancellationToken cancellationToken = default);

        /// <summary>删除附件。</summary>
        void Remove(UninvoicedAttachment attachment);

        /// <summary>提交工作单元。</summary>
        Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
    }
}
