using YunCai.Modules.AccountSets.Domain;

namespace YunCai.Modules.AccountSets.Application
{
    /// <summary>账套成员邀请仓储。</summary>
    public interface IAccountSetInvitationRepository
    {
        Task<IReadOnlyList<AccountSetInvitation>> GetListAsync(Guid accountSetId, bool pendingOnly, CancellationToken cancellationToken = default);

        Task<AccountSetInvitation?> GetByIdAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default);

        Task<AccountSetInvitation?> GetByTokenAsync(string token, CancellationToken cancellationToken = default);

        /// <summary>该手机号在本账套是否已有待接受邀请。</summary>
        Task<bool> HasPendingForPhoneAsync(Guid accountSetId, string phone, CancellationToken cancellationToken = default);

        Task AddAsync(AccountSetInvitation invitation, CancellationToken cancellationToken = default);

        void Remove(AccountSetInvitation invitation);

        Task SaveChangesAsync(CancellationToken cancellationToken = default);
    }
}
