using YunCai.Modules.Identity.Application;
using YunCai.Modules.Identity.Domain;
using YunCai.SharedKernel.Infrastructure.Data;

namespace YunCai.Modules.Identity.Infrastructure
{
    /// <summary>登录审计写入器实现：写入与调用方同一作用域的 AppDbContext，由其 SaveChanges 一并提交。</summary>
    public sealed class LoginAuditRecorder : ILoginAuditRecorder
    {
        private readonly AppDbContext _context;

        public LoginAuditRecorder(AppDbContext context)
        {
            _context = context;
        }

        public void Record(string userId)
        {
            if (string.IsNullOrWhiteSpace(userId))
            {
                return;
            }

            _context.LoginLogs.Add(new LoginLog(Guid.CreateVersion7(), userId.Trim(), DateTime.UtcNow));
        }
    }
}
