using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.FixedAssets.Domain;
using YunCai.SharedKernel.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace YunCai.Modules.Accounting.Infrastructure
{
    /// <summary>基于 EF Core 的会计科目仓储实现。</summary>
    public class AccountRepository : IAccountRepository
    {
        private readonly AppDbContext _context;

        public AccountRepository(AppDbContext context)
        {
            _context = context;
        }

        public Task<Account?> GetByIdAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            return _context.Accounts.SingleOrDefaultAsync(a => a.AccountSetId == accountSetId && a.Id == id, cancellationToken);
        }

        public Task<Account?> GetByIdWithSettingsAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            return _context.Accounts
                .Include(a => a.AssistTypes)
                .Include(a => a.Currencies)
                .Include(a => a.OpeningAssistLines)
                .AsSplitQuery()
                .SingleOrDefaultAsync(a => a.AccountSetId == accountSetId && a.Id == id, cancellationToken);
        }

        public Task<Account?> GetByCodeAsync(Guid accountSetId, string code, CancellationToken cancellationToken = default)
        {
            return _context.Accounts.SingleOrDefaultAsync(a => a.AccountSetId == accountSetId && a.Code == code, cancellationToken);
        }

        public async Task<IReadOnlyList<Account>> GetAllAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            return await _context.Accounts
                .Where(a => a.AccountSetId == accountSetId)
                .OrderBy(a => a.Code)
                .ToListAsync(cancellationToken);
        }

        public async Task<IReadOnlyList<Account>> GetAllWithSettingsAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            return await _context.Accounts
                .Include(a => a.AssistTypes)
                .Include(a => a.Currencies)
                .Include(a => a.OpeningAssistLines)
                .AsSplitQuery()
                .Where(a => a.AccountSetId == accountSetId)
                .OrderBy(a => a.Code)
                .ToListAsync(cancellationToken);
        }

        public async Task<IReadOnlyList<Account>> GetAllForDisplayAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            return await _context.Accounts
                .AsNoTracking()
                .Include(a => a.AssistTypes)
                .Include(a => a.Currencies)
                .AsSplitQuery()
                .Where(a => a.AccountSetId == accountSetId)
                .OrderBy(a => a.Code)
                .ToListAsync(cancellationToken);
        }

        public async Task<IReadOnlyList<Account>> GetChildrenAsync(Guid accountSetId, Guid? parentId, CancellationToken cancellationToken = default)
        {
            return await _context.Accounts
                .AsNoTracking()
                .Where(a => a.AccountSetId == accountSetId && a.ParentId == parentId)
                .OrderBy(a => a.Code)
                .ToListAsync(cancellationToken);
        }

        public Task<bool> ExistsByCodeAsync(Guid accountSetId, string code, CancellationToken cancellationToken = default)
        {
            return _context.Accounts.AnyAsync(a => a.AccountSetId == accountSetId && a.Code == code, cancellationToken);
        }

        public Task<bool> HasChildrenAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            return _context.Accounts.AnyAsync(a => a.AccountSetId == accountSetId && a.ParentId == id, cancellationToken);
        }

        public async Task AddAsync(Account account, CancellationToken cancellationToken = default)
        {
            // 避免重复追踪：已在 tracker 中则跳过。
            var entry = _context.Entry(account);
            if (entry.State != EntityState.Detached)
                return;
            await _context.Accounts.AddAsync(account, cancellationToken);
        }

        public void Remove(Account account)
        {
            _context.Accounts.Remove(account);
        }

        public Task LockOpeningAsync(Guid accountSetId, CancellationToken ct)
            => _context.LockOpeningAsync(accountSetId, ct);

        public async Task<bool> HasProtectedOpeningChangesAsync(Guid accountSetId, CancellationToken ct)
        {
            // 期初表可能整表提交，只检查实际发生变化的余额和明细。
            var changed = _context.ChangeTracker.Entries()
                .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
                .Select(e => e.Entity switch
                {
                    Account a when a.AccountSetId == accountSetId => a.Id,
                    AccountOpeningAssistLine line => line.AccountId,
                    AccountCurrency currency => currency.AccountId,
                    _ => Guid.Empty,
                }).Where(id => id != Guid.Empty).Distinct().ToList();
            if (changed.Count == 0) return false;
            return await (from line in _context.FaOpeningBalances
                          join batch in _context.FaOpeningBatches on line.BatchId equals batch.Id
                          where line.AccountSetId == accountSetId && batch.AccountSetId == accountSetId
                              && batch.State == FaOpeningBatchState.Confirmed && changed.Contains(line.AccountId)
                          select line.Id).AnyAsync(ct);
        }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            return _context.SaveChangesAsync(cancellationToken);
        }

        public async Task<T> ExecuteInTransactionAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken = default)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
            var result = await action();
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
    }
}
