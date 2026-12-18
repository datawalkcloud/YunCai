namespace YunCai.Modules.Identity.Application
{
    /// <summary>短信验证码配置，对应配置节 "YunCai:Sms"。</summary>
    public class SmsOptions
    {
        /// <summary>
        /// 短信通道："Mock"（本地模拟，验证码回显在响应里）、"Aliyun"（阿里云短信）。
        /// 其它值或空视为未配置，一律拒绝发送。
        /// </summary>
        public string Provider { get; set; } = string.Empty;

        /// <summary>验证码有效期（秒）。</summary>
        public int CodeExpireSeconds { get; set; } = 300;

        /// <summary>同一手机号两次发送的最小间隔（秒）。</summary>
        public int RetrySeconds { get; set; } = 60;

        /// <summary>
        /// 同一手机号 24 小时内最大发送次数。防止竞争对手或脚本换 IP 轰炸单个号码。
        /// </summary>
        public int DailyPhoneLimit { get; set; } = 10;

        /// <summary>
        /// 同一来源 IP 24 小时内最大发送次数。防止单机脚本遍历手机号批量刷短信。
        /// </summary>
        public int DailyIpLimit { get; set; } = 30;

        /// <summary>
        /// 同一手机号单个验证码累计校验失败次数上限，达到后立即作废该验证码。
        /// 防止对 6 位验证码做暴力枚举。
        /// </summary>
        public int MaxVerifyFailures { get; set; } = 5;

        /// <summary>
        /// 全站 24 小时内最大发送总量（0 = 不限）。作为兜底闸门：前两层按号/IP
        /// 的限制都可能被分布式刷量绕过，超出即拒绝发送，保住短信通道账单。
        /// </summary>
        public int DailyGlobalLimit { get; set; } = 2000;

        /// <summary>阿里云 AccessKey ID。生产环境请用环境变量注入，勿写进版本库。</summary>
        public string AccessKeyId { get; set; } = string.Empty;

        /// <summary>阿里云 AccessKey Secret。生产环境请用环境变量注入，勿写进版本库。</summary>
        public string AccessKeySecret { get; set; } = string.Empty;

        /// <summary>短信签名（阿里云控制台审核通过的签名名称）。</summary>
        public string SignName { get; set; } = string.Empty;

        /// <summary>短信模板 CODE，例如 SMS_123456789。</summary>
        public string TemplateCode { get; set; } = string.Empty;

        /// <summary>模板中承载验证码的变量名，默认 code，对应模板里的 ${code}。</summary>
        public string TemplateCodeParam { get; set; } = "code";

        /// <summary>接入点域名，默认国内 dysmsapi.aliyuncs.com。</summary>
        public string Endpoint { get; set; } = "dysmsapi.aliyuncs.com";

        /// <summary>地域 ID，默认 cn-hangzhou。</summary>
        public string RegionId { get; set; } = "cn-hangzhou";
    }
}
