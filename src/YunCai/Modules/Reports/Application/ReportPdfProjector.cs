using System.Globalization;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Ledgers.Application;
using YunCai.Modules.Reports.Domain;
using YunCai.SharedKernel.Infrastructure.Pdf;

namespace YunCai.Modules.Reports.Application
{
    /// <summary>
    /// 报表打印 PDF 的表格投影：列名、分组表头、行次、缩进与合计行按各报表页面的屏幕表格 1:1 描述，
    /// 版式（A4、边框、跨页续表、页脚页码与打印时间）由 <see cref="PrintSheetPdfBuilder"/> 一处负责。
    /// 与 <see cref="ReportExportService"/>（压平成单行表头写 xlsx）取数口径相同，只是保留表头层级与标准行次模板。
    /// </summary>
    public static class ReportPdfProjector
    {
        /// <summary>页头与文件名需要的账套信息：报表 DTO 只带期间文本，编制单位与账套名由控制器注入；Standard 决定利润表版式。</summary>
        public sealed record PrintContext(string AccountSetName, AccountingStandard Standard, string? CompanyName = null);

        /// <summary>
        /// 投影为打印稿。<paramref name="page"/> 是与 <paramref name="kind"/> 对应的报表 DTO；
        /// <paramref name="supplement"/> 只给现金流量表月报（补充资料与主表同页打印）；
        /// <paramref name="options"/> 只给科目余额表（科目区间写进页头）；
        /// <paramref name="showLastYear"/> 对应页面上的「显示上年累计金额」开关。
        /// 未做打印版式的报表抛 <see cref="ReportException"/>，由控制器翻成 400。
        /// </summary>
        public static PrintSheet Project(
            ReportExportKind kind,
            object page,
            PrintContext context,
            CashFlowSupplementDto? supplement = null,
            LedgerQueryOptions? options = null,
            bool showLastYear = false) => kind switch
        {
            ReportExportKind.TrialBalance => TrialBalance((TrialBalanceDto)page, context, options),
            ReportExportKind.IncomeStatement => Income((IncomeStatementDto)page, context, showLastYear),
            ReportExportKind.IncomeQuarter => IncomeQuarter((IncomeStatementQuarterDto)page, context, showLastYear),
            ReportExportKind.DepartmentIncome => DepartmentIncome((DepartmentIncomeDto)page, context),
            ReportExportKind.CashFlow => CashFlow((CashFlowDto)page, context, supplement, showLastYear),
            ReportExportKind.CashFlowQuarter => CashFlowQuarter((CashFlowQuarterDto)page, context, showLastYear),
            ReportExportKind.ExpenseDetail => ExpenseDetail((ExpenseDetailDto)page, context),
            ReportExportKind.TaxStatistics => Tax((TaxStatisticsDto)page, context),
            ReportExportKind.FinancialSummary => FinancialSummary((FinancialSummaryDto)page, context),
            _ => throw new ReportException("该报表暂不支持打印。"),
        };

        /// <summary>文件名后缀：月报 yyyyMM、季报 yyyyQn、科目余额表为区间 yyyyMM-yyyyMM。</summary>
        public static string SuffixOf(object page) => page switch
        {
            CashJournalDto dto => $"{dto.StartDate}-{dto.EndDate}",
            TrialBalanceDto dto => $"{MonthOf(dto.StartDate)}-{MonthOf(dto.EndDate)}",
            IncomeStatementDto dto => $"{dto.Year:D4}{dto.Month:D2}",
            IncomeStatementQuarterDto dto => $"{dto.Year:D4}Q{dto.Quarter}",
            DepartmentIncomeDto dto => $"{dto.Year:D4}{dto.Month:D2}",
            CashFlowDto dto => $"{dto.Year:D4}{dto.Month:D2}",
            CashFlowQuarterDto dto => $"{dto.Year:D4}Q{dto.Quarter}",
            ExpenseDetailDto dto => $"{dto.Year:D4}{dto.Month:D2}",
            TaxStatisticsDto dto => $"{dto.Year:D4}{dto.Month:D2}",
            FinancialSummaryDto dto => $"{dto.Year:D4}{dto.Month:D2}",
            _ => string.Empty,
        };

        /* ---------- 现金 / 银行存款日记账 ---------- */

        /// <summary>
        /// 现金 / 银行存款日记账打印稿：期初余额行 + 逐笔流水（含逐行余额）+ 本期合计行；
        /// 合并列示多个明细科目时补「科目」列，与页面表格和 Excel 导出同一取数口径。
        /// </summary>
        public static PrintSheet FundJournal(
            CashJournalDto dto,
            string title,
            string allAccountsLabel,
            PrintContext context)
        {
            var showAccount = (dto.Rows ?? [])
                .Select(r => r.AccountCode)
                .Where(code => !string.IsNullOrEmpty(code))
                .Distinct()
                .Count() > 1;
            var columns = new List<PrintColumn>();
            if (showAccount)
            {
                columns.Add(new PrintColumn("日期", Width: "10%", Align: PdfAlign.Center));
                columns.Add(new PrintColumn("凭证字号", Width: "9%", Align: PdfAlign.Center));
                columns.Add(new PrintColumn("科目", Width: "14%"));
                columns.Add(new PrintColumn("摘要", Width: "20%"));
                columns.Add(new PrintColumn("对方科目", Width: "15%"));
            }
            else
            {
                columns.Add(new PrintColumn("日期", Width: "12%", Align: PdfAlign.Center));
                columns.Add(new PrintColumn("凭证字号", Width: "10%", Align: PdfAlign.Center));
                columns.Add(new PrintColumn("摘要", Width: "26%"));
                columns.Add(new PrintColumn("对方科目", Width: "20%"));
            }
            columns.Add(new PrintColumn("收入（借方）", Width: "11%", Align: PdfAlign.Right, Css: PdfCss.NoWrap));
            columns.Add(new PrintColumn("支出（贷方）", Width: "11%", Align: PdfAlign.Right, Css: PdfCss.NoWrap));
            columns.Add(new PrintColumn("余额", Width: "10%", Align: PdfAlign.Right, Css: PdfCss.NoWrap));

            PrintRow RowOf(
                string date,
                string voucherNo,
                string account,
                string summary,
                string contra,
                object? income,
                object? expense,
                string balance,
                string css = "")
            {
                var cells = new List<PrintCell>
                {
                    new(date, Align: PdfAlign.Center),
                    new(voucherNo, Align: PdfAlign.Center),
                };
                if (showAccount)
                {
                    cells.Add(new PrintCell(account, Align: PdfAlign.Center));
                }
                cells.Add(new PrintCell(summary));
                cells.Add(new PrintCell(contra, Align: PdfAlign.Center));
                cells.Add(new PrintCell(income, Align: PdfAlign.Right));
                cells.Add(new PrintCell(expense, Align: PdfAlign.Right));
                cells.Add(new PrintCell(balance, Align: PdfAlign.Right));
                return new PrintRow(cells, css);
            }

            var rows = new List<PrintRow>
            {
                RowOf("", "", "", "期初余额", "", null, null, PdfText.AmountAlways(dto.OpeningBalance), PdfCss.Strong),
            };
            var balance = dto.OpeningBalance;
            foreach (var row in dto.Rows ?? [])
            {
                balance += row.Income - row.Expense;
                rows.Add(RowOf(
                    row.Date,
                    row.VoucherNo,
                    $"{row.AccountCode} {row.AccountName}".Trim(),
                    row.Summary,
                    row.ContraAccount,
                    row.Income,
                    row.Expense,
                    PdfText.AmountAlways(balance)));
            }
            rows.Add(RowOf(
                "",
                "",
                "",
                "本期合计",
                "",
                PdfText.AmountAlways(dto.TotalIncome),
                PdfText.AmountAlways(dto.TotalExpense),
                PdfText.AmountAlways(dto.ClosingBalance),
                PdfCss.Strong));

            var subject = dto.AccountId is null
                ? allAccountsLabel
                : $"{dto.AccountCode} {dto.AccountName}".Trim();
            return Sheet(
                title,
                context,
                dto.PeriodText,
                columns,
                rows,
                subject: subject,
                notes: ["本账簿由已过账凭证自动派生；凭证反过账后不再计入。"]);
        }

        /* ---------- 科目余额表 ---------- */

