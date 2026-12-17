using YunCai.Modules.Accounting.Domain;

namespace YunCai.Modules.Reports.Domain.CashFlow
{
    /// <summary>
    /// 现金流量归类领域服务：把现金收付的对手方科目归类到标准现金流量行次。
    /// <para>
    /// 归类口径（与主流代账软件公式法对齐，配合按科目净额轧差使用）：
    /// ① 权益类对手方 → 筹资活动（出资/资本公积=吸收投资，利润分配/盈余公积=分配股利利润）；
    /// ② 负债类对手方按科目名称区分借款/税费/职工薪酬；采购/销售往来（应付账款、应付票据、
    ///    预收账款）固定并入货款行——流入方向在净额轧差后以负数列示冲减货款付现/收现；
    /// ③ 资产类对手方中，长期资产与投资类科目归入投资活动，预付与存货固定并入购买商品行，
    ///    应收账款/应收票据固定并入销售收现行；
    /// ④ 成本类 → 经营（购买商品）；损益类按余额方向：收入类=销售收现，费用类按
    ///    薪酬/税费/成本/其他细分到对应经营行次。
    /// 科目编码同时兼容新旧准则（旧 3xxx 权益、4xxx 成本；新 4xxx 权益、5xxx 成本）。
    /// </para>
    /// </summary>
    public static class CashFlowClassifier
    {
        /// <summary>现金及现金等价物科目的一级编码（库存现金/银行存款/其他货币资金，企业/小企业准则）。</summary>
        public static readonly IReadOnlySet<string> CashAccountPrefixes = new HashSet<string> { "1001", "1002", "1012" };

        /// <summary>民间非营利组织的现金及现金等价物一级编码：现金 1001、银行存款 1002、其他货币资金 1009。</summary>
        public static readonly IReadOnlySet<string> NonProfitCashAccountPrefixes = new HashSet<string> { "1001", "1002", "1009" };

        /// <summary>投资活动涉及的资产类一级编码（短期投资/长期投资/固定资产/在建工程/无形资产/长期待摊等，兼容新旧准则）。
        /// 1401-1406 是存货类（材料采购/在途/原材料/库存商品等），归经营活动购买商品，不能列入投资。</summary>
        private static readonly IReadOnlySet<string> InvestingPrefixes = new HashSet<string>
        {
            "1101", "1102",
            "1501", "1502", "1503", "1504", "1505", "1511", "1512",
            "1601", "1602", "1603", "1604", "1605", "1606", "1607", "1608", "1609",
            "1701", "1702", "1703", "1711",
            "1801", "1811",
        };

        /// <summary>借款类负债的一级编码（新旧准则：短期借款/长期借款/应付债券/长期应付款）。</summary>
        private static readonly IReadOnlySet<string> LoanPrefixes = new HashSet<string> { "2001", "2101", "2301", "2311", "2321", "2501", "2502", "2701" };

        /// <summary>权益类（出资/资本公积/其他权益工具）一级编码。</summary>
        private static readonly IReadOnlySet<string> PaidInPrefixes = new HashSet<string> { "3001", "3002", "4001", "4002", "4004" };

        /// <summary>利润分配/本年利润相关权益编码。</summary>
        private static readonly IReadOnlySet<string> ProfitDistributePrefixes = new HashSet<string> { "3101", "3103", "3104", "4101", "4103", "4104" };

