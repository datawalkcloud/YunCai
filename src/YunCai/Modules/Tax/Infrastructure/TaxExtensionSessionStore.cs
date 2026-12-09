using System.Collections.Concurrent;
using System.Security.Cryptography;
using YunCai.TaxGateway.Contracts;

namespace YunCai.Modules.Tax.Infrastructure
{
    /// <summary>
    /// 插件通道的票据与短期 token，复用现有 TaxPortalBrowserHandoffStore 的一次性票据思路：
    /// 网页持云财登录态签发票据（2 分钟有效、只能兑换一次、绑定扩展 ID），
    /// 插件用票据换 8 小时短期 token，之后只凭 token 领任务、回传结果。
    ///
    /// 与现有 handoff 的区别：那个由税局服务签发、换回 Cookie；这个由主站签发、换回调任务的能力。
    /// 两者都在进程内存里，多副本会丢——但票据是即时兑换的，token 丢失只影响在线插件，
    /// 网页侧检测不到心跳就降级到 Playwright 通道，不影响正确性。
    /// </summary>
    public sealed class TaxExtensionSessionStore
    {
        /// <summary>票据有效期，与网页倒计时共用。</summary>
        public static readonly TimeSpan TicketTtl = TimeSpan.FromMinutes(2);

        /// <summary>插件短期 token 有效期。</summary>
        public static readonly TimeSpan TokenTtl = TimeSpan.FromHours(8);

        private readonly ConcurrentDictionary<string, TicketEntry> _tickets = new(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, TokenEntry> _tokens = new(StringComparer.Ordinal);

        /// <summary>网页发票据：绑定当前用户、账套与扩展 ID。</summary>
        public TaxExtensionTicketDto IssueTicket(
            Guid accountSetId,
            string userId,
            string extensionId,
            DateTimeOffset now)
        {
            PurgeExpired(now);
            var ticket = NewToken();
            _tickets[ticket] = new TicketEntry(
                accountSetId,
                userId?.Trim() ?? string.Empty,
                extensionId?.Trim() ?? string.Empty,
                now.Add(TicketTtl));
            return new TaxExtensionTicketDto(ticket, now.Add(TicketTtl));
        }

        /// <summary>插件兑换：票据一次性；扩展 ID 必须与签发时一致；返回 token 及归属。</summary>
        public TaxExtensionTokenDto? RedeemTicket(
            string? ticket,
            string? extensionId,
            DateTimeOffset now)
        {
            if (string.IsNullOrWhiteSpace(ticket)
                || !_tickets.TryRemove(ticket, out var entry)
                || entry.ExpiresAt <= now)
            {
                return null;
            }

            if (!string.Equals(entry.ExtensionId, extensionId?.Trim(), StringComparison.Ordinal))
            {
                return null;
            }

            var token = NewToken();
            var expiresAt = now.Add(TokenTtl);
            _tokens[token] = new TokenEntry(entry.AccountSetId, entry.UserId, expiresAt);
            return new TaxExtensionTokenDto(token, entry.AccountSetId, entry.UserId, expiresAt);
        }

        /// <summary>校验 token 并取回归属；过期返回 null。</summary>
        public TaxExtensionTokenDto? ValidateToken(string? token, DateTimeOffset now)
        {
            if (string.IsNullOrWhiteSpace(token)
                || !_tokens.TryGetValue(token, out var entry)
                || entry.ExpiresAt <= now)
            {
                return null;
            }

            if (entry.ExpiresAt <= now)
            {
                _tokens.TryRemove(token, out _);
                return null;
            }

            return new TaxExtensionTokenDto(token, entry.AccountSetId, entry.UserId, entry.ExpiresAt);
        }

        private void PurgeExpired(DateTimeOffset now)
        {
            foreach (var pair in _tickets)
            {
                if (pair.Value.ExpiresAt <= now)
                {
                    _tickets.TryRemove(pair.Key, out _);
                }
            }

            foreach (var pair in _tokens)
            {
                if (pair.Value.ExpiresAt <= now)
                {
                    _tokens.TryRemove(pair.Key, out _);
                }
            }
        }

        private static string NewToken()
            => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
                .Replace('+', '-')
                .Replace('/', '_')
                .TrimEnd('=');

        private sealed record TicketEntry(
            Guid AccountSetId,
            string UserId,
            string ExtensionId,
            DateTimeOffset ExpiresAt);

        private sealed record TokenEntry(
            Guid AccountSetId,
            string UserId,
            DateTimeOffset ExpiresAt);
    }
}
