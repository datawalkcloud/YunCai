using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using YunCai.Modules.AccountSets.Application;

namespace YunCai.Modules.AccountSets.Infrastructure
{
    /// <summary>
    /// 中国外汇交易中心「人民币汇率中间价」(CcprHisNew) 报文解析器。
    /// 真实结构（已用线上样本核对）：<c>data.head</c> 是币对标签数组，<c>records</c> 在<b>顶层</b>（与 data 平级），
    /// 每条 <c>records[i].values</c> 与 head <b>按下标一一对应</b>；未发布的格子是 <c>"---"</c>。
    /// 标签三种形态统一归一为「1 外币 = ? 人民币」：直接标价 <c>USD/CNY</c>、百单位 <c>100JPY/CNY</c>（÷100）、
    /// 间接标价 <c>CNY/XXX</c>（取倒数）。
    /// </summary>
    public static class CcprParser
    {
        // 形如 100JPY/CNY 或 USD/CNY 或 CNY/MOP：可选数字前缀 + 三字码 / 三字码。
        private static readonly Regex PairPattern = new(@"^(\d+)?([A-Z]{3})/([A-Z]{3})$", RegexOptions.Compiled);

        /// <summary>解析原始 JSON 报文为按日期倒序的 fixing 序列；结构异常时抛出带上下文的异常。</summary>
        public static IReadOnlyList<ExchangeRateFixing> Parse(string json)
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (!root.TryGetProperty("data", out var data)
                || !data.TryGetProperty("head", out var headEl)
                || headEl.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidOperationException("中间价报文缺少 data.head 表头。");
            }

            if (!root.TryGetProperty("records", out var recordsEl) || recordsEl.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidOperationException("中间价报文缺少顶层 records 数组。");
            }

            var head = headEl.EnumerateArray().Select(e => e.GetString() ?? string.Empty).ToArray();

            var fixings = new List<ExchangeRateFixing>();
            foreach (var record in recordsEl.EnumerateArray())
            {
                if (!record.TryGetProperty("values", out var valuesEl) || valuesEl.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                if (!TryParseDate(record, out var date))
                {
                    continue;
                }

                var values = valuesEl.EnumerateArray().Select(e => e.GetString() ?? string.Empty).ToArray();
                var map = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
                for (var i = 0; i < head.Length && i < values.Length; i++)
                {
                    if (Normalize(head[i], values[i], out var code, out var rate))
                    {
                        map[code] = rate;
                    }
                }

                if (map.Count > 0)
                {
                    fixings.Add(new ExchangeRateFixing(date, map));
                }
            }

            return fixings.OrderByDescending(f => f.Date).ToList();
        }

        private static bool TryParseDate(JsonElement record, out DateOnly date)
        {
            date = default;
            return record.TryGetProperty("date", out var dateEl)
                && DateOnly.TryParseExact(dateEl.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
        }

        /// <summary>把单个币对标签 + 原始报价归一为「1 外币 = ? 人民币」。占位 / 非法值返回 false。</summary>
        private static bool Normalize(string label, string rawValue, out string foreignCode, out decimal cnyPerUnit)
        {
            foreignCode = string.Empty;
            cnyPerUnit = 0m;

            if (string.IsNullOrWhiteSpace(rawValue) || rawValue.Trim() == "---")
            {
                return false;
            }

            if (!decimal.TryParse(rawValue.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out var value) || value <= 0m)
            {
                return false;
            }

            var match = PairPattern.Match(label.Trim().ToUpperInvariant());
            if (!match.Success)
            {
                return false;
            }

            var units = int.TryParse(match.Groups[1].Value, out var u) && u > 0 ? u : 1;
            var baseCur = match.Groups[2].Value;
            var quoteCur = match.Groups[3].Value;

            if (quoteCur == "CNY")
            {
                // 直接标价：{units} 外币 = value 人民币。
                foreignCode = baseCur;
                cnyPerUnit = value / units;
                return true;
            }

            if (baseCur == "CNY")
            {
                // 间接标价：{units} 人民币 = value 外币 ⇒ 1 外币 = units / value 人民币（units 通常为 1）。
                foreignCode = quoteCur;
                cnyPerUnit = units / value;
                return true;
            }

            return false;
        }
    }
}
