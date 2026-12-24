using YunCai.Modules.Reports.Domain;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Vouchers.Domain;

namespace YunCai.Modules.Reports.Application
{
    /// <summary>
    /// 资产负债表（会企01表）应用服务：从凭证分录汇总各科目余额，并按《企业会计准则》标准科目编码
    /// 归集到报表标准行次。金额按行次的正常方向净额列示（含累计折旧、减值准备等备抵科目）。
    /// 未做期末结转时，损益类科目的当期净利润并入「未分配利润」，以保证「资产总计 = 负债和所有者权益总计」恒成立。
    /// </summary>
    public sealed class BalanceSheetService
    {
        private readonly IAccountSetRepository _accountSetRepository;
        private readonly IAccountRepository _accountRepository;
        private readonly IVoucherRepository _voucherRepository;

        public BalanceSheetService(
            IAccountSetRepository accountSetRepository,
            IAccountRepository accountRepository,
            IVoucherRepository voucherRepository)
        {
            _accountSetRepository = accountSetRepository;
            _accountRepository = accountRepository;
            _voucherRepository = voucherRepository;
        }

        /// <summary>
        /// 生成指定账套、指定会计期间的资产负债表。year/month 省略时优先取最近有凭证的月份，
        /// 无凭证时回退账套启用期间。期末余额取期间月末，年初余额取该年 1 月 1 日。
        /// </summary>
        public async Task<BalanceSheetDto> GetAsync(Guid accountSetId, int? year, int? month, CancellationToken cancellationToken = default)
        {
            var core = await LoadCoreAsync(accountSetId, year, month, cancellationToken);
            var periodEnd = new DateOnly(core.Year, core.Month, 1).AddMonths(1);

            // 按报表行次累计金额（值已换算为该行的正常方向：资产借方为正，负债/权益贷方为正）。
            var endingByLine = new Dictionary<int, decimal>();
            var openingByLine = new Dictionary<int, decimal>();

            foreach (var accountId in core.AccountIds)
            {
                var account = core.AccountsById[accountId];
                var endingDelta = core.EndingNet.GetValueOrDefault(accountId); // 借-贷
                var openingDelta = core.OpeningNet.GetValueOrDefault(accountId);

                foreach (var (line, sign) in AccountLines(account, core.Template, core.AccountSet.Standard))
                {
                    endingByLine[line] = endingByLine.GetValueOrDefault(line) + endingDelta * sign;
                    openingByLine[line] = openingByLine.GetValueOrDefault(line) + openingDelta * sign;
                }
            }

            var lines = new List<BalanceSheetLineDto>();
            var allLines = new HashSet<int>(endingByLine.Keys);
            allLines.UnionWith(openingByLine.Keys);
            foreach (var line in allLines.OrderBy(l => l))
            {
                lines.Add(new BalanceSheetLineDto
                {
                    Line = line,
                    Ending = endingByLine.GetValueOrDefault(line),
                    Opening = openingByLine.GetValueOrDefault(line),
                });
            }

            var endingDay = periodEnd.AddDays(-1);
            return new BalanceSheetDto
            {
                Standard = (int)core.AccountSet.Standard,
                TemplateTitle = BalanceSheetTemplates.Title(core.Template),
                Year = core.Year,
                Month = core.Month,
                EndingDate = $"{endingDay.Year:D4}年{endingDay.Month:D2}月{endingDay.Day:D2}日",
                OpeningDate = $"{core.Year:D4}年01月01日",
                Lines = lines,
            };
        }

