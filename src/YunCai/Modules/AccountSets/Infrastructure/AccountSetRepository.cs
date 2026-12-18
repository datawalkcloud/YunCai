using YunCai.Modules.AccountSets.Domain;
using YunCai.SharedKernel.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace YunCai.Modules.AccountSets.Infrastructure
{
    /// <summary>基于 EF Core 的账套仓储实现。以聚合根 <see cref="AccountSet"/> 为单位读写。</summary>
    public class AccountSetRepository : IAccountSetRepository
    {
        private readonly AppDbContext _context;

        public AccountSetRepository(AppDbContext context)
        {
            _context = context;
        }

        public Task<AccountSet?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        {
            return _context.AccountSets.SingleOrDefaultAsync(a => a.Id == id, cancellationToken);
        }

        public Task<AccountSet?> GetByNameAsync(string name, CancellationToken cancellationToken = default)
        {
            return _context.AccountSets.SingleOrDefaultAsync(a => a.Name == name, cancellationToken);
        }

        public async Task<IReadOnlyList<AccountSet>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            return await _context.AccountSets
                .AsNoTracking()
                .OrderBy(a => a.Name)
                .ToListAsync(cancellationToken);
        }

        public Task<AccountSet?> GetCurrentAsync(CancellationToken cancellationToken = default)
        {
            return _context.AccountSets.SingleOrDefaultAsync(a => a.IsCurrent, cancellationToken);
        }

        public Task<bool> ExistsByNameAsync(string name, CancellationToken cancellationToken = default)
        {
            return _context.AccountSets.AnyAsync(a => a.Name == name, cancellationToken);
        }

        public Task<bool> ExistsByNameInAnyAsync(IReadOnlyCollection<Guid> accountSetIds, string name, CancellationToken cancellationToken = default)
        {
            // 空集合（新用户还没任何账套）直接 false，绝不与别人的同名账套冲突。
            return accountSetIds.Count == 0
                ? Task.FromResult(false)
                : _context.AccountSets.AnyAsync(a => accountSetIds.Contains(a.Id) && a.Name == name, cancellationToken);
        }

        public Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken = default)
        {
            return _context.AccountSets.AnyAsync(a => a.Id == id, cancellationToken);
        }

        public async Task AddAsync(AccountSet accountSet, CancellationToken cancellationToken = default)
        {
            await _context.AccountSets.AddAsync(accountSet, cancellationToken);
        }

        public void Remove(AccountSet accountSet)
        {
            _context.AccountSets.Remove(accountSet);
        }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            return _context.SaveChangesAsync(cancellationToken);
        }
    }
}