        /// <summary>
        /// 归类对手方科目到现金流量标准行次。
        /// </summary>
        /// <param name="account">对手方科目。</param>
        /// <param name="isCashInflow">true=现金流入（现金科目为借方），false=现金流出。</param>
        public static int MapLine(Account account, bool isCashInflow)
        {
            var p = Prefix(account.Code);

            switch (account.Category)
            {
                case AccountCategory.Equity:
                    if (PaidInPrefixes.Contains(p))
                    {
                        return isCashInflow ? 23 : 29; // 吸收投资 / 支付其他筹资
                    }
                    if (ProfitDistributePrefixes.Contains(p))
                    {
                        return isCashInflow ? 25 : 28; // 收到其他筹资 / 分配股利利润或偿付利息
                    }
                    return isCashInflow ? 25 : 29;

                case AccountCategory.Liability:
                    // 租赁负债：租金本息属于筹资活动（收到其他筹资 / 支付其他筹资）。
                    if (p == "2703")
                    {
                        return isCashInflow ? 25 : 29;
                    }
                    if (LoanPrefixes.Contains(p) || account.Name.Contains("借款"))
                    {
                        return isCashInflow ? 24 : 27; // 取得借款 / 偿还债务
                    }
                    // 增值税进项/销项是货款的组成部分：销售含税收现并入行 1，采购含税付现并入行 5；
                    // 「支付的各项税费」只反映实际缴纳的税款，不能把计提的进销项拆到税费行。
                    if (IsVatTurnoverAccount(account))
                    {
                        return isCashInflow ? 1 : 5;
                    }
                    if (account.Name.Contains("税"))
                    {
                        return isCashInflow ? 2 : 7;   // 税费返还 / 支付各项税费
                    }
                    if (account.Name.Contains("工资") || account.Name.Contains("薪酬") || account.Name.Contains("福利"))
                    {
                        return isCashInflow ? 3 : 6;   // 收到其他经营 / 支付职工
                    }
                    // 采购/销售往来（应付账款、应付票据、预收账款）在主流代账软件公式法口径下固定并入
                    // 各自的货款行：应付/票据 → 购买商品行（流入以负数冲减采购付现），
                    // 预收 → 销售收现行（退款以负数冲减销售收现）。
                    if (account.Name.Contains("预收") || account.Name.Contains("合同负债"))
                    {
                        return 1;
                    }

                    if (account.Name.Contains("应付账款") || account.Name.Contains("应付票据"))
                    {
                        return 5;
                    }

                    // 其他往来（其他应付款等）：流入属于收到其他经营，流出属于购买商品。
                    if (isCashInflow)
                    {
                        return 3;
                    }
                    return 5;

                case AccountCategory.Asset:
                    if (InvestingPrefixes.Contains(p)
                        || account.Name.Contains("投资")
                        || account.Name.Contains("固定资产")
                        || account.Name.Contains("在建")
                        || account.Name.Contains("无形")
                        || account.Name.Contains("长期"))
                    {
                        if (isCashInflow)
                        {
                            return account.Name.Contains("投资") ? 11 : 13; // 收回投资 / 处置长期资产
                        }
                        return account.Name.Contains("投资") ? 18 : 17;     // 投资支付 / 购建长期资产
                    }
                    // 预付与存货付现固定并入购买商品行（净流入以负数冲减采购付现）；
                    // 应收账款/应收票据的收现与退付固定并入销售收现行；
                    // 其余（其他应收等）：流入=销售收现（应收收回），流出=购买商品（预付/购货）。
                    if (IsInventoryPrefix(p) || account.Name.Contains("预付"))
                    {
                        return 5;
                    }
                    if (account.Name.Contains("应收账款") || account.Name.Contains("应收票据"))
                    {
                        return 1;
                    }
                    return isCashInflow ? 1 : 5;

                case AccountCategory.Cost:
                    return isCashInflow ? 3 : 5; // 成本类 → 购买商品（流出）

                case AccountCategory.ProfitAndLoss:
                default:
                    // 营业外收入/其他收益/资产处置收益及营业外支出：不属于销售收现，计入收到/支付其他经营
                    if (p is "6301" or "6117" or "6115" or "6116" or "6711")
                    {
                        return isCashInflow ? 3 : 8;
                    }
                    if (account.Direction == BalanceDirection.Credit)
                    {
                        // 收入类：流入=销售商品提供劳务收到的现金；流出=销售退回（计入购买商品冲减口径）
                        return isCashInflow ? 1 : 5;
                    }
                    if (account.Name.Contains("工资") || account.Name.Contains("薪酬") || account.Name.Contains("福利"))
                    {
                        return 6; // 支付职工
                    }
                    if (account.Name.Contains("税"))
                    {
                        return isCashInflow ? 2 : 7; // 税费返还 / 支付税费
                    }
                    if (p is "6401" or "6402" or "6403")
                    {
                        return 5; // 购买商品（营业成本/税金及附加）
                    }
                    return isCashInflow ? 3 : 8; // 其他经营活动
            }
        }

