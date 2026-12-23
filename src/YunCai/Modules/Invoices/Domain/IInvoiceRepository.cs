namespace YunCai.Modules.Invoices.Domain
{
    /// <summary>发票仓储。按账套隔离。</summary>
    public interface IInvoiceRepository
    {
        /// <summary>按标识获取发票（含明细行，限定账套）。</summary>
        Task<Invoice?> GetByIdAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default);

        /// <summary>按方向与日期区间获取发票（含明细行，按录入日期倒序）。</summary>
        Task<IReadOnlyList<Invoice>> GetRangeAsync(
            Guid accountSetId,
            InvoiceDirection direction,
            DateOnly? startDate = null,
            DateOnly? endDate = null,
            InvoiceStatus? status = null,
            CancellationToken cancellationToken = default);

        /// <summary>判断同一账套同一方向内是否已存在同发票号（可排除指定标识）。</summary>
        Task<bool> ExistsByInvoiceNoAsync(Guid accountSetId, InvoiceDirection direction, string invoiceNo, Guid? excludeId = null, CancellationToken cancellationToken = default);

        /// <summary>批量查询当前账套该方向下已存在的发票号码。</summary>
        Task<IReadOnlyList<string>> FindExistingInvoiceNosAsync(Guid accountSetId, InvoiceDirection direction, IReadOnlyList<string> invoiceNos, CancellationToken cancellationToken = default);

        /// <summary>新增发票。</summary>
        Task AddAsync(Invoice invoice, CancellationToken cancellationToken = default);

        /// <summary>
        /// 新增并提交一次工作单元（识别导入逐票落库用）。
        /// 仅当冲突来自「账套+方向+票号」唯一索引时返回 false（实体已分离，不再出现在后续提交）；
        /// 其他数据库异常原样上抛。数据库异常类型只在 Infrastructure 解释，Application 不感知。
        /// </summary>
        Task<bool> TryAddAndSaveAsync(Invoice invoice, CancellationToken cancellationToken = default);

        /// <summary>删除发票（明细行级联清除）。</summary>
        void Remove(Invoice invoice);

        /// <summary>
        /// 标记发票为已修改，使其变更能被提交。
        /// 列表查询走 AsNoTracking，实体不被上下文跟踪，自愈等非跟踪场景下
        /// 必须先 Attach 再置为 Modified，否则 SaveChanges 检测不到变更。
        /// </summary>
        void Update(Invoice invoice);

        /// <summary>提交工作单元。</summary>
        Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// 为「读取发票状态 → 生成凭证 → 回写已入账」这段流程开启一次事务。
        /// 与凭证仓储共用同一请求作用域内的 DbContext，故本事务同时覆盖凭证写入。
        /// 已处于事务中时不重复开启（供批量出票复用外层事务）。
        /// </summary>
        Task EnsureTransactionAsync(CancellationToken cancellationToken = default);

        /// <summary>提交当前事务（无活动事务时为空操作）。</summary>
        Task CommitTransactionAsync(CancellationToken cancellationToken = default);

        /// <summary>回滚当前事务（无活动事务时为空操作）。</summary>
        Task RollbackTransactionAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// 对指定发票行加数据库行锁（<c>SELECT … FOR UPDATE</c>），须在本仓储开启的事务内调用。
        /// 并发请求处理同一张发票时在此串行：先到者提交后，后到者读到已入账状态即被拒，杜绝重复生成凭证。
        /// </summary>
        Task LockForUpdateAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default);
    }
}