        /// <summary>
        /// 科目余额表：编码/名称 + 期初余额、本期发生额、本年累计发生额、期末余额四组列，末行合计只累加一级科目。
        /// 综合本位币口径每组借/贷两列；按具体币种查看时每组展开「借方(原币)/借方(本位币)/贷方(原币)/贷方(本位币)」四列。
        /// </summary>
        private static PrintSheet TrialBalance(TrialBalanceDto dto, PrintContext context, LedgerQueryOptions? options)
        {
            var showQty = options?.ShowQtyAmount ?? false;
            // 仅人民币（本位币）视图也带 CurrencyId，但应输出单栏借/贷，故按 IsForeignView 判定列式。
            var isCurrency = dto.IsForeignView;
            var groups = new[] { "期初余额", "本期发生额", "本年累计发生额", "期末余额" };

            var columns = new List<PrintColumn>
            {
                new("科目编码", Width: isCurrency ? "9%" : "13%", Align: PdfAlign.Center),
                new("科目名称", Width: isCurrency ? "15%" : "21%"),
            };
            var groupWidth = isCurrency ? "4.6%" : "11%";
            foreach (var group in groups)
            {
                if (isCurrency)
                {
                    columns.Add(new PrintColumn("借方(原币)", group, groupWidth, PdfAlign.Right));
                    columns.Add(new PrintColumn("借方(本位币)", group, groupWidth, PdfAlign.Right));
                    columns.Add(new PrintColumn("贷方(原币)", group, groupWidth, PdfAlign.Right));
                    columns.Add(new PrintColumn("贷方(本位币)", group, groupWidth, PdfAlign.Right));
                }
                else
                {
                    columns.Add(new PrintColumn("借方", group, groupWidth, PdfAlign.Right));
                    columns.Add(new PrintColumn("贷方", group, groupWidth, PdfAlign.Right));
                }
            }
            if (showQty)
            {
                var qw = "7%";
                columns.Add(new PrintColumn("期初数量", "数量", qw, PdfAlign.Right));
                columns.Add(new PrintColumn("收入数量", "数量", qw, PdfAlign.Right));
                columns.Add(new PrintColumn("发出数量", "数量", qw, PdfAlign.Right));
                columns.Add(new PrintColumn("结存数量", "数量", qw, PdfAlign.Right));
            }

            // 每组累计：借本位 / 贷本位 / 借原币 / 贷原币（综合本位币只用前两列）。
            var totals = new decimal[groups.Length, 4];
            var rows = new List<PrintRow>();
            foreach (var row in dto.Rows ?? [])
            {
                var groupValues = new (decimal Debit, decimal Credit, decimal DebitF, decimal CreditF)[]
                {
                    (row.OpeningDebit, row.OpeningCredit, row.OpeningDebitForeign, row.OpeningCreditForeign),
                    (row.PeriodDebit, row.PeriodCredit, row.PeriodDebitForeign, row.PeriodCreditForeign),
                    (row.YearDebit, row.YearCredit, row.YearDebitForeign, row.YearCreditForeign),
                    (row.EndingDebit, row.EndingCredit, row.EndingDebitForeign, row.EndingCreditForeign),
                };

                // 上级行已含下级合计，合计只累加一级科目，否则会重复计入（与页面表尾同口径）。
                if (row.ParentCode is null)
                {
                    for (var g = 0; g < groups.Length; g++)
                    {
                        totals[g, 0] += groupValues[g].Debit;
                        totals[g, 1] += groupValues[g].Credit;
                        totals[g, 2] += groupValues[g].DebitF;
                        totals[g, 3] += groupValues[g].CreditF;
                    }
                }

                var cells = new List<PrintCell>
                {
                    new(row.Code, Align: PdfAlign.Center),
                    new(row.Name, Css: IndentOfLevel(row.Level)),
                };
                foreach (var (debit, credit, debitF, creditF) in groupValues)
                {
                    if (isCurrency)
                    {
                        cells.Add(new PrintCell(debitF));
                        cells.Add(new PrintCell(debit));
                        cells.Add(new PrintCell(creditF));
                        cells.Add(new PrintCell(credit));
                    }
                    else
                    {
                        cells.Add(new PrintCell(debit));
                        cells.Add(new PrintCell(credit));
                    }
                }
                if (showQty)
                {
                    cells.Add(QtyCell(row.OpeningQty));
                    cells.Add(QtyCell(row.PeriodInQty));
                    cells.Add(QtyCell(row.PeriodOutQty));
                    cells.Add(QtyCell(row.EndingQty));
                }

                rows.Add(new PrintRow(cells));
            }

            var totalCells = new List<PrintCell> { new("合计", ColSpan: 2, Css: PdfCss.Strong) };
            for (var g = 0; g < groups.Length; g++)
            {
                if (isCurrency)
                {
                    totalCells.Add(new PrintCell(PdfText.AmountAlways(totals[g, 2])));
                    totalCells.Add(new PrintCell(PdfText.AmountAlways(totals[g, 0])));
                    totalCells.Add(new PrintCell(PdfText.AmountAlways(totals[g, 3])));
                    totalCells.Add(new PrintCell(PdfText.AmountAlways(totals[g, 1])));
                }
                else
                {
                    totalCells.Add(new PrintCell(PdfText.AmountAlways(totals[g, 0])));
                    totalCells.Add(new PrintCell(PdfText.AmountAlways(totals[g, 1])));
                }
            }
            // 数量跨科目、跨单位相加无意义，合计行数量列留白。
            if (showQty)
            {
                for (var i = 0; i < 4; i++)
                {
                    totalCells.Add(PrintCell.Blank);
                }
            }

            rows.Add(new PrintRow(totalCells, PdfCss.Strong));

            // 试算平衡只在「综合本位币」口径（未选币种）下成立：每组借方合计 = 贷方合计。
            // 一旦按币种筛选——无论选本位币（仅人民币，扣减全部外币）还是选具体外币——借贷都只列该口径，
            // 与之配平的另一币种分录被排除在外，合计本就不相等，此时不能判「试算不平衡」。
            string balanceNote;
            if (dto.CurrencyId is not null)
            {
                balanceNote = "按币种查看：借贷按该币种口径列示，试算平衡仅在「综合本位币」下判定。";
            }
            else
            {
                var balanced = true;
                for (var g = 0; g < groups.Length; g++)
                {
                    if (g == 2)
                    {
                        continue; // 本年累计发生额借贷不一定相等，不参与试算平衡判定。
                    }

                    balanced &= SameMoney(totals[g, 0], totals[g, 1]);
                }

                balanceNote = balanced ? "试算平衡：借方合计 = 贷方合计。" : "试算不平衡，请核对数据。";
            }

            var currencyNote = isCurrency ? $"币种：{dto.CurrencyName ?? dto.CurrencyCode}。" : string.Empty;
            return Sheet(
                "科目余额表",
                context,
                dto.PeriodText,
                columns,
                rows,
                landscape: isCurrency,
                subject: SubjectOf(options),
                notes:
                [
                    balanceNote,
                    currencyNote + "仅统计正常凭证。",
                ]);
        }

        /* ---------- 利润表（月报 / 季报） ---------- */

        /// <summary>利润表合计行类型：决定行次公式的取值种类。</summary>
        internal enum IncomeTotalKind
        {
            None,
            Operating,
            Profit,
            Net,
            Comprehensive,
            /// <summary>民非业务活动表：收入合计（行 11）。</summary>
            NonProfitRevenue,
            /// <summary>民非业务活动表：费用合计（行 35）。</summary>
            NonProfitExpense,
            /// <summary>民非业务活动表：净资产变动额（行 45）。</summary>
            NonProfitChange,
        }

        /// <summary>企业会计准则（会企02表）行模板：行次 1-32，名称与缩进层级与页面一致。DataLine 为后端行次（取数键），DisplayLine 为打印行次。</summary>
        private static readonly (int DataLine, int DisplayLine, string Label, int Indent, IncomeTotalKind Total)[] IncomeTemplateEnterprise =
        [
            (1, 1, "一、营业收入", 0, IncomeTotalKind.None),
            (2, 2, "减：营业成本", 1, IncomeTotalKind.None),
            (3, 3, "税金及附加", 1, IncomeTotalKind.None),
            (4, 4, "销售费用", 1, IncomeTotalKind.None),
            (5, 5, "管理费用", 1, IncomeTotalKind.None),
            (6, 6, "财务费用", 1, IncomeTotalKind.None),
            (33, 33, "其中：利息费用（收入以“-”号填列）", 2, IncomeTotalKind.None),
            (7, 7, "资产减值损失", 1, IncomeTotalKind.None),
            (8, 8, "加：公允价值变动收益（损失以“－”号填列）", 1, IncomeTotalKind.None),
            (9, 9, "投资收益（损失以“－”号填列）", 1, IncomeTotalKind.None),
            (10, 10, "其中：对联营企业和合营企业的投资收益", 2, IncomeTotalKind.None),
            (11, 11, "二、营业利润（亏损以“－”号填列）", 0, IncomeTotalKind.Operating),
            (12, 12, "加：营业外收入", 1, IncomeTotalKind.None),
            (34, 34, "其中：政府补助", 2, IncomeTotalKind.None),
            (13, 13, "其中：非流动资产处置利得", 2, IncomeTotalKind.None),
            (14, 14, "减：营业外支出", 1, IncomeTotalKind.None),
            (15, 15, "其中：非流动资产处置损失", 2, IncomeTotalKind.None),
            (16, 16, "三、利润总额（亏损总额以“－”号填列）", 0, IncomeTotalKind.Profit),
            (17, 17, "减：所得税费用", 1, IncomeTotalKind.None),
            (18, 18, "四、净利润（净亏损以“－”号填列）", 0, IncomeTotalKind.Net),
            (19, 19, "五、其他综合收益的税后净额", 0, IncomeTotalKind.None),
            (20, 20, "(一)以后不能重分类进损益的其他综合收益", 1, IncomeTotalKind.None),
            (21, 21, "1.重新计量设定受益计划净负债或净资产的变动", 2, IncomeTotalKind.None),
            (22, 22, "2.权益法下在被投资单位不能重分类进损益的其他综合收益中享有的份额", 2, IncomeTotalKind.None),
            (23, 23, "(二)以后将重分类进损益的其他综合收益", 1, IncomeTotalKind.None),
            (24, 24, "1.权益法下在被投资单位以后将重分类进损益的其他综合收益中享有的份额", 2, IncomeTotalKind.None),
            (25, 25, "2.可供出售金融资产公允价值变动损益", 2, IncomeTotalKind.None),
            (26, 26, "3.持有至到期投资重分类可供出售金融资产损益", 2, IncomeTotalKind.None),
            (27, 27, "4.现金流量套期损益的有效部分", 2, IncomeTotalKind.None),
            (28, 28, "5.外币财务报表折算差额", 2, IncomeTotalKind.None),
            (29, 29, "六、综合收益总额", 0, IncomeTotalKind.Comprehensive),
            (30, 30, "七、每股收益：", 0, IncomeTotalKind.None),
            (31, 31, "(一) 基本每股收益", 1, IncomeTotalKind.None),
            (32, 32, "(二) 稀释每股收益", 1, IncomeTotalKind.None),
        ];

