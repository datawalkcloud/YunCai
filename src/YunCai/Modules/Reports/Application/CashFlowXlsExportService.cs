using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Reports.Domain;
using YunCai.Modules.Reports.Domain.CashFlow;

namespace YunCai.Modules.Reports.Application
{
    /// <summary>一行表体数据：IsSection 的段标题行不写行次与金额（显示空白）。</summary>
    public sealed record CashFlowXlsRow(string Label, int? Line, decimal? YearToDate, decimal? Current, bool IsSection = false, bool Strong = false);

    public sealed record CashFlowXlsModel(
        string CompanyName,
        string PeriodText,
        string TemplateTitle,
        string CurrentColumnTitle,
        IReadOnlyList<CashFlowXlsRow> MainRows,
        IReadOnlyList<CashFlowXlsRow> SupplementRows);

    /// <summary>
    /// 现金流量表导出服务：月报与季报统一产出主流代账软件样式的 .xls——
    /// 标题、表格编号、编制单位抬头合并居中，表体细边框，行次零值与金额零值显示空白、负数红字。
    /// </summary>
    public sealed class CashFlowXlsExportService
    {
        private readonly IAccountSetRepository _accountSetRepository;
        private readonly CashFlowService _cashFlowService;
        private readonly CashFlowFormulaService _cashFlowFormulaService;
        private readonly CashFlowSupplementService _cashFlowSupplementService;

        public CashFlowXlsExportService(
            IAccountSetRepository accountSetRepository,
            CashFlowService cashFlowService,
            CashFlowFormulaService cashFlowFormulaService,
            CashFlowSupplementService cashFlowSupplementService)
        {
            _accountSetRepository = accountSetRepository;
            _cashFlowService = cashFlowService;
            _cashFlowFormulaService = cashFlowFormulaService;
            _cashFlowSupplementService = cashFlowSupplementService;
        }

        /// <summary>按页面选择的口径导出，未指定口径时导出标准表。</summary>
        public async Task<(byte[] Content, string FileName)> ExportAsync(
            Guid accountSetId,
            bool quarter,
            int? year,
            int? month,
            int? quarterNo,
            string? method,
            CancellationToken cancellationToken = default)
        {
            var accountSet = await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken)
                             ?? throw new ReportException("指定的账套不存在。");
            var smallBusiness = accountSet.Standard == AccountingStandard.SmallBusiness;
            var nonProfit = accountSet.Standard is AccountingStandard.NonProfit or AccountingStandard.NonProfit2024;

            var company = string.IsNullOrWhiteSpace(accountSet.CompanyName)
                ? accountSet.Name ?? "账套"
                : accountSet.CompanyName;
            byte[] content;
            string period;
            if (quarter)
            {
                var dto = await _cashFlowService.GetQuarterAsync(accountSetId, year, quarterNo, cancellationToken);
                period = dto.PeriodText ?? "";
                content = CashFlowXlsBuilder.Build(BuildModel(dto.Lines, accountSet.Standard, "本季金额", supplement: null, company, period));
            }
            else
            {
                var dto = method switch
                {
                    "formula" => await _cashFlowFormulaService.GetPeriodAsync(accountSetId, year, month, cancellationToken),
                    "assist" => await _cashFlowService.GetAssistAsync(accountSetId, year, month, cancellationToken),
                    // 旧调用方只使用 formula/assist/省略：未知值明确拒绝，避免静默回退让用户误拿口径不一致的表。
                    not null when method != "" => throw new ReportException("导出口径 method 仅支持 formula（公式法）、assist（辅助核算法）或留空（按准则默认）。"),
                    _ => await _cashFlowService.GetPeriodAsync(accountSetId, year, month, cancellationToken),
                };
                period = dto.PeriodText ?? "";

                CashFlowSupplementDto? supplement = null;
                if (!smallBusiness && !nonProfit && string.IsNullOrWhiteSpace(method))
                {
                    supplement = await _cashFlowSupplementService.GetPeriodAsync(accountSetId, year, month, cancellationToken);
                }

                content = CashFlowXlsBuilder.Build(BuildModel(dto.Lines, accountSet.Standard, "本期金额", supplement, company, period));
            }

            var fileName = $"标准现金流量表_{Sanitize(period)}_{Sanitize(company)}_{DateTime.Now:yyyyMMdd}.xls";
            return (content, fileName);
        }

        private static CashFlowXlsModel BuildModel(
            IReadOnlyList<CashFlowLineDto>? lines,
            AccountingStandard standard,
            string currentColumnTitle,
            CashFlowSupplementDto? supplement,
            string company,
            string period)
        {
            var byLine = new Dictionary<int, CashFlowLineDto>();
            foreach (var l in lines ?? [])
            {
                if (l.Line > 0)
                {
                    byLine[l.Line] = l;
                }
            }

            var nonProfit = standard is AccountingStandard.NonProfit or AccountingStandard.NonProfit2024;
            var template = nonProfit
                ? CashFlowNonProfitTemplate
                : standard == AccountingStandard.SmallBusiness ? CashFlowSmallBusinessTemplate : CashFlowEnterpriseTemplate;
            var rows = new List<CashFlowXlsRow>();
            foreach (var (label, line, isSection) in template)
            {
                if (isSection)
                {
                    rows.Add(new CashFlowXlsRow(label, null, null, null, IsSection: true));
                    continue;
                }

                var hit = byLine.GetValueOrDefault(line);
                rows.Add(new CashFlowXlsRow(label, line, hit?.YearToDate, hit?.Current));
            }

            var supplementRows = new List<CashFlowXlsRow>();
            if (supplement is { Lines.Count: > 0 })
            {
                supplementRows.Add(new CashFlowXlsRow("补充资料（将净利润调节为经营活动现金流量）", null, null, null, IsSection: true));
                var lastGroup = 0;
                foreach (var line in supplement.Lines)
                {
                    var group = (int)line.Group;
                    if (group != lastGroup)
                    {
                        lastGroup = group;
                        supplementRows.Add(new CashFlowXlsRow(SupplementTitle(group), null, null, null, IsSection: true));
                    }

                    supplementRows.Add(new CashFlowXlsRow(
                        line.Name,
                        null,
                        line.YearToDate,
                        line.Current,
                        IsSection: false,
                        Strong: line.IsTotal));
                }
            }

            return new CashFlowXlsModel(
                company,
                period,
                nonProfit ? "会民非03表" : standard == AccountingStandard.SmallBusiness ? "会小企03表" : "会企03表",
                currentColumnTitle,
                rows,
                supplementRows);
        }

        private static string SupplementTitle(int group) => group switch
        {
            1 => "1.将净利润调节为经营活动现金流量：",
            2 => "2.不涉及现金收支的重大投资和筹资活动",
            _ => "3.现金及现金等价物净变动情况",
        };

        /// <summary>会企03表主表模板：3 个活动小标题 + 35 个标准行次。</summary>
        private static readonly (string Label, int Line, bool IsSection)[] CashFlowEnterpriseTemplate =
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

        /// <summary>会小企03表模板：3 个活动小标题 + 22 个标准行次。</summary>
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

        /// <summary>会民非03表模板：3 个活动 + 各流入/流出小计与净额 + 汇率影响与净增加额。</summary>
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

        private static string Sanitize(string name)
        {
            foreach (var invalid in Path.GetInvalidFileNameChars())
            {
                name = name.Replace(invalid, '_');
            }

            return name;
        }
    }
}