        /// <summary>
        /// 报表行下钻：某行次由哪些科目组成、各科目期末/年初余额多少。
        /// 与 <see cref="GetAsync"/> 共用逐科目净额与行次归集，合计天然等于报表行金额。
        /// </summary>
        public async Task<ReportDrilldownDto> GetLineDrilldownAsync(
            Guid accountSetId, int? year, int? month, int line, CancellationToken cancellationToken = default)
        {
            if (line <= 0)
            {
                throw new ReportException("报表行次不合法。");
            }

            var core = await LoadCoreAsync(accountSetId, year, month, cancellationToken);
            var rows = new List<ReportDrilldownAccountDto>();
            foreach (var accountId in core.AccountIds)
            {
                var account = core.AccountsById[accountId];
                // 同一科目可能落多行（小企业存货主行与明细行），只取被下钻的那一行。
                var sign = AccountLines(account, core.Template, core.AccountSet.Standard)
                    .Where(mapped => mapped.Line == line)
                    .Select(mapped => (decimal?)mapped.Sign)
                    .FirstOrDefault();
                if (sign is null)
                {
                    continue;
                }

                rows.Add(new ReportDrilldownAccountDto
                {
                    AccountId = account.Id,
                    Code = account.Code,
                    Name = account.Name,
                    Current = core.EndingNet.GetValueOrDefault(accountId) * sign.Value,
                    YearToDate = core.OpeningNet.GetValueOrDefault(accountId) * sign.Value,
                });
            }

            var ordered = rows.OrderBy(r => r.Code, StringComparer.Ordinal).ToList();
            return new ReportDrilldownDto
            {
                Line = line,
                Year = core.Year,
                Month = core.Month,
                PeriodText = $"{core.Year:D4}年{core.Month:D2}月",
                Accounts = ordered,
                TotalCurrent = ordered.Sum(r => r.Current),
                TotalYearToDate = ordered.Sum(r => r.YearToDate),
            };
        }

        /// <summary>账套、科目、期间与逐科目「借-贷」净额（报表与下钻共用）。</summary>
        private sealed record BalanceSheetCore(
            AccountSet AccountSet,
            BalanceSheetTemplate Template,
            Dictionary<Guid, Account> AccountsById,
            Dictionary<Guid, decimal> EndingNet,
            Dictionary<Guid, decimal> OpeningNet,
            IReadOnlyCollection<Guid> AccountIds,
            int Year,
            int Month);

        private async Task<BalanceSheetCore> LoadCoreAsync(
            Guid accountSetId, int? year, int? month, CancellationToken cancellationToken)
        {
            var accountSet = await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken)
                             ?? throw new ReportException("指定的账套不存在。");

            var template = BalanceSheetTemplates.Resolve(accountSet.Standard);
            var accounts = await _accountRepository.GetAllWithSettingsAsync(accountSetId, cancellationToken);
            var accountsById = accounts.ToDictionary(a => a.Id, a => a);
            // 报表只统计已过账凭证（口径 §0.1）：反过账退回的草稿不得入账。
            var vouchers = (await _voucherRepository.GetAllAsync(accountSetId, cancellationToken))
                .Where(v => v.Status == VoucherStatus.Posted)
                .ToList();

            var (resolvedYear, resolvedMonth) = ReportPeriodResolver.Resolve(accountSet, vouchers, year, month);
            var periodStart = new DateOnly(resolvedYear, resolvedMonth, 1);
            var periodEnd = periodStart.AddMonths(1);          // 期末：不含次月
            var yearStart = new DateOnly(resolvedYear, 1, 1);   // 年初：本年 1 月 1 日之前

            // 逐科目累计净发生额：期末（截至月末）与年初（截至本年 1 月 1 日前）。
            var endingNet = new Dictionary<Guid, decimal>();
            var openingNet = new Dictionary<Guid, decimal>();

            // 启用前累计仅用于反算启用年度年初，不能重复进入期末或以后年度。
            foreach (var account in accounts.Where(a => a.IsLeaf))
            {
                var netDebit = account.Direction == BalanceDirection.Debit
                    ? account.OpeningBalance
                    : -account.OpeningBalance;
                var yearNet = resolvedYear == accountSet.StartYear && accountSet.StartMonth > 1
                    ? account.YearOpeningNet() : netDebit;
                if (netDebit != 0m) endingNet[account.Id] = netDebit;
                if (yearNet != 0m) openingNet[account.Id] = yearNet;
            }

            foreach (var voucher in vouchers)
            {
                foreach (var entry in voucher.Entries)
                {
                    var delta = entry.Debit - entry.Credit;
                    if (voucher.Date < periodEnd)
                    {
                        endingNet[entry.AccountId] = endingNet.GetValueOrDefault(entry.AccountId) + delta;
                    }

                    if (voucher.Date < yearStart)
                    {
                        openingNet[entry.AccountId] = openingNet.GetValueOrDefault(entry.AccountId) + delta;
                    }
                }
            }

            var accountIds = new HashSet<Guid>(endingNet.Keys);
            accountIds.UnionWith(openingNet.Keys);

            return new BalanceSheetCore(
                accountSet,
                template,
                accountsById,
                endingNet,
                openingNet,
                accountIds.Where(id => accountsById.ContainsKey(id)).ToList(),
                resolvedYear,
                resolvedMonth);
        }

