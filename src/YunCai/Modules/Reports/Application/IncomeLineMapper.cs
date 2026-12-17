using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.AccountSets.Domain;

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

        /// <summary>按账套准则映射损益科目到利润表行次：民非走业务活动表、现行准则走 2019 版行次，其余沿用 2007 版口径。</summary>
        public static int MapLine(AccountingStandard standard, string code, BalanceDirection direction)
            => standard switch
            {
                AccountingStandard.NonProfit or AccountingStandard.NonProfit2024 => MapNonProfitLine(code, direction, standard == AccountingStandard.NonProfit2024),
                AccountingStandard.EnterpriseCurrent => MapCurrentLine(code, direction),
                _ => MapLine(code, direction),
            };

        /// <summary>按账套准则取收入方向行次（民非为收入类各行；现行准则含其他收益、投资收益、公允价值变动收益、资产处置收益、营业外收入等）。</summary>
        public static bool IsRevenueLine(AccountingStandard standard, int line)
            => standard switch
            {
                AccountingStandard.NonProfit or AccountingStandard.NonProfit2024 => line is 1 or 2 or 3 or 4 or 5 or 6 or 9,
                AccountingStandard.EnterpriseCurrent => line is 1 or 10 or 11 or 14 or 15 or 18 or 20,
                _ => IsRevenueLine(line),
            };

        /// <summary>按账套准则判断「其中」子项行次（不参与合计）。</summary>
        public static bool IsSubItemLine(AccountingStandard standard, int line)
            => standard == AccountingStandard.EnterpriseCurrent
                ? line is 8 or 9 or 12 or 13
                : IsSubItemLine(line);

        /// <summary>按账套准则取利润表项目名称（民非为业务活动表项目名）。</summary>
        public static string LineName(AccountingStandard standard, int line)
            => standard switch
            {
                AccountingStandard.NonProfit or AccountingStandard.NonProfit2024 => NonProfitLineName(line),
                AccountingStandard.EnterpriseCurrent => CurrentLineName(line),
                _ => LineName(line),
            };

        /// <summary>按账套准则取「其中」子项行次（现行准则：利息费用/利息收入、联营合营投资收益、摊余成本终止确认收益；民非业务活动表无子项）。</summary>
        public static int? SubLine(AccountingStandard standard, Account account)
            => standard switch
            {
                AccountingStandard.NonProfit or AccountingStandard.NonProfit2024 => null,
                AccountingStandard.EnterpriseCurrent => CurrentSubLine(account),
                _ => SubLine(account),
            };

        /// <summary>
        /// 民间非营利组织（会民非02表业务活动表）收入/费用科目 → 行次。
        /// 收入类：捐赠1、会费2、服务3、商品销售4、政府补助5、投资收益6、其他收入9；
        /// 费用类：业务活动成本12、管理费用21、筹资费用24、其他费用28。
        /// 2004 与 2024 制度费用编码整体后移一位（管理5201→5301、筹资5301→5401、其他5401→5901），按版本区分。
        /// 未识别科目按方向兜底：贷方并入其他收入(9)、借方并入其他费用(28)。
        /// </summary>
        public static int MapNonProfitLine(string code, BalanceDirection direction, bool is2024)
        {
            var p = Prefix(code);
            return p switch
            {
                "4101" => 1,                 // 捐赠收入
                "4201" => 2,                 // 会费收入
                "4301" => 3,                 // 提供服务收入
                "4501" => 4,                 // 商品销售收入
                "4401" => 5,                 // 政府补助收入
                "4601" => 6,                 // 投资收益
                "4901" or "4701" => 9,       // 其他收入 / 2024 总部拨款收入
                "5101" => 12,                // 业务活动成本
                "5201" when is2024 => 28,    // 2024 税金及附加 → 其他费用
                "5301" when is2024 => 21,    // 2024 管理费用
                "5401" when is2024 => 24,    // 2024 筹资费用
                "5901" => 28,                // 2024 其他费用
                "5201" => 21,                // 2004 管理费用
                "5301" => 24,                // 2004 筹资费用
                "5401" => 28,                // 2004 其他费用
                "5501" or "5601" => 28,      // 2024 资产减值损失 / 所得税费用 → 其他费用
                _ => direction == BalanceDirection.Credit ? 9 : 28,
            };
        }

        /// <summary>会民非02表行次 → 项目名称（业务活动表）。</summary>
        public static string NonProfitLineName(int line) => line switch
        {
            1 => "一、收入 其中：捐赠收入",
            2 => "会费收入",
            3 => "提供服务收入",
            4 => "商品销售收入",
            5 => "政府补助收入",
            6 => "投资收益",
            9 => "其他收入",
            11 => "收入合计",
            12 => "二、费用 （一）业务活动成本",
            21 => "（二）管理费用",
            24 => "（三）筹资费用",
            28 => "（四）其他费用",
            35 => "费用合计",
            40 => "三、限定性净资产转为非限定性净资产",
            45 => "四、净资产变动额（若为净资产减少额，以“-”号填列）",
            _ => $"行次{line}",
        };

        /// <summary>
        /// 现行企业会计准则（2019 版会企02表，财会〔2019〕6 号）损益科目 → 行次。
        /// 未识别损益科目按余额方向兜底：贷方并入营业收入(1)，借方并入营业成本(2)，保证净利润完整。
        /// 行次 25-41 为其他综合收益与每股收益列示行，不由损益科目取数。
        /// </summary>
        public static int MapCurrentLine(string code, BalanceDirection direction)
        {
            var p = Prefix(code);
            return p switch
            {
                "6001" or "6051" or "5001" or "5051" => 1,   // 营业收入
                "6401" or "6402" or "5401" or "5402" => 2,   // 营业成本
                "6403" or "5403" => 3,                       // 税金及附加
                "6601" or "5601" or "5501" => 4,             // 销售费用
                "6602" or "5602" or "5502" => 5,             // 管理费用
                "6604" => 6,                                 // 研发费用
                "6603" or "5603" or "5503" => 7,             // 财务费用
                "6117" => 10,                                // 其他收益
                "6111" or "5111" => 11,                      // 投资收益
                "6116" => 14,                                // 净敞口套期收益
                "6101" => 15,                                // 公允价值变动收益
                "6702" => 16,                                // 信用减值损失
                "6701" => 17,                                // 资产减值损失
                "6115" => 18,                                // 资产处置收益
                "6301" or "5301" => 20,                      // 营业外收入
                "6711" or "5711" => 21,                      // 营业外支出
                "6801" or "5801" => 23,                      // 所得税费用
                _ => direction == BalanceDirection.Credit ? 1 : 2, // 兜底：按方向并入营业收入/营业成本
            };
        }

        /// <summary>现行准则版式（2019 版会企02表）行次 → 项目名称。</summary>
        public static string CurrentLineName(int line)
        {
            return line switch
            {
                1 => "一、营业收入",
                2 => "减：营业成本",
                3 => "税金及附加",
                4 => "销售费用",
                5 => "管理费用",
                6 => "研发费用",
                7 => "财务费用",
                8 => "其中：利息费用",
                9 => "利息收入",
                10 => "加：其他收益",
                11 => "投资收益（损失以“－”号填列）",
                12 => "其中：对联营企业和合营企业的投资收益",
                13 => "以摊余成本计量的金融资产终止确认收益",
                14 => "净敞口套期收益（损失以“－”号填列）",
                15 => "公允价值变动收益（损失以“－”号填列）",
                16 => "信用减值损失（损失以“-”号填列）",
                17 => "资产减值损失（损失以“-”号填列）",
                18 => "资产处置收益（损失以“-”号填列）",
                19 => "二、营业利润（亏损以“－”号填列）",
                20 => "加：营业外收入",
                21 => "减：营业外支出",
                22 => "三、利润总额（亏损总额以“－”号填列）",
                23 => "减：所得税费用",
                24 => "四、净利润（净亏损以“－”号填列）",
                25 => "五、其他综合收益的税后净额",
                26 => "(一)不能重分类进损益的其他综合收益",
                27 => "1.重新计量设定受益计划变动额",
                28 => "2.权益法下不能转损益的其他综合收益",
                29 => "3.其他权益工具投资公允价值变动",
                30 => "4.企业自身信用风险公允价值变动",
                31 => "(二)将重分类进损益的其他综合收益",
                32 => "1.权益法下可转损益的其他综合收益",
                33 => "2.其他债权投资公允价值变动",
                34 => "3.金融资产重分类计入其他综合收益的金额",
                35 => "4.其他债权投资信用减值准备",
                36 => "5.现金流量套期储备",
                37 => "6.外币财务报表折算差额",
                38 => "六、综合收益总额",
                39 => "七、每股收益：",
                40 => "(一)基本每股收益",
                41 => "(二)稀释每股收益",
                _ => $"行次{line}",
            };
        }

        private static int? CurrentSubLine(Account account)
        {
            var p = Prefix(account.Code);
            if (p == "6603")
            {
                if (account.Name.Contains("利息收入"))
                {
                    return 9;
                }

                if (account.Name.Contains("利息"))
                {
                    return 8;
                }
            }

            if (p == "6111")
            {
                if (account.Name.Contains("联营") || account.Name.Contains("合营") || account.Name.Contains("权益法"))
                {
                    return 12;
                }

                if (account.Name.Contains("摊余成本"))
                {
                    return 13;
                }
            }

            return null;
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
