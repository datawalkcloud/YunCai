using System.Globalization;
using YunCai.Modules.Salary.Application;

namespace YunCai.Modules.Salary.Api
{
    /// <summary>
    /// 把「自然人电子税务局（扣缴端 / Web 端）人员信息采集 → 导出 → 全部人员」得到的 Excel 表，
    /// 解析成 <see cref="IitPersonnelSyncRow"/>，复用 SyncIitPersonnelAsync 的匹配 / 写档逻辑。
    ///
    /// 税局导出表的列名各省/各版本略有差异（联系电话 vs 手机号码、证照号码 vs 证件号码…），
    /// 所以按「候选列名」容错匹配，与 IitPersonnelPayloadParser 的 hint 思路一致。
    /// 缺「性别 / 出生日期」列、但证照号码是 18 位明文时，从身份证号推导（第 7–14 位生日、第 17 位奇偶性别）。
    /// </summary>
    internal static class TaxRosterTableParser
    {
        private static readonly string[] NameHints = ["姓名", "纳税人姓名（中文）", "纳税人姓名(中文)", "人员姓名", "中文名", "姓名(中文)", "姓名（中文）"];
        private static readonly string[] IdNoHints = ["证件号码", "证照号码", "身份证件号码", "居民身份证号码", "身份证件号", "身份证号", "纳税人识别号", "号码"];
        private static readonly string[] IdTypeHints = ["证件类型", "证照类型", "身份证件类型"];
        private static readonly string[] PhoneHints = ["手机号码", "联系电话", "手机号", "手机", "电话", "联系方式"];
        private static readonly string[] BirthHints = ["出生日期", "出生年月", "生日"];
        private static readonly string[] GenderHints = ["性别"];
        private static readonly string[] HireHints = ["任职受雇从业日期", "任职受雇日期", "任职日期", "入职日期", "雇工日期"];
        private static readonly string[] LeaveHints = ["离职日期"];
        private static readonly string[] StatusHints = ["人员状态", "状态"];
        private static readonly string[] EmployHints = ["任职受雇从业类型", "从业类型", "人员类型"];
        private static readonly string[] DeptHints = ["部门", "部门名称", "所在部门"];
        private static readonly string[] DisabledHints = ["是否残疾", "残疾", "残疾人"];
        private static readonly string[] MartyrHints = ["是否烈属", "烈属"];
        private static readonly string[] SoloHints = ["是否孤老", "孤老"];

        // 办税大厅A表采集表里有「子表头行」和「1.0|2.0… 列号行」，姓名/号码列会落进这些噪声值，用这个集合挡掉。
        private static readonly HashSet<string> HeaderLabels = new(StringComparer.Ordinal)
        {
            "姓名", "纳税人姓名（中文）", "中文名", "序号", "工号", "性别", "出生日期", "出生年月",
            "手机号码", "联系电话", "手机号", "电话", "证件号码", "证照号码", "身份证件号码", "身份证号", "号码", "纳税人识别号",
            "证件类型", "证照类型", "身份证件类型", "国籍（地区）", "国籍", "人员状态", "状态", "部门",
            "电子邮箱", "邮箱", "备注", "更新时间", "报送状态", "身份验证状态", "任职受雇从业日期", "离职日期",
            "任职受雇从业类型", "从业类型", "是否残疾", "是否烈属", "是否孤老", "职务", "学历", "姓名（中文）", "姓名(中文)",
        };

        public sealed record Result(List<IitPersonnelSyncRow> Rows, List<string> MissingColumns);

        /// <summary>解析税局导出表；返回人员行 + 没匹配上的关键列名（供首跑核对真实表头）。</summary>
        public static Result Parse(List<Dictionary<string, string?>> sheet)
        {
            var rows = new List<IitPersonnelSyncRow>();
            var detected = new HashSet<string>(StringComparer.Ordinal);
            foreach (var row in sheet)
            {
                foreach (var key in row.Keys)
                {
                    detected.Add(key);
                }

                var name = Pick(row, NameHints);
                // 噪声行：姓名空 / 姓名本身就是某个表头标签（子表头行）/ 姓名是纯数字（列号行）。
                if (string.IsNullOrWhiteSpace(name) || HeaderLabels.Contains(name) || IsNumbery(name))
                {
                    continue;
                }

                var idRaw = Pick(row, IdNoHints);
                var phoneRaw = Pick(row, PhoneHints);
                var idNo = IsValidId(idRaw) ? idRaw : string.Empty;
                var phone = IsValidPhone(phoneRaw) ? phoneRaw : string.Empty;
                // 既没有像样的证件号、也没有像样的手机号，判为噪声（如「1.0|2.0」列号行）。
                if (idNo.Length == 0 && phone.Length == 0)
                {
                    continue;
                }

                var gender = Pick(row, GenderHints);
                var birth = NormalizeDate(Pick(row, BirthHints));
                if (IsPlainId(idNo))
                {
                    if (string.IsNullOrWhiteSpace(gender))
                    {
                        gender = GenderFromId(idNo);
                    }

                    if (string.IsNullOrWhiteSpace(birth))
                    {
                        birth = BirthFromId(idNo);
                    }
                }

                rows.Add(new IitPersonnelSyncRow
                {
                    Name = name,
                    IdTypeText = CleanIdType(Pick(row, IdTypeHints)),
                    IdNo = idNo,
                    GenderText = gender,
                    Phone = phone,
                    BirthDate = birth,
                    HireDate = NormalizeDate(Pick(row, HireHints)),
                    LeaveDate = NormalizeDate(Pick(row, LeaveHints)),
                    StatusText = Pick(row, StatusHints),
                    EmployTypeText = Pick(row, EmployHints),
                    Dept = Pick(row, DeptHints),
                    IsDisabled = YesNo(Pick(row, DisabledHints)),
                    IsMartyrFamily = YesNo(Pick(row, MartyrHints)),
                    IsSoloElder = YesNo(Pick(row, SoloHints)),
                });
            }

            // 关键列一个都没命中时，回传"表里到底有哪些列"，方便对照补 hint。
            var missing = new List<string>();
            if (detected.Count > 0 && !Overlaps(detected, NameHints) && !Overlaps(detected, IdNoHints))
            {
                missing.Add("未识别到「姓名 / 证件号码」列，实际表头：" + string.Join("|", detected));
            }

            return new Result(rows, missing);
        }