        /// <summary>
        /// 科目归集到报表行次及其方向符号：企业准则一科一行；小企业准则存货类同时进主行与明细行、
        /// 固定资产原价与累计折旧分行列示；现行企业会计准则按 2019 版会企01表行次归集。
        /// </summary>
        private static IEnumerable<(int Line, decimal Sign)> AccountLines(Account account, BalanceSheetTemplate template, AccountingStandard standard)
        {
            if (template == BalanceSheetTemplate.SmallBusiness)
            {
                return MapSmallBusinessLines(account.Code, account.Category);
            }

            if (template == BalanceSheetTemplate.NonProfit)
            {
                return MapNonProfitLines(standard, account.Code, account.Category);
            }

            // 资产/成本类以借方为正方向；负债/权益/损益类以贷方为正方向。
            var signed = account.Category is AccountCategory.Asset or AccountCategory.Cost ? 1m : -1m;
            var line = template == BalanceSheetTemplate.Current
                ? MapCurrentLine(account.Code, account.Category)
                : MapLine(account.Code, account.Category);
            return [(line, signed)];
        }

        /// <summary>按账套准则取资产负债表行次映射（现行准则与民非各有独立行次体系，其余沿用 2007 版 / 企业编码口径）。</summary>
        public static int MapLine(AccountingStandard standard, string code, AccountCategory category)
            => standard switch
            {
                AccountingStandard.EnterpriseCurrent => MapCurrentLine(code, category),
                AccountingStandard.NonProfit or AccountingStandard.NonProfit2024
                    => MapNonProfitLines(standard, code, category)[0].Line,
                _ => MapLine(code, category),
            };

        /// <summary>按账套准则取资产负债表项目名称（导出、补充资料与展示共用）。</summary>
        public static string LineName(AccountingStandard standard, int line)
            => standard switch
            {
                AccountingStandard.EnterpriseCurrent => CurrentLineName(line),
                AccountingStandard.NonProfit or AccountingStandard.NonProfit2024 => NonProfitLineName(line),
                _ => LineName(line),
            };

        /// <summary>
        /// 将科目按《企业会计准则》标准编码归集到会企01表行次。损益类（含本期结转前净利润）
        /// 与未识别的权益科目并入「未分配利润」(54)；未识别的资产/负债并入「其他流动资产/负债」。
        /// 备抵科目（累计折旧、坏账准备等）与其对应科目归入同一行，靠净额自动抵减。
        /// 补充资料（间接法）等报表共用该归集口径。
        /// </summary>
        internal static int MapLine(string code, AccountCategory category)
        {
            return category switch
            {
                AccountCategory.Asset or AccountCategory.Cost => MapAssetLine(code, category),
                AccountCategory.Liability => MapLiabilityLine(code),
                AccountCategory.Equity => MapEquityLine(code),
                _ => 60, // 损益类 → 未分配利润
            };
        }

        private static int MapAssetLine(string code, AccountCategory category)
        {
            // 成本类（生产成本、制造费用、劳务成本等）余额属在产品，列入存货；
            // 研发支出余额属「开发支出」，单列行 25。
            if (category == AccountCategory.Cost)
            {
                return Prefix(code) == "5301" ? 25 : 9;
            }

            var p = Prefix(code);
            return p switch
            {
                "1001" or "1002" or "1012" => 1,   // 货币资金
                "1101" => 2,                       // 以公允价值计量且其变动计入当期损益的金融资产
                "1121" => 3,                       // 应收票据
                "1122" or "1231" => 4,             // 应收账款（含坏账准备备抵）
                "1123" => 5,                       // 预付账款
                "1132" => 6,                       // 应收利息
                "1131" => 7,                       // 应收股利
                "1221" => 8,                       // 其他应收款
                "1401" or "1402" or "1403" or "1404" or "1405" or "1406"
                    or "1407" or "1408" or "1411" or "1421" or "1471" => 9, // 存货
                "1503" => 13,                      // 可供出售金融资产
                "1501" or "1502" => 14,            // 持有至到期投资（含减值准备）
                "1531" or "1532" => 15,            // 长期应收款
                "1511" or "1512" => 16,            // 长期股权投资（含减值准备）
                "1521" => 17,                      // 投资性房地产
                "1601" or "1602" or "1603" => 18,  // 固定资产（含累计折旧、减值准备备抵）
                "1604" => 19,                      // 在建工程
                "1605" => 20,                      // 工程物资
                "1606" => 21,                      // 固定资产清理
                "1621" or "1622" or "1623" => 22,  // 生产性生物资产
                "1631" or "1632" => 23,            // 油气资产
                "1701" or "1702" or "1703" => 24,  // 无形资产（含累计摊销、减值准备）
                "1711" => 26,                      // 商誉
                "1801" => 27,                      // 长期待摊费用
                "1811" => 28,                      // 递延所得税资产
                _ => 11,                           // 其他流动资产（兜底，保证总计）
            };
        }

