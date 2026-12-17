namespace YunCai.Modules.Uninvoiced.Domain
{
    /// <summary>无票业务单据仓储。按账套隔离。</summary>
    public interface IUninvoicedDocRepository
    {
        /// <summary>按标识获取单据（含明细行，限定账套）。</summary>
        Task<UninvoicedDoc?> GetByIdAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default);

        /// <summary>按方向与业务日期区间获取单据（含明细行，按录入日期倒序）。</summary>
        Task<IReadOnlyList<UninvoicedDoc>> GetRangeAsync(
            Guid accountSetId,
            UninvoicedDirection? direction = null,
            DateOnly? startDate = null,
            DateOnly? endDate = null,
            UninvoicedStatus? status = null,
            CancellationToken cancellationToken = default);

        /// <summary>新增单据。</summary>
        Task AddAsync(UninvoicedDoc doc, CancellationToken cancellationToken = default);

        /// <summary>删除单据（明细行级联清除）。</summary>
        void Remove(UninvoicedDoc doc);

        /// <summary>
        /// 标记单据为已修改，使其变更能被提交。
        /// 列表查询走 AsNoTracking，实体不被上下文跟踪，自愈等非跟踪场景下
        /// 必须先 Attach 再置为 Modified，否则 SaveChanges 检测不到变更。
        /// </summary>
        void Update(UninvoicedDoc doc);

        /// <summary>提交工作单元。</summary>
        Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// 开启一个数据库事务。生成凭证 / 撤销入账要把「写凭证」与「回写单据」放进同一事务，
        /// 用 <c>await using</c> 包裹，未显式 <see cref="IDocUnitOfWork.CommitAsync"/> 即整体回滚，
        /// 避免出现凭证已入账而单据仍显示未入账的半截状态（再次操作会重复入账）。
        /// 须与凭证仓储共用同一 <c>AppDbContext</c>，否则事务罩不住凭证那一侧。
        /// </summary>
        Task<IDocUnitOfWork> BeginUnitOfWorkAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// 原子地把「未入账」单据置为「已入账」并回填凭证标识：仅当该单据仍处于未入账时才生效。
        /// 返回受影响行数，0 表示已被并发请求处理过，据此拒绝重复出票。条件更新在数据库层比对状态，
        /// 不依赖实体状态令牌，也就不影响列表查询里指向已删凭证的自愈回退。
        /// </summary>
        Task<int> MarkPostedIfPendingAsync(Guid accountSetId, Guid docId, Guid voucherId, CancellationToken cancellationToken = default);
    }

    /// <summary>一次数据库事务的句柄：提交后生效，Dispose 未提交即回滚。</summary>
    public interface IDocUnitOfWork : IAsyncDisposable
    {
        /// <summary>提交事务。</summary>
        Task CommitAsync(CancellationToken cancellationToken = default);
    }
}
