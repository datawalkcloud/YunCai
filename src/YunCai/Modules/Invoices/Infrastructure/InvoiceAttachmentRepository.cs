using YunCai.Modules.Invoices.Domain;
using YunCai.SharedKernel.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace YunCai.Modules.Invoices.Infrastructure
{
    /// <summary>基于 EF Core 的发票附件仓储实现。</summary>
    public class InvoiceAttachmentRepository : IInvoiceAttachmentRepository
    {
        private readonly AppDbContext _context;

        public InvoiceAttachmentRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task<IReadOnlyList<InvoiceAttachmentInfo>> ListByInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken = default)
        {
            // 列表只取元数据，避免把大文件读进内存。上传时间在内存里排序：
            // SQLite 不支持按 DateTimeOffset 排序（集成测试环境会 500），PG 下也保持同样的顺序。
            var items = await _context.InvoiceAttachments
                .AsNoTracking()
                .Where(a => a.InvoiceId == invoiceId)
                .Select(a => new InvoiceAttachmentInfo(a.Id, a.InvoiceId, a.FileName, a.ContentType, a.SizeBytes, a.UploadedAt))
                .ToListAsync(cancellationToken);
            return items.OrderBy(a => a.UploadedAt).ToList();
        }

        public async Task<Dictionary<Guid, int>> CountByInvoiceIdsAsync(IReadOnlyCollection<Guid> invoiceIds, CancellationToken cancellationToken = default)
        {
            if (invoiceIds.Count == 0)
            {
                return [];
            }

            // 一次分组统计，避免逐张发票 N+1；无附件的发票不出现在字典里。
            var rows = await _context.InvoiceAttachments
                .AsNoTracking()
                .Where(a => invoiceIds.Contains(a.InvoiceId))
                .GroupBy(a => a.InvoiceId)
                .Select(g => new { InvoiceId = g.Key, Count = g.Count() })
                .ToListAsync(cancellationToken);
            return rows.ToDictionary(r => r.InvoiceId, r => r.Count);
        }

        public Task<InvoiceAttachment?> GetAsync(Guid invoiceId, Guid attachmentId, CancellationToken cancellationToken = default)
        {
            return _context.InvoiceAttachments
                .AsNoTracking()
                .SingleOrDefaultAsync(a => a.InvoiceId == invoiceId && a.Id == attachmentId, cancellationToken);
        }

        public async Task AddAsync(InvoiceAttachment attachment, CancellationToken cancellationToken = default)
        {
            await _context.InvoiceAttachments.AddAsync(attachment, cancellationToken);
        }

        public void Remove(InvoiceAttachment attachment)
        {
            _context.InvoiceAttachments.Remove(attachment);
        }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            return _context.SaveChangesAsync(cancellationToken);
        }
    }
}