        /// <summary>小企业会计准则（会小企02表）行模板：仅营业收入/成本/税金及附加/三项费用/投资收益/营业外收支/所得税/净利润；
        /// 不含「其中」子项、资产减值损失、公允价值变动收益、其他综合收益与每股收益。DisplayLine 为小企业准则行次（1-13）。</summary>
        private static readonly (int DataLine, int DisplayLine, string Label, int Indent, IncomeTotalKind Total)[] IncomeTemplateSmallBusiness =
        [
            (1, 1, "一、营业收入", 0, IncomeTotalKind.None),
            (2, 2, "减：营业成本", 1, IncomeTotalKind.None),
            (3, 3, "税金及附加", 1, IncomeTotalKind.None),
            (4, 4, "销售费用", 1, IncomeTotalKind.None),
            (5, 5, "管理费用", 1, IncomeTotalKind.None),
            (6, 6, "财务费用", 1, IncomeTotalKind.None),
            (9, 7, "加：投资收益（损失以“-”号填列）", 1, IncomeTotalKind.None),
            (0, 8, "二、营业利润（亏损以“-”号填列）", 0, IncomeTotalKind.Operating),
            (12, 9, "加：营业外收入", 1, IncomeTotalKind.None),
            (14, 10, "减：营业外支出", 1, IncomeTotalKind.None),
            (0, 11, "三、利润总额（亏损总额以“-”号填列）", 0, IncomeTotalKind.Profit),
            (17, 12, "减：所得税费用", 1, IncomeTotalKind.None),
            (0, 13, "四、净利润（净亏损以“-”号填列）", 0, IncomeTotalKind.Net),
        ];

        internal static readonly (int DataLine, int DisplayLine, string Label, int Indent, IncomeTotalKind Total)[] SmallBusinessIncomeStatementTemplate =
        [
            (1, 1, "一、营业收入", 0, IncomeTotalKind.None),
            (2, 2, "减：营业成本", 1, IncomeTotalKind.None),
            (3, 3, "税金及附加", 1, IncomeTotalKind.None),
            (104, 4, "其中：消费税", 2, IncomeTotalKind.None),
            (105, 5, "营业税", 2, IncomeTotalKind.None),
            (106, 6, "城市维护建设税", 2, IncomeTotalKind.None),
            (107, 7, "资源税", 2, IncomeTotalKind.None),
            (108, 8, "土地增值税", 2, IncomeTotalKind.None),
            (109, 9, "城镇土地使用税、房产税、车船税、印花税", 2, IncomeTotalKind.None),
            (110, 10, "教育费附加、矿产资源补偿费、排污费", 2, IncomeTotalKind.None),
            (4, 11, "销售费用", 1, IncomeTotalKind.None),
            (112, 12, "其中：商品维修费", 2, IncomeTotalKind.None),
            (113, 13, "广告费和业务宣传费", 2, IncomeTotalKind.None),
            (5, 14, "管理费用", 1, IncomeTotalKind.None),
            (115, 15, "其中：开办费", 2, IncomeTotalKind.None),
            (116, 16, "业务招待费", 2, IncomeTotalKind.None),
            (117, 17, "研究费用", 2, IncomeTotalKind.None),
            (6, 18, "财务费用", 1, IncomeTotalKind.None),
            (33, 19, "其中：利息费用（收入以“-”号填列）", 2, IncomeTotalKind.None),
            (9, 20, "加：投资收益（亏损以“-”号填列）", 1, IncomeTotalKind.None),
            (0, 21, "二、营业利润（亏损以“-”号填列）", 0, IncomeTotalKind.Operating),
            (12, 22, "加：营业外收入", 1, IncomeTotalKind.None),
            (34, 23, "其中：政府补助", 2, IncomeTotalKind.None),
            (14, 24, "减：营业外支出", 1, IncomeTotalKind.None),
            (125, 25, "其中：坏账损失", 2, IncomeTotalKind.None),
            (126, 26, "无法收回的长期债券投资损失", 2, IncomeTotalKind.None),
            (127, 27, "无法收回的长期股权投资损失", 2, IncomeTotalKind.None),
            (128, 28, "自然灾害等不可抗力因素造成的损失", 2, IncomeTotalKind.None),
            (129, 29, "税收滞纳金", 2, IncomeTotalKind.None),
            (0, 30, "三、利润总额（亏损总额以“-”号填列）", 0, IncomeTotalKind.Profit),
            (17, 31, "减：所得税费用", 1, IncomeTotalKind.None),
            (0, 32, "四、净利润（净亏损以“-”号填列）", 0, IncomeTotalKind.Net),
        ];

        /// <summary>
        /// 企业会计准则（现行，财会〔2019〕6 号一般企业利润表格式）行模板：行次 1-41，DataLine = DisplayLine。
        /// 合计行（19 营业利润 / 22 利润总额 / 24 净利润 / 38 综合收益总额）由行次公式现算，DataLine 为 0。
        /// </summary>
        internal static readonly (int DataLine, int DisplayLine, string Label, int Indent, IncomeTotalKind Total)[] CurrentIncomeStatementTemplate =
        [
            (1, 1, "一、营业收入", 0, IncomeTotalKind.None),
            (2, 2, "减：营业成本", 1, IncomeTotalKind.None),
            (3, 3, "税金及附加", 1, IncomeTotalKind.None),
            (4, 4, "销售费用", 1, IncomeTotalKind.None),
            (5, 5, "管理费用", 1, IncomeTotalKind.None),
            (6, 6, "研发费用", 1, IncomeTotalKind.None),
            (7, 7, "财务费用", 1, IncomeTotalKind.None),
            (8, 8, "其中：利息费用", 2, IncomeTotalKind.None),
            (9, 9, "利息收入", 2, IncomeTotalKind.None),
            (10, 10, "加：其他收益", 1, IncomeTotalKind.None),
            (11, 11, "投资收益（损失以“－”号填列）", 1, IncomeTotalKind.None),
            (12, 12, "其中：对联营企业和合营企业的投资收益", 2, IncomeTotalKind.None),
            (13, 13, "以摊余成本计量的金融资产终止确认收益", 2, IncomeTotalKind.None),
            (14, 14, "净敞口套期收益（损失以“－”号填列）", 1, IncomeTotalKind.None),
            (15, 15, "公允价值变动收益（损失以“－”号填列）", 1, IncomeTotalKind.None),
            (16, 16, "信用减值损失（损失以“-”号填列）", 1, IncomeTotalKind.None),
            (17, 17, "资产减值损失（损失以“-”号填列）", 1, IncomeTotalKind.None),
            (18, 18, "资产处置收益（损失以“-”号填列）", 1, IncomeTotalKind.None),
            (0, 19, "二、营业利润（亏损以“－”号填列）", 0, IncomeTotalKind.Operating),
            (20, 20, "加：营业外收入", 1, IncomeTotalKind.None),
            (21, 21, "减：营业外支出", 1, IncomeTotalKind.None),
            (0, 22, "三、利润总额（亏损总额以“－”号填列）", 0, IncomeTotalKind.Profit),
            (23, 23, "减：所得税费用", 1, IncomeTotalKind.None),
            (0, 24, "四、净利润（净亏损以“－”号填列）", 0, IncomeTotalKind.Net),
            (25, 25, "五、其他综合收益的税后净额", 0, IncomeTotalKind.None),
            (26, 26, "(一)不能重分类进损益的其他综合收益", 1, IncomeTotalKind.None),
            (27, 27, "1.重新计量设定受益计划变动额", 2, IncomeTotalKind.None),
            (28, 28, "2.权益法下不能转损益的其他综合收益", 2, IncomeTotalKind.None),
            (29, 29, "3.其他权益工具投资公允价值变动", 2, IncomeTotalKind.None),
            (30, 30, "4.企业自身信用风险公允价值变动", 2, IncomeTotalKind.None),
            (31, 31, "(二)将重分类进损益的其他综合收益", 1, IncomeTotalKind.None),
            (32, 32, "1.权益法下可转损益的其他综合收益", 2, IncomeTotalKind.None),
            (33, 33, "2.其他债权投资公允价值变动", 2, IncomeTotalKind.None),
            (34, 34, "3.金融资产重分类计入其他综合收益的金额", 2, IncomeTotalKind.None),
            (35, 35, "4.其他债权投资信用减值准备", 2, IncomeTotalKind.None),
            (36, 36, "5.现金流量套期储备", 2, IncomeTotalKind.None),
            (37, 37, "6.外币财务报表折算差额", 2, IncomeTotalKind.None),
            (0, 38, "六、综合收益总额", 0, IncomeTotalKind.Comprehensive),
            (39, 39, "七、每股收益：", 0, IncomeTotalKind.None),
            (40, 40, "(一)基本每股收益", 1, IncomeTotalKind.None),
            (41, 41, "(二)稀释每股收益", 1, IncomeTotalKind.None),
        ];

