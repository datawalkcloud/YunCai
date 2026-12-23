using YunCai.Modules.Invoices.Domain;
using YunCai.SharedKernel.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace YunCai.Modules.Invoices.Infrastructure
{
    /// <summary>发票仓储实现（含明细行加载）。</summary>
    public class InvoiceRepository : IInvoiceRepository
    {
        private readonly AppDbContext _context;

        public InvoiceRepository(AppDbContext context)
        {
            _context = context;
        }

        public Task<Invoice?> GetByIdAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            return _context.Invoices
                .Include(i => i.Lines)
                .FirstOrDefaultAsync(i => i.AccountSetId == accountSetId && i.Id == id, cancellationToken);
        }

        public async Task<IReadOnlyList<Invoice>> GetRangeAsync(
            Guid accountSetId,
            InvoiceDirection direction,
            DateOnly? startDate = null,
            DateOnly? endDate = null,
            InvoiceStatus? status = null,
            CancellationToken cancellationToken = default)
        {
            var query = _context.Invoices.AsNoTracking()
                .Include(i => i.Lines)
                .Where(i => i.AccountSetId == accountSetId && i.Direction == direction);
            if (startDate is { } st)
            {
                query = query.Where(i => i.IssueDate >= st);
            }

            if (endDate is { } en)
            {
                query = query.Where(i => i.IssueDate <= en);
            }

            if (status is { } stat)
            {
                query = query.Where(i => i.Status == stat);
            }

            var list = await query.OrderByDescending(i => i.InputDate).ToListAsync(cancellationToken);
            return list;
        }

        public Task<bool> ExistsByInvoiceNoAsync(Guid accountSetId, InvoiceDirection direction, string invoiceNo, Guid? excludeId = null, CancellationToken cancellationToken = default)
        {
            return _context.Invoices
                .AnyAsync(i => i.AccountSetId == accountSetId && i.Direction == direction && i.InvoiceNo == invoiceNo && (excludeId == null || i.Id != excludeId), cancellationToken);
        }

        public async Task<IReadOnlyList<string>> FindExistingInvoiceNosAsync(
            Guid accountSetId, InvoiceDirection direction, IReadOnlyList<string> invoiceNos,
            CancellationToken cancellationToken = default)
        {
            return await _context.Invoices.AsNoTracking()
                .Where(i => i.AccountSetId == accountSetId
                            && i.Direction == direction
                            && invoiceNos.Contains(i.InvoiceNo))
                .Select(i => i.InvoiceNo)
                .ToListAsync(cancellationToken);
        }

        public async Task AddAsync(Invoice invoice, CancellationToken cancellationToken = default)
        {
            await _context.Invoices.AddAsync(invoice, cancellationToken);
        }

        /// <summary>票号唯一索引名（EF 默认按属性命名，迁移已固化，设计文档 §7.3）。</summary>
        private const string InvoiceNoUniqueIndex = "IX_invoices_account_set_id_direction_invoice_no";

        public async Task<bool> TryAddAndSaveAsync(Invoice invoice, CancellationToken cancellationToken = default)
        {
            await _context.Invoices.AddAsync(invoice, cancellationToken);
            try
            {
                await _context.SaveChangesAsync(cancellationToken);
                return true;
            }
            catch (DbUpdateException ex) when (IsInvoiceNoUniqueViolation(ex))
            {
                // EF 在 SaveChanges 失败后仍跟踪 Added 实体，必须显式分离，避免残行进入下一票提交。
                _context.Invoices.Remove(invoice);
                return false;
            }
            catch (DbUpdateException)
            {
                _context.Invoices.Remove(invoice);
                throw;
            }
        }

        /// <summary>只把该票号唯一索引的 23505 映射为重复；其他约束冲突一律不算。</summary>
        private static bool IsInvoiceNoUniqueViolation(DbUpdateException ex)
        {
            var inner = ex.InnerException;
            while (inner is not null)
            {
                if (inner is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: InvoiceNoUniqueIndex })
                {
                    return true;
                }

                inner = inner.InnerException;
            }

            return false;
        }

        public void Remove(Invoice invoice)
        {
            _context.Invoices.Remove(invoice);
        }

        public void Update(Invoice invoice)
        {
            var entry = _context.Entry(invoice);
            if (entry.State == EntityState.Detached)
            {
                _context.Invoices.Attach(invoice);
            }

            entry.State = EntityState.Modified;
        }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            return _context.SaveChangesAsync(cancellationToken);
        }

        public async Task EnsureTransactionAsync(CancellationToken cancellationToken = default)
        {
            if (_context.Database.CurrentTransaction is null)
            {
                await _context.Database.BeginTransactionAsync(cancellationToken);
            }
        }

        public async Task CommitTransactionAsync(CancellationToken cancellationToken = default)
        {
            if (_context.Database.CurrentTransaction is not null)
            {
                await _context.Database.CommitTransactionAsync(cancellationToken);
            }
        }

        public async Task RollbackTransactionAsync(CancellationToken cancellationToken = default)
        {
            if (_context.Database.CurrentTransaction is not null)
            {
                await _context.Database.RollbackTransactionAsync(cancellationToken);
            }
        }

        public Task LockForUpdateAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            // PostgreSQL：事务内加行锁，并发请求串行到本事务提交，后到者重读即见「已入账」。
            // SQLite（内存测试库）不支持 FOR UPDATE——重复出票改由发票的乐观并发令牌（booking_version）在 SaveChanges 处拦截。
            if (!_context.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) ?? false)
            {
                return Task.CompletedTask;
            }

            return _context.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM invoices WHERE account_set_id = {accountSetId} AND id = {id} FOR UPDATE",
                cancellationToken);
        }
    }
}
