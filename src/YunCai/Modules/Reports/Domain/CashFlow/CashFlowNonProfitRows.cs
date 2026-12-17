using System.Globalization;

namespace YunCai.Modules.Reports.Domain.CashFlow
{
    /// <summary>
    /// 民间非营利组织现金流量表（会民非03表，财会〔2004〕7 号；2024 新制度沿用同一表式）标准行次。
    /// 分业务活动、投资活动、筹资活动三段，各段设现金流入小计、现金流出小计与活动净额，
    /// 末行「现金及现金等价物净增加额」(61)。表式不含期初/期末现金余额行，与一般企业/小企业表不同。
    /// </summary>
    public static class CashFlowNonProfitRows
    {
        public static readonly IReadOnlyList<CashFlowRowDef> All = new List<CashFlowRowDef>
        {
            // 一、业务活动产生的现金流量
            new(1, "接受捐赠收到的现金", CashFlowSection.Operating, CashFlowRowKind.Inflow),
            new(2, "收取会费收到的现金", CashFlowSection.Operating, CashFlowRowKind.Inflow),
            new(3, "提供服务收到的现金", CashFlowSection.Operating, CashFlowRowKind.Inflow),
            new(4, "销售商品收到的现金", CashFlowSection.Operating, CashFlowRowKind.Inflow),
            new(5, "政府补助收到的现金", CashFlowSection.Operating, CashFlowRowKind.Inflow),
            new(8, "收到的其他与业务活动有关的现金", CashFlowSection.Operating, CashFlowRowKind.Inflow),
            new(13, "现金流入小计", CashFlowSection.Operating, CashFlowRowKind.Subtotal),
            new(14, "提供捐赠或者资助支付的现金", CashFlowSection.Operating, CashFlowRowKind.Outflow),
            new(15, "支付给员工以及为员工支付的现金", CashFlowSection.Operating, CashFlowRowKind.Outflow),
            new(16, "购买商品、接受服务支付的现金", CashFlowSection.Operating, CashFlowRowKind.Outflow),
            new(19, "支付的其他与业务活动有关的现金", CashFlowSection.Operating, CashFlowRowKind.Outflow),
            new(23, "现金流出小计", CashFlowSection.Operating, CashFlowRowKind.Subtotal),
            new(24, "业务活动产生的现金流量净额", CashFlowSection.Operating, CashFlowRowKind.Subtotal),
            // 二、投资活动产生的现金流量
            new(25, "收回投资所收到的现金", CashFlowSection.Investing, CashFlowRowKind.Inflow),
            new(26, "取得投资收益所收到的现金", CashFlowSection.Investing, CashFlowRowKind.Inflow),
            new(27, "处置固定资产和无形资产所收回的现金", CashFlowSection.Investing, CashFlowRowKind.Inflow),
            new(30, "收到的其他与投资活动有关的现金", CashFlowSection.Investing, CashFlowRowKind.Inflow),
            new(34, "现金流入小计", CashFlowSection.Investing, CashFlowRowKind.Subtotal),
            new(35, "购建固定资产和无形资产所支付的现金", CashFlowSection.Investing, CashFlowRowKind.Outflow),
            new(36, "对外投资所支付的现金", CashFlowSection.Investing, CashFlowRowKind.Outflow),
            new(39, "支付的其他与投资活动有关的现金", CashFlowSection.Investing, CashFlowRowKind.Outflow),
            new(43, "现金流出小计", CashFlowSection.Investing, CashFlowRowKind.Subtotal),
            new(44, "投资活动产生的现金流量净额", CashFlowSection.Investing, CashFlowRowKind.Subtotal),
            // 三、筹资活动产生的现金流量
            new(45, "借款所收到的现金", CashFlowSection.Financing, CashFlowRowKind.Inflow),
            new(48, "收到的其他与筹资活动有关的现金", CashFlowSection.Financing, CashFlowRowKind.Inflow),
            new(50, "现金流入小计", CashFlowSection.Financing, CashFlowRowKind.Subtotal),
            new(51, "偿还借款所支付的现金", CashFlowSection.Financing, CashFlowRowKind.Outflow),
            new(52, "偿付利息所支付的现金", CashFlowSection.Financing, CashFlowRowKind.Outflow),
            new(55, "支付的其他与筹资活动有关的现金", CashFlowSection.Financing, CashFlowRowKind.Outflow),
            new(58, "现金流出小计", CashFlowSection.Financing, CashFlowRowKind.Subtotal),
            new(59, "筹资活动产生的现金流量净额", CashFlowSection.Financing, CashFlowRowKind.Subtotal),
            // 四、五
            new(60, "四、汇率变动对现金的影响额", null, CashFlowRowKind.ExchangeEffect),
            new(61, "五、现金及现金等价物净增加额", null, CashFlowRowKind.NetIncrease),
        };