        /// <summary>民间非营利组织业务活动表（会民非02表）：收入与费用分列，行次沿用官方 1-45。</summary>
        internal static readonly (int DataLine, int DisplayLine, string Label, int Indent, IncomeTotalKind Total)[] NonProfitActivityTemplate =
        [
            (1, 1, "一、收入 其中：捐赠收入", 0, IncomeTotalKind.None),
            (2, 2, "会费收入", 1, IncomeTotalKind.None),
            (3, 3, "提供服务收入", 1, IncomeTotalKind.None),
            (4, 4, "商品销售收入", 1, IncomeTotalKind.None),
            (5, 5, "政府补助收入", 1, IncomeTotalKind.None),
            (6, 6, "投资收益", 1, IncomeTotalKind.None),
            (9, 9, "其他收入", 1, IncomeTotalKind.None),
            (0, 11, "收入合计", 0, IncomeTotalKind.NonProfitRevenue),
            (12, 12, "二、费用 （一）业务活动成本", 0, IncomeTotalKind.None),
            (21, 21, "（二）管理费用", 1, IncomeTotalKind.None),
            (24, 24, "（三）筹资费用", 1, IncomeTotalKind.None),
            (28, 28, "（四）其他费用", 1, IncomeTotalKind.None),
            (0, 35, "费用合计", 0, IncomeTotalKind.NonProfitExpense),
            (0, 40, "三、限定性净资产转为非限定性净资产", 0, IncomeTotalKind.None),
            (0, 45, "四、净资产变动额（若为净资产减少额，以“-”号填列）", 0, IncomeTotalKind.NonProfitChange),
        ];

        /// <summary>按账套准则选利润表行模板。</summary>
        internal static (int DataLine, int DisplayLine, string Label, int Indent, IncomeTotalKind Total)[] IncomeTemplateFor(AccountingStandard standard)
            => standard switch
            {
                AccountingStandard.SmallBusiness => SmallBusinessIncomeStatementTemplate,
                AccountingStandard.EnterpriseCurrent => CurrentIncomeStatementTemplate,
                AccountingStandard.NonProfit or AccountingStandard.NonProfit2024 => NonProfitActivityTemplate,
                _ => IncomeTemplateEnterprise,
            };

        /// <summary>利润表角标：小企业为会小企02表，民非为会民非02表，其余（含现行准则）为会企02表。</summary>
        internal static string IncomeSubtitleFor(AccountingStandard standard)
            => standard switch
            {
                AccountingStandard.SmallBusiness => "会小企02表",
                AccountingStandard.NonProfit or AccountingStandard.NonProfit2024 => "会民非02表",
                _ => "会企02表",
            };

        private static PrintSheet Income(IncomeStatementDto dto, PrintContext context, bool showLastYear)
            => IncomeSheet("利润表", "本期金额", dto.PeriodText, MapOf(dto.Lines), context, showLastYear);

        private static PrintSheet IncomeQuarter(IncomeStatementQuarterDto dto, PrintContext context, bool showLastYear)
            => IncomeSheet("利润表季报", "本季金额", dto.PeriodText, MapOf(dto.Lines), context, showLastYear);

        private static PrintSheet IncomeSheet(
            string title,
            string currentTitle,
            string? periodText,
            IReadOnlyDictionary<int, LineAmount> map,
            PrintContext context,
            bool showLastYear)
        {
            var columns = ReportColumns(currentTitle, showLastYear, withFormula: false);
            var template = IncomeTemplateFor(context.Standard);
            var rows = new List<PrintRow>();
            foreach (var (dataLine, displayLine, label, indent, total) in template)
            {
                var isTotal = total != IncomeTotalKind.None;
                rows.Add(new PrintRow(
                    IncomeCells(map, dataLine, displayLine, label, indent, total, context.Standard, showLastYear),
                    isTotal ? PdfCss.Strong : string.Empty));
            }

            var subtitle = IncomeSubtitleFor(context.Standard);
            return Sheet(title, context, periodText, columns, rows, subtitle,
                notes: ["明细行次取自正常凭证发生额；结转损益凭证不计入。"]);
        }

        private static List<PrintCell> IncomeCells(
            IReadOnlyDictionary<int, LineAmount> map,
            int dataLine,
            int displayLine,
            string label,
            int indent,
            IncomeTotalKind total,
            AccountingStandard standard,
            bool showLastYear)
        {
            decimal Of(Func<LineAmount, decimal> pick)
                => total == IncomeTotalKind.None
                    ? (map.TryGetValue(dataLine, out var hit) ? pick(hit) : 0m)
                    : IncomeTotal(key => map.TryGetValue(key, out var hit) ? pick(hit) : 0m, total, standard);

            return ReportCells(label, displayLine, indent, Of(a => a.YearToDate), Of(a => a.LastYear), Of(a => a.Current), showLastYear, total != IncomeTotalKind.None);
        }

        /// <summary>营业利润 / 利润总额 / 净利润 / 综合收益总额的行次公式：减项行取负，「其中」行不参与；小企业准则不含资产减值损失与公允价值变动收益。
        /// valueOf(key) 返回已取好口径（本期/累计/上年）的某行次金额，由调用方按会计标准提供正确行次数据，便于部门利润表逐维度复用同一公式。</summary>
        internal static decimal IncomeTotal(
            Func<int, decimal> valueOf,
            IncomeTotalKind total,
            AccountingStandard standard)
        {
            decimal Of(int key) => valueOf(key);
            // 民间非营利组织业务活动表（会民非02表）：收入合计 = 各收入行；费用合计 = 各费用行；
            // 净资产变动额 = 收入合计 − 费用合计 + 限定性净资产转为非限定性净资产(40)。
            if (standard is AccountingStandard.NonProfit or AccountingStandard.NonProfit2024)
            {
                decimal Revenue() => Of(1) + Of(2) + Of(3) + Of(4) + Of(5) + Of(6) + Of(9);
                decimal Expense() => Of(12) + Of(21) + Of(24) + Of(28);
                return total switch
                {
                    IncomeTotalKind.NonProfitRevenue => Revenue(),
                    IncomeTotalKind.NonProfitExpense => Expense(),
                    IncomeTotalKind.NonProfitChange => Revenue() - Expense() + Of(40),
                    _ => 0m,
                };
            }

            // 小企业会计准则：营业利润 = 营业收入 − 成本 − 税金及附加 − 销售费用 − 管理费用 − 财务费用 + 投资收益。
            if (standard == AccountingStandard.SmallBusiness)
            {
                decimal Operating() => Of(1) - Of(2) - Of(3) - Of(4) - Of(5) - Of(6) + Of(9);
                decimal Profit() => Operating() + Of(12) - Of(14);
                decimal Net() => Profit() - Of(17);
                return total switch
                {
                    IncomeTotalKind.Operating => Operating(),
                    IncomeTotalKind.Profit => Profit(),
                    IncomeTotalKind.Net => Net(),
                    _ => 0m,
                };
            }

            // 现行企业会计准则（2019 版会企02表）：营业利润 = 收入类行 − 费用类行（含研发费用、
            // 信用减值损失、资产减值损失），另加其他收益/投资收益/净敞口套期收益/公允价值变动收益/资产处置收益；
            // 利润总额 = 营业利润 + 营业外收入 − 营业外支出；净利润 = 利润总额 − 所得税费用。
            if (standard == AccountingStandard.EnterpriseCurrent)
            {
                decimal Operating() => Of(1) - Of(2) - Of(3) - Of(4) - Of(5) - Of(6) - Of(7)
                                       + Of(10) + Of(11) + Of(14) + Of(15) - Of(16) - Of(17) + Of(18);
                decimal Profit() => Operating() + Of(20) - Of(21);
                decimal Net() => Profit() - Of(23);
                return total switch
                {
                    IncomeTotalKind.Operating => Operating(),
                    IncomeTotalKind.Profit => Profit(),
                    IncomeTotalKind.Net => Net(),
                    IncomeTotalKind.Comprehensive => Net() + Of(25),
                    _ => 0m,
                };
            }

            decimal NetE() => Of(1) + Of(8) + Of(9) - Of(2) - Of(3) - Of(4) - Of(5) - Of(6) - Of(7);
            decimal TotalE() => NetE() + Of(12) - Of(14);
            decimal ProfitE() => TotalE() - Of(17);
            return total switch
            {
                IncomeTotalKind.Operating => NetE(),
                IncomeTotalKind.Profit => TotalE(),
                IncomeTotalKind.Net => ProfitE(),
                IncomeTotalKind.Comprehensive => ProfitE() + Of(19),
                _ => 0m,
            };
        }