        private static int MapLiabilityLine(string code)
        {
            var p = Prefix(code);
            return p switch
            {
                "2001" => 32,             // 短期借款
                "2101" => 33,             // 以公允价值计量且其变动计入当期损益的金融负债
                "2201" => 34,             // 应付票据
                "2202" => 35,             // 应付账款
                "2203" => 36,             // 预收款项
                "2211" => 37,             // 应付职工薪酬
                "2221" => 38,             // 应交税费
                "2231" => 39,             // 应付利息
                "2232" => 40,             // 应付股利
                "2241" => 41,             // 其他应付款
                "2501" => 45,             // 长期借款
                "2502" => 46,             // 应付债券
                "2701" => 47,             // 长期应付款
                "2711" => 48,             // 专项应付款
                "2801" => 49,             // 预计负债
                "2401" => 50,             // 递延收益
                "2901" => 51,             // 递延所得税负债
                _ => 43,                  // 其他流动负债（兜底）
            };
        }

        private static int MapEquityLine(string code)
        {
            var p = Prefix(code);
            return p switch
            {
                // 新准则（4xxx 权益类）
                "4001" => 55,             // 实收资本（或股本）
                "4002" or "4105" => 56,   // 资本公积（专项储备并入）
                "4201" => 57,             // 减:库存股
                "4004" => 58,             // 其他综合收益
                "4101" or "4102" => 59,   // 盈余公积（一般风险准备并入）
                "4103" or "4104" => 60,   // 未分配利润（本年利润 + 利润分配）
                // 旧准则兼容（3xxx 权益类），避免历史数据遗漏
                "3001" => 55,             // 实收资本（旧准则）
                "3002" => 56,             // 资本公积（旧准则）
                "3101" => 59,             // 盈余公积（旧准则）
                "3103" or "3104" => 60,   // 本年利润 / 利润分配（旧准则）
                _ => 60,                  // 未识别权益并入未分配利润（兜底）
            };
        }

        /// <summary>标准行次对应的项目名称（导出与展示共用；未识别行返回空）。</summary>
        public static string LineName(int line)
        {
            return line switch
            {
                1 => "货币资金",
                2 => "以公允价值计量且其变动计入当期损益的金融资产",
                3 => "应收票据",
                4 => "应收账款",
                5 => "预付账款",
                6 => "应收利息",
                7 => "应收股利",
                8 => "其他应收款",
                9 => "存货",
                10 => "一年内到期的非流动资产",
                11 => "其他流动资产",
                12 => "流动资产合计",
                13 => "可供出售金融资产",
                14 => "持有至到期投资",
                15 => "长期应收款",
                16 => "长期股权投资",
                17 => "投资性房地产",
                18 => "固定资产",
                19 => "在建工程",
                20 => "工程物资",
                21 => "固定资产清理",
                22 => "生产性生物资产",
                23 => "油气资产",
                24 => "无形资产",
                25 => "开发支出",
                26 => "商誉",
                27 => "长期待摊费用",
                28 => "递延所得税资产",
                29 => "其他非流动资产",
                30 => "非流动资产合计",
                31 => "资产总计",
                32 => "短期借款",
                33 => "以公允价值计量且其变动计入当期损益的金融负债",
                34 => "应付票据",
                35 => "应付账款",
                36 => "预收款项",
                37 => "应付职工薪酬",
                38 => "应交税费",
                39 => "应付利息",
                40 => "应付股利",
                41 => "其他应付款",
                42 => "一年内到期的非流动负债",
                43 => "其他流动负债",
                44 => "流动负债合计",
                45 => "长期借款",
                46 => "应付债券",
                47 => "长期应付款",
                48 => "专项应付款",
                49 => "预计负债",
                50 => "递延收益",
                51 => "递延所得税负债",
                52 => "其他非流动负债",
                53 => "非流动负债合计",
                54 => "负债合计",
                55 => "实收资本（或股本）",
                56 => "资本公积",
                57 => "减:库存股",
                58 => "其他综合收益",
                59 => "盈余公积",
                60 => "未分配利润",
                61 => "所有者权益（或股东权益）合计",
                62 => "负债和所有者权益（或股东权益）总计",
                _ => $"行次{line}",
            };
        }

