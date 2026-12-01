using System.Security.Cryptography;
using System.Text;

namespace YunCai.TaxGateway.Contracts
{
    /// <summary>
    /// 主 API 与税局服务之间的内部凭据。两个方向（主站调税局、税局回写登录态）都用同一个共享密钥，
    /// 放在请求头里。税局服务不认证终端用户：用户身份与账套权限由主 API 校验完再带进来。
    /// </summary>
    public static class TaxGatewayAuth
    {
        /// <summary>内部请求头名称；两侧都必须带，且值必须完全一致。</summary>
        public const string HeaderName = "X-YunCai-Internal-Key";

        /// <summary>等长比较，避免用耗时差异探测密钥。</summary>
        public static bool KeyMatches(string? provided, string expected)
        {
            if (string.IsNullOrEmpty(provided) || string.IsNullOrEmpty(expected))
            {
                return false;
            }

            var left = Encoding.UTF8.GetBytes(provided);
            var right = Encoding.UTF8.GetBytes(expected);
            return left.Length == right.Length && CryptographicOperations.FixedTimeEquals(left, right);
        }
    }
}
