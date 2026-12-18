namespace YunCai.Modules.Invoices.Domain
{
    /// <summary>
    /// 发票凭证模板仓储。以 <see cref="InvoiceVoucherTemplate"/> 为单位持久化访问，按账套隔离。
    /// </summary>
    public interface IInvoiceVoucherTemplateRepository
    {
        /// <summary>按标识获取模板（限定账套）。</summary>
        Task<InvoiceVoucherTemplate?> GetByIdAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default);

        /// <summary>获取指定账套的全部模板（按优先级、名称排列）。</summary>
        Task<IReadOnlyList<InvoiceVoucherTemplate>> GetAllAsync(Guid accountSetId, CancellationToken cancellationToken = default);

        /// <summary>判断同一账套内是否已存在同名模板（可排除指定标识，供改名 / 新建校验）。</summary>
        Task<bool> ExistsByNameAsync(Guid accountSetId, string name, Guid? excludeId = null, CancellationToken cancellationToken = default);

        /// <summary>新增模板。</summary>
        Task AddAsync(InvoiceVoucherTemplate template, CancellationToken cancellationToken = default);

        /// <summary>删除模板。</summary>
        void Remove(InvoiceVoucherTemplate template);

        /// <summary>提交工作单元。</summary>
        Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
    }
}
