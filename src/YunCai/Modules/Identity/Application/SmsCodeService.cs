using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace YunCai.Modules.Identity.Application
{
    /// <summary>
    /// 登录验证码：6 位数字、限时有效、同一手机号限频发送。验证码只存进程内存缓存，
    /// 应用重启后失效；未通过前不消耗，校验成功后立即删除，避免重放。
    /// </summary>
    public sealed class SmsCodeService
    {
    private const string CodeKeyPrefix = "sms:code:";
    private const string SendKeyPrefix = "sms:send:";
    private const string FailKeyPrefix = "sms:fail:";
    private const string DailyPhonePrefix = "sms:daily:phone:";
    private const string DailyIpPrefix = "sms:daily:ip:";
    private const string DailyGlobalKey = "sms:daily:global";

    private static readonly Regex PhonePattern = new(@"^1\d{10}$", RegexOptions.Compiled);
    private static readonly TimeSpan DailyWindow = TimeSpan.FromHours(24);

        private readonly IMemoryCache _cache;
        private readonly ISmsSender _sender;
        private readonly SmsOptions _options;

        public SmsCodeService(IMemoryCache cache, ISmsSender sender, IOptions<SmsOptions> options)
        {
            _cache = cache;
            _sender = sender;
            _options = options.Value;
        }

        /// <summary>发送登录验证码；格式错误、限频或超日上限时抛 ArgumentException（对应 400）。</summary>
        /// <param name="phone">目标手机号。</param>
        /// <param name="clientIp">请求来源 IP（限流分层用）；未知传 null。</param>
        public async Task<SendSmsCodeResult> SendAsync(string phone, string? clientIp = null, CancellationToken cancellationToken = default)
        {
            phone = (phone ?? string.Empty).Trim();
            if (!PhonePattern.IsMatch(phone))
            {
                throw new ArgumentException("手机号格式不正确。");
            }

            var sendKey = SendKeyPrefix + phone;
            if (_cache.TryGetValue(sendKey, out _))
            {
                throw new ArgumentException("验证码发送过于频繁，请稍后再试。");
            }

            // 日发送量闸门：手机号上限防轰炸，IP 上限防脚本遍历号段，全局上限兜底防分布式刷量。
            // 在真正调用短信通道前检查，超限不产生任何账单消耗。
            if (_cache.TryGetValue(DailyPhonePrefix + phone, out int phoneSent) && phoneSent >= _options.DailyPhoneLimit)
            {
                throw new ArgumentException("今日验证码发送次数已达上限，请明天再试或联系管理员。");
            }
            if (!string.IsNullOrEmpty(clientIp)
                && _cache.TryGetValue(DailyIpPrefix + clientIp, out int ipSent) && ipSent >= _options.DailyIpLimit)
            {
                throw new ArgumentException("当前网络验证码请求过于频繁，请稍后再试。");
            }
            if (_options.DailyGlobalLimit > 0
                && _cache.TryGetValue(DailyGlobalKey, out int globalSent) && globalSent >= _options.DailyGlobalLimit)
            {
                throw new ArgumentException("系统繁忙，请稍后再试。");
            }

            var code = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
            var outcome = await _sender.SendAsync(phone, code, cancellationToken);
            if (!outcome.Success)
            {
                throw new InvalidOperationException(outcome.Message);
            }

            _cache.Set(sendKey, true, TimeSpan.FromSeconds(_options.RetrySeconds));
            _cache.Set(CodeKeyPrefix + phone, code, TimeSpan.FromSeconds(_options.CodeExpireSeconds));
            _cache.Remove(FailKeyPrefix + phone);

            // 发送成功后才计数，失败不计入日额度。
            var phoneCount = IncrementDaily(DailyPhonePrefix + phone);
            if (!string.IsNullOrEmpty(clientIp))
            {
                IncrementDaily(DailyIpPrefix + clientIp);
            }
            if (_options.DailyGlobalLimit > 0)
            {
                IncrementDaily(DailyGlobalKey);
            }

            return new SendSmsCodeResult
            {
                Success = true,
                RetrySeconds = _options.RetrySeconds,
                Message = outcome.Message,
                DebugCode = outcome.DebugCode
            };
        }

        /// <summary>读一次当日计数；达到上限返回 true。</summary>
        private int GetDaily(string key)
        {
            return _cache.TryGetValue(key, out int count) ? count : 0;
        }

        /// <summary>当日计数 +1，返回累计值。窗口从首次发送起算 24 小时，IMemoryCache 非原子，
        /// 并发下可能轻微超发 1~2 条，属可接受误差。</summary>
        private int IncrementDaily(string key)
        {
            var count = GetDaily(key) + 1;
            _cache.Set(key, count, DailyWindow);
            return count;
        }

        /// <summary>校验验证码；成功后立即作废，失败计入锁定窗口，累计超限直接作废验证码（防暴力枚举）。</summary>
        public bool Verify(string phone, string code)
        {
            phone = (phone ?? string.Empty).Trim();
            code = (code ?? string.Empty).Trim();
            if (!PhonePattern.IsMatch(phone) || code.Length == 0)
            {
                return false;
            }

            var key = CodeKeyPrefix + phone;
            if (!_cache.TryGetValue(key, out string? saved) || string.IsNullOrEmpty(saved))
            {
                return false;
            }

            var matches = CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(saved),
                Encoding.UTF8.GetBytes(code));
            if (matches)
            {
                _cache.Remove(key);
                _cache.Remove(FailKeyPrefix + phone);
                return true;
            }

            var failures = GetDaily(FailKeyPrefix + phone) + 1;
            if (failures >= _options.MaxVerifyFailures)
            {
                // 错满上限直接作废，攻击者必须重新触发发送（受全部发送侧闸门约束）。
                _cache.Remove(key);
                _cache.Remove(FailKeyPrefix + phone);
            }
            else
            {
                _cache.Set(FailKeyPrefix + phone, failures, TimeSpan.FromSeconds(_options.CodeExpireSeconds));
            }

            return false;
        }
    }
}