        /// <summary>
        /// 小企业会计准则（会小企01表）行次归集。每个科目返回一个或多个「行次 + 方向符号」：
        /// 存货类同时计入主行 9 与明细行 10-13；固定资产原价、累计折旧分别落 18、19 两行。
        /// </summary>
        internal static IReadOnlyList<(int Line, decimal Sign)> MapSmallBusinessLines(string code, AccountCategory category)
        {
            var p = Prefix(code);
            switch (category)
            {
                case AccountCategory.Asset:
                    var assetLine = MapSmallBusinessAssetLine(p);
                    // 累计折旧、固定资产减值准备是备抵科目，贷方余额在「减：累计折旧」行以正数展示。
                    var sign = p is "1602" or "1603" ? -1m : 1m;
                    if (assetLine == 9)
                    {
                        var detail = MapSmallBusinessInventoryDetail(p);
                        return detail is null ? [(9, sign)] : [(9, sign), (detail.Value, sign)];
                    }

                    return [(assetLine, sign)];

                case AccountCategory.Cost:
                    // 生产成本、制造费用等余额属在产品：计入存货总额，并列入「在产品」明细行。
                    // 研发支出（5301）属「开发支出」，单列非流动资产行 26，不并入存货。
                    return p == "5301" ? [(26, 1m)] : [(9, 1m), (11, 1m)];

                case AccountCategory.Liability:
                    return [(MapSmallBusinessLiabilityLine(p), -1m)];

                case AccountCategory.Equity:
                    return [(MapSmallBusinessEquityLine(p), -1m)];

                default:
                    return [(51, -1m)]; // 损益类 → 未分配利润
            }
        }

        private static int MapSmallBusinessAssetLine(string p) => p switch
        {
            "1001" or "1002" or "1012" => 1,   // 货币资金
            "1101" => 2,                       // 短期投资
            "1121" => 3,                       // 应收票据
            "1122" or "1231" => 4,             // 应收账款（含坏账准备备抵）
            "1123" => 5,                       // 预付账款
            "1131" => 6,                       // 应收股利
            "1132" => 7,                       // 应收利息
            "1221" => 8,                       // 其他应收款
            "1401" or "1402" or "1403" or "1404" or "1405" or "1406"
                or "1407" or "1408" or "1411" or "1421" or "1471" => 9, // 存货
            "1501" or "1502" or "1503" => 16,  // 长期债券投资
            "1511" or "1512" => 17,            // 长期股权投资
            "1601" => 18,                      // 固定资产原价
            "1602" or "1603" => 19,            // 减：累计折旧（含固定资产减值准备）
            "1604" => 21,                      // 在建工程
            "1605" => 22,                      // 工程物资
            "1606" => 23,                      // 固定资产清理
            "1621" or "1622" or "1623" => 24,  // 生产性生物资产
            "1701" or "1702" or "1703" => 25,  // 无形资产
            "1801" => 27,                      // 长期待摊费用
            "1711" or "1811" or "1521" or "1531" or "1532" => 28, // 其他非流动资产
            _ => 14,                           // 其他流动资产（兜底，保证资产侧合计）
        };

        private static int? MapSmallBusinessInventoryDetail(string p) => p switch
        {
            "1403" => 10, // 原材料
            "1405" => 12, // 库存商品
            "1411" => 13, // 周转材料
            _ => null,
        };

        private static int MapSmallBusinessLiabilityLine(string p) => p switch
        {
            "2001" => 31,
            "2201" => 32,
            "2202" => 33,
            "2203" => 34,
            "2211" => 35,
            "2221" => 36,
            "2231" => 37,
            "2232" => 38,
            "2241" => 39,
            "2101" => 40,
            "2501" => 42,
            "2502" or "2701" or "2711" => 43,
            "2401" => 44,
            "2801" or "2901" => 45,
            _ => 40, // 其他流动负债（兜底）
        };

        private static int MapSmallBusinessEquityLine(string p) => p switch
        {
            "4001" or "3001" => 48, // 实收资本
            "4002" or "4003" or "4004" or "4005" or "3002" or "4105" => 49, // 资本公积
            "4101" or "4102" or "3101" => 50, // 盈余公积
            "4103" or "4104" or "3103" or "3104" => 51, // 未分配利润
            _ => 51, // 未识别权益（含库存股）并入未分配利润
        };

