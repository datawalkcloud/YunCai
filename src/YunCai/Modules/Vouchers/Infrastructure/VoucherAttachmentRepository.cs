using YunCai.Modules.Vouchers.Domain;
using YunCai.SharedKernel.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace YunCai.Modules.Vouchers.Infrastructure
{
    /// <summary>基于 EF Core 的凭证附件仓储实现。</summary>
    public class VoucherAttachmentRepository : IVoucherAttachmentRepository
    {
        private readonly AppDbContext _context;

        public VoucherAttachmentRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task<IReadOnlyList<VoucherAttachmentInfo>> ListByVoucherAsync(Guid voucherId, CancellationToken cancellationToken = default)
        {
            // 列表只取元数据，避免把大文件读进内存。上传时间在内存里排序：
            // SQLite 不支持按 DateTimeOffset 排序（集成测试环境会 500），PG 下也保持同样的顺序。
            var items = await _context.VoucherAttachments
                .AsNoTracking()
                .Where(a => a.VoucherId == voucherId)
                .Select(a => new VoucherAttachmentInfo(a.Id, a.VoucherId, a.FileName, a.ContentType, a.SizeBytes, a.UploadedAt))
                .ToListAsync(cancellationToken);
            return items.OrderBy(a => a.UploadedAt).ToList();
        }

        public async Task<int> CountByVoucherAsync(Guid voucherId, CancellationToken cancellationToken = default)
        {
            return await _context.VoucherAttachments
                .AsNoTracking()
                .CountAsync(a => a.VoucherId == voucherId, cancellationToken);
        }

        public Task<VoucherAttachment?> GetAsync(Guid voucherId, Guid attachmentId, CancellationToken cancellationToken = default)
        {
            return _context.VoucherAttachments
                .AsNoTracking()
                .SingleOrDefaultAsync(a => a.VoucherId == voucherId && a.Id == attachmentId, cancellationToken);
        }

        public async Task AddAsync(VoucherAttachment attachment, CancellationToken cancellationToken = default)
        {
            await _context.VoucherAttachments.AddAsync(attachment, cancellationToken);
        }

        public void Remove(VoucherAttachment attachment)
        {
            _context.VoucherAttachments.Remove(attachment);
        }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            return _context.SaveChangesAsync(cancellationToken);
        }
    }
}
