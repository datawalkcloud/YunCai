using System.Globalization;

namespace YunCai.Modules.Salary.Domain;

internal static class EmployeeDocumentNumber
{
    private static readonly int[] Weights = [7, 9, 10, 5, 8, 4, 2, 1, 6, 3, 7, 9, 10, 5, 8, 4, 2];
    private const string CheckDigits = "10X98765432";

    public static string KeyOf(string? number) => number?.Trim().ToUpperInvariant() ?? string.Empty;

    /// <summary>人工录入校验。居民身份证按 GB 11643 校验结构，不核验证件真伪。</summary>
    public static string? ValidationError(EmployeeIdType type, string number)
    {
        if (number.Length == 0) return null;
        if (!Enum.IsDefined(type)) return "请选择有效的证件类型。";
        if (number.Length > 30 || number.Contains('*')) return "请填写完整证件号码，且不得超过 30 位。";
        if (type != EmployeeIdType.ResidentIdCard) return null;
        if (number.Length != 18) return "居民身份证号码必须为 18 位。";

        var sum = 0;
        for (var i = 0; i < Weights.Length; i++)
        {
            if (!char.IsAsciiDigit(number[i])) return "居民身份证号码前 17 位必须为数字。";
            sum += (number[i] - '0') * Weights[i];
        }
        if (!DateOnly.TryParseExact(number.AsSpan(6, 8), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            return "居民身份证号码中的出生日期无效。";
        return number[17] == CheckDigits[sum % 11] ? null : "居民身份证号码的校验码不正确。";
    }
}
