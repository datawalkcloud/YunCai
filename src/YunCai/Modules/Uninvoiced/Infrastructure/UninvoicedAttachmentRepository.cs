using YunCai.Modules.Uninvoiced.Domain;
using YunCai.SharedKernel.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace YunCai.Modules.Uninvoiced.Infrastructure
{
    /// <summary>基于 EF Core 的无票业务附件仓储实现。</summary>
    public class UninvoicedAttachmentRepository : IUninvoicedAttachmentRepository
    {
        private readonly AppDbContext _context;

        public UninvoicedAttachmentRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task<IReadOnlyList<UninvoicedAttachmentInfo>> ListByDocAsync(Guid docId, CancellationToken cancellationToken = default)
        {
            // 列表只取元数据，避免把大文件读进内存。上传时间在内存里排序：
            // SQLite 不支持按 DateTimeOffset 排序（集成测试环境会 500），PG 下也保持同样的顺序。
            var items = await _context.UninvoicedAttachments
                .AsNoTracking()
                .Where(a => a.DocId == docId)
                .Select(a => new UninvoicedAttachmentInfo(a.Id, a.DocId, a.FileName, a.ContentType, a.SizeBytes, a.UploadedAt))
                .ToListAsync(cancellationToken);
            return items.OrderBy(a => a.UploadedAt).ToList();
        }

        public async Task<Dictionary<Guid, int>> CountByDocIdsAsync(IReadOnlyCollection<Guid> docIds, CancellationToken cancellationToken = default)
        {
            if (docIds.Count == 0)
            {
                return [];
            }

            var rows = await _context.UninvoicedAttachments
                .AsNoTracking()
                .Where(a => docIds.Contains(a.DocId))
                .GroupBy(a => a.DocId)
                .Select(g => new { DocId = g.Key, Count = g.Count() })
                .ToListAsync(cancellationToken);
            return rows.ToDictionary(r => r.DocId, r => r.Count);
        }

        public Task<UninvoicedAttachment?> GetAsync(Guid docId, Guid attachmentId, CancellationToken cancellationToken = default)
        {
            return _context.UninvoicedAttachments
                .AsNoTracking()
                .SingleOrDefaultAsync(a => a.DocId == docId && a.Id == attachmentId, cancellationToken);
        }

        public async Task AddAsync(UninvoicedAttachment attachment, CancellationToken cancellationToken = default)
        {
            await _context.UninvoicedAttachments.AddAsync(attachment, cancellationToken);
        }

        public void Remove(UninvoicedAttachment attachment)
        {
            _context.UninvoicedAttachments.Remove(attachment);
        }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            return _context.SaveChangesAsync(cancellationToken);
        }
    }
}