        /* ---------- 部门利润表 ---------- */

        /// <summary>
        /// 部门利润表：项目/行次 + 每个部门两列（本期、本年累计），行模板与「利润表」一致；
        /// 营业利润/利润总额/净利润三个合计行由后端按部门现算，部门多时转横向。
        /// </summary>
        private static PrintSheet DepartmentIncome(DepartmentIncomeDto dto, PrintContext context)
        {
            var departments = dto.Departments ?? [];
            // 部门多时列宽不够，转横向；两个部门以内纵向即可一页放下整张 32 行模板。
            var landscape = departments.Count >= 3;
            // 百分比列宽必须是整数：渲染器遇到小数百分比会退回按内容自动分配，金额列被压窄折行。
            var amountWidth = departments.Count switch
            {
                <= 1 => 22,
                2 => 13,
                3 => 10,
                4 => 8,
                _ => 7,
            };
            var labelWidth = Math.Max(10, 94 - amountWidth * departments.Count * 2);
            var columns = new List<PrintColumn>
            {
                new("项目", Width: $"{labelWidth}%"),
                // 表头不折行：列宽偏窄时「行次」会被拆成两行。
                new("行次", Width: "6%", Align: PdfAlign.Center, Css: PdfCss.NoWrap),
            };

            foreach (var department in departments)
            {
                columns.Add(new PrintColumn("本期金额", department.Name, $"{amountWidth}%", PdfAlign.Right));
                columns.Add(new PrintColumn("本年累计金额", department.Name, $"{amountWidth}%", PdfAlign.Right));
            }

            var byLine = (dto.Rows ?? [])
                .GroupBy(r => r.Line)
                .ToDictionary(g => g.Key, g => g.First().Amounts ?? []);

            // 明细行直接按行次取数；合计行（营业利润/利润总额/净利润）按与「利润表」相同的公式逐部门计算，
            // 保证部门利润表合计列与主表一致，并随账套会计标准切换版式。
            decimal DimOf(int key, int i, Func<IncomeDimensionAmountDto, decimal> pick)
                => byLine.TryGetValue(key, out var amts) && i < amts.Count ? pick(amts[i]) : 0m;

            var isSmall = context.Standard == AccountingStandard.SmallBusiness;
            var template = IncomeTemplateFor(context.Standard);
            var subtitle = IncomeSubtitleFor(context.Standard);

            var rows = new List<PrintRow>();
            if (departments.Count > 0)
            {
                foreach (var (dataLine, displayLine, label, indent, total) in template)
                {
                    var isTotal = total != IncomeTotalKind.None;
                    var cells = new List<PrintCell>
                    {
                        new(label, Css: isTotal ? PdfCss.Strong : IndentOfClass(indent)),
                        new(displayLine.ToString(), Align: PdfAlign.Center),
                    };
                    for (var i = 0; i < departments.Count; i++)
                    {
                        IncomeDimensionAmountDto? amount = null;
                        if (isTotal)
                        {
                            // 合计行按主表公式逐部门计算，dataLine 不参与取数。
                            amount = new IncomeDimensionAmountDto
                            {
                                Current = IncomeTotal(key => DimOf(key, i, a => a.Current), total, context.Standard),
                                YearToDate = IncomeTotal(key => DimOf(key, i, a => a.YearToDate), total, context.Standard),
                            };
                        }
                        else if (byLine.TryGetValue(dataLine, out var amts) && i < amts.Count)
                        {
                            amount = amts[i];
                        }

                        // 合计行 0 也印 0.00，明细行按账页惯例留白；金额不折行，列宽随数字撑开。
                        cells.Add(isTotal
                            ? new PrintCell(PdfText.AmountAlways(amount?.Current), Css: PdfCss.NoWrap)
                            : new PrintCell(amount?.Current, Css: PdfCss.NoWrap));
                        cells.Add(isTotal
                            ? new PrintCell(PdfText.AmountAlways(amount?.YearToDate), Css: PdfCss.NoWrap)
                            : new PrintCell(amount?.YearToDate, Css: PdfCss.NoWrap));
                    }

                    rows.Add(new PrintRow(cells, isTotal ? PdfCss.Strong : string.Empty));
                }
            }

            return Sheet("部门利润表", context, dto.PeriodText, columns, rows, subtitle,
                notes:
                [
                    "按部门辅助核算归集收入与费用，仅列示本年有损益发生的部门。",
                    "明细行次取自正常凭证发生额；结转损益凭证不计入。",
                ],
                landscape: landscape);
        }

        /* ---------- 现金流量表（月报 / 季报） ---------- */

        /// <summary>主表 38 行（3 个活动小标题 + 35 个标准行次），行序与文案同页面；小标题行无行次。</summary>
        private static readonly (string Label, int Line, bool IsSection)[] CashFlowTemplate =
        [
            ("一、经营活动产生的现金流量：", 0, true),
            ("销售商品、提供劳务收到的现金", 1, false),
            ("收到的税费返还", 2, false),
            ("收到其他与经营活动有关的现金", 3, false),
            ("经营活动现金流入小计", 4, false),
            ("购买商品、接受劳务支付的现金", 5, false),
            ("支付给职工以及为职工支付的现金", 6, false),
            ("支付的各项税费", 7, false),
            ("支付其他与经营活动有关的现金", 8, false),
            ("经营活动现金流出小计", 9, false),
            ("经营活动产生的现金流量净额", 10, false),
            ("二、投资活动产生的现金流量：", 0, true),
            ("收回投资收到的现金", 11, false),
            ("取得投资收益收到的现金", 12, false),
            ("处置固定资产、无形资产和其他长期资产收回的现金净额", 13, false),
            ("处置子公司及其他营业单位收到的现金净额", 14, false),
            ("收到其他与投资活动有关的现金", 15, false),
            ("投资活动现金流入小计", 16, false),
            ("购建固定资产、无形资产和其他长期资产支付的现金", 17, false),
            ("投资支付的现金", 18, false),
            ("取得子公司及其他营业单位支付的现金净额", 19, false),
            ("支付其他与投资活动有关的现金", 20, false),
            ("投资活动现金流出小计", 21, false),
            ("投资活动产生的现金流量净额", 22, false),
            ("三、筹资活动产生的现金流量：", 0, true),
            ("吸收投资收到的现金", 23, false),
            ("取得借款收到的现金", 24, false),
            ("收到其他与筹资活动有关的现金", 25, false),
            ("筹资活动现金流入小计", 26, false),
            ("偿还债务支付的现金", 27, false),
            ("分配股利、利润或偿付利息支付的现金", 28, false),
            ("支付其他与筹资活动有关的现金", 29, false),
            ("筹资活动现金流出小计", 30, false),
            ("筹资活动产生的现金流量净额", 31, false),
            ("四、汇率变动对现金及现金等价物的影响", 32, false),
            ("五、现金及现金等价物净增加额", 33, false),
            ("加：期初现金及现金等价物的余额", 34, false),
            ("六、期末现金及现金等价物余额", 35, false),
        ];

        /// <summary>会小企03表模板：3 个活动小标题 + 22 个标准行次（无流入/流出小计、无补充资料）。</summary>
        private static readonly (string Label, int Line, bool IsSection)[] CashFlowSmallBusinessTemplate =
        [
            ("一、经营活动产生的现金流量：", 0, true),
            ("销售产成品、商品、提供劳务收到的现金", 1, false),
            ("收到其他与经营活动有关的现金", 2, false),
            ("购买原材料、商品、接受劳务支付的现金", 3, false),
            ("支付的职工薪酬", 4, false),
            ("支付的税费", 5, false),
            ("支付其他与经营活动有关的现金", 6, false),
            ("经营活动产生的现金流量净额", 7, false),
            ("二、投资活动产生的现金流量：", 0, true),
            ("收回短期投资、长期债券投资和长期股权投资收到的现金", 8, false),
            ("取得投资收益收到的现金", 9, false),
            ("处置固定资产、无形资产和其他非流动资产收回的现金净额", 10, false),
            ("短期投资、长期债券投资和长期股权投资支付的现金", 11, false),
            ("购建固定资产、无形资产和其他非流动资产支付的现金", 12, false),
            ("投资活动产生的现金流量净额", 13, false),
            ("三、筹资活动产生的现金流量：", 0, true),
            ("取得借款收到的现金", 14, false),
            ("吸收投资者投资收到的现金", 15, false),
            ("偿还借款本金支付的现金", 16, false),
            ("偿还借款利息支付的现金", 17, false),
            ("分配利润支付的现金", 18, false),
            ("筹资活动产生的现金流量净额", 19, false),
            ("四、现金净增加额", 20, false),
            ("加：期初现金余额", 21, false),
            ("五、期末现金余额", 22, false),
        ];

