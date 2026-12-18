using YunCai.Modules.Closing.Domain;
using YunCai.SharedKernel.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace YunCai.Modules.Closing.Infrastructure
{
    /// <summary>基于 EF Core 的预提 / 摊销计划仓储实现。</summary>
    public class AmortizationPlanRepository : IAmortizationPlanRepository
    {
        private readonly AppDbContext _context;

        public AmortizationPlanRepository(AppDbContext context)
        {
            _context = context;
        }

        public Task<AmortizationPlan?> GetByIdAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            return _context.AmortizationPlans
                .Include(p => p.Runs)
                .SingleOrDefaultAsync(p => p.AccountSetId == accountSetId && p.Id == id, cancellationToken);
        }

        public async Task<IReadOnlyList<AmortizationPlan>> GetAllAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            return await _context.AmortizationPlans
                .AsNoTracking()
                .Include(p => p.Runs)
                .Where(p => p.AccountSetId == accountSetId)
                .OrderBy(p => p.Name)
                .ToListAsync(cancellationToken);
        }

        public Task<bool> ExistsByNameAsync(Guid accountSetId, string name, Guid? excludeId = null, CancellationToken cancellationToken = default)
        {
            return _context.AmortizationPlans.AnyAsync(
                p => p.AccountSetId == accountSetId
                     && p.Name == name
                     && (excludeId == null || p.Id != excludeId),
                cancellationToken);
        }

        public async Task AddAsync(AmortizationPlan plan, CancellationToken cancellationToken = default)
        {
            var entry = _context.Entry(plan);
            if (entry.State != EntityState.Detached)
            {
                return;
            }

            await _context.AmortizationPlans.AddAsync(plan, cancellationToken);
        }

        public void Remove(AmortizationPlan plan)
        {
            _context.AmortizationPlans.Remove(plan);
        }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            return _context.SaveChangesAsync(cancellationToken);
        }
    }
}