        /// <summary>
        /// 把小企业会计准则（会小企03表）的对手方科目归类到 22 行标准行次。
        /// 先按小准则独有的行次拆分——利息付现单独进「偿还借款利息」、分配利润进「分配利润」——
        /// 其余沿用一般企业归类结果再折到小准则行次（税费返还并入「收到其他经营」等）。
        /// </summary>
        public static int MapSmallBusinessLine(Account account, bool isCashInflow)
        {
            var prefix = Prefix(account.Code);
            if (isCashInflow && ((account.Category == AccountCategory.Asset && prefix is ("1131" or "1132"))
                                || (account.Category == AccountCategory.ProfitAndLoss && prefix is ("4601" or "5111" or "6111"))))
            {
                return 9; // 收到投资股利或利息，包含此前已计提的应收股利及应收利息。
            }

            // 小企业准则营业外收入（5301，含政府补助等明细）不是销售收现：
            // 流入并入「收到其他与经营活动有关的现金」，流出（红字冲销）并入「支付其他」。
            // 一般企业编码 6301 在 MapLine 已特判，小企业编码 5301 此前漏判导致流入误入「销售收现」。
            if (account.Category == AccountCategory.ProfitAndLoss && prefix == "5301")
            {
                return isCashInflow ? 2 : 6;
            }

            if (IsInterestAccount(account))
            {
                return isCashInflow ? 2 : 17; // 收到其他经营 / 偿还借款利息
            }

            if (IsProfitDistributionAccount(account))
            {
                return isCashInflow ? 15 : 18; // 吸收投资 / 分配利润
            }

            return CashFlowSmallBusinessRows.FromEnterpriseLine(MapLine(account, isCashInflow));
        }

        /// <summary>
        /// 把民间非营利组织（会民非03表）的对手方科目归类到 61 行标准行次。
        /// 收入类按捐赠/会费/服务/商品/政府补助分列；费用类按名称关键词拆员工/采购/捐赠资助/其他；
        /// 投资与筹资活动沿用编码判断。2004 与 2024 费用编码不同，按名称优先、编码兜底。
        /// </summary>
        public static int MapNonProfitLine(Account account, bool isCashInflow, bool is2024)
        {
            var p = Prefix(account.Code);
            var name = account.Name ?? string.Empty;

            switch (account.Category)
            {
                case AccountCategory.ProfitAndLoss:
                    // 收入类（贷方发生为现金流入）
                    if (p is "4101") return isCashInflow ? 1 : 19;   // 捐赠收入 ↔ 接受捐赠 / 支付其他
                    if (p is "4201") return isCashInflow ? 2 : 19;   // 会费收入
                    if (p is "4301") return isCashInflow ? 3 : 16;   // 提供服务收入 ↔ 提供服务 / 接受服务付现
                    if (p is "4501") return isCashInflow ? 4 : 16;   // 商品销售收入
                    if (p is "4401") return isCashInflow ? 5 : 19;   // 政府补助收入
                    if (p is "4901" or "4701") return isCashInflow ? 8 : 19; // 其他收入/总部拨款
                    if (p is "4601") return isCashInflow ? 26 : 36;  // 投资收益 / 对外投资
                    // 费用类 5xxx：按名称拆员工薪酬、捐赠资助、采购、其他
                    if (name.Contains("工资") || name.Contains("薪酬") || name.Contains("福利")
                        || name.Contains("社会保障") || name.Contains("公积金") || name.Contains("离退休"))
                    {
                        return 15;
                    }
                    if (name.Contains("捐赠") || name.Contains("资助"))
                    {
                        return 14;
                    }
                    if (name.Contains("商品") || name.Contains("材料") || name.Contains("服务"))
                    {
                        return 16;
                    }
                    if (IsInterestAccount(account))
                    {
                        return isCashInflow ? 48 : 52; // 收到其他筹资 / 偿付利息
                    }
                    return 19; // 其他与业务活动有关的现金（管理费用/筹资费用/其他费用等）

                case AccountCategory.Asset:
                    // 对外投资与长期资产：收回投资 / 处置长期资产 / 对外投资 / 购建
                    if (p is "1101" or "1102" or "1401" or "1402" or "1403" or "1421")
                    {
                        return isCashInflow ? 25 : 36; // 收回投资 / 对外投资
                    }
                    if (p is "1501" or "1502" or "1505" or "1506" or "1509" or "1601" or "1602" or "1701" or "1801"
                        || name.Contains("固定资产") || name.Contains("无形"))
                    {
                        return isCashInflow ? 27 : 35; // 处置长期资产 / 购建长期资产
                    }
                    // 应收类往来：收回应收款作为业务活动其他流入；坏账准备/累计折旧不单独产生现金流
                    if (p is "1502" or "1602" or "1131" or "1202" or "1102")
                    {
                        return 8;
                    }
                    return isCashInflow ? 8 : 19;

                case AccountCategory.Liability:
                    if (p is "2101" or "2501")
                    {
                        return isCashInflow ? 45 : 51; // 借款所收到 / 偿还借款
                    }
                    if (p is "2502" or "2601" or "2401" or "2503")
                    {
                        return isCashInflow ? 48 : 55; // 其他筹资
                    }
                    if (name.Contains("税"))
                    {
                        return isCashInflow ? 8 : 19;
                    }
                    if (name.Contains("工资") || name.Contains("薪酬"))
                    {
                        return isCashInflow ? 8 : 15;
                    }
                    return isCashInflow ? 8 : 19;

                case AccountCategory.Equity:
                    // 净资产类科目不直接产生筹资现金流（民非无出资分红），列入其他筹资。
                    return isCashInflow ? 48 : 55;

                default:
                    return isCashInflow ? 8 : 19;
            }
        }