        /// <summary>会民非03表模板：3 个活动 + 各流入/流出小计与净额 + 汇率影响与净增加额（无期初/期末行、无补充资料）。</summary>
        private static readonly (string Label, int Line, bool IsSection)[] CashFlowNonProfitTemplate =
        [
            ("一、业务活动产生的现金流量：", 0, true),
            ("接受捐赠收到的现金", 1, false),
            ("收取会费收到的现金", 2, false),
            ("提供服务收到的现金", 3, false),
            ("销售商品收到的现金", 4, false),
            ("政府补助收到的现金", 5, false),
            ("收到的其他与业务活动有关的现金", 8, false),
            ("现金流入小计", 13, false),
            ("提供捐赠或者资助支付的现金", 14, false),
            ("支付给员工以及为员工支付的现金", 15, false),
            ("购买商品、接受服务支付的现金", 16, false),
            ("支付的其他与业务活动有关的现金", 19, false),
            ("现金流出小计", 23, false),
            ("业务活动产生的现金流量净额", 24, false),
            ("二、投资活动产生的现金流量：", 0, true),
            ("收回投资所收到的现金", 25, false),
            ("取得投资收益所收到的现金", 26, false),
            ("处置固定资产和无形资产所收回的现金", 27, false),
            ("收到的其他与投资活动有关的现金", 30, false),
            ("现金流入小计", 34, false),
            ("购建固定资产和无形资产所支付的现金", 35, false),
            ("对外投资所支付的现金", 36, false),
            ("支付的其他与投资活动有关的现金", 39, false),
            ("现金流出小计", 43, false),
            ("投资活动产生的现金流量净额", 44, false),
            ("三、筹资活动产生的现金流量：", 0, true),
            ("借款所收到的现金", 45, false),
            ("收到的其他与筹资活动有关的现金", 48, false),
            ("现金流入小计", 50, false),
            ("偿还借款所支付的现金", 51, false),
            ("偿付利息所支付的现金", 52, false),
            ("支付的其他与筹资活动有关的现金", 55, false),
            ("现金流出小计", 58, false),
            ("筹资活动产生的现金流量净额", 59, false),
            ("四、汇率变动对现金的影响额", 60, false),
            ("五、现金及现金等价物净增加额", 61, false),
        ];

        /// <summary>补充资料三段小标题（按行的 Group 切换时插入，同页面文案）。</summary>
        private static readonly Dictionary<int, string> SupplementTitles = new()
        {
            [1] = "1.将净利润调节为经营活动现金流量：",
            [2] = "2.不涉及现金收支的重大投资和筹资活动",
            [3] = "3.现金及现金等价物净变动情况",
        };

        private static PrintSheet CashFlow(
            CashFlowDto dto,
            PrintContext context,
            CashFlowSupplementDto? supplement,
            bool showLastYear)
        {
            var map = MapOf(dto.Lines);
            var smallBusiness = context.Standard == AccountingStandard.SmallBusiness;
            var nonProfit = context.Standard is AccountingStandard.NonProfit or AccountingStandard.NonProfit2024;
            // 「取数公式」列只在公式法取数时出现（直接法、辅助核算法后端不回公式）。
            var withFormula = (dto.Lines ?? []).Any(l => !string.IsNullOrWhiteSpace(l.Formula));
            var columns = ReportColumns("本期金额", showLastYear, withFormula);
            var template = nonProfit ? CashFlowNonProfitTemplate : smallBusiness ? CashFlowSmallBusinessTemplate : CashFlowTemplate;
            var rows = CashFlowRows(map, columns.Count, withFormula, showLastYear, template, context.Standard);

            var notes = new List<string>
            {
                nonProfit
                    ? "民间非营利组织会计制度（会民非03表）版式；现金科目=1001/1002/1009。"
                    : smallBusiness
                        ? "小企业会计准则（会小企03表）版式；直接法简化工作底稿口径；现金科目=1001/1002/1012。"
                        : "直接法简化工作底稿口径；现金科目=1001/1002/1012。",
            };
            if (!smallBusiness && supplement is { Lines.Count: > 0 })
            {
                rows.Add(FullWidthRow("补充资料（将净利润调节为经营活动现金流量）", columns.Count));
                var lastGroup = 0;
                foreach (var line in supplement.Lines)
                {
                    var group = (int)line.Group;
                    if (group != lastGroup)
                    {
                        lastGroup = group;
                        rows.Add(FullWidthRow(SupplementTitles.GetValueOrDefault(group, string.Empty), columns.Count));
                    }

                    // 补充资料列序与主表相同（本年累计 / 本期），故复用同一行构造；无上年与公式列。
                    rows.Add(new PrintRow(
                        ReportCells(line.Name, line.Line, line.IsTotal ? 0 : 1, line.YearToDate, 0m, line.Current, showLastYear, line.IsTotal),
                        line.IsTotal ? PdfCss.Strong : string.Empty));
                }

                notes.Add($"补充资料与主表勾稽：主表「经营活动产生的现金流量净额」{PdfText.AmountAlways(supplement.MainTableOperatingNet)} 元，" +
                          $"差异 {PdfText.AmountAlways(supplement.Difference)} 元。");
            }

            return Sheet("现金流量表", context, dto.PeriodText, columns, rows,
                nonProfit ? "会民非03表" : smallBusiness ? "会小企03表" : "会企03表", notes: notes);
        }

        private static PrintSheet CashFlowQuarter(CashFlowQuarterDto dto, PrintContext context, bool showLastYear)
        {
            var map = MapOf(dto.Lines);
            var smallBusiness = context.Standard == AccountingStandard.SmallBusiness;
            var nonProfit = context.Standard is AccountingStandard.NonProfit or AccountingStandard.NonProfit2024;
            var columns = ReportColumns("本季金额", showLastYear, withFormula: false);
            var template = nonProfit ? CashFlowNonProfitTemplate : smallBusiness ? CashFlowSmallBusinessTemplate : CashFlowTemplate;
            var rows = CashFlowRows(map, columns.Count, withFormula: false, showLastYear, template, context.Standard);
            return Sheet("现金流量表季报", context, dto.PeriodText, columns, rows,
                nonProfit ? "会民非03表" : smallBusiness ? "会小企03表" : "会企03表",
                notes:
                [
                    nonProfit
                        ? "民间非营利组织会计制度（会民非03表）版式；现金科目=1001/1002/1009。"
                        : smallBusiness
                            ? "小企业会计准则（会小企03表）版式；直接法简化工作底稿口径；现金科目=1001/1002/1012。"
                            : "直接法简化工作底稿口径；现金科目=1001/1002/1012。",
                ]);
        }

        private static List<PrintRow> CashFlowRows(
            IReadOnlyDictionary<int, LineAmount> map,
            int columnCount,
            bool withFormula,
            bool showLastYear,
            IReadOnlyList<(string Label, int Line, bool IsSection)> template,
            AccountingStandard standard)
        {
            var rows = new List<PrintRow>();
            foreach (var (label, line, isSection) in template)
            {
                if (isSection)
                {
                    rows.Add(FullWidthRow(label, columnCount));
                    continue;
                }

                // 小准则的净额、净增加额、期末余额行加粗（该表没有流入/流出小计行）；
                // 民非表的小计与净额行加粗；企业表沿用默认（合并行本身在模板中不单独加粗）。
                var strong = standard switch
                {
                    AccountingStandard.SmallBusiness => line is 7 or 13 or 19 or 20 or 22,
                    AccountingStandard.NonProfit or AccountingStandard.NonProfit2024
                        => line is 13 or 23 or 24 or 34 or 43 or 44 or 50 or 58 or 59 or 61,
                    _ => false,
                };
                var amount = map.TryGetValue(line, out var hit) ? hit : new LineAmount(0m, 0m, 0m);
                rows.Add(new PrintRow(ReportCells(label, line, 1, amount.YearToDate, amount.LastYear, amount.Current,
                    showLastYear, strong, formula: withFormula ? amount.Formula : null),
                    strong ? PdfCss.Strong : string.Empty));
            }

            return rows;
        }

        /* ---------- 费用明细表 ---------- */

        /// <summary>费用明细表：科目编码（按级次缩进）/名称 + 当月金额 + 合计（本年累计），末行总计只累加一级科目。</summary>
        private static PrintSheet ExpenseDetail(ExpenseDetailDto dto, PrintContext context)
        {
            var columns = new List<PrintColumn>
            {
                new("科目编码", Width: "18%", Align: PdfAlign.Center),
                new("科目名称"),
                new($"{dto.Year}年{dto.Month}月金额", Width: "20%", Align: PdfAlign.Right),
                new("合计", Width: "20%", Align: PdfAlign.Right),
            };

            var rows = new List<PrintRow>();
            decimal current = 0m;
            decimal total = 0m;
            foreach (var row in dto.Rows ?? [])
            {
                if (row.Level == 1)
                {
                    // 净发生额 ≤ 0 已在后端置空（对标主流代账软件），总计只累加正数列示值
                    current += row.Current ?? 0m;
                    total += row.Total ?? 0m;
                }

                rows.Add(new PrintRow(
                [
                    new PrintCell(row.Code, Align: PdfAlign.Center, Css: IndentOfLevel(row.Level)),
                    new PrintCell(row.Name),
                    new PrintCell(row.Current),
                    new PrintCell(row.Total),
                ]));
            }

            rows.Add(new PrintRow(
            [
                PrintCell.Blank,
                new PrintCell("总计", Css: PdfCss.Strong),
                new PrintCell(current > 0m ? PdfText.AmountAlways(current) : null),
                new PrintCell(total > 0m ? PdfText.AmountAlways(total) : null),
            ], PdfCss.Strong));

            return Sheet("费用明细表", context, dto.PeriodText, columns, rows,
                notes: ["成本类与损益类（借方向）科目；上级行由下级汇总；净发生额≤0（红字冲减）不列示。"]);
        }

