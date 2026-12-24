using YunCai.Modules.AccountSets.Domain;

namespace YunCai.Modules.AccountSets.Application
{
    /// <summary>
    /// 账套成员邀请服务：管理员按手机号发起邀请，被邀请人手机号验证码登录（自动建号）后自助接受，
    /// 接受即按邀请角色登记为成员并绑定其登录账号，避免管理员代设密码。
    /// </summary>
    public sealed class InvitationService
    {
        private readonly IAccountSetInvitationRepository _invitationRepository;
        private readonly IAccountSetMemberRepository _memberRepository;
        private readonly RoleService _roleService;

        public InvitationService(
            IAccountSetInvitationRepository invitationRepository,
            IAccountSetMemberRepository memberRepository,
            RoleService roleService)
        {
            _invitationRepository = invitationRepository;
            _memberRepository = memberRepository;
            _roleService = roleService;
        }

        /// <summary>邀请列表（默认仅待接受）。</summary>
        public async Task<IReadOnlyList<AccountSetInvitationDto>> ListAsync(Guid accountSetId, bool pendingOnly, CancellationToken cancellationToken = default)
        {
            var roleMap = (await _roleService.GetListAsync(accountSetId, cancellationToken)).ToDictionary(r => r.Id);
            var list = await _invitationRepository.GetListAsync(accountSetId, pendingOnly, cancellationToken);
            return list.Select(i => ToDto(i, roleMap)).ToList();
        }

        /// <summary>发起邀请。</summary>
        public async Task<AccountSetInvitationDto> CreateAsync(Guid accountSetId, CreateInvitationRequest request, string? invitedBy, CancellationToken cancellationToken = default)
        {
            var phone = (request.Phone ?? string.Empty).Trim();
            if (phone.Length != AccountSetInvitation.PhoneLength || phone.Any(c => !char.IsAsciiDigit(c)) || phone[0] != '1')
            {
                throw new InvitationException("手机号需为 11 位数字且以 1 开头。");
            }

            var name = (request.Name ?? string.Empty).Trim();
            if (name.Length == 0)
            {
                throw new InvitationException("请填写被邀请人姓名。");
            }

            if (name.Length > 20)
            {
                throw new InvitationException("姓名不能超过 20 个字符。");
            }

            var roles = await _roleService.GetListAsync(accountSetId, cancellationToken);
            var role = roles.FirstOrDefault(r => r.Id == request.RoleId)
                ?? throw new InvitationException("请选择有效的角色。");

            var members = await _memberRepository.GetMembersAsync(accountSetId, cancellationToken);
            if (members.Any(m => m.Phone == phone))
            {
                throw new InvitationException($"手机号 {phone} 已是本账套成员。");
            }

            if (await _invitationRepository.HasPendingForPhoneAsync(accountSetId, phone, cancellationToken))
            {
                throw new InvitationException($"手机号 {phone} 已有一条待接受的邀请。");
            }

            var invitation = AccountSetInvitation.Create(accountSetId, phone, name, request.Email, request.RoleId, invitedBy);
            await _invitationRepository.AddAsync(invitation, cancellationToken);
            await _invitationRepository.SaveChangesAsync(cancellationToken);
            return ToDto(invitation, new Dictionary<Guid, AccountSetRoleDto> { [role.Id] = role });
        }

        /// <summary>撤销邀请。</summary>
        public async Task CancelAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            var invitation = await _invitationRepository.GetByIdAsync(accountSetId, id, cancellationToken)
                ?? throw new InvitationException("邀请不存在。");
            if (invitation.Status == InvitationStatus.Accepted)
            {
                throw new InvitationException("已接受的邀请不能撤销，请在成员列表中移除该成员。");
            }

            invitation.Revoke();
            await _invitationRepository.SaveChangesAsync(cancellationToken);
        }

        /// <summary>
        /// 被邀请人接受邀请：核对令牌与登录手机号，登记为成员并绑定登录账号。
        /// 返回账套标识与角色名，供前端跳转进入。
        /// </summary>
        public async Task<AcceptResult> AcceptAsync(string token, string userId, string? phone, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(token))
            {
                throw new InvitationException("缺少邀请令牌。");
            }

            var invitation = await _invitationRepository.GetByTokenAsync(token, cancellationToken)
                ?? throw new InvitationException("邀请不存在或已被删除。");

            if (invitation.Status == InvitationStatus.Accepted)
            {
                throw new InvitationException("该邀请已被接受。");
            }

            if (invitation.Status == InvitationStatus.Revoked)
            {
                throw new InvitationException("该邀请已撤销。");
            }

            if (invitation.ExpiresAt <= DateTime.UtcNow)
            {
                throw new InvitationException("该邀请已过期，请联系管理员重新邀请。");
            }

            if (string.IsNullOrEmpty(phone) || !string.Equals(phone.Trim(), invitation.Phone, StringComparison.Ordinal))
            {
                throw new InvitationException("请使用被邀请手机号登录后再接受邀请。");
            }

            var members = await _memberRepository.GetMembersAsync(invitation.AccountSetId, cancellationToken);
            var existing = members.FirstOrDefault(m => m.Phone == invitation.Phone || (m.UserId != null && m.UserId == userId));
            if (existing is not null)
            {
                // 已是成员：补齐账号绑定并标记邀请已接受。
                existing.LinkUser(userId, invitation.Phone);
                invitation.MarkAccepted(DateTime.UtcNow);
                await _invitationRepository.SaveChangesAsync(cancellationToken);
                return new AcceptResult(invitation.AccountSetId, "已是本账套成员");
            }

            var role = (await _roleService.GetListAsync(invitation.AccountSetId, cancellationToken))
                .FirstOrDefault(r => r.Id == invitation.RoleId)
                ?? throw new InvitationException("邀请指定的角色已不存在，请联系管理员。");

            var member = AccountSetMember.Create(invitation.AccountSetId, invitation.Name, invitation.Phone, invitation.Email, invitation.RoleId, userId);
            await _memberRepository.AddAsync(member, cancellationToken);
            invitation.MarkAccepted(DateTime.UtcNow);
            await _invitationRepository.SaveChangesAsync(cancellationToken);
            return new AcceptResult(invitation.AccountSetId, role.Name);
        }

        private static AccountSetInvitationDto ToDto(AccountSetInvitation i, IReadOnlyDictionary<Guid, AccountSetRoleDto> roleMap)
        {
            roleMap.TryGetValue(i.RoleId, out var role);
            return new AccountSetInvitationDto
            {
                Id = i.Id,
                Phone = i.Phone,
                Name = i.Name,
                Email = i.Email,
                RoleId = i.RoleId,
                RoleName = role?.Name ?? "已删除角色",
                Status = i.Status,
                Expired = i.Status == InvitationStatus.Pending && i.ExpiresAt <= DateTime.UtcNow,
                Token = i.Token,
                CreatedAt = i.CreatedAt,
                ExpiresAt = i.ExpiresAt,
            };
        }

        /// <summary>接受结果。</summary>
        public sealed record AcceptResult(Guid AccountSetId, string RoleName);
    }
}
