using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Identity.Domain;
using YunCai.Modules.Identity.Infrastructure;

namespace YunCai.Modules.AccountSets.Application
{
    /// <summary>账套成员服务：列表补种创建者、增删改与启停；成员角色来自账套角色表。</summary>
    public class MemberService
    {
        private readonly IAccountSetMemberRepository _memberRepository;
        private readonly IAccountSetRepository _accountSetRepository;
        private readonly RoleService _roleService;
        private readonly IUserRepository _userRepository;

        public MemberService(
            IAccountSetMemberRepository memberRepository,
            IAccountSetRepository accountSetRepository,
            RoleService roleService,
            IUserRepository userRepository)
        {
            _memberRepository = memberRepository;
            _accountSetRepository = accountSetRepository;
            _roleService = roleService;
            _userRepository = userRepository;
        }

        /// <summary>
        /// 确保账套有创建者成员并绑定到创建者的登录账号；已有创建者时只补齐空的账号 / 手机号绑定。
        /// 新建账套、启动时回填存量账套都走这里。
        /// </summary>
        public async Task EnsureOwnerAsync(Guid accountSetId, string name, string? userId, string? phone, CancellationToken cancellationToken = default)
        {
            var roles = await _roleService.GetListAsync(accountSetId, cancellationToken);
            var adminRole = roles.FirstOrDefault(r => r.IsAdmin)
                ?? throw new MemberException("账套缺少管理员角色。");

            var members = await _memberRepository.GetMembersAsync(accountSetId, cancellationToken);
            var owner = members.FirstOrDefault(m => m.IsOwner);
            if (owner is not null)
            {
                owner.LinkUser(userId, phone);
                await _memberRepository.SaveChangesAsync(cancellationToken);
                return;
            }

            var created = AccountSetMember.CreateOwner(accountSetId, name, adminRole.Id, userId, phone);
            await _memberRepository.AddAsync(created, cancellationToken);
            await _memberRepository.SaveChangesAsync(cancellationToken);
        }

        /// <summary>获取成员列表；首次访问时补种账套创建者（管理员角色）。</summary>
        public async Task<IReadOnlyList<AccountSetMemberDto>> GetAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            var roles = await _roleService.GetListAsync(accountSetId, cancellationToken);
            var roleMap = roles.ToDictionary(r => r.Id);

            var members = await _memberRepository.GetMembersAsync(accountSetId, cancellationToken);
            if (members.Count == 0)
            {
                var accountSet = await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken)
                    ?? throw new MemberException("账套不存在。");
                var adminRole = roles.FirstOrDefault(r => r.IsAdmin)
                    ?? throw new MemberException("账套缺少管理员角色。");
                var ownerName = string.IsNullOrWhiteSpace(accountSet.CompanyName) ? accountSet.Name : accountSet.CompanyName;
                var owner = AccountSetMember.CreateOwner(accountSetId, ownerName, adminRole.Id);
                await _memberRepository.AddAsync(owner, cancellationToken);
                await _memberRepository.SaveChangesAsync(cancellationToken);
                members = await _memberRepository.GetMembersAsync(accountSetId, cancellationToken);
            }