        /* ---------- 纳税统计表 ---------- */

        /// <summary>税种分组：与页面一致的固定四组（按科目名称包含关键字归集）+「其他税费」兜底 + 合计，每组列「应交 / 已交」两行。</summary>
        private static readonly (string Title, string FallbackLabel, string[] Keywords)[] TaxGroups =
        [
            ("（一）增值税：", "增值税", ["增值税", "销项税额", "进项税额"]),
            ("（二）所得税：", "所得税", ["所得税"]),
            ("（三）消费税：", "消费税", ["消费税"]),
            ("（四）城建税：", "城建税", ["城建税", "城市维护建设税"]),
        ];

        private static PrintSheet Tax(TaxStatisticsDto dto, PrintContext context)
        {
            var columns = new List<PrintColumn>
            {
                new("项目"),
                new("行次", Width: "6%", Align: PdfAlign.Center),
                new("金额", "本年累计金额", "18%", PdfAlign.Right),
                new("同比变化", "本年累计金额", "12%", PdfAlign.Right),
                new("金额", "本期金额", "18%", PdfAlign.Right),
                new("同比变化", "本期金额", "12%", PdfAlign.Right),
            };

            var accounts = dto.Rows ?? [];
            var used = new HashSet<string>();
            var rows = new List<PrintRow>();
            var seq = 0;
            decimal totalCur = 0m;
            decimal totalYtd = 0m;
            decimal totalCurPaid = 0m;
            decimal totalYtdPaid = 0m;

            // 科目名若已带「应交/已交」前缀（如种子账套的「应交所得税」），先剥离，避免叠加成「应交应交所得税」。
            static string Clean(string s) => s.StartsWith("应交") || s.StartsWith("已交") ? s[2..] : s;

            void Pair(string label, decimal ytd, decimal cur, decimal ytdPaid, decimal curPaid, bool strong = false)
            {
                var L = Clean(label);
                seq += 1;
                rows.Add(TaxRow($"应交{L}", seq, ytd, cur, strong));
                seq += 1;
                rows.Add(TaxRow($"已交{L}", seq, ytdPaid, curPaid, strong));
            }

            foreach (var (title, fallback, keywords) in TaxGroups)
            {
                rows.Add(FullWidthRow(title, columns.Count));
                var label = fallback;
                decimal groupCur = 0m;
                decimal groupYtd = 0m;
                decimal groupCurPaid = 0m;
                decimal groupYtdPaid = 0m;
                foreach (var account in accounts)
                {
                    var name = account.Name ?? string.Empty;
                    if (!keywords.Any(keyword => name.Contains(keyword, StringComparison.Ordinal))) continue;

                    used.Add(account.Code);
                    groupCur += account.CurrentAmount;
                    groupYtd += account.YearToDateAmount;
                    groupCurPaid += account.CurrentPaidAmount;
                    groupYtdPaid += account.YearToDatePaidAmount;
                    label = name;
                }

                totalCur += groupCur;
                totalYtd += groupYtd;
                totalCurPaid += groupCurPaid;
                totalYtdPaid += groupYtdPaid;
                Pair(label, groupYtd, groupCur, groupYtdPaid, groupCurPaid);
            }

            // （五）其他税费：未落入前四组的税费科目；（六）合计为全表计提净额与已缴之和。
            rows.Add(FullWidthRow("（五）其他税费：", columns.Count));
            decimal otherCur = 0m;
            decimal otherYtd = 0m;
            decimal otherCurPaid = 0m;
            decimal otherYtdPaid = 0m;
            foreach (var account in accounts.Where(a => !used.Contains(a.Code)))
            {
                otherCur += account.CurrentAmount;
                otherYtd += account.YearToDateAmount;
                otherCurPaid += account.CurrentPaidAmount;
                otherYtdPaid += account.YearToDatePaidAmount;
            }

            totalCur += otherCur;
            totalYtd += otherYtd;
            totalCurPaid += otherCurPaid;
            totalYtdPaid += otherYtdPaid;
            Pair("其他税费", otherYtd, otherCur, otherYtdPaid, otherCurPaid);

            rows.Add(FullWidthRow("（六）合计：", columns.Count));
            seq += 1;
            rows.Add(TaxRow("应交税费合计", seq, totalYtd, totalCur, strong: true));
            seq += 1;
            rows.Add(TaxRow("已交税费合计", seq, totalYtdPaid, totalCurPaid, strong: true));

            return Sheet("纳税统计表", context, dto.PeriodText, columns, rows,
                notes:
                [
                    "应交税费类科目；计提净额=贷方发生-借方缴纳。",
                    "同比变化按科目统计，页面同列留空，故打印稿不汇总同比。",
                ]);
        }

        /// <summary>纳税统计表的应交/已交行：金额为借-贷净额，同比两列按页面口径留白（合计行为 0 也印 0.00）。</summary>
        private static PrintRow TaxRow(string label, int seq, decimal yearToDate, decimal current, bool strong)
        {
            // 列位固定：金额落在「本年累计-金额」与「本期-金额」，同比列必须显式留空补齐，不能靠补白。
            // 金额为 0 留白（对标主流代账软件），合计行也不例外。
            static object Money(decimal value) => value == 0m ? (decimal?)null : value;

            return new PrintRow(new List<PrintCell>
            {
                new PrintCell(label, Css: strong ? PdfCss.Strong : PdfCss.Indent1),
                new PrintCell(seq.ToString(), Align: PdfAlign.Center),
                new PrintCell(Money(yearToDate), Css: strong ? PdfCss.Strong : string.Empty),
                new PrintCell(string.Empty),
                new PrintCell(Money(current), Css: strong ? PdfCss.Strong : string.Empty),
                new PrintCell(string.Empty),
            }, strong ? PdfCss.Strong : string.Empty);
        }

        /* ---------- 财务概要信息 ---------- */

        private static PrintSheet FinancialSummary(FinancialSummaryDto dto, PrintContext context)
        {
            var columns = new List<PrintColumn>
            {
                new("项目"),
                new("行次", Width: "6%", Align: PdfAlign.Center),
                new("金额", "本年累计金额", "16%", PdfAlign.Right),
                new("同比变化", "本年累计金额", "11%", PdfAlign.Right),
                new("金额", "本期金额", "16%", PdfAlign.Right),
                new("同比变化", "本期金额", "11%", PdfAlign.Right),
                new("环比变化", "本期金额", "11%", PdfAlign.Right),
            };

            var byItem = new Dictionary<string, FinancialSummaryRowDto>();
            foreach (var row in dto.Rows ?? [])
            {
                if (!string.IsNullOrWhiteSpace(row.Item)) byItem[row.Item] = row;
            }

            decimal Ytd(string name) => byItem.TryGetValue(name, out var row) ? row.YearToDateAmount : 0m;
            decimal Cur(string name) => byItem.TryGetValue(name, out var row) ? row.CurrentAmount : 0m;

            var rows = new List<PrintRow>();
            void Fill(string name, int seq)
            {
                var row = byItem.TryGetValue(name, out var hit) ? hit : null;
                rows.Add(new PrintRow(new List<PrintCell>
                {
                    new PrintCell(name, Css: PdfCss.Indent1),
                    new PrintCell(seq.ToString(), Align: PdfAlign.Center),
                    new PrintCell(row?.YearToDateAmount ?? 0m),
                    new PrintCell(Percent(row?.YearToDateYoyPercent)),
                    new PrintCell(row?.CurrentAmount ?? 0m),
                    new PrintCell(Percent(row?.CurrentYoyPercent)),
                    new PrintCell(Percent(row?.CurrentMomPercent)),
                }));
            }

            void Ratio(int seq, string label, decimal ytdNumerator, decimal ytdDenominator, decimal curNumerator, decimal curDenominator)
                => rows.Add(new PrintRow(new List<PrintCell>
                {
                    new PrintCell(label, Css: PdfCss.Indent1),
                    new PrintCell(seq.ToString(), Align: PdfAlign.Center),
                    new PrintCell(RatioPct(ytdNumerator, ytdDenominator)),
                    new PrintCell(string.Empty),
                    new PrintCell(RatioPct(curNumerator, curDenominator)),
                    new PrintCell(string.Empty),
                    new PrintCell(string.Empty),
                }));

            rows.Add(FullWidthRow("(一) 盈利状况：", columns.Count));
            Fill("营业收入", 1);
            Fill("净利润", 2);
            Ratio(3, "营业收入净利率", Ytd("净利润"), Ytd("营业收入"), Cur("净利润"), Cur("营业收入"));

            rows.Add(FullWidthRow("(二) 三项费用：", columns.Count));
            Fill("管理费用", 4);
            Fill("销售费用", 5);
            Fill("财务费用", 6);
            decimal ExpenseYtd(Func<string, decimal> pick) => pick("管理费用") + pick("销售费用") + pick("财务费用");
            Ratio(7, "费用比率", ExpenseYtd(Ytd), Ytd("营业收入"), ExpenseYtd(Cur), Cur("营业收入"));

            rows.Add(FullWidthRow("(三) 应收应付：", columns.Count));
            Fill("应收款", 8);
            Fill("应付款", 9);

            rows.Add(FullWidthRow("(四) 资金状况：", columns.Count));
            Fill("资金收入", 10);
            Fill("资金支付", 11);
            Fill("资金收支", 12);

            rows.Add(FullWidthRow("(五) 税金状况：", columns.Count));
            Fill("应交税费", 13);
            Ratio(14, "综合税负率", Ytd("应交税费"), Ytd("营业收入"), Cur("应交税费"), Cur("营业收入"));

            return Sheet("财务概要信息", context, dto.PeriodText, columns, rows,
                notes: ["存量指标取期末余额，流量指标取发生额；比率行由本表金额现算。"]);
        }

