using YunCai.Modules.AccountSets.Application;
using YunCai.Modules.AccountSets.Domain;
using YunCai.SharedKernel.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace YunCai.Modules.AccountSets.Infrastructure
{
    /// <summary>账套成员邀请仓储实现（EF Core）。</summary>
    public class AccountSetInvitationRepository : IAccountSetInvitationRepository
    {
        private readonly AppDbContext _context;

        public AccountSetInvitationRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task<IReadOnlyList<AccountSetInvitation>> GetListAsync(Guid accountSetId, bool pendingOnly, CancellationToken cancellationToken = default)
        {
            var query = _context.AccountSetInvitations.AsNoTracking().Where(i => i.AccountSetId == accountSetId);
            if (pendingOnly)
            {
                query = query.Where(i => i.Status == InvitationStatus.Pending);
            }

            return await query.OrderByDescending(i => i.CreatedAt).ToListAsync(cancellationToken);
        }

        public Task<AccountSetInvitation?> GetByIdAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
            => _context.AccountSetInvitations.FirstOrDefaultAsync(i => i.AccountSetId == accountSetId && i.Id == id, cancellationToken);

        public Task<AccountSetInvitation?> GetByTokenAsync(string token, CancellationToken cancellationToken = default)
            => _context.AccountSetInvitations.FirstOrDefaultAsync(i => i.Token == token, cancellationToken);

        public Task<bool> HasPendingForPhoneAsync(Guid accountSetId, string phone, CancellationToken cancellationToken = default)
            => _context.AccountSetInvitations.AsNoTracking()
                .AnyAsync(i => i.AccountSetId == accountSetId && i.Phone == phone && i.Status == InvitationStatus.Pending, cancellationToken);

        public async Task AddAsync(AccountSetInvitation invitation, CancellationToken cancellationToken = default)
            => await _context.AccountSetInvitations.AddAsync(invitation, cancellationToken);

        public void Remove(AccountSetInvitation invitation) => _context.AccountSetInvitations.Remove(invitation);

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) => _context.SaveChangesAsync(cancellationToken);
    }
}