        private static bool Overlaps(HashSet<string> detected, string[] hints)
            => hints.Any(detected.Contains);

        private static string Pick(Dictionary<string, string?> row, string[] hints)
        {
            foreach (var hint in hints)
            {
                if (row.TryGetValue(hint, out var value) && !string.IsNullOrWhiteSpace(value))
                {
                    return value.Trim();
                }
            }

            return string.Empty;
        }

        /// <summary>有效证件号：≥6 位、含数字、且不是表头标签（脱敏号含 * 也算，写档时由 Writable 处理）。</summary>
        private static bool IsValidId(string raw)
            => raw.Length >= 6 && !HeaderLabels.Contains(raw) && raw.Any(char.IsDigit);

        /// <summary>有效手机号：去掉非数字后 ≥7 位（容忍 +86、空格、脱敏 134****5680）。</summary>
        private static bool IsValidPhone(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw) || HeaderLabels.Contains(raw))
            {
                return false;
            }

            var digits = new string(raw.Where(char.IsDigit).ToArray());
            return digits.Length >= 7;
        }

        private static bool IsNumbery(string text)
            => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out _);

        /// <summary>办税大厅表把证件类型写成「__201__居民身份证」这种编码前缀，剥掉只留名称。</summary>
        private static string CleanIdType(string raw)
        {
            var idx = raw.LastIndexOf("__", StringComparison.Ordinal);
            return idx >= 0 && idx + 2 < raw.Length ? raw[(idx + 2)..].Trim() : raw;
        }

        private static bool IsPlainId(string idNo)
            => idNo.Length == 18 && !idNo.Contains('*', StringComparison.Ordinal);

        private static string GenderFromId(string idNo)
        {
            var c = idNo[16];
            return char.IsDigit(c) ? (int.IsOddInteger(c - '0') ? "男" : "女") : string.Empty;
        }

        private static string BirthFromId(string idNo)
        {
            var y = idNo[6..10];
            var m = idNo[10..12];
            var d = idNo[12..14];
            if (!int.TryParse(y, out var year) || !int.TryParse(m, out var mm) || !int.TryParse(d, out var dd))
            {
                return string.Empty;
            }

            if (year < 1900 || year > 2100 || mm is < 1 or > 12 || dd is < 1 or > 31)
            {
                return string.Empty;
            }

            return $"{y}-{m}-{d}";
        }

        /// <summary>把 1900-01-01 占位、斜杠日期、Excel 序列号统一成 yyyy-MM-dd；非日期原样返回。</summary>
        private static string NormalizeDate(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return string.Empty;
            }

            var text = raw.Trim().Replace('/', '-').Replace('.', '-');
            if (text.StartsWith("1900", StringComparison.Ordinal))
            {
                return string.Empty;
            }

            // 万一 dateAware 没生效、日期仍是 Excel 序列号（纯数字 1..60000），按 1900 历换算。
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var serial)
                && serial >= 1 && serial <= 60000 && !text.Contains('-', StringComparison.Ordinal))
            {
                try
                {
                    return DateTime.FromOADate(serial).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                }
                catch (ArgumentException)
                {
                    return text;
                }
            }

            // 取日期部分（容忍 yyyy-MM-dd 后面带时间）。
            var dash = text.IndexOf('-');
            if (dash > 0 && text.Length >= 10 && DateTime.TryParse(text, CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var parsed))
            {
                return parsed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }

            return text.Length >= 10 ? text[..10] : text;
        }

        private static bool YesNo(string raw)
        {
            var t = raw.Trim().ToUpperInvariant();
            return t is "Y" or "是" or "TRUE" or "1";
        }
    }
}
