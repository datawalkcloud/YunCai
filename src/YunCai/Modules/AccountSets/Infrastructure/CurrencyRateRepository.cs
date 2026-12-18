using YunCai.Modules.AccountSets.Domain;
using YunCai.SharedKernel.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace YunCai.Modules.AccountSets.Infrastructure
{
    /// <summary>币别期间汇率仓储实现（PostgreSQL / AppDbContext）。</summary>
    public class CurrencyRateRepository : ICurrencyRateRepository
    {
        private readonly AppDbContext _context;

        public CurrencyRateRepository(AppDbContext context)
        {
            _context = context;
        }

        public Task<CurrencyRate?> GetAsync(Guid accountSetId, Guid currencyId, int period, CancellationToken cancellationToken = default)
        {
            return _context.CurrencyRates
                .FirstOrDefaultAsync(r => r.AccountSetId == accountSetId && r.CurrencyId == currencyId && r.Period == period, cancellationToken);
        }

        public async Task<IReadOnlyList<CurrencyRate>> GetAllAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            var list = await _context.CurrencyRates.AsNoTracking()
                .Where(r => r.AccountSetId == accountSetId)
                .OrderByDescending(r => r.Period)
                .ToListAsync(cancellationToken);
            return list;
        }

        public Task<CurrencyRate?> GetByIdAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            return _context.CurrencyRates
                .FirstOrDefaultAsync(r => r.AccountSetId == accountSetId && r.Id == id, cancellationToken);
        }

        public async Task<IReadOnlyList<CurrencyRate>> GetByCurrencyAsync(Guid accountSetId, Guid currencyId, CancellationToken cancellationToken = default)
        {
            var list = await _context.CurrencyRates.AsNoTracking()
                .Where(r => r.AccountSetId == accountSetId && r.CurrencyId == currencyId)
                .OrderByDescending(r => r.Period)
                .ToListAsync(cancellationToken);
            return list;
        }

        public async Task AddAsync(CurrencyRate rate, CancellationToken cancellationToken = default)
        {
            await _context.CurrencyRates.AddAsync(rate, cancellationToken);
        }

        public void Remove(CurrencyRate rate)
        {
            _context.CurrencyRates.Remove(rate);
        }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            return _context.SaveChangesAsync(cancellationToken);
        }
    }
}
