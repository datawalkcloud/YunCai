using YunCai.Modules.Settlement.Domain;
using YunCai.SharedKernel.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace YunCai.Modules.Settlement.Infrastructure
{
    /// <summary>基于 EF Core 的核销单仓储实现。</summary>
    public class SettlementRepository : ISettlementRepository
    {
        private readonly AppDbContext _context;

        public SettlementRepository(AppDbContext context)
        {
            _context = context;
        }

        public Task<SettlementRecord?> GetByIdAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            return _context.Settlements
                .Include(s => s.Allocations)
                .SingleOrDefaultAsync(s => s.AccountSetId == accountSetId && s.Id == id, cancellationToken);
        }

        public async Task<IReadOnlyList<SettlementRecord>> GetAllAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            return await _context.Settlements
                .AsNoTracking()
                .Include(s => s.Allocations)
                .Where(s => s.AccountSetId == accountSetId)
                .OrderByDescending(s => s.Date)
                .ThenByDescending(s => s.Id)
                .ToListAsync(cancellationToken);
        }

        public async Task AddAsync(SettlementRecord record, CancellationToken cancellationToken = default)
        {
            var entry = _context.Entry(record);
            if (entry.State != EntityState.Detached)
            {
                return;
            }

            await _context.Settlements.AddAsync(record, cancellationToken);
        }

        public void Remove(SettlementRecord record)
        {
            _context.Settlements.Remove(record);
        }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            return _context.SaveChangesAsync(cancellationToken);
        }
    }
}