        // ── 民间非营利组织：会民非01表（财会〔2004〕7 号，2024 新制度沿用同一表式） ──
        // 行次 1-60 资产、61-120 负债和净资产，均为不连续行号，与企业口径完全不同。
        // 固定资产原价(31)与减：累计折旧(32)分行列示，固定资产净值(33)=31-32 由前端/导出计算。
        // 2004 与 2024 科目编码有冲突（如 1701：2004 受托代理资产、2024 长期待摊费用），按准则分别归集。

        /// <summary>会民非01表行次归集：一科一行；累计折旧在「减：累计折旧」行以正数展示。</summary>
        internal static IReadOnlyList<(int Line, decimal Sign)> MapNonProfitLines(
            AccountingStandard standard, string code, AccountCategory category)
        {
            var p = Prefix(code);
            var is2024 = standard == AccountingStandard.NonProfit2024;
            return category switch
            {
                AccountCategory.Asset or AccountCategory.Cost => p == "1502"
                    ? [(32, -1m)]                       // 减：累计折旧（备抵科目贷方余额取反为正数）
                    : [(MapNonProfitAssetLine(p, is2024), 1m)],
                AccountCategory.Liability => [(MapNonProfitLiabilityLine(p, is2024), -1m)],
                AccountCategory.Equity => [(MapNonProfitEquityLine(p), -1m)],
                _ => [(101, -1m)],                      // 未结转收支并入非限定性净资产，保证表平衡
            };
        }

        private static int MapNonProfitAssetLine(string p, bool is2024)
        {
            // 编码 1701 在两版制度中含义不同：2004 受托代理资产(51)、2024 长期待摊费用(45)。
            if (p == "1701")
            {
                return is2024 ? 45 : 51;
            }

            return p switch
            {
                "1001" or "1002" or "1009" => 1,       // 货币资金（现金/银行存款/其他货币资金）
                "1101" or "1102" => 2,                 // 短期投资（含跌价准备备抵）
                "1111" or "1121" or "1122" or "1131" => 3, // 应收款项（含坏账准备备抵）
                "1141" => 4,                           // 预付账款
                "1201" or "1202" => 8,                 // 存货（含跌价准备备抵）
                "1301" => 9,                           // 待摊费用
                "1402" => 15,                          // 一年内到期的长期债权投资
                "1401" or "1421" or "1403" => 21,      // 长期股权投资（含减值准备；2024 其他长期投资）
                "1601" or "1602" => 41,                // 无形资产（含累计摊销）
                "1501" => 31,                          // 固定资产原价
                "1505" => 34,                          // 在建工程
                "1506" => 35,                          // 文物文化资产 / 2024 文物资源
                "1509" => 38,                          // 固定资产清理
                "1801" => 51,                          // 2024 受托代理资产
                _ => 18,                               // 其他流动资产（兜底）
            };
        }

        private static int MapNonProfitLiabilityLine(string p, bool is2024) => p switch
        {
            "2101" => 61,                              // 短期借款
            "2201" or "2202" or "2209" => 62,          // 应付款项（应付票据/应付账款/其他应付款）
            "2204" => 63,                              // 应付工资 / 2024 应付职工薪酬
            "2206" => 65,                              // 应交税金 / 2024 应交税费
            "2203" => 66,                              // 预收账款
            "2301" => 71,                              // 预提费用
            "2401" or "2503" => 72,                    // 预计负债（2004=2401，2024=2503）
            "2501" => 81,                              // 长期借款
            "2502" => 84,                              // 长期应付款
            "2601" => 91,                              // 受托代理负债
            _ => 78,                                   // 其他流动负债（兜底）
        };

        private static int MapNonProfitEquityLine(string p) => p switch
        {
            "3102" => 105,                             // 限定性净资产
            _ => 101,                                  // 非限定性净资产（含以前年度净资产调整）
        };