        /* ---------- 公共构造 ---------- */

        /// <summary>报表的一行单元格：项目（含缩进/加粗）+ 行次 + 本年累计（+ 可选上年累计）+ 本期（+ 可选取数公式）。</summary>
        private static List<PrintCell> ReportCells(
            string label,
            int line,
            int indent,
            decimal yearToDate,
            decimal lastYear,
            decimal current,
            bool showLastYear,
            bool strong,
            string? formula = null)
        {
            // 合计行即使为 0 也要印出 0.00；明细行直接交 decimal，由渲染层按账页惯例把 0 留白。
            var cells = new List<PrintCell>
            {
                new PrintCell(label, Css: strong ? PdfCss.Strong : IndentOfClass(indent)),
                new PrintCell(line == 0 ? null : line.ToString(), Align: PdfAlign.Center),
            };
            if (strong)
            {
                cells.Add(new PrintCell(PdfText.AmountAlways(yearToDate), Css: PdfCss.Strong));
                if (showLastYear) cells.Add(new PrintCell(PdfText.AmountAlways(lastYear), Css: PdfCss.Strong));
                cells.Add(new PrintCell(PdfText.AmountAlways(current), Css: PdfCss.Strong));
            }
            else
            {
                cells.Add(new PrintCell(yearToDate));
                if (showLastYear) cells.Add(new PrintCell(lastYear));
                cells.Add(new PrintCell(current));
            }

            if (formula is not null) cells.Add(new PrintCell(formula));
            return cells;
        }

        /// <summary>段落/分组标题行：整行合并成一格，与小计标题一致的观感（页面上该行只占项目列）。</summary>
        private static PrintRow FullWidthRow(string text, int columnCount)
            => new(new List<PrintCell> { new(text, ColSpan: Math.Max(1, columnCount)) });

        /// <summary>利润表 / 现金流量表的公共列：项目 + 行次 + 本年累计（+ 可选上年累计）+ 本期（+ 可选取数公式）。</summary>
        private static List<PrintColumn> ReportColumns(string currentTitle, bool showLastYear, bool withFormula)
        {
            var columns = new List<PrintColumn>
            {
                new("项目"),
                new("行次", Width: "6%", Align: PdfAlign.Center),
                new("本年累计金额", Width: "18%", Align: PdfAlign.Right),
            };
            if (showLastYear) columns.Add(new PrintColumn("上年累计金额", Width: "18%", Align: PdfAlign.Right));
            columns.Add(new PrintColumn(currentTitle, Width: withFormula ? "14%" : "18%", Align: PdfAlign.Right));
            if (withFormula) columns.Add(new PrintColumn("取数公式", Width: "26%"));
            return columns;
        }

        private static PrintSheet Sheet(
            string title,
            PrintContext context,
            string? periodText,
            IReadOnlyList<PrintColumn> columns,
            IReadOnlyList<PrintRow> rows,
            string? subtitle = null,
            string? subject = null,
            IReadOnlyList<string>? notes = null,
            bool landscape = false)
        {
            var company = string.IsNullOrWhiteSpace(context.CompanyName) ? context.AccountSetName : context.CompanyName!;
            var head = new List<PrintMeta>
            {
                new($"编制单位：{company}"),
                new($"账套：{context.AccountSetName}", PdfAlign.Center),
            };
            if (!string.IsNullOrWhiteSpace(subtitle)) head.Add(new PrintMeta(subtitle!, PdfAlign.Center));
            if (!string.IsNullOrWhiteSpace(subject)) head.Add(new PrintMeta($"科目：{subject}", PdfAlign.Center));
            if (!string.IsNullOrWhiteSpace(periodText)) head.Add(new PrintMeta($"期间：{periodText}", PdfAlign.Right));

            var tail = new List<string> { "单位：元" };
            if (notes is { Count: > 0 }) tail.AddRange(notes);

            return new PrintSheet
            {
                Title = title,
                Meta = head,
                Columns = columns,
                Rows = rows,
                Notes = tail,
                Landscape = landscape,
                PrintedAt = DateTimeOffset.Now,
                EmptyText = "该期间暂无数据，请确认凭证为正常状态。",
            };
        }

        /// <summary>一行金额，按行次归集；月报与季报共用（本期即所选期间）。</summary>
        private sealed record LineAmount(decimal Current, decimal YearToDate, decimal LastYear, string? Formula = null);

        private static Dictionary<int, LineAmount> MapOf(IReadOnlyList<IncomeStatementLineDto>? lines)
            => (lines ?? [])
                .GroupBy(l => l.Line)
                .ToDictionary(g => g.Key, g => new LineAmount(
                    g.Sum(l => l.Current), g.Sum(l => l.YearToDate), g.Sum(l => l.LastYear)));

        private static Dictionary<int, LineAmount> MapOf(IReadOnlyList<CashFlowLineDto>? lines)
            => (lines ?? [])
                .GroupBy(l => l.Line)
                .ToDictionary(g => g.Key, g => new LineAmount(
                    g.Sum(l => l.Current), g.Sum(l => l.YearToDate), g.Sum(l => l.LastYear),
                    g.Select(l => l.Formula).FirstOrDefault(f => !string.IsNullOrWhiteSpace(f))));

        /// <summary>页头「科目」：只在指定了编码区间时输出，与账页打印同口径。</summary>
        private static string? SubjectOf(LedgerQueryOptions? options)
        {
            var from = options?.AccountFrom;
            var to = options?.AccountTo;
            if (string.IsNullOrEmpty(from) && string.IsNullOrEmpty(to)) return null;
            if (!string.IsNullOrEmpty(from) && from == to) return from;
            return $"{from} 至 {to}";
        }

        /// <summary>科目级次 → 缩进样式：一级不缩进，二级缩一档，三级及以上缩两档。</summary>
        private static string IndentOfLevel(int level) => level switch
        {
            <= 1 => string.Empty,
            2 => PdfCss.Indent1,
            _ => PdfCss.Indent2,
        };

        /// <summary>模板里的缩进层级（0/1/2）→ 样式类。</summary>
        private static string IndentOfClass(int indent) => indent switch
        {
            <= 0 => string.Empty,
            1 => PdfCss.Indent1,
            _ => PdfCss.Indent2,
        };

        /// <summary>百分比文本：后端已是百分数值（8.36 表示 8.36%），无对比基数时留白。</summary>
        private static string Percent(decimal? value)
            => value is { } percent ? Fixed(percent) + "%" : string.Empty;

        /// <summary>两个金额相除的百分比（页面同口径：分子或分母为 0 时留白）。</summary>
        private static string RatioPct(decimal numerator, decimal denominator)
            => numerator == 0m || denominator == 0m ? string.Empty : Fixed(numerator / denominator * 100m) + "%";

        private static string Fixed(decimal value)
            => Math.Round(value, 2).ToString("0.00", CultureInfo.InvariantCulture);

        /// <summary>「2026-07-01」→「202607」；非日期文本取数字前六位，保证文件名干净。</summary>
        private static string MonthOf(string? date)
        {
            var digits = new string((date ?? string.Empty).Where(char.IsDigit).ToArray());
            return digits.Length >= 6 ? digits[..6] : digits;
        }

        /// <summary>金额按分比较，规避累计误差（页面的试算平衡同口径）。</summary>
        private static bool SameMoney(decimal left, decimal right) => Math.Round(left, 2) == Math.Round(right, 2);

        /// <summary>数量单元格：0 留白，非 0 按数值输出（最多 4 位小数）。</summary>
        private static PrintCell QtyCell(decimal value) =>
            value == 0m ? PrintCell.Blank : new PrintCell(Math.Round(value, 4), Align: PdfAlign.Right);
    }
}
