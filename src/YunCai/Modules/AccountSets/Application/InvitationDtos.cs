using YunCai.Modules.AccountSets.Domain;

namespace YunCai.Modules.AccountSets.Application
{
    /// <summary>邀请列表行。</summary>
    public sealed class AccountSetInvitationDto
    {
        public Guid Id { get; init; }

        public string Phone { get; init; } = string.Empty;

        public string Name { get; init; } = string.Empty;

        public string? Email { get; init; }

        public Guid RoleId { get; init; }

        public string RoleName { get; init; } = string.Empty;

        public InvitationStatus Status { get; init; }

        /// <summary>是否已过期（状态仍为待接受但已过有效期）。</summary>
        public bool Expired { get; init; }

        /// <summary>接受令牌，仅管理员可见，用于生成接受链接。</summary>
        public string Token { get; init; } = string.Empty;

        public DateTime CreatedAt { get; init; }

        public DateTime ExpiresAt { get; init; }
    }

    /// <summary>创建邀请请求。</summary>
    public sealed class CreateInvitationRequest
    {
        public string Phone { get; init; } = string.Empty;

        public string Name { get; init; } = string.Empty;

        public string? Email { get; init; }

        public Guid RoleId { get; init; }
    }

    /// <summary>接受邀请请求（被邀请人登录后携带令牌调用）。</summary>
    public sealed class AcceptInvitationRequest
    {
        public string Token { get; init; } = string.Empty;
    }

    /// <summary>邀请业务异常。</summary>
    public sealed class InvitationException : Exception
    {
        public InvitationException(string message)
            : base(message)
        {
        }
    }
}
