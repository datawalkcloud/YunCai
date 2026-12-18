using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using YunCai.Modules.Identity.Application;

namespace YunCai.Modules.Identity.Infrastructure.Sms
{
    /// <summary>
    /// 阿里云短信通道：调用 dysmsapi 的 SendSms 接口（RPC 风格，HMAC-SHA1 签名），
    /// 不引入官方 SDK，直接用 IHttpClientFactory 完成，契合主站「少依赖」的取向。
    /// 验证码的生成、有效期与限频由 <see cref="SmsCodeService"/> 负责，本类只管把码发出去。
    /// </summary>
    public sealed class AliyunSmsSender(IHttpClientFactory httpClientFactory, IOptions<SmsOptions> options) : ISmsSender
    {
        private const string Action = "SendSms";
        private const string ApiVersion = "2017-05-25";

        private readonly SmsOptions _options = options.Value;

        public string Name => "阿里云短信";

        public async Task<SmsSendOutcome> SendAsync(string phone, string code, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(_options.AccessKeyId)
                || string.IsNullOrWhiteSpace(_options.AccessKeySecret)
                || string.IsNullOrWhiteSpace(_options.SignName)
                || string.IsNullOrWhiteSpace(_options.TemplateCode))
            {
                return new SmsSendOutcome(false, "短信通道未配置，暂时无法使用手机验证码登录。");
            }

            string paramKey = string.IsNullOrWhiteSpace(_options.TemplateCodeParam) ? "code" : _options.TemplateCodeParam.Trim();
            string templateParam = JsonSerializer.Serialize(new Dictionary<string, string> { [paramKey] = code });

            var parameters = new Dictionary<string, string>
            {
                ["Action"] = Action,
                ["Version"] = ApiVersion,
                ["Format"] = "JSON",
                ["AccessKeyId"] = _options.AccessKeyId,
                ["SignatureMethod"] = "HMAC-SHA1",
                ["SignatureVersion"] = "1.0",
                ["SignatureNonce"] = Guid.NewGuid().ToString(),
                ["Timestamp"] = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                ["RegionId"] = string.IsNullOrWhiteSpace(_options.RegionId) ? "cn-hangzhou" : _options.RegionId,
                ["PhoneNumbers"] = phone,
                ["SignName"] = _options.SignName,
                ["TemplateCode"] = _options.TemplateCode,
                ["TemplateParam"] = templateParam,
            };

            string endpoint = string.IsNullOrWhiteSpace(_options.Endpoint) ? "dysmsapi.aliyuncs.com" : _options.Endpoint.Trim();
            string url = $"https://{endpoint}/?{BuildSignedUrl(parameters, _options.AccessKeySecret)}";

            HttpClient client = httpClientFactory.CreateClient("aliyun-sms");
            client.Timeout = TimeSpan.FromSeconds(10);
            try
            {
                using HttpResponseMessage response = await client.GetAsync(url, cancellationToken);
                string body = await response.Content.ReadAsStringAsync(cancellationToken);

                using JsonDocument doc = JsonDocument.Parse(body);
                JsonElement root = doc.RootElement;
                string aliyunCode = ReadString(root, "Code");

                if (string.Equals(aliyunCode, "OK", StringComparison.OrdinalIgnoreCase))
                {
                    return new SmsSendOutcome(true, "验证码已发送，请查收短信。");
                }

                string message = ReadString(root, "Message");
                return new SmsSendOutcome(false, $"短信发送失败（{aliyunCode}）：{message}");
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
            {
                return new SmsSendOutcome(false, "短信服务暂时不可用，请稍后重试。");
            }
        }

        /// <summary>按阿里云 RPC 签名规范拼接已签名的查询串（不含前导 https 与域名）。</summary>
        private static string BuildSignedUrl(Dictionary<string, string> parameters, string accessKeySecret)
        {
            // 1) 参数按编码后的 key 升序排列，构造规范化查询串。
            var ordered = parameters
                .Select(kv => new { Key = PercentEncode(kv.Key), Value = PercentEncode(kv.Value) })
                .OrderBy(x => x.Key, StringComparer.Ordinal)
                .ToList();

            string canonical = string.Join("&", ordered.Select(x => $"{x.Key}={x.Value}"));

            // 2) StringToSign = HTTPMethod & percentEncode("/") & percentEncode(canonical)。
            string stringToSign = "GET&" + PercentEncode("/") + "&" + PercentEncode(canonical);

            // 3) Signature = Base64(HMAC-SHA1(AccessKeySecret + "&", StringToSign))。
            using var hmac = new HMACSHA1(Encoding.UTF8.GetBytes(accessKeySecret + "&"));
            byte[] hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(stringToSign));
            string signature = Convert.ToBase64String(hash);

            return canonical + "&Signature=" + PercentEncode(signature);
        }

        /// <summary>阿里云要求的 RFC3986 百分号编码：空格→%20、* →%2A、%7E→~。</summary>
        private static string PercentEncode(string value)
        {
            return Uri.EscapeDataString(value)
                .Replace("+", "%20", StringComparison.Ordinal)
                .Replace("*", "%2A", StringComparison.Ordinal)
                .Replace("%7E", "~", StringComparison.Ordinal);
        }

        private static string ReadString(JsonElement root, string name)
            => root.TryGetProperty(name, out JsonElement el) && el.ValueKind == JsonValueKind.String
                ? el.GetString() ?? string.Empty
                : string.Empty;
    }
}
