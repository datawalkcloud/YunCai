using YunCai.Modules.Uninvoiced.Domain;
using YunCai.SharedKernel.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace YunCai.Modules.Uninvoiced.Infrastructure
{
    /// <summary>无票业务单据仓储实现（含明细行加载）。</summary>
    public class UninvoicedDocRepository : IUninvoicedDocRepository
    {
        private readonly AppDbContext _context;

        public UninvoicedDocRepository(AppDbContext context)
        {
            _context = context;
        }

        public Task<UninvoicedDoc?> GetByIdAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            return _context.UninvoicedDocs
                .Include(d => d.Lines)
                .FirstOrDefaultAsync(d => d.AccountSetId == accountSetId && d.Id == id, cancellationToken);
        }

        public async Task<IReadOnlyList<UninvoicedDoc>> GetRangeAsync(
            Guid accountSetId,
            UninvoicedDirection? direction = null,
            DateOnly? startDate = null,
            DateOnly? endDate = null,
            UninvoicedStatus? status = null,
            CancellationToken cancellationToken = default)
        {
            var query = _context.UninvoicedDocs.AsNoTracking()
                .Include(d => d.Lines)
                .Where(d => d.AccountSetId == accountSetId);

            if (direction is { } dir)
            {
                query = query.Where(d => d.Direction == dir);
            }

            if (startDate is { } st)
            {
                query = query.Where(d => d.BizDate >= st);
            }

            if (endDate is { } en)
            {
                query = query.Where(d => d.BizDate <= en);
            }

            if (status is { } stat)
            {
                query = query.Where(d => d.Status == stat);
            }

            var list = await query
                .OrderByDescending(d => d.TaxPeriod)
                .ThenByDescending(d => d.InputDate)
                .ToListAsync(cancellationToken);
            return list;
        }

        public async Task AddAsync(UninvoicedDoc doc, CancellationToken cancellationToken = default)
        {
            await _context.UninvoicedDocs.AddAsync(doc, cancellationToken);
        }

        public void Remove(UninvoicedDoc doc)
        {
            _context.UninvoicedDocs.Remove(doc);
        }

        public void Update(UninvoicedDoc doc)
        {
            var entry = _context.Entry(doc);
            if (entry.State == EntityState.Detached)
            {
                _context.UninvoicedDocs.Attach(doc);
            }

            entry.State = EntityState.Modified;
        }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            return _context.SaveChangesAsync(cancellationToken);
        }

        public async Task<IDocUnitOfWork> BeginUnitOfWorkAsync(CancellationToken cancellationToken = default)
        {
            var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
            return new DocUnitOfWork(transaction);
        }

        public Task<int> MarkPostedIfPendingAsync(Guid accountSetId, Guid docId, Guid voucherId, CancellationToken cancellationToken = default)
        {
            // 条件更新：WHERE 里带上「仍为未入账」，两个并发请求只有一个能命中，另一个受影响 0 行被拒。
            return _context.UninvoicedDocs
                .Where(d => d.AccountSetId == accountSetId && d.Id == docId && d.Status == UninvoicedStatus.Pending)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(d => d.Status, UninvoicedStatus.Posted)
                    .SetProperty(d => d.VoucherId, voucherId),
                    cancellationToken);
        }

        /// <summary>把 EF 事务句柄包成领域层可见的轻量工作单元，避免领域接口暴露持久化类型。</summary>
        private sealed class DocUnitOfWork(IDbContextTransaction transaction) : IDocUnitOfWork
        {
            public Task CommitAsync(CancellationToken cancellationToken = default)
                => transaction.CommitAsync(cancellationToken);

            public ValueTask DisposeAsync() => transaction.DisposeAsync();
        }
    }
}
