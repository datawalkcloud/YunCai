namespace YunCai.Modules.AccountSets.Domain
{
    /// <summary>邀请状态。</summary>
    public enum InvitationStatus
    {
        /// <summary>待接受。</summary>
        Pending = 0,

        /// <summary>已接受（已成为成员）。</summary>
        Accepted = 1,

        /// <summary>已撤销。</summary>
        Revoked = 2,
    }

    /// <summary>
    /// 账套成员邀请：管理员按手机号邀请，被邀请人凭手机号验证码登录（自动建号）后自助接受并设密码，
    /// 接受即按邀请角色登记为账套成员，避免管理员代设密码。
    /// </summary>
    public class AccountSetInvitation
    {
        /// <summary>手机号长度。</summary>
        public const int PhoneLength = 11;

        /// <summary>邀请默认有效期（天）。</summary>
        public const int DefaultValidDays = 7;

        // EF Core 物化实体所需的无参构造函数。
        private AccountSetInvitation()
        {
        }

        private AccountSetInvitation(Guid id, Guid accountSetId, string phone, string name, string? email,
            Guid roleId, string token, string? invitedBy, DateTime createdAt, DateTime expiresAt)
        {
            Id = id;
            AccountSetId = accountSetId;
            Phone = phone;
            Name = name;
            Email = email;
            RoleId = roleId;
            Token = token;
            InvitedBy = invitedBy;
            Status = InvitationStatus.Pending;
            CreatedAt = createdAt;
            ExpiresAt = expiresAt;
        }

        /// <summary>邀请标识。</summary>
        public Guid Id { get; private set; }

        /// <summary>所属账套。</summary>
        public Guid AccountSetId { get; private set; }

        /// <summary>被邀请手机号（接受时与登录账号手机号核对）。</summary>
        public string Phone { get; private set; } = string.Empty;

        /// <summary>成员显示名（管理员填写，接受后可改）。</summary>
        public string Name { get; private set; } = string.Empty;

        /// <summary>邮箱，可空。</summary>
        public string? Email { get; private set; }

        /// <summary>授予的账套角色。</summary>
        public Guid RoleId { get; private set; }

        /// <summary>接受链接令牌（随机、不可猜）。</summary>
        public string Token { get; private set; } = string.Empty;

        /// <summary>邀请状态。</summary>
        public InvitationStatus Status { get; private set; }

        /// <summary>发起人登录用户标识，可空。</summary>
        public string? InvitedBy { get; private set; }

        public DateTime CreatedAt { get; private set; }

        /// <summary>过期时间（UTC）。</summary>
        public DateTime ExpiresAt { get; private set; }

        /// <summary>接受时间（UTC）。</summary>
        public DateTime? AcceptedAt { get; private set; }

        /// <summary>是否仍在有效期内且待接受。</summary>
        public bool IsUsable => Status == InvitationStatus.Pending && ExpiresAt > DateTime.UtcNow;

        /// <summary>新建待接受邀请，令牌随机生成。</summary>
        public static AccountSetInvitation Create(Guid accountSetId, string phone, string name, string? email,
            Guid roleId, string? invitedBy, int validDays = DefaultValidDays)
        {
            var now = DateTime.UtcNow;
            return new AccountSetInvitation(
                Guid.NewGuid(),
                accountSetId,
                phone.Trim(),
                name.Trim(),
                string.IsNullOrWhiteSpace(email) ? null : email.Trim(),
                roleId,
                Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N")[..8],
                string.IsNullOrWhiteSpace(invitedBy) ? null : invitedBy,
                now,
                now.AddDays(validDays <= 0 ? DefaultValidDays : validDays));
        }

        /// <summary>标记为已接受，绑定接受时间与登录用户标识。</summary>
        public void MarkAccepted(DateTime at)
        {
            Status = InvitationStatus.Accepted;
            AcceptedAt = at;
        }

        /// <summary>撤销邀请。</summary>
        public void Revoke() => Status = InvitationStatus.Revoked;
    }
}
