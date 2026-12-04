using YunCai.Modules.Accounting.Domain;

namespace YunCai.Modules.Reports.Application
{
    /// <summary>
    /// 利润表（会企02表）行次归集的共享口径：科目编码 → 标准行次、行方向与行名称。
    /// 供利润表、季报、部门/项目利润表等共用，避免各处复制归集规则。
    /// </summary>
    public static class IncomeLineMapper
    {
        /// <summary>收入方向的行次（贷方为正）：营业收入、公允价值变动收益、投资收益、营业外收入。</summary>
        public static bool IsRevenueLine(int line)
        {
            return line is 1 or 8 or 9 or 12;
        }

        /// <summary>
        /// 将损益类科目按《企业会计准则》标准编码归集到会企02表行次。
        /// 行次口径与「企业会计准则（2007 年）」版式一致（1-32 行）。
        /// 未识别的损益科目按余额方向兜底：贷方并入营业收入(1)，借方并入营业成本(2)，保证净利润完整。
        /// </summary>
        public static int MapLine(string code, BalanceDirection direction)
        {
            var p = Prefix(code);
            return p switch
            {
                // 旧准则（2001 版《企业会计制度》）5xxx 与新准则 6xxx 并存：
                // 账套可能同时保留两套一级科目，任何一套都不能落到「按方向兜底」。
                "6001" or "6051" or "5001" or "5051" => 1, // 营业收入（主营业务收入 + 其他业务收入）
                "6401" or "6402" or "5401" or "5402" => 2, // 营业成本（主营业务成本 + 其他业务成本）
                "6403" or "5403" => 3,             // 税金及附加
                "6601" or "5601" or "5501" => 4,    // 销售费用（旧准则 5601 / 5501 营业费用）
                "6602" or "6604" or "5602" or "5502" => 5, // 管理费用（2019 版单列的研发费用并入管理费用）
                "6603" or "5603" or "5503" => 6,    // 财务费用
                "6701" or "6702" => 7,             // 资产减值损失（信用减值损失同归此行）
                "6101" => 8,                       // 公允价值变动收益
                "6111" or "5111" => 9,             // 投资收益
                "6301" or "6117" or "6115" or "6116" or "5301" => 12, // 营业外收入（其他收益/资产处置收益并入）
                "6711" or "5711" => 14,            // 营业外支出
                "6801" or "5801" => 17,            // 所得税费用（新旧准则编码）
                _ => direction == BalanceDirection.Credit ? 1 : 2, // 兜底：按方向并入营业收入/营业成本
            };
        }

        /// <summary>「其中」子项行次（利息费用 33、政府补助 34），不参与营业利润/利润总额/净利润合计。</summary>
        public static bool IsSubItemLine(int line)
        {
            return line is 33 or 34 or >= 104 and <= 110 or 112 or 113 or >= 115 and <= 117 or >= 125 and <= 129;
        }

        /// <summary>
        /// 「其中」子项行次：利息费用（行 33）、政府补助（行 34）。子项不参与报表合计，
        /// 仅用于与准则模板的单列口径对齐。
        /// </summary>
        public static int? SubLine(Account account)
        {
            var p = Prefix(account.Code);
            if (p is "6603" or "5603" or "5503" && account.Name.Contains("利息"))
            {
                return 33; // 财务费用-利息费用（收入以“-”号填列）
            }
            if (p is "6301" or "5301" && account.Name.Contains("政府补助"))
            {
                return 34; // 营业外收入-其中：政府补助
            }
            return null;
        }

        /// <summary>会小企02表补充明细。取数键使用 100 加展示行次，避开原有利润表行次。</summary>
        internal static int? SmallBusinessSubLine(int parentLine, string name)
        {
            return parentLine switch
            {
                3 when name.Contains("消费税") => 104,
                3 when name.Contains("营业税") => 105,
                3 when name.Contains("城建税") || name.Contains("城市维护建设税") => 106,
                3 when name.Contains("资源税") => 107,
                3 when name.Contains("土地增值税") => 108,
                3 when name.Contains("土地使用税") || name.Contains("房产税")
                    || name.Contains("车船") || name.Contains("印花税") => 109,
                3 when name.Contains("教育费附加") || name.Contains("矿产资源补偿费") || name.Contains("排污费") => 110,
                4 when name.Contains("商品维修费") => 112,
                4 when name.Contains("广告") || name.Contains("业务宣传费") => 113,
                5 when name.Contains("开办费") => 115,
                5 when name.Contains("业务招待费") => 116,
                5 when name.Contains("研发费用") || name.Contains("研究费用") => 117,
                14 when name.Contains("坏账损失") => 125,
                14 when name.Contains("长期债券投资损失") || name.Contains("长期债权投资损失") => 126,
                14 when name.Contains("长期股权投资损失") => 127,
                14 when name.Contains("自然灾害") || name.Contains("不可抗力") => 128,
                14 when name.Contains("税收滞纳金") => 129,
                _ => null,
            };
        }

        /// <summary>标准行次对应的利润表项目名称（用于部门/项目利润表等按项目名输出）。</summary>
        public static string LineName(int line)
        {
            return line switch
            {
                1 => "营业收入",
                2 => "营业成本",
                3 => "税金及附加",
                4 => "销售费用",
                5 => "管理费用",
                6 => "财务费用",
                7 => "资产减值损失",
                8 => "公允价值变动收益",
                9 => "投资收益",
                12 => "营业外收入",
                14 => "营业外支出",
                17 => "所得税费用",
                33 => "其中：利息费用（收入以“-”号填列）",
                34 => "其中：政府补助",
                _ => "其他项目",
            };
        }

        /// <summary>取科目编码前 4 位作为一级科目归集键（明细科目以一级编码为前缀）。</summary>
        public static string Prefix(string code)
        {
            return code.Length <= 4 ? code : code[..4];
        }
    }
}
