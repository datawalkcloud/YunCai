using YunCai.Modules.Ledgers.Application;
using YunCai.Modules.Assist.Domain;
using YunCai.Modules.AccountSets.Api;
using YunCai.Modules.Ledgers.Infrastructure;
using YunCai.SharedKernel.Infrastructure.Pdf;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace YunCai.Modules.Ledgers.Api
{
    /// <summary>
    /// 账簿接口。以账套为边界，从已过账凭证分录派生各类账页；每张账页一个只读 GET。
    /// 日期区间会归一到所在自然月，起止均省略时取全部凭证的日期边界。
    /// </summary>
    [ApiController]
    [Route("accountsets/{accountSetId:guid}/[controller]")]
    [Authorize]
    public class LedgersController : ControllerBase
    {
        private readonly SubsidiaryLedgerService _subsidiaryLedgerService;
        private readonly GeneralLedgerService _generalLedgerService;
        private readonly VoucherJournalService _voucherJournalService;
        private readonly VoucherSummaryService _voucherSummaryService;
        private readonly AssistLedgerService _assistLedgerService;
        private readonly MultiColumnLedgerService _multiColumnLedgerService;
        private readonly AgeingAnalysisService _ageingAnalysisService;

        public LedgersController(
            SubsidiaryLedgerService subsidiaryLedgerService,
            GeneralLedgerService generalLedgerService,
            VoucherJournalService voucherJournalService,
            VoucherSummaryService voucherSummaryService,
            AssistLedgerService assistLedgerService,
            MultiColumnLedgerService multiColumnLedgerService,
            AgeingAnalysisService ageingAnalysisService)
        {
            _subsidiaryLedgerService = subsidiaryLedgerService;
            _generalLedgerService = generalLedgerService;
            _voucherJournalService = voucherJournalService;
            _voucherSummaryService = voucherSummaryService;
            _assistLedgerService = assistLedgerService;
            _multiColumnLedgerService = multiColumnLedgerService;
            _ageingAnalysisService = ageingAnalysisService;
        }

        /// <summary>
        /// 明细账。按科目分段列示逐笔发生额与滚动余额，每月末插「本月合计」、末尾插「本年累计」。
        /// 非明细科目自动带出其全部下级科目的流水；摘要关键字只影响列示行，不改变余额。
        /// </summary>
        [HttpGet("subsidiary")]
        public async Task<ActionResult<SubsidiaryLedgerDto>> GetSubsidiaryLedger(
            Guid accountSetId,
            [FromQuery] DateOnly? startDate,
            [FromQuery] DateOnly? endDate,
            [FromQuery] string? accountFrom,
            [FromQuery] string? accountTo,
            [FromQuery] int? maxLevel,
            [FromQuery] int? minLevel,
            [FromQuery] string? summaryKeyword,
            [FromQuery] LedgerSortBy? sortBy,
            [FromQuery] bool? showAssist,
            [FromQuery] bool? showCounterAccount,
            [FromQuery] bool? showOnlyLeaf,
            [FromQuery] bool? hideZeroBalance,
            [FromQuery] bool? hideNoActivity,
            [FromQuery] bool? hideTotalsNoActivity,
            [FromQuery] bool? includeIdleAccounts,
            [FromQuery] bool? showQtyAmount,
            [FromQuery] Guid? currencyId,
            CancellationToken cancellationToken)
        {
            var options = new LedgerQueryOptions
            {
                StartDate = startDate,
                EndDate = endDate,
                AccountFrom = accountFrom,
                AccountTo = accountTo,
                MaxLevel = maxLevel,
                MinLevel = minLevel,
                SummaryKeyword = summaryKeyword,
                SortBy = sortBy ?? LedgerSortBy.VoucherNumber,
                ShowAssist = showAssist ?? false,
                ShowCounterAccount = showCounterAccount ?? true,
                ShowOnlyLeaf = showOnlyLeaf ?? true,
                HideZeroBalance = hideZeroBalance ?? false,
                HideNoActivity = hideNoActivity ?? false,
                HideTotalsNoActivity = hideTotalsNoActivity ?? false,
                IncludeIdleAccounts = includeIdleAccounts ?? false,
                ShowQtyAmount = showQtyAmount ?? false,
                CurrencyId = currencyId,
            };

            try
            {
                return Ok(await _subsidiaryLedgerService.GetAsync(accountSetId, options, cancellationToken));
            }
            catch (LedgerException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>
        /// 总账。按科目分段、每个自然月一行列示期初、本月借贷、期末与余额方向；
        /// 上级科目的发生额与余额恒为其下级之和，无发生额的月份也占一行以保持余额连续。
        /// </summary>
        [HttpGet("general")]
        public async Task<ActionResult<GeneralLedgerDto>> GetGeneralLedger(
            Guid accountSetId,
            [FromQuery] DateOnly? startDate,
            [FromQuery] DateOnly? endDate,
            [FromQuery] string? accountFrom,
            [FromQuery] string? accountTo,
            [FromQuery] int? minLevel,
            [FromQuery] int? maxLevel,
            [FromQuery] bool? showAssist,
            [FromQuery] bool? showOnlyLeaf,
            [FromQuery] bool? hideZeroBalance,
            [FromQuery] bool? hideNoActivity,
            [FromQuery] bool? hideTotalsNoActivity,
            [FromQuery] bool? includeIdleAccounts,
            CancellationToken cancellationToken)
        {
            var options = new LedgerQueryOptions
            {
                StartDate = startDate,
                EndDate = endDate,
                AccountFrom = accountFrom,
                AccountTo = accountTo,
                MinLevel = minLevel,
                MaxLevel = maxLevel,
                ShowAssist = showAssist ?? false,
                // 总账按科目层级汇总，默认展示全部级次（含上级科目），。
                ShowOnlyLeaf = showOnlyLeaf ?? false,
                HideZeroBalance = hideZeroBalance ?? false,
                HideNoActivity = hideNoActivity ?? false,
                HideTotalsNoActivity = hideTotalsNoActivity ?? false,
                IncludeIdleAccounts = includeIdleAccounts ?? false,
            };

            try
            {
                return Ok(await _generalLedgerService.GetAsync(accountSetId, options, cancellationToken));
            }
            catch (LedgerException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>
        /// 序时账。按查询排序方式逐笔流水列示已过账分录，带科目编码名称、制单人、审核人与附件张数；
        /// 摘要关键字命中任一分录时整张凭证列示。
        /// </summary>
        [HttpGet("journal")]
        public async Task<ActionResult<VoucherJournalDto>> GetJournal(
            Guid accountSetId,
            [FromQuery] DateOnly? startDate,
            [FromQuery] DateOnly? endDate,
            [FromQuery] string? accountFrom,
            [FromQuery] string? accountTo,
            [FromQuery] string? summaryKeyword,
            [FromQuery] LedgerSortBy? sortBy,
            [FromQuery] bool? showOnlyLeaf,
            CancellationToken cancellationToken)
        {
            var options = new LedgerQueryOptions
            {
                StartDate = startDate,
                EndDate = endDate,
                AccountFrom = accountFrom,
                AccountTo = accountTo,
                SummaryKeyword = summaryKeyword,
                SortBy = sortBy ?? LedgerSortBy.VoucherNumber,
                // 序时账默认列全部分录：分录记在非明细科目上时也要出现（与主流代账软件一致），需要收窄再由开关显式打开。
                ShowOnlyLeaf = showOnlyLeaf ?? false,
            };

            try
            {
                return Ok(await _voucherJournalService.GetAsync(accountSetId, options, cancellationToken));
            }
            catch (LedgerException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>
        /// 凭证汇总表。按科目列示区间内借贷发生额合计，表头统计涉及凭证张数与附件张数（均按凭证去重）。
        /// </summary>
        [HttpGet("voucher-summary")]
        public async Task<ActionResult<VoucherSummaryDto>> GetVoucherSummary(
            Guid accountSetId,
            [FromQuery] DateOnly? startDate,
            [FromQuery] DateOnly? endDate,
            [FromQuery] string? accountFrom,
            [FromQuery] string? accountTo,
            [FromQuery] string? summaryKeyword,
            [FromQuery] bool? showOnlyLeaf,
            CancellationToken cancellationToken)
        {
            var options = new LedgerQueryOptions
            {
                StartDate = startDate,
                EndDate = endDate,
                AccountFrom = accountFrom,
                AccountTo = accountTo,
                SummaryKeyword = summaryKeyword,
                ShowOnlyLeaf = showOnlyLeaf ?? true,
            };

            try
            {
                return Ok(await _voucherSummaryService.GetAsync(accountSetId, options, cancellationToken));
            }
            catch (LedgerException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>
        /// 核算项目余额表。按辅助核算类别列示各档案在科目下的期初、本期发生额与期末余额；
        /// 一条分录在同一类别下挂多个档案时各档案分别计全额。
        /// </summary>
        [HttpGet("assist-balance")]
        public async Task<ActionResult<AssistBalanceDto>> GetAssistBalance(
            Guid accountSetId,
            [FromQuery] string? assistType,
            [FromQuery] DateOnly? startDate,
            [FromQuery] DateOnly? endDate,
            [FromQuery] string? accountFrom,
            [FromQuery] string? accountTo,
            [FromQuery] Guid? assistItemId,
            [FromQuery] bool? hideZeroBalance,
            [FromQuery] bool? hideNoActivity,
            [FromQuery] bool? includeIdleAccounts,
            [FromQuery] bool? showQtyAmount,
            [FromQuery] bool? showAccount,
            [FromQuery] bool? showAccountHorizontal,
            [FromQuery] bool? showYearToDate,
            CancellationToken cancellationToken)
        {
            try
            {
                var type = LedgerPageQuery.ParseAssistType(assistType) ?? throw new LedgerException("请先选择辅助核算类别。");
                var options = AssistOptions(type, startDate, endDate, accountFrom, accountTo, assistItemId,
                    hideZeroBalance, hideNoActivity, includeIdleAccounts, showQtyAmount) with
                {
                    ShowAccount = showAccount ?? false,
                    ShowAccountHorizontal = showAccountHorizontal ?? false,
                    ShowYearToDate = showYearToDate ?? false,
                };
                return Ok(await _assistLedgerService.GetBalanceAsync(accountSetId, options, cancellationToken));
            }
            catch (LedgerException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>
        /// 核算项目明细账。按「科目 × 档案」分段列示逐笔发生额与滚动余额，行结构与明细账一致。
        /// </summary>
        [HttpGet("assist-subsidiary")]
        public async Task<ActionResult<AssistSubsidiaryDto>> GetAssistSubsidiary(
            Guid accountSetId,
            [FromQuery] string? assistType,
            [FromQuery] DateOnly? startDate,
            [FromQuery] DateOnly? endDate,
            [FromQuery] string? accountFrom,
            [FromQuery] string? accountTo,
            [FromQuery] Guid? assistItemId,
            [FromQuery] string? summaryKeyword,
            [FromQuery] bool? showCounterAccount,
            [FromQuery] bool? hideZeroBalance,
            [FromQuery] bool? hideNoActivity,
            [FromQuery] bool? showQtyAmount,
            CancellationToken cancellationToken)
        {
            try
            {
                var type = LedgerPageQuery.ParseAssistType(assistType) ?? throw new LedgerException("请先选择辅助核算类别。");
                var options = AssistOptions(type, startDate, endDate, accountFrom, accountTo, assistItemId,
                    hideZeroBalance, hideNoActivity, includeIdleAccounts: null, showQtyAmount: showQtyAmount) with
                {
                    SummaryKeyword = summaryKeyword,
                    ShowCounterAccount = showCounterAccount ?? true,
                };
                return Ok(await _assistLedgerService.GetSubsidiaryAsync(accountSetId, options, cancellationToken));
            }
            catch (LedgerException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>
        /// 核算项目组合表。一行一个「主档案 × 次档案」组合，列期初余额 / 本期发生额 / 期末余额的借贷两栏；
        /// <c>showAccount</c> 把行再按科目拆一层，<c>showPrimaryTotal</c> 在每个主档案后追加合计行。
        /// </summary>
        [HttpGet("assist-combine")]
        public async Task<ActionResult<AssistCombineDto>> GetAssistCombine(
            Guid accountSetId,
            [FromQuery] string? assistType,
            [FromQuery] string? secondaryAssistType,
            [FromQuery] DateOnly? startDate,
            [FromQuery] DateOnly? endDate,
            [FromQuery] string? accountFrom,
            [FromQuery] string? accountTo,
            [FromQuery] bool? showAccount,
            [FromQuery] bool? showPrimaryTotal,
            [FromQuery] bool? showQtyAmount,
            CancellationToken cancellationToken)
        {
            try
            {
                // 主 / 次类别都按字符串接收再解析：自定义类别编号（8+）不是 AssistType 的具名成员，
                // 直接绑定枚举会被模型校验拦成「One or more validation errors」，与余额表 / 明细账同口径。
                var primary = LedgerPageQuery.ParseAssistType(assistType) ?? throw new LedgerException("请先选择主辅助类别。");
                var secondary = LedgerPageQuery.ParseAssistType(secondaryAssistType) ?? throw new LedgerException("请先选择次辅助类别。");
                var options = new LedgerQueryOptions
                {
                    StartDate = startDate,
                    EndDate = endDate,
                    AccountFrom = accountFrom,
                    AccountTo = accountTo,
                    AssistType = primary,
                    SecondaryAssistType = secondary,
                    ShowAccount = showAccount ?? false,
                    ShowPrimaryTotal = showPrimaryTotal ?? false,
                    ShowQtyAmount = showQtyAmount ?? false,
                };

                return Ok(await _assistLedgerService.GetCombineAsync(accountSetId, options, cancellationToken));
            }
            catch (LedgerException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>
        /// 凭证辅助余额。某科目在一个辅助档案组合（<c>comboKey</c> 为正规化组合串）下、
        /// 截至 <c>endDate</c> 所在自然月末的累计净额（借 - 贷，本位币），含组合完全匹配的启用期初行。
        /// 组合串为空或非法、科目缺失回 400；科目不属于该账套回 404。
        /// </summary>
        [HttpGet("voucher-assist-balance")]
        [RequirePermission("vouchers.view", "vouchers.edit")]
        public async Task<ActionResult<VoucherAssistBalanceDto>> GetVoucherAssistBalance(
            Guid accountSetId,
            Guid accountId,
            DateOnly? endDate,
            [FromQuery] string? comboKey,
            CancellationToken cancellationToken)
        {
            try
            {
                var balance = await _assistLedgerService.GetVoucherAssistBalanceAsync(
                    accountSetId, accountId, endDate, comboKey, cancellationToken);
                return balance is null ? NotFound(new { message = "科目不存在或不属于该账套。" }) : Ok(balance);
            }
            catch (LedgerException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>
        /// 多栏账。选定一个科目（如管理费用），把其下级科目展开成栏逐笔登记；
        /// 主科目本身为明细科目时退化为单栏；未指定科目时取本年有发生额的第一个费用类上级科目。
        /// </summary>
        [HttpGet("multi-column")]
        public async Task<ActionResult<MultiColumnDto>> GetMultiColumn(
            Guid accountSetId,
            [FromQuery] Guid? accountId,
            [FromQuery] DateOnly? startDate,
            [FromQuery] DateOnly? endDate,
            [FromQuery] string? summaryKeyword,
            CancellationToken cancellationToken)
        {
            var options = new LedgerQueryOptions
            {
                StartDate = startDate,
                EndDate = endDate,
                SingleAccountId = accountId,
                SummaryKeyword = summaryKeyword,
            };

            try
            {
                return Ok(await _multiColumnLedgerService.GetAsync(accountSetId, options, cancellationToken));
            }
            catch (LedgerException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>
        /// 账龄分析表。按「科目 × 档案」的期末未核销余额，从最晚分录向前倒序消耗后归入账龄档；
        /// 档位上限天数由 <c>ageingDays</c>（逗号分隔）指定，省略即默认档。
        /// 一期未做单据核销，返回的 note 需在页脚原样提示。
        /// </summary>
        [HttpGet("ageing")]
        public async Task<ActionResult<AgeingAnalysisDto>> GetAgeing(
            Guid accountSetId,
            AssistType assistType,
            [FromQuery] DateOnly? startDate,
            [FromQuery] DateOnly? endDate,
            [FromQuery] string? accountFrom,
            [FromQuery] string? accountTo,
            [FromQuery] Guid? assistItemId,
            [FromQuery] string? ageingDays,
            CancellationToken cancellationToken)
        {
            try
            {
                // 档位天数在 try 内解析：串不合法属于用户输入问题，要按 400 透出中文，不能冒成 500
                var options = new LedgerQueryOptions
                {
                    StartDate = startDate,
                    EndDate = endDate,
                    AccountFrom = accountFrom,
                    AccountTo = accountTo,
                    AssistType = assistType,
                    AssistItemId = assistItemId,
                    AgeingDays = LedgerPageQuery.ParseAgeingDays(ageingDays),
                };

                return Ok(await _ageingAnalysisService.GetAsync(accountSetId, options, cancellationToken));
            }
            catch (LedgerException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>
        /// 导出账页为 .xlsx。<c>kind</c> 即上述账页的路径段（subsidiary / general / journal / voucher-summary /
        /// assist-balance / assist-subsidiary / assist-combine / multi-column / ageing），
        /// 查询条件与对应 GET 接口同名，取各页的并集，未用到的条件对该页无影响。
        /// </summary>
        [HttpGet("{kind}/export")]
        public async Task<IActionResult> Export(
            Guid accountSetId,
            string kind,
            [FromQuery] LedgerPageQuery? query,
            CancellationToken cancellationToken)
        {
            if (!LedgerExportKindText.TryParse(kind, out var exportKind))
            {
                return BadRequest(new { message = "不支持导出的账页类型。" });
            }

            try
            {
                var options = (query ?? new LedgerPageQuery()).ToOptions();
                var page = await LoadAsync(exportKind, accountSetId, options, cancellationToken);
                var sheet = LedgerExportProjector.Project(exportKind, page, options);
                return File(LedgerExportBuilder.Build(sheet), LedgerExportBuilder.ContentType, LedgerExportBuilder.BuildFileName(sheet));
            }
            catch (LedgerException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>
        /// 打印账页为 PDF（服务端用 PaperSharp 渲染，A4 版式、跨页续表、页脚页码与打印时间）。
        /// <c>kind</c> 与查询条件同 <see cref="Export"/>；未提供打印版式的账页返回 400。
        /// </summary>
        [HttpGet("{kind}/pdf")]
        public async Task<IActionResult> Pdf(
            Guid accountSetId,
            string kind,
            [FromQuery] LedgerPageQuery? query,
            CancellationToken cancellationToken)
        {
            if (!LedgerExportKindText.TryParse(kind, out var exportKind))
            {
                return BadRequest(new { message = "不支持打印的账页类型。" });
            }

            try
            {
                var options = (query ?? new LedgerPageQuery()).ToOptions();
                var page = await LoadAsync(exportKind, accountSetId, options, cancellationToken);

                // 总账页面另有「本年累计」行，取数是按年窗口另查一次，打印沿用同一口径。
                LedgerPdfProjector.GeneralYearTotals? yearTotals = null;
                if (exportKind == LedgerExportKind.General && page is GeneralLedgerDto general)
                {
                    yearTotals = await YearTotalsAsync(accountSetId, general.Meta, options, cancellationToken);
                }

                var sheet = LedgerPdfProjector.Project(exportKind, page, options, yearTotals);
                var meta = LedgerPdfProjector.MetaOf(page);
                var bytes = PrintSheetPdfBuilder.Build(sheet);
                return File(bytes, PrintSheetPdfBuilder.ContentType, PrintSheetPdfBuilder.BuildFileName(sheet.Title, meta.AccountSetName, PeriodSuffixOf(meta)));
            }
            catch (LedgerException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>按账页种类取数，导出与打印共用。</summary>
        private async Task<object> LoadAsync(
            LedgerExportKind kind, Guid accountSetId, LedgerQueryOptions options, CancellationToken cancellationToken) => kind switch
        {
            LedgerExportKind.Subsidiary => await _subsidiaryLedgerService.GetAsync(accountSetId, options, cancellationToken),
            LedgerExportKind.General => await _generalLedgerService.GetAsync(accountSetId, options, cancellationToken),
            LedgerExportKind.Journal => await _voucherJournalService.GetAsync(accountSetId, options, cancellationToken),
            LedgerExportKind.VoucherSummary => await _voucherSummaryService.GetAsync(accountSetId, options, cancellationToken),
            LedgerExportKind.AssistBalance => await _assistLedgerService.GetBalanceAsync(accountSetId, options, cancellationToken),
            LedgerExportKind.AssistSubsidiary => await _assistLedgerService.GetSubsidiaryAsync(accountSetId, options, cancellationToken),
            LedgerExportKind.AssistCombine => await _assistLedgerService.GetCombineAsync(accountSetId, options, cancellationToken),
            LedgerExportKind.MultiColumn => await _multiColumnLedgerService.GetAsync(accountSetId, options, cancellationToken),
            _ => await _ageingAnalysisService.GetAsync(accountSetId, options, cancellationToken),
        };

        /// <summary>总账「本年累计」：按截止期所在年的 1 月 1 日至截止期再取一次发生额。</summary>
        private async Task<LedgerPdfProjector.GeneralYearTotals> YearTotalsAsync(
            Guid accountSetId, LedgerMetaDto meta, LedgerQueryOptions options, CancellationToken cancellationToken)
        {
            if (!DateOnly.TryParse(meta.EndDate, out var end))
            {
                return new LedgerPdfProjector.GeneralYearTotals(new Dictionary<string, (decimal, decimal)>());
            }

            var yearOptions = options with { StartDate = new DateOnly(end.Year, 1, 1), EndDate = end };
            var year = await _generalLedgerService.GetAsync(accountSetId, yearOptions, cancellationToken);
            return new LedgerPdfProjector.GeneralYearTotals(
                year.Accounts.ToDictionary(a => a.Code, a => (a.TotalDebit, a.TotalCredit)));
        }

        /// <summary>文件名里的期间后缀，如 202601-202603。</summary>
        private static string PeriodSuffixOf(LedgerMetaDto meta)
        {
            var start = meta.StartDate?.Replace("-", "");
            var end = meta.EndDate?.Replace("-", "");
            return start is { Length: >= 6 } && end is { Length: >= 6 }
                ? $"{start[..6]}-{end[..6]}"
                : string.Empty;
        }

        private static LedgerQueryOptions AssistOptions(
            AssistType assistType,
            DateOnly? startDate,
            DateOnly? endDate,
            string? accountFrom,
            string? accountTo,
            Guid? assistItemId,
            bool? hideZeroBalance,
            bool? hideNoActivity,
            bool? includeIdleAccounts,
            bool? showQtyAmount) => new()
        {
            StartDate = startDate,
            EndDate = endDate,
            AccountFrom = accountFrom,
            AccountTo = accountTo,
            AssistType = assistType,
            AssistItemId = assistItemId,
            HideZeroBalance = hideZeroBalance ?? false,
            HideNoActivity = hideNoActivity ?? false,
            IncludeIdleAccounts = includeIdleAccounts ?? false,
            ShowQtyAmount = showQtyAmount ?? false,
        };
    }
}
