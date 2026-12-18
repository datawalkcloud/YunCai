using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace YunCai.TaxGateway.Infrastructure
{
    /// <summary>
    /// 个税（自然人电子税务局）响应解析共用的取值工具：接口字段名有拼音缩写与中文键两套风格，
    /// 且各省前置系统可能再包一层，所以统一按「候选字段名」取值，并把命中的数组递归找出来。
    /// </summary>
    internal static class IitPayloadReader
    {
        internal static readonly JsonSerializerOptions RawJsonOptions = new()
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };

        /// <summary>
        /// 证件类型编码 → 名称。
        /// ITS 真机 sfzjlxDm 是 2xx/5xx 段（201=居民身份证），历史/门户接口用 1..10；两套都收。
        /// 未识别时保留原值。
        /// </summary>
        private static readonly Dictionary<string, string> IdTypeNames = new(StringComparer.Ordinal)
        {
            ["1"] = "居民身份证", ["201"] = "居民身份证",
            ["2"] = "军官证", ["210"] = "军官证",
            ["3"] = "士兵证",
            ["4"] = "武警警官证",
            ["5"] = "港澳居民来往内地通行证", ["213"] = "港澳居民来往内地通行证",
            ["6"] = "外交人员身份证件",
            ["7"] = "外国人永久居留身份证", ["233"] = "外国人永久居留身份证",
            ["8"] = "台湾居民来往大陆通行证", ["518"] = "台湾居民来往大陆通行证",
            ["9"] = "护照", ["217"] = "护照",
            ["10"] = "港澳台居民居住证", ["237"] = "港澳台居民居住证",
        };

        /// <summary>递归收集「元素是对象」的数组，深度限制防止把整棵响应树翻到底。</summary>
        internal static void CollectArrays(JsonNode node, List<JsonArray> arrays, int depth)
        {
            if (depth > 8)
            {
                return;
            }

            if (node is JsonArray array)
            {
                if (array.Count > 0 && array.Any(item => item is JsonObject))
                {
                    arrays.Add(array);
                }

                foreach (var item in array)
                {
                    if (item is not null)
                    {
                        CollectArrays(item, arrays, depth + 1);
                    }
                }

                return;
            }

            if (node is JsonObject obj)
            {
                foreach (var pair in obj)
                {
                    if (pair.Value is not null)
                    {
                        CollectArrays(pair.Value, arrays, depth + 1);
                    }
                }
            }
        }

        /// <summary>按候选字段名取第一个非空字符串值。</summary>
        internal static string PickText(JsonObject obj, IReadOnlyList<string> hints)
        {
            foreach (var hint in hints)
            {
                if (obj.TryGetPropertyValue(hint, out var value))
                {
                    var text = ValueToString(value);
                    if (text.Length > 0)
                    {
                        return text;
                    }
                }
            }

            return string.Empty;
        }

        /// <summary>
        /// 取日期并截到 yyyy-MM-dd；1900-01-01 是个税侧「无该日期」的占位值。
        /// 13 位纯数字按 CST 时区的 epoch ms 解析——ITS 真机 rzsgcyrq / lzrq 就是这种形态
        /// （例：1761062400000 = 2025-10-22 00:00 CST）。不加东八区偏移直接 ToUnixTime 会退回前一天。
        /// </summary>
        internal static string PickDate(JsonObject obj, IReadOnlyList<string> hints)
        {
            var text = PickText(obj, hints);
            if (text.Length == 0 || text.StartsWith("1900", StringComparison.Ordinal))
            {
                return string.Empty;
            }

            if (text.Length == 13 && long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var ms)
                && ms > 0 && ms <= 4102444800000L)
            {
                return DateTimeOffset
                    .FromUnixTimeMilliseconds(ms)
                    .ToOffset(TimeSpan.FromHours(8))
                    .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }

            return text.Length >= 10 ? text[..10] : text;
        }

        /// <summary>把布尔/0-1/「是否」几种写法统一成「是」或「否」，取不到返回空串。</summary>
        internal static string PickBoolText(JsonObject obj, IReadOnlyList<string> hints)
        {
            foreach (var hint in hints)
            {
                if (!obj.TryGetPropertyValue(hint, out var value) || value is null)
                {
                    continue;
                }

                if (value.GetValueKind() == JsonValueKind.True)
                {
                    return "是";
                }

                if (value.GetValueKind() == JsonValueKind.False)
                {
                    return "否";
                }

                var text = ValueToString(value);
                if (text is "1" or "true" or "是")
                {
                    return "是";
                }

                if (text is "0" or "false" or "否")
                {
                    return "否";
                }
            }

            return string.Empty;
        }

        /// <summary>Y/N（大小写、是/否、true/false、1/0）统一成布尔；取不到返回 false。</summary>
        internal static bool PickYesNo(JsonObject obj, IReadOnlyList<string> hints)
        {
            foreach (var hint in hints)
            {
                if (!obj.TryGetPropertyValue(hint, out var value) || value is null)
                {
                    continue;
                }

                var text = ValueToString(value).ToUpperInvariant();
                if (text is "Y" or "是" or "TRUE" or "1")
                {
                    return true;
                }

                if (text is "N" or "否" or "FALSE" or "0")
                {
                    return false;
                }
            }

            return false;
        }

        /// <summary>
        /// 从 18 位明文身份证号推出生日期（第 7–14 位 YYYYMMDD）；脱敏号（含 *）或格式不符返回空串。
        /// </summary>
        internal static string DeriveBirth(string idNo)
        {
            if (idNo.Length != 18 || idNo.Contains('*', StringComparison.Ordinal))
            {
                return string.Empty;
            }

            var y = idNo[6..10];
            var m = idNo[10..12];
            var d = idNo[12..14];
            if (!int.TryParse(y, out var year) || !int.TryParse(m, out var mm) || !int.TryParse(d, out var dd))
            {
                return string.Empty;
            }

            if (year < 1900 || year > 2100 || mm < 1 || mm > 12 || dd < 1 || dd > 31)
            {
                return string.Empty;
            }

            return $"{y}-{m}-{d}";
        }

        internal static string ValueToString(JsonNode? value)
        {
            if (value is null || value.GetValueKind() is JsonValueKind.Null)
            {
                return string.Empty;
            }

            if (value.GetValueKind() is JsonValueKind.String)
            {
                return value.GetValue<string>().Trim();
            }

            return value.ToJsonString().Trim().Trim('"');
        }

        /// <summary>取金额：兼容 1234.5、"1,234.50" 与数字字符串三种写法，取不到返回 0。</summary>
        internal static decimal PickDecimal(JsonObject obj, IReadOnlyList<string> hints)
        {
            var text = PickText(obj, hints);
            if (text.Length == 0)
            {
                return 0m;
            }

            var cleaned = text.Replace(",", string.Empty).Replace("元", string.Empty).Trim();
            return decimal.TryParse(cleaned, NumberStyles.Number, CultureInfo.InvariantCulture, out var value)
                ? value
                : 0m;
        }

        internal static string MapIdType(string raw)
        {
            if (raw.Length == 0)
            {
                return string.Empty;
            }

            return IdTypeNames.TryGetValue(raw, out var name) ? name : raw;
        }

        /// <summary>按 Key 去重，保留首次出现的行。</summary>
        internal static List<T> DedupBy<T>(List<T> rows, Func<T, string> keyOf)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var result = new List<T>();
            foreach (var row in rows)
            {
                if (seen.Add(keyOf(row)))
                {
                    result.Add(row);
                }
            }

            return result;
        }

        /// <summary>诊断信息里的接口地址只留路径与查询串，避免整行过长。</summary>
        internal static string Shorten(string url)
        {
            if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
            {
                url = uri.PathAndQuery;
            }

            return url.Length <= 90 ? url : url[..90];
        }

        /// <summary>解析单个响应体；解析不出行时回传候选数组的字段名，供补解析规则。</summary>
        internal static List<JsonArray> ArraysOf(string body)
        {
            var root = ParseRoot(body);
            var arrays = new List<JsonArray>();
            if (root is not null)
            {
                CollectArrays(root, arrays, 0);
            }

            return arrays;
        }

        /// <summary>安全解析响应体为 JsonNode；非法 JSON 返回 null。</summary>
        internal static JsonNode? ParseRoot(string body)
        {
            try
            {
                return JsonNode.Parse(body);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        /// <summary>
        /// 从响应根里挑「扁平单人对象」（详情接口形态）：data / data.result / result 直接就是一个人员对象。
        /// 只认这几个固定挂载点，避免把无关对象误判成人。真正的字段成立与否由调用方（BuildRow）把关。
        /// </summary>
        internal static List<JsonObject> PersonObjectsOf(JsonNode? root)
        {
            var outObjs = new List<JsonObject>();
            if (root is not JsonObject obj)
            {
                return outObjs;
            }

            var seen = new HashSet<JsonNode>();
            void Add(JsonNode? node)
            {
                if (node is JsonObject o && seen.Add(o))
                {
                    outObjs.Add(o);
                }
            }

            var data = obj["data"];
            Add(obj);
            Add(data);
            if (data is JsonObject dataObj)
            {
                Add(dataObj["result"]);
            }

            return outObjs;
        }
    }
}