            return members.Select(m => ToDto(m, roleMap)).ToList();
        }

        /// <summary>新增成员。</summary>
        public async Task<AccountSetMemberDto> CreateAsync(Guid accountSetId, SaveAccountSetMemberRequest request, CancellationToken cancellationToken = default)
        {
            Validate(request);
            var roleMap = (await _roleService.GetListAsync(accountSetId, cancellationToken)).ToDictionary(r => r.Id);
            if (!roleMap.ContainsKey(request.RoleId))
            {
                throw new MemberException("请选择有效的角色。");
            }

            var existing = await _memberRepository.GetMembersAsync(accountSetId, cancellationToken);
            var phone = request.Phone.Trim();
            if (phone.Length > 0 && existing.Any(m => m.Phone == phone))
            {
                throw new MemberException($"手机号 {phone} 已存在于本账套成员中。");
            }

            // 设了初始密码：按手机号开 / 链一个登录账号，让新成员能直接用「手机号 + 初始密码」登录，
            // 不必依赖短信验证码首登（本地/内网未接短信通道时尤其需要）。未设密码时保持仅登记成员。
            var userId = ProvisionLoginAccount(phone, request.Name, request.Password);

            var member = AccountSetMember.Create(accountSetId, request.Name, phone, request.Email, request.RoleId, userId);
            await _memberRepository.AddAsync(member, cancellationToken);
            await _memberRepository.SaveChangesAsync(cancellationToken);
            return ToDto(member, roleMap);
        }

        /// <summary>
        /// 依据手机号与初始密码准备可登录账号并返回其标识；未提供密码时返回 null（不开登录账号）。
        /// 账号不存在则新建并设密；已存在但从未设密（短信首登自动建号）则补设；已有密码则不覆盖，仅返回标识用于绑定。
        /// </summary>
        private string? ProvisionLoginAccount(string phone, string name, string? password)
        {
            if (string.IsNullOrWhiteSpace(password))
            {
                return null;
            }

            if (phone.Length == 0)
            {
                throw new MemberException("设置初始密码需要先填写手机号。");
            }

            var value = password.Trim();
            if (value.Length < 8 || value.Length > 64)
            {
                throw new MemberException("初始密码长度需为 8～64 位。");
            }

            var user = _userRepository.FindByPhone(phone);
            if (user is null)
            {
                user = new User
                {
                    Id = Guid.CreateVersion7().ToString("N"),
                    Username = phone,
                    DisplayName = string.IsNullOrWhiteSpace(name) ? $"用户{phone[^4..]}" : name.Trim(),
                    Phone = phone,
                };
                user.SetPassword(PasswordHasher.Hash(value));
                _userRepository.Add(user);
            }
            else if (string.IsNullOrEmpty(user.PasswordHash))
            {
                // 短信首登自动建出的无密码账号：补设初始密码后即可密码登录。
                user.SetPassword(PasswordHasher.Hash(value));
            }
            // 否则账号已设有密码，不覆盖，仅把成员绑定到该登录账号。

            _userRepository.SaveChanges();
            return user.Id;
        }

        /// <summary>修改成员资料与角色。</summary>
        public async Task<AccountSetMemberDto> UpdateAsync(Guid accountSetId, Guid id, SaveAccountSetMemberRequest request, CancellationToken cancellationToken = default)
        {
            Validate(request);
            var roleMap = (await _roleService.GetListAsync(accountSetId, cancellationToken)).ToDictionary(r => r.Id);
            var member = await _memberRepository.GetByIdAsync(accountSetId, id, cancellationToken)
                ?? throw new MemberException("成员不存在。");

            if (!roleMap.TryGetValue(request.RoleId, out var role))
            {
                throw new MemberException("请选择有效的角色。");
            }

            if (member.IsOwner && !role.IsAdmin)
            {
                throw new MemberException("账套创建者必须保持「账套管理员」角色。");
            }

            member.Update(request.Name, request.Phone ?? string.Empty, request.Email, request.RoleId);
            await _memberRepository.SaveChangesAsync(cancellationToken);
            return ToDto(member, roleMap);
        }

        /// <summary>启用 / 停用成员。</summary>
        public async Task<AccountSetMemberDto> SetEnabledAsync(Guid accountSetId, Guid id, bool enabled, CancellationToken cancellationToken = default)
        {
            var roleMap = (await _roleService.GetListAsync(accountSetId, cancellationToken)).ToDictionary(r => r.Id);
            var member = await _memberRepository.GetByIdAsync(accountSetId, id, cancellationToken)
                ?? throw new MemberException("成员不存在。");
            if (member.IsOwner && !enabled)
            {
                throw new MemberException("账套创建者不能被停用。");
            }

            member.SetEnabled(enabled);
            await _memberRepository.SaveChangesAsync(cancellationToken);
            return ToDto(member, roleMap);
        }

        /// <summary>删除成员；创建者不可删除。</summary>
        public async Task DeleteAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            var member = await _memberRepository.GetByIdAsync(accountSetId, id, cancellationToken)
                ?? throw new MemberException("成员不存在。");
            if (member.IsOwner)
            {
                throw new MemberException("账套创建者不能删除。");
            }

            _memberRepository.Remove(member);
            await _memberRepository.SaveChangesAsync(cancellationToken);
        }

        private static void Validate(SaveAccountSetMemberRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Name))
            {
                throw new MemberException("请填写成员姓名。");
            }

            if (request.Name.Trim().Length > 20)
            {
                throw new MemberException("成员姓名不能超过 20 个字符。");
            }

            var phone = request.Phone?.Trim() ?? string.Empty;
            if (phone.Length > 0 && (phone.Length != 11 || phone.Any(c => !char.IsAsciiDigit(c)) || phone[0] != '1'))
            {
                throw new MemberException("手机号需为 11 位数字且以 1 开头。");
            }

            var email = request.Email?.Trim() ?? string.Empty;
            if (email.Length > 0 && (!email.Contains('@') || email.Length < 5 || email.Contains(' ')))
            {
                throw new MemberException("邮箱格式不正确。");
            }
        }

        private static AccountSetMemberDto ToDto(AccountSetMember member, IReadOnlyDictionary<Guid, AccountSetRoleDto> roleMap)
        {
            roleMap.TryGetValue(member.RoleId, out var role);
            return new AccountSetMemberDto
            {
                Id = member.Id,
                Name = member.Name,
                Phone = member.Phone,
                Email = member.Email,
                RoleId = member.RoleId,
                RoleName = role?.Name ?? "未分配",
                PermissionText = role?.PermissionText ?? string.Empty,
                Enabled = member.Enabled,
                IsOwner = member.IsOwner,
                CreatedAt = member.CreatedAt,
            };
        }
    }
}