        public static readonly IReadOnlyDictionary<int, CashFlowRowDef> ByLine =
            All.ToDictionary(r => r.Line, r => r);

        public static IReadOnlyList<int> InflowLines(CashFlowSection section) =>
            All.Where(r => r.Section == section && r.Kind == CashFlowRowKind.Inflow).Select(r => r.Line).ToList();

        public static IReadOnlyList<int> OutflowLines(CashFlowSection section) =>
            All.Where(r => r.Section == section && r.Kind == CashFlowRowKind.Outflow).Select(r => r.Line).ToList();

        /// <summary>各活动的（流入小计，流出小计，净额）行次。</summary>
        public static (int InflowSubtotal, int OutflowSubtotal, int Net) SubtotalLines(CashFlowSection section) => section switch
        {
            CashFlowSection.Operating => (13, 23, 24),
            CashFlowSection.Investing => (34, 43, 44),
            CashFlowSection.Financing => (50, 58, 59),
            _ => throw new ArgumentOutOfRangeException(nameof(section)),
        };

        public const int ExchangeEffectLine = 60;

        public const int NetIncreaseLine = 61;

        /// <summary>预置辅助项目名 → 会民非03表行次（同时兼容一般企业/小企业名称）。</summary>
        private static readonly IReadOnlyDictionary<string, int> AssistItemLinesByName =
            new Dictionary<string, int>(StringComparer.Ordinal)
            {
                ["接受捐赠收到的现金"] = 1,
                ["捐赠收入"] = 1,
                ["收取会费收到的现金"] = 2,
                ["会费收入"] = 2,
                ["提供服务收到的现金"] = 3,
                ["提供服务收入"] = 3,
                ["销售商品收到的现金"] = 4,
                ["商品销售收入"] = 4,
                ["政府补助收到的现金"] = 5,
                ["政府补助收入"] = 5,
                ["收到的其他与业务活动有关的现金"] = 8,
                ["其他收入"] = 8,
                ["提供捐赠或者资助支付的现金"] = 14,
                ["业务活动成本"] = 14,
                ["支付给员工以及为员工支付的现金"] = 15,
                ["购买商品、接受服务支付的现金"] = 16,
                ["支付的其他与业务活动有关的现金"] = 19,
                ["管理费用"] = 19,
                ["筹资费用"] = 19,
                ["其他费用"] = 19,
                ["收回投资所收到的现金"] = 25,
                ["收回投资收到的现金"] = 25,
                ["取得投资收益所收到的现金"] = 26,
                ["处置固定资产和无形资产所收回的现金"] = 27,
                ["收到的其他与投资活动有关的现金"] = 30,
                ["购建固定资产和无形资产所支付的现金"] = 35,
                ["对外投资所支付的现金"] = 36,
                ["投资支付的现金"] = 36,
                ["支付的其他与投资活动有关的现金"] = 39,
                ["借款所收到的现金"] = 45,
                ["取得借款收到的现金"] = 45,
                ["收到的其他与筹资活动有关的现金"] = 48,
                ["偿还借款所支付的现金"] = 51,
                ["偿还债务支付的现金"] = 51,
                ["偿付利息所支付的现金"] = 52,
                ["支付的其他与筹资活动有关的现金"] = 55,
                ["汇率变动对现金的影响额"] = 60,
            };

        private static readonly IReadOnlySet<string> IgnoredNames =
            new HashSet<string>(StringComparer.Ordinal) { "现金内部流转", "期初现金余额" };

        /// <summary>辅助项目 → 会民非03表行次：先按名称匹配，未知时把编码前两位当行号；仅流入/流出明细行有效。</summary>
        public static int? ResolveAssistItemLine(string? code, string? name)
        {
            var key = NormalizeName(name);
            if (IgnoredNames.Contains(key))
            {
                return null;
            }

            if (AssistItemLinesByName.TryGetValue(key, out var byName))
            {
                return byName;
            }

            var trimmed = (code ?? string.Empty).Trim();
            var digits = trimmed.Length >= 2 ? trimmed[..2] : trimmed;
            if (!int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var line))
            {
                return null;
            }

            return ByLine.TryGetValue(line, out var def)
                   && def.Kind is CashFlowRowKind.Inflow or CashFlowRowKind.Outflow
                ? line
                : null;
        }

        private static string NormalizeName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return string.Empty;
            }

            return new string(name.Where(c => !char.IsWhiteSpace(c) && c != '　').ToArray()).Trim();
        }
    }
}