        /// <summary>会民非01表行次对应的项目名称（导出与打印共用）。</summary>
        public static string NonProfitLineName(int line) => line switch
        {
            1 => "货币资金",
            2 => "短期投资",
            3 => "应收款项",
            4 => "预付账款",
            8 => "存货",
            9 => "待摊费用",
            15 => "一年内到期的长期债权投资",
            18 => "其他流动资产",
            20 => "流动资产合计",
            21 => "长期股权投资",
            24 => "长期债权投资",
            30 => "长期投资合计",
            31 => "固定资产原价",
            32 => "减：累计折旧",
            33 => "固定资产净值",
            34 => "在建工程",
            35 => "文物文化资产",
            38 => "固定资产清理",
            40 => "固定资产合计",
            41 => "无形资产",
            45 => "长期待摊费用",
            51 => "受托代理资产",
            60 => "资产总计",
            61 => "短期借款",
            62 => "应付款项",
            63 => "应付工资",
            65 => "应交税金",
            66 => "预收账款",
            71 => "预提费用",
            72 => "预计负债",
            74 => "一年内到期的长期负债",
            78 => "其他流动负债",
            80 => "流动负债合计",
            81 => "长期借款",
            84 => "长期应付款",
            88 => "其他长期负债",
            90 => "长期负债合计",
            91 => "受托代理负债",
            100 => "负债合计",
            101 => "非限定性净资产",
            105 => "限定性净资产",
            110 => "净资产合计",
            120 => "负债和净资产总计",
            _ => $"行次{line}",
        };

        // ── 企业会计准则（现行）：财会〔2019〕6 号一般企业资产负债表（会企01表） ──
        // 行次 1-34 资产、35-58 负债、59-68 所有者权益，与报表页面/导出模板一一对应。

        /// <summary>现行准则资产负债表行次对应的项目名称。</summary>
        public static string CurrentLineName(int line)
        {
            return line switch
            {
                1 => "货币资金",
                2 => "交易性金融资产",
                3 => "衍生金融资产",
                4 => "应收票据",
                5 => "应收账款",
                6 => "应收款项融资",
                7 => "预付款项",
                8 => "其他应收款",
                9 => "存货",
                10 => "合同资产",
                11 => "持有待售资产",
                12 => "一年内到期的非流动资产",
                13 => "其他流动资产",
                14 => "流动资产合计",
                15 => "债权投资",
                16 => "其他债权投资",
                17 => "长期应收款",
                18 => "长期股权投资",
                19 => "其他权益工具投资",
                20 => "其他非流动金融资产",
                21 => "投资性房地产",
                22 => "固定资产",
                23 => "在建工程",
                24 => "生产性生物资产",
                25 => "油气资产",
                26 => "使用权资产",
                27 => "无形资产",
                28 => "开发支出",
                29 => "商誉",
                30 => "长期待摊费用",
                31 => "递延所得税资产",
                32 => "其他非流动资产",
                33 => "非流动资产合计",
                34 => "资产总计",
                35 => "短期借款",
                36 => "交易性金融负债",
                37 => "衍生金融负债",
                38 => "应付票据",
                39 => "应付账款",
                40 => "预收款项",
                41 => "合同负债",
                42 => "应付职工薪酬",
                43 => "应交税费",
                44 => "其他应付款",
                45 => "持有待售负债",
                46 => "一年内到期的非流动负债",
                47 => "其他流动负债",
                48 => "流动负债合计",
                49 => "长期借款",
                50 => "应付债券",
                51 => "租赁负债",
                52 => "长期应付款",
                53 => "预计负债",
                54 => "递延收益",
                55 => "递延所得税负债",
                56 => "其他非流动负债",
                57 => "非流动负债合计",
                58 => "负债合计",
                59 => "实收资本（或股本）",
                60 => "其他权益工具",
                61 => "资本公积",
                62 => "减：库存股",
                63 => "其他综合收益",
                64 => "专项储备",
                65 => "盈余公积",
                66 => "未分配利润",
                67 => "所有者权益（或股东权益）合计",
                68 => "负债和所有者权益（或股东权益）总计",
                _ => $"行次{line}",
            };
        }

