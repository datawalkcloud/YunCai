using YunCai.Modules.Invoices.Domain;
using YunCai.SharedKernel.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace YunCai.Modules.Invoices.Infrastructure
{
    /// <summary>基于 EF Core 的发票凭证模板仓储实现，按账套隔离。</summary>
    public class InvoiceVoucherTemplateRepository : IInvoiceVoucherTemplateRepository
    {
        private readonly AppDbContext _context;

        public InvoiceVoucherTemplateRepository(AppDbContext context)
        {
            _context = context;
        }

        public Task<InvoiceVoucherTemplate?> GetByIdAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            return _context.InvoiceVoucherTemplates
                .FirstOrDefaultAsync(t => t.AccountSetId == accountSetId && t.Id == id, cancellationToken);
        }

        public async Task<IReadOnlyList<InvoiceVoucherTemplate>> GetAllAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            var list = await _context.InvoiceVoucherTemplates
                .AsNoTracking()
                .Where(t => t.AccountSetId == accountSetId)
                .ToListAsync(cancellationToken);

            // 匹配择一按「优先级升序、命中得分降序」在应用层完成，这里只按优先级、名称稳定排序供列表展示。
            return list
                .OrderBy(t => t.Priority)
                .ThenBy(t => t.Name, StringComparer.Ordinal)
                .ToList();
        }

        public Task<bool> ExistsByNameAsync(Guid accountSetId, string name, Guid? excludeId = null, CancellationToken cancellationToken = default)
        {
            return _context.InvoiceVoucherTemplates.AnyAsync(
                t => t.AccountSetId == accountSetId
                     && t.Name == name
                     && (excludeId == null || t.Id != excludeId),
                cancellationToken);
        }

        public async Task AddAsync(InvoiceVoucherTemplate template, CancellationToken cancellationToken = default)
        {
            await _context.InvoiceVoucherTemplates.AddAsync(template, cancellationToken);
        }

        public void Remove(InvoiceVoucherTemplate template)
        {
            _context.InvoiceVoucherTemplates.Remove(template);
        }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            return _context.SaveChangesAsync(cancellationToken);
        }
    }
}
