using System.Collections.Concurrent;

namespace YunCai.Modules.Tax.Infrastructure
{
    /// <summary>
    /// 插件在线状态登记簿：按「账套 + 用户」记住最后一次心跳的时间与插件版本。
    ///
    /// 为什么放在内存里而不是落库：在线状态本来就是「此刻有没有人装着插件」的瞬时事实，
    /// 落库反而要处理清理。进程重启后忘记在线状态也没关系——最坏结果是网页多走一次
    /// Playwright 通道，正确性不受影响。
    ///
    /// 为什么要按账套 + 用户分：同一个浏览器里可能登着多个账套的云财会话，
    /// 网页只能看到自己账套下那个插件是不是活着。
    /// </summary>
    public sealed class TaxExtensionPresenceStore
    {
        /// <summary>心跳保鲜期：超过这个时间没心跳就认为插件不在线（浏览器被关、扩展被停用等）。</summary>
        private static readonly TimeSpan OnlineTtl = TimeSpan.FromMinutes(5);

        private readonly ConcurrentDictionary<string, Presence> _presence = new(StringComparer.Ordinal);

        /// <summary>记录一次心跳。</summary>
        public void Touch(Guid accountSetId, string userId, string version, DateTimeOffset now)
        {
            var key = Key(accountSetId, userId);
            _presence[key] = new Presence(now, version ?? string.Empty);
        }

        /// <summary>查某账套下插件是否在线；超过保鲜期视为不在线。</summary>
        public (bool Online, DateTimeOffset? LastSeenAt, string Version) Get(
            Guid accountSetId,
            string userId,
            DateTimeOffset now)
        {
            var key = Key(accountSetId, userId);
            if (!_presence.TryGetValue(key, out var entry))
            {
                return (false, null, string.Empty);
            }

            if (now - entry.LastSeenAt > OnlineTtl)
            {
                // 顺手清掉过期的，免得字典无限增长。
                _presence.TryRemove(key, out _);
                return (false, entry.LastSeenAt, entry.Version);
            }

            return (true, entry.LastSeenAt, entry.Version);
        }

        private static string Key(Guid accountSetId, string userId)
            => $"{accountSetId:N}:{(userId ?? string.Empty).Trim()}";

        private sealed record Presence(DateTimeOffset LastSeenAt, string Version);
    }
}