        /// <summary>
        /// 现行准则（2019 版会企01表）科目 → 行次归集。一科一行，备抵科目与对应科目同行靠借-贷净额抵减；
        /// 未识别的资产/负债并入「其他流动资产 / 其他流动负债」，未识别权益与损益并入「未分配利润」。
        /// </summary>
        internal static int MapCurrentLine(string code, AccountCategory category)
        {
            var p = Prefix(code);
            switch (category)
            {
                case AccountCategory.Asset:
                    return p switch
                    {
                        "1001" or "1002" or "1012" => 1,   // 货币资金
                        "1101" => 2,                       // 交易性金融资产
                        "1102" => 3,                       // 衍生金融资产
                        "1121" => 4,                       // 应收票据
                        "1122" => 5,                       // 应收账款
                        "1124" => 6,                       // 应收款项融资
                        "1123" => 7,                       // 预付款项
                        "1131" or "1132" or "1221" => 8,   // 其他应收款（含应收利息、应收股利）
                        // 坏账准备按明细归集：应收账款坏账准备抵应收账款，其余抵其他应收款。
                        "1231" => code.StartsWith("123102", StringComparison.Ordinal) ? 8 : 5,
                        "1401" or "1402" or "1403" or "1404" or "1405" or "1406" or "1407"
                            or "1408" or "1411" or "1421" or "1471"
                            or "1472" or "1473" or "1474" or "1475" => 9, // 存货（含合同履约成本、合同取得成本）
                        "1125" or "1126" => 10,            // 合同资产（含减值准备）
                        "1481" or "1482" => 11,            // 持有待售资产（含减值准备）
                        "1476" => 13,                      // 应收退货成本 → 其他流动资产
                        "1501" or "1502" => 15,            // 债权投资（含减值准备）
                        "1503" => 16,                      // 其他债权投资
                        "1504" => 19,                      // 其他权益工具投资
                        "1505" => 20,                      // 其他非流动金融资产
                        "1531" or "1532" => 17,            // 长期应收款
                        "1511" or "1512" => 18,            // 长期股权投资（含减值准备）
                        "1521" => 21,                      // 投资性房地产
                        "1601" or "1602" or "1603" or "1606" => 22, // 固定资产（含累计折旧、减值准备、清理）
                        "1604" or "1605" => 23,            // 在建工程（含工程物资）
                        "1607" or "1608" or "1609" => 26,  // 使用权资产（含累计折旧、减值准备）
                        "1621" or "1622" or "1623" => 24,  // 生产性生物资产
                        "1631" or "1632" => 25,            // 油气资产
                        "1701" or "1702" or "1703" => 27,  // 无形资产（含累计摊销、减值准备）
                        "1711" => 29,                      // 商誉
                        "1801" => 30,                      // 长期待摊费用
                        "1811" => 31,                      // 递延所得税资产
                        _ => 13,                           // 其他流动资产（兜底，保证总计）
                    };

                case AccountCategory.Cost:
                    // 研发支出余额属「开发支出」，单列行 28；生产成本、制造费用、劳务成本属在产品计入存货。
                    return p == "5301" ? 28 : 9;

                case AccountCategory.Liability:
                    return p switch
                    {
                        "2001" => 35,             // 短期借款
                        "2101" => 36,             // 交易性金融负债
                        "2102" => 37,             // 衍生金融负债
                        "2201" => 38,             // 应付票据
                        "2202" => 39,             // 应付账款
                        "2203" => 40,             // 预收款项
                        "2204" => 41,             // 合同负债
                        "2211" => 42,             // 应付职工薪酬
                        "2221" => 43,             // 应交税费
                        "2231" or "2232" or "2241" => 44, // 其他应付款（含应付利息、应付股利）
                        "2245" => 45,             // 持有待售负债
                        "2501" => 49,             // 长期借款
                        "2502" => 50,             // 应付债券
                        "2703" => 51,             // 租赁负债
                        "2701" or "2702" or "2711" => 52, // 长期应付款（含未确认融资费用、专项应付款）
                        "2801" => 53,             // 预计负债
                        "2401" => 54,             // 递延收益
                        "2901" => 55,             // 递延所得税负债
                        _ => 47,                  // 其他流动负债（兜底）
                    };

                case AccountCategory.Equity:
                    return p switch
                    {
                        "4001" => 59,             // 实收资本（或股本）
                        "4004" => 60,             // 其他权益工具
                        "4002" => 61,             // 资本公积
                        "4201" => 62,             // 减：库存股
                        "4003" => 63,             // 其他综合收益
                        "4005" => 64,             // 专项储备
                        "4101" or "4102" => 65,   // 盈余公积
                        "4103" or "4104" => 66,   // 未分配利润（本年利润 + 利润分配）
                        _ => 66,                  // 未识别权益并入未分配利润（兜底）
                    };

                default:
                    return 66;                    // 损益类 → 未分配利润
            }
        }

        /// <summary>取科目编码前 4 位作为一级科目归集键（明细科目以一级编码为前缀）。</summary>
        private static string Prefix(string code)
        {
            return code.Length <= 4 ? code : code[..4];
        }
    }
}
