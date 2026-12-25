using YunCai.Modules.Budgets.Domain;
using YunCai.Modules.Vouchers.Domain;
using YunCai.SharedKernel.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace YunCai.Modules.Budgets.Infrastructure
{
    /// <summary>预算单仓储：预算读写在预算模块内，执行数直接聚合已过账凭证分录。</summary>
    public class BudgetRepository : IBudgetRepository
    {
        private readonly AppDbContext _context;

        public BudgetRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task<IReadOnlyList<Budget>> GetListAsync(Guid accountSetId, int? year,
            CancellationToken cancellationToken = default)
        {
            var query = _context.Budgets.AsNoTracking()
                .Include(b => b.Lines)
                .Where(b => b.AccountSetId == accountSetId);
            if (year is { } target)
            {
                query = query.Where(b => b.Year == target);
            }

            return await query
                .OrderByDescending(b => b.Year)
                .ThenBy(b => b.Name)
                .ToListAsync(cancellationToken);
        }

        public Task<Budget?> GetByIdAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
            => _context.Budgets
                .Include(b => b.Lines)
                .FirstOrDefaultAsync(b => b.AccountSetId == accountSetId && b.Id == id, cancellationToken);

        public Task<bool> ExistsNameAsync(Guid accountSetId, int year, string name, Guid? excludeId,
            CancellationToken cancellationToken = default)
            => _context.Budgets.AsNoTracking()
                .AnyAsync(b => b.AccountSetId == accountSetId
                               && b.Year == year
                               && b.Name == name
                               && (excludeId == null || b.Id != excludeId), cancellationToken);

        public async Task<IReadOnlyList<BudgetActualRow>> GetActualsAsync(Guid accountSetId, int year,
            CancellationToken cancellationToken = default)
        {
            var start = new DateOnly(year, 1, 1);
            var end = new DateOnly(year, 12, 31);

            // 结转凭证同时具备本年利润科目与结转摘要；仅凭科目排除会误删业务冲销。
            var profitAccountIds = _context.Accounts.AsNoTracking()
                .Where(a => a.AccountSetId == accountSetId && (a.Code.StartsWith("4103") || a.Code.StartsWith("3103")))
                .Select(a => a.Id);

            return await (
                    from e in _context.VoucherEntries.AsNoTracking()
                    join v in _context.Vouchers.AsNoTracking() on e.VoucherId equals v.Id
                    where v.AccountSetId == accountSetId
                          && v.Status == VoucherStatus.Posted && v.DeletedAt == null
                          && v.Date >= start && v.Date <= end
                          && !(v.Entries.Any(line => profitAccountIds.Contains(line.AccountId))
                               && v.Entries.All(line => line.Summary.Trim().EndsWith("结转损益")
                                                     || line.Summary.Trim().EndsWith("结转未分配利润")))
                    group e by new { e.AccountId, v.Date.Month } into g
                    select new BudgetActualRow(g.Key.AccountId, g.Key.Month, g.Sum(x => x.Debit), g.Sum(x => x.Credit)))
                .ToListAsync(cancellationToken);
        }

        public async Task AddAsync(Budget budget, CancellationToken cancellationToken = default)
            => await _context.Budgets.AddAsync(budget, cancellationToken);

        public void Remove(Budget budget) => _context.Budgets.Remove(budget);

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
            => _context.SaveChangesAsync(cancellationToken);
    }
}