        /// <summary>
        /// 增值税流转税明细：进项（含待认证/待抵扣/留抵）、销项（含待转销）随货款计入商品现金流。
        /// 实际缴纳的「已交税金」「未交增值税」等不属于这里，仍走税费行。
        /// </summary>
        private static bool IsVatTurnoverAccount(Account account)
        {
            if (Prefix(account.Code) != "2221")
            {
                return false;
            }

            return account.Name.Contains("进项")
                   || account.Name.Contains("销项")
                   || account.Name.Contains("待认证")
                   || account.Name.Contains("待抵扣")
                   || account.Name.Contains("待转销")
                   || account.Name.Contains("留抵");
        }

        /// <summary>利息类科目：财务费用（新 6603 / 旧 5503）与应付利息（2231），名称含「利息」的损益/负债科目同样命中。</summary>
        private static bool IsInterestAccount(Account account)
        {
            var p = Prefix(account.Code);
            return account.Category switch
            {
                AccountCategory.ProfitAndLoss => account.Code is "6603" or "5503" || account.Name.Contains("利息"),
                AccountCategory.Liability => p is "2231" || account.Name.Contains("利息"),
                _ => false,
            };
        }

        /// <summary>利润分配类科目：权益类的利润分配/盈余公积/本年利润，以及负债类的应付利润。</summary>
        private static bool IsProfitDistributionAccount(Account account)
        {
            var p = Prefix(account.Code);
            return account.Category switch
            {
                AccountCategory.Equity => ProfitDistributePrefixes.Contains(p)
                                           || account.Name.Contains("利润")
                                           || account.Name.Contains("盈余公积"),
                AccountCategory.Liability => account.Name.Contains("应付利润") || account.Name.Contains("股利"),
                _ => false,
            };
        }

        private static string Prefix(string code)
        {
            return code.Length <= 4 ? code : code[..4];
        }

        /// <summary>存货类一级编码（1401 材料采购 … 1406 发出商品等）：采购付现的净额组成，固定并入购买商品行。</summary>
        private static bool IsInventoryPrefix(string prefix)
        {
            return prefix.StartsWith("140", StringComparison.Ordinal);
        }
    }
}
