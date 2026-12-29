using YunCai.TaxGateway.Contracts;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using YunCai.Modules.AccountSets.Api;
using YunCai.Modules.AccountSets.Application;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Tax.Application;
using YunCai.Modules.Tax.Domain;
using YunCai.Modules.Tax.Infrastructure;
using YunCai.SharedKernel.Infrastructure.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;

namespace YunCai.Modules.Tax.Api
{
    /// <summary>
    /// 智能报税的服务端税局通道：登录、短信验证、税费种 / 申报记录 / 一键取票取数。
    /// 税局口令只从账套里解密后交给服务器上的浏览器，不再下发到前端，也不依赖本机助手。
    /// </summary>
    [ApiController]
    [Route("[controller]")]
    [Authorize]
    public class TaxPortalController : ControllerBase
    {
        private readonly IAccountSetRepository _accountSets;
        private readonly ITaxCredentialProtector _credentials;
        private readonly TaxPortalService _portal;
        private readonly IitReportService _iitReport;
        private readonly TaxTaskStore _tasks;
        private readonly TaxIitFetchJobRunner _iitJobs;
        private readonly TaxInvoiceSyncJobRunner _invoiceJobs;
        private readonly IWebHostEnvironment _environment;

        /// <summary>插件回传的浏览器查询耗时上限（5 分钟），超出即视为伪造或误报。</summary>
        private const int BrowserQueryMaxElapsedMs = 300_000;

        /// <summary>浏览器插件企业只读查询的操作标识 → 任务中心固定标题；键必须逐字匹配。</summary>
        private static readonly Dictionary<string, string> BrowserQueryTitles = new(StringComparer.Ordinal)
        {
            ["todos"] = "浏览器同步申报待办",
            ["financialReports"] = "浏览器查询财务报表申报信息",
            ["declarations"] = "浏览器查询申报记录",
            ["payments"] = "浏览器查询缴款记录",
            ["certificates"] = "浏览器查询完税证明",
            ["taxKinds"] = "浏览器同步税费种认定",
            ["invoices"] = "浏览器获取发票",
            ["corrections"] = "浏览器同步更正与作废清单",
            ["certificateDocuments"] = "浏览器查询文书式完税证明明细",
            ["certificateVouchers"] = "浏览器查询可开具凭证",
        };

        /// <summary>完税证明「正式开具」授权票据的专用 Data Protection purpose，与其它用途隔离，避免票据跨场景复用。</summary>
        private const string CertificateIssueGrantPurpose = "YunCai.TaxGateway.CertificateIssueGrant.v1";

        /// <summary>授权票据有效期：2 分钟；到期后 ITimeLimitedDataProtector 解不开，等同于失效。</summary>
        private static readonly TimeSpan CertificateIssueGrantLifetime = TimeSpan.FromMinutes(2);

        /// <summary>正式开具落任务中心的固定标题；与「浏览器查询完税证明」区分，绝不带票证号。</summary>
        private const string CertificateIssueTitle = "浏览器开具完税证明";

        /// <summary>开具回执为失败时，任务中心固定给出的解决建议。</summary>
        private const string CertificateIssueFailureSuggestion = "请先核对税局开具记录，确认后再办理";

        /// <summary>税局开具凭证号：只接受纯数字，长度 6~35。</summary>
        private const int VoucherNoMinLength = 6;
        private const int VoucherNoMaxLength = 35;

        public TaxPortalController(
            IAccountSetRepository accountSets,
            ITaxCredentialProtector credentials,
            TaxPortalService portal,
            IitReportService iitReport,
            TaxTaskStore tasks,
            TaxIitFetchJobRunner iitJobs,
            TaxInvoiceSyncJobRunner invoiceJobs,
            IWebHostEnvironment environment)
        {
            _accountSets = accountSets;
            _credentials = credentials;
            _portal = portal;
            _iitReport = iitReport;
            _tasks = tasks;
            _iitJobs = iitJobs;
            _invoiceJobs = invoiceJobs;
            _environment = environment;
        }

        /// <summary>
        /// 摸底用的诊断端点只在开发环境开放：它们会把税局页面结构与原始报文回传调用方，线上不应可调。
        /// </summary>
        private bool DiagnosticDisabled => !_environment.IsDevelopment();

        /// <summary>用账套里保存的税局资料发起服务端登录；返回会话后前端轮询状态。</summary>
        [HttpPost("{accountSetId:guid}/login")]
        [RequirePermission("tax.login")]
        public async Task<ActionResult<TaxPortalLoginStatusDto>> Login(Guid accountSetId, CancellationToken cancellationToken)
        {
            var accountSet = await _accountSets.GetByIdAsync(accountSetId, cancellationToken);
            if (accountSet is null)
            {
                return NotFound();
            }

            if (string.IsNullOrWhiteSpace(accountSet.TaxpayerNumber)
                || string.IsNullOrWhiteSpace(accountSet.TaxRegion)
                || string.IsNullOrWhiteSpace(accountSet.TaxLoginAccount))
            {
                return BadRequest(new { message = "请先补全统一社会信用代码、报税地区与税局实名账号。" });
            }

            if (!TaxPortalRegions.IsSupportedRegion(accountSet.TaxRegion))
            {
                return BadRequest(new { message = "当前账套保存的报税地区无法识别，请在「税局登录」弹窗里重新选择报税地区并保存。" });
            }

            var password = _credentials.Decrypt(accountSet.TaxLoginPasswordCipher);
            if (string.IsNullOrEmpty(password))
            {
                return BadRequest(new { message = "当前账套尚未保存可用的税局密码，请重新填写一次密码。" });
            }

            var credentials = new TaxPortalCredentials(
                accountSet.CompanyName,
                accountSet.TaxpayerNumber.Trim(),
                accountSet.TaxRegion.Trim(),
                string.IsNullOrWhiteSpace(accountSet.TaxLoginType) ? "企业业务登录" : accountSet.TaxLoginType,
                string.IsNullOrWhiteSpace(accountSet.TaxIdentityType) ? "办税员" : accountSet.TaxIdentityType,
                accountSet.TaxLoginAccount.Trim(),
                password);

            return Ok(await _portal.StartLogin(CurrentKey(accountSetId), credentials, cancellationToken));
        }

        /// <summary>
        /// 进入税局页面时确认登录态：能用就返回 success，用不了返回 failed 让网页弹窗重新登录。
        /// 判据与取数一致（内存里正在登录中也算未登录）；内存里没有会话时会先用保存的登录态恢复，
        /// 可能要拉起浏览器，耗时比 status 长。
        /// </summary>
        [HttpPost("{accountSetId:guid}/login/resume")]
        public async Task<ActionResult<TaxPortalLoginStatusDto>> Resume(Guid accountSetId, CancellationToken cancellationToken)
        {
            return Ok(await _portal.ResumeAsync(CurrentKey(accountSetId), cancellationToken));
        }

        /// <summary>查询登录进展：等短信、成功或失败。</summary>
        [HttpGet("{accountSetId:guid}/login/status")]
        public async Task<ActionResult<TaxPortalLoginStatusDto>> Status(Guid accountSetId, CancellationToken cancellationToken)
        {
            return Ok(await _portal.GetStatus(CurrentKey(accountSetId), cancellationToken));
        }

        /// <summary>提交税局短信验证码。</summary>
        [HttpPost("{accountSetId:guid}/login/verify")]
        public async Task<ActionResult<TaxPortalLoginStatusDto>> Verify(
            Guid accountSetId,
            [FromBody] TaxPortalVerifyRequest request,
            CancellationToken cancellationToken)
        {
            var result = await _portal.VerifyAsync(CurrentKey(accountSetId), request?.Code ?? string.Empty, cancellationToken);
            return Ok(result);
        }

        /// <summary>提交网页上完成的文字点选验证码。</summary>
        [HttpPost("{accountSetId:guid}/login/captcha")]
        public async Task<ActionResult<TaxPortalLoginStatusDto>> Captcha(
            Guid accountSetId,
            [FromBody] TaxPortalCaptchaRequest request,
            CancellationToken cancellationToken)
        {
            return Ok(await _portal.SubmitCaptcha(CurrentKey(accountSetId), request?.Clicks, cancellationToken));
        }

        /// <summary>退出税局登录，丢弃服务器上的登录态。</summary>
        [HttpPost("{accountSetId:guid}/logout")]
        public async Task<IActionResult> Logout(Guid accountSetId)
        {
            await _portal.LogoutAsync(CurrentKey(accountSetId));
            return NoContent();
        }

        /// <summary>
        /// 把服务器上的税局登录态换成一次性票据，交给本机助手注入自己的浏览器。
        /// 助手打开企业电子税务局时就已经是登录状态；票据 2 分钟内只能兑换一次。
        /// </summary>
        [HttpPost("{accountSetId:guid}/browser-session-ticket")]
        public async Task<ActionResult<TaxPortalBrowserTicketDto>> CreateBrowserSessionTicket(
            Guid accountSetId,
            CancellationToken cancellationToken)
        {
            var accountSet = await _accountSets.GetByIdAsync(accountSetId, cancellationToken);
            if (accountSet is null)
            {
                return NotFound();
            }

            if (!TaxPortalRegions.IsSupportedRegion(accountSet.TaxRegion))
            {
                return BadRequest(new { message = "当前账套的报税地区无法识别，请先在「税局登录」弹窗里重新选择并保存。" });
            }

            var url = TaxPortalRegions.ResolveEtaxHomeUrl(accountSet.TaxRegion);
            var ticket = await _portal.CreateBrowserSessionTicket(CurrentKey(accountSetId), url, cancellationToken);
            if (ticket is null)
            {
                return Conflict(new { message = "税局登录状态已失效，请先重新登录电子税务局。" });
            }

            return Ok(ticket);
        }

        /// <summary>
        /// 临时诊断：按菜单文字逐步点击，返回页面结构与本轮抓到的 JSON 摘要。
        /// 仅用于摸清税局各业务的菜单路径，摸底完成后删除。
        /// </summary>
        [HttpPost("{accountSetId:guid}/debug/explore")]
        public async Task<ActionResult<object>> Explore(
            Guid accountSetId,
            [FromBody] ExploreRequest request,
            CancellationToken cancellationToken)
        {
            if (DiagnosticDisabled)
            {
                return NotFound();
            }

            return Ok(await _portal.ExploreAsync(
                CurrentKey(accountSetId, request?.Kind ?? TaxPortalKind.Enterprise), request, cancellationToken));
        }

        /// <summary>
        /// 临时诊断：打开全量发票查询，按给定日期查询并返回抓到的 JSON 摘要。
        /// 摸清查询接口后删除。
        /// </summary>
        [HttpPost("{accountSetId:guid}/debug/invoice-query")]
        public async Task<ActionResult<object>> DebugInvoiceQuery(
            Guid accountSetId,
            [FromBody] InvoiceQueryProbeRequest request,
            CancellationToken cancellationToken)
        {
            if (DiagnosticDisabled)
            {
                return NotFound();
            }

            var start = request?.StartDate is { } s ? DateOnly.FromDateTime(s) : DateOnly.FromDateTime(DateTime.Today.AddMonths(-1));
            var end = request?.EndDate is { } e ? DateOnly.FromDateTime(e) : DateOnly.FromDateTime(DateTime.Today);

            return Ok(await _portal.DebugInvoiceQueryAsync(
                CurrentKey(accountSetId),
                start,
                end,
                cancellationToken,
                request?.ResetFilters ?? false));
        }

        /// <summary>
        /// 临时诊断：在已登录的自然人电子税务局页面里摸清它的加解密落在哪一层，
        /// 并抓一份「页面自己解密后的明文报文」，用来判断个税能不能改直连。摸底完成后删除。
        /// </summary>
        [HttpPost("{accountSetId:guid}/debug/iit-plain")]
        public async Task<ActionResult<object>> DebugIitPlain(
            Guid accountSetId,
            [FromBody] IitPlainProbeRequest? request,
            CancellationToken cancellationToken)
        {
            if (DiagnosticDisabled)
            {
                return NotFound();
            }

            var accountSet = await _accountSets.GetByIdAsync(accountSetId, cancellationToken);
            if (accountSet is null)
            {
                return NotFound();
            }

            return Ok(await _portal.DebugIitPlainAsync(
                CurrentKey(accountSetId, TaxPortalKind.Iit),
                accountSet.CompanyName,
                request?.Menu,
                cancellationToken));
        }

        /// <summary>从已登录的税局会话读取税费种认定。</summary>
        [HttpGet("{accountSetId:guid}/tax-kinds")]
        public async Task<ActionResult<TaxKindsResultDto>> TaxKinds(Guid accountSetId, CancellationToken cancellationToken)
        {
            var accountSet = await _accountSets.GetByIdAsync(accountSetId, cancellationToken);
            if (accountSet is null)
            {
                return NotFound();
            }

            var key = CurrentKey(accountSetId);
            var startedAt = DateTimeOffset.UtcNow;
            // 契约层的镜像枚举与账套枚举取值一一对应（见 TaxGatewayContracts 注释），跨进程只传数字。
            var profile = new TaxKindProfileDto(
                (TaxGatewayTaxpayerType)accountSet.TaxpayerType,
                (TaxGatewayAccountingStandard)accountSet.Standard);
            var result = await _portal.FetchTaxKindsAsync(key, profile, cancellationToken);
            if (!result.NeedLogin)
            {
                // 没登录就没办事，任务中心只记真正向税局发起过的操作。
                await _tasks.RecordAsync(
                    key, CurrentUserName(), "查询税费种认定信息", result.Message is null, result.Message, startedAt,
                    cancellationToken: cancellationToken);
            }
            return Ok(result);
        }

        /// <summary>读取所选税款所属期（yyyyMM）在电子税务局里的申报记录。</summary>
        [HttpGet("{accountSetId:guid}/declarations")]
        public async Task<ActionResult<TaxDeclarationsResultDto>> Declarations(
            Guid accountSetId,
            [FromQuery] string? period,
            CancellationToken cancellationToken)
        {
            var (year, month) = ResolvePeriod(period);
            var key = CurrentKey(accountSetId);
            var startedAt = DateTimeOffset.UtcNow;
            var result = await _portal.FetchDeclarationsAsync(key, year, month, cancellationToken);
            if (!result.NeedLogin)
            {
                await _tasks.RecordAsync(
                    key, CurrentUserName(), $"获取申报记录（{year}年{month}月）", result.Message is null, result.Message,
                    startedAt, year * 100 + month, cancellationToken);
            }
            return Ok(result);
        }

        /// <summary>一次性排查「未申报查询」的真实接口与报文。</summary>
        [HttpGet("{accountSetId:guid}/probe-undeclared")]
        public async Task<ActionResult<TaxDeclarationsResultDto>> ProbeUndeclared(
            Guid accountSetId,
            CancellationToken cancellationToken)
        {
            if (DiagnosticDisabled)
            {
                return NotFound();
            }

            return Ok(await _portal.ProbeUndeclaredAsync(CurrentKey(accountSetId), cancellationToken));
        }

        /// <summary>
        /// 读取「报表查询」页的申报表：按申报日期区间（东八区自然日，含首尾）查询，两端省略即今年年初至今。
        /// 税局的申报查询接口只按所属期过滤，服务端会放宽所属期窗口取数后再按申报日期筛。
        /// </summary>
        [HttpGet("{accountSetId:guid}/declaration-reports")]
        public async Task<ActionResult<TaxDeclarationsResultDto>> DeclarationReports(
            Guid accountSetId,
            [FromQuery] DateOnly? from,
            [FromQuery] DateOnly? to,
            CancellationToken cancellationToken)
        {
            var today = DateOnly.FromDateTime(DateTime.Now);
            var start = from ?? new DateOnly(today.Year, 1, 1);
            var end = to ?? today;
            if (end < start)
            {
                (start, end) = (end, start);
            }

            var key = CurrentKey(accountSetId);
            var startedAt = DateTimeOffset.UtcNow;
            var result = await _portal.FetchDeclarationReportsAsync(key, start, end, cancellationToken);
            if (!result.NeedLogin)
            {
                await _tasks.RecordAsync(
                    key, CurrentUserName(), $"查询申报表（{start:yyyy-MM-dd}至{end:yyyy-MM-dd}）", result.Message is null,
                    result.Message, startedAt, start.Year * 100 + start.Month, cancellationToken);
            }
            return Ok(result);
        }

        /// <summary>
        /// 读取「缴款信息查询」：按缴款日期区间（东八区自然日，含首尾）返回税局已入库的缴款记录。
        /// 两端省略即今年年初至今。
        /// </summary>
        [HttpGet("{accountSetId:guid}/payments")]
        public async Task<ActionResult<TaxPaymentsResultDto>> Payments(
            Guid accountSetId,
            [FromQuery] DateOnly? from,
            [FromQuery] DateOnly? to,
            CancellationToken cancellationToken)
        {
            var (start, end) = ResolveDateRange(from, to);
            var key = CurrentKey(accountSetId);
            var startedAt = DateTimeOffset.UtcNow;
            var result = await _portal.FetchPaymentsAsync(key, start, end, cancellationToken);
            if (!result.NeedLogin)
            {
                await _tasks.RecordAsync(
                    key, CurrentUserName(), $"查询缴款信息（{start:yyyy-MM-dd}至{end:yyyy-MM-dd}）",
                    result.Message is null, result.Message, startedAt,
                    start.Year * 100 + start.Month, cancellationToken);
            }
            return Ok(result);
        }

        /// <summary>
        /// 读取「缴税」页的应缴税款：按税款所属期（yyyyMM）查询；税局页面取不到时退回申报记录。
        /// </summary>
        [HttpGet("{accountSetId:guid}/payables")]
        public async Task<ActionResult<TaxPayablesResultDto>> Payables(
            Guid accountSetId,
            [FromQuery] string? period,
            CancellationToken cancellationToken)
        {
            var (year, month) = ResolvePeriod(period);
            var key = CurrentKey(accountSetId);
            var startedAt = DateTimeOffset.UtcNow;
            var result = await _portal.FetchPayablesAsync(key, year, month, cancellationToken);
            if (!result.NeedLogin)
            {
                await _tasks.RecordAsync(
                    key, CurrentUserName(), $"查询应缴税款（{year}年{month}月）", result.Message is null,
                    result.Message, startedAt, year * 100 + month, cancellationToken);
            }
            return Ok(result);
        }

        /// <summary>
        /// 读取「下载完税证明」：按开具日期区间（东八区自然日，含首尾）返回税局已开具的完税证明。
        /// 两端省略即今年年初至今。
        /// </summary>
        [HttpGet("{accountSetId:guid}/certificates")]
        public async Task<ActionResult<TaxCertificatesResultDto>> Certificates(
            Guid accountSetId,
            [FromQuery] DateOnly? from,
            [FromQuery] DateOnly? to,
            CancellationToken cancellationToken)
        {
            var (start, end) = ResolveDateRange(from, to);
            var key = CurrentKey(accountSetId);
            var startedAt = DateTimeOffset.UtcNow;
            var result = await _portal.FetchIssuedCertificatesAsync(key, start, end, cancellationToken);
            if (!result.NeedLogin)
            {
                await _tasks.RecordAsync(
                    key, CurrentUserName(), $"查询已开具完税证明（{start:yyyy-MM-dd}至{end:yyyy-MM-dd}）",
                    result.Message is null, result.Message, startedAt,
                    start.Year * 100 + start.Month, cancellationToken);
            }
            return Ok(result);
        }

        /// <summary>发起个税（自然人电子税务局）登录：password=账号密码登录；scan=个人所得税 APP 扫码。</summary>
        [HttpPost("{accountSetId:guid}/iit/login")]
        public async Task<ActionResult<TaxPortalLoginStatusDto>> IitLogin(
            Guid accountSetId,
            [FromBody] TaxIitLoginRequest? request,
            CancellationToken cancellationToken)
        {
            var accountSet = await _accountSets.GetByIdAsync(accountSetId, cancellationToken);
            if (accountSet is null)
            {
                return NotFound();
            }

            var mode = string.IsNullOrWhiteSpace(request?.Mode) ? "password" : request!.Mode!.Trim().ToLowerInvariant();
            // 个税是独立的实名体系，优先用账套「个税申报登录」里填的账号密码；没填时退回企税那套。
            var account = (accountSet.IitLoginAccount ?? accountSet.TaxLoginAccount)?.Trim() ?? string.Empty;
            var password = string.Empty;
            if (mode == "password")
            {
                if (string.IsNullOrWhiteSpace(account))
                {
                    return BadRequest(new { message = "当前账套尚未保存个税实名账号，请先在「账套 - 税务信息」里补全后再试。" });
                }

                var cipher = accountSet.IitLoginPasswordCipher ?? accountSet.TaxLoginPasswordCipher;
                password = _credentials.Decrypt(cipher);
                if (string.IsNullOrEmpty(password))
                {
                    return BadRequest(new { message = "当前账套尚未保存可用的个税密码，请先补全密码或改用「扫码登录」。" });
                }
            }

            return Ok(await _portal.StartIitLogin(
                CurrentKey(accountSetId, TaxPortalKind.Iit), mode, account, password, cancellationToken));
        }

        /// <summary>查询个税登录进展：等短信、等扫码、成功或失败。</summary>
        [HttpGet("{accountSetId:guid}/iit/login/status")]
        public async Task<ActionResult<TaxPortalLoginStatusDto>> IitStatus(Guid accountSetId, CancellationToken cancellationToken)
        {
            return Ok(await _portal.GetStatus(CurrentKey(accountSetId, TaxPortalKind.Iit), cancellationToken));
        }

        /// <summary>提交个税短信验证码。</summary>
        [HttpPost("{accountSetId:guid}/iit/login/verify")]
        public async Task<ActionResult<TaxPortalLoginStatusDto>> IitVerify(
            Guid accountSetId,
            [FromBody] TaxPortalVerifyRequest request,
            CancellationToken cancellationToken)
        {
            var result = await _portal.VerifyIitAsync(CurrentKey(accountSetId, TaxPortalKind.Iit), request?.Code ?? string.Empty, cancellationToken);
            return Ok(result);
        }

        /// <summary>退出个税登录，丢弃服务器上的个税登录态。</summary>
        [HttpPost("{accountSetId:guid}/iit/logout")]
        public async Task<IActionResult> IitLogout(Guid accountSetId)
        {
            await _portal.LogoutAsync(CurrentKey(accountSetId, TaxPortalKind.Iit));
            return NoContent();
        }

        /// <summary>
        /// 提交一次个税人员信息取数。税局页面要在无头浏览器里一步步点、耗时不可控，
        /// 所以接口立刻返回任务标识并落一行「进行中」台账，页面改轮询 /iit/jobs/{taskId}。
        /// </summary>
        [HttpPost("{accountSetId:guid}/iit/personnel")]
        public async Task<ActionResult<TaxIitJobDto>> IitPersonnel(
            Guid accountSetId,
            CancellationToken cancellationToken)
        {
            var accountSet = await _accountSets.GetByIdAsync(accountSetId, cancellationToken);
            if (accountSet is null)
            {
                return NotFound();
            }

            var key = CurrentKey(accountSetId, TaxPortalKind.Iit);
            return Ok(await _iitJobs.SubmitAsync(
                key,
                CurrentUserName(),
                "同步自然人电子税局人员信息",
                async ct => await _portal.FetchIitPersonnelAsync(key, accountSet.CompanyName, ct),
                cancellationToken));
        }

        /// <summary>提交一次个税「单位办税 → 专项附加扣除信息采集」取数，同样轮询 /iit/jobs/{taskId}。</summary>
        [HttpPost("{accountSetId:guid}/iit/deductions")]
        public async Task<ActionResult<TaxIitJobDto>> IitDeductions(
            Guid accountSetId,
            CancellationToken cancellationToken)
        {
            var accountSet = await _accountSets.GetByIdAsync(accountSetId, cancellationToken);
            if (accountSet is null)
            {
                return NotFound();
            }

            var key = CurrentKey(accountSetId, TaxPortalKind.Iit);
            return Ok(await _iitJobs.SubmitAsync(
                key,
                CurrentUserName(),
                "获取专项附加扣除采集结果",
                async ct => await _portal.FetchIitDeductionsAsync(key, accountSet.CompanyName, ct),
                cancellationToken));
        }

        /// <summary>
        /// 提交一次个税「查询统计 → 申报记录查询」取数。起止所属期形如 2026-01，任一端省略或解析不出
        /// 就沿用税局页面自己的默认区间。
        /// </summary>
        [HttpPost("{accountSetId:guid}/iit/filings")]
        public async Task<ActionResult<TaxIitJobDto>> IitFilings(
            Guid accountSetId,
            [FromQuery] string? start,
            [FromQuery] string? end,
            CancellationToken cancellationToken)
        {
            var accountSet = await _accountSets.GetByIdAsync(accountSetId, cancellationToken);
            if (accountSet is null)
            {
                return NotFound();
            }

            var key = CurrentKey(accountSetId, TaxPortalKind.Iit);
            return Ok(await _iitJobs.SubmitAsync(
                key,
                CurrentUserName(),
                "获取个税申报记录",
                async ct => await _portal.FetchIitFilingsAsync(key, accountSet.CompanyName, MonthOf(start), MonthOf(end), ct),
                cancellationToken));
        }

        /// <summary>
        /// 提交一次个税「查询统计 → 缴税记录查询」取数。dateField=period 按税款所属期过滤，
        /// 否则按缴税日期；起止形如 2026-01（所属期）或 2026-01-01（缴税日期），任一端为空就沿用税局默认区间。
        /// </summary>
        [HttpPost("{accountSetId:guid}/iit/payments")]
        public async Task<ActionResult<TaxIitJobDto>> IitPayments(
            Guid accountSetId,
            [FromQuery] string? dateField,
            [FromQuery] string? start,
            [FromQuery] string? end,
            CancellationToken cancellationToken)
        {
            var accountSet = await _accountSets.GetByIdAsync(accountSetId, cancellationToken);
            if (accountSet is null)
            {
                return NotFound();
            }

            var key = CurrentKey(accountSetId, TaxPortalKind.Iit);
            return Ok(await _iitJobs.SubmitAsync(
                key,
                CurrentUserName(),
                "获取个税缴税记录",
                async ct => await _portal.FetchIitPaymentsAsync(
                    key, accountSet.CompanyName, dateField, start, end, ct),
                cancellationToken));
        }

        /// <summary>
        /// 轮询后台取数任务：running 表示税局那边还在跑，success 时 data 里就是取到的数据，
        /// failed 时 message 同时写进了任务中心的「解决建议」。
        /// </summary>
        [HttpGet("{accountSetId:guid}/iit/jobs/{taskId:guid}")]
        public async Task<ActionResult<TaxIitJobDto>> IitJob(
            Guid accountSetId,
            Guid taskId,
            CancellationToken cancellationToken)
        {
            return Ok(await _iitJobs.GetAsync(CurrentKey(accountSetId, TaxPortalKind.Iit), taskId, cancellationToken));
        }

        /// <summary>个税「报表填写」：按累计预扣法把本系统工资表算成综合所得（工资薪金）申报表。</summary>
        [HttpGet("{accountSetId:guid}/iit/report")]
        public async Task<ActionResult<TaxIitReportResultDto>> IitReport(
            Guid accountSetId,
            [FromQuery] string? period,
            CancellationToken cancellationToken)
        {
            var (year, month) = ResolvePeriod(period);
            return Ok(await _iitReport.BuildAsync(accountSetId, year, month, cancellationToken));
        }

        /// <summary>
        /// 一键取票：从电子税务局「全量发票查询」取开票日期区间内的发票，判定销项/进项后写进发票池。
        /// 查询与翻页都跑在无头浏览器里，接口立刻返回任务标识，页面轮询 /invoices/sync/{taskId}。
        /// </summary>
        [HttpPost("{accountSetId:guid}/invoices/sync")]
        public async Task<ActionResult<TaxInvoiceSyncJobDto>> SyncInvoices(
            Guid accountSetId,
            [FromQuery] DateOnly? startDate,
            [FromQuery] DateOnly? endDate,
            CancellationToken cancellationToken)
        {
            var accountSet = await _accountSets.GetByIdAsync(accountSetId, cancellationToken);
            if (accountSet is null)
            {
                return NotFound();
            }

            if (string.IsNullOrWhiteSpace(accountSet.TaxpayerNumber))
            {
                return BadRequest(new { message = "请先在账套的税务信息里补全统一社会信用代码，再一键取票。" });
            }

            var today = DateOnly.FromDateTime(DateTime.Today);
            var start = startDate ?? new DateOnly(today.Year, today.Month, 1);
            var end = endDate ?? start.AddMonths(1).AddDays(-1);
            if (end < start)
            {
                return BadRequest(new { message = "取票区间的截止日期不能早于起始日期。" });
            }

            return Ok(await _invoiceJobs.SubmitAsync(
                CurrentKey(accountSetId),
                CurrentUserName(),
                accountSet.TaxpayerNumber.Trim(),
                start,
                end,
                cancellationToken));
        }

        /// <summary>轮询一键取票任务：running 时税局还在查，success 时发票已经落库，页面刷新列表即可。</summary>
        [HttpGet("{accountSetId:guid}/invoices/sync/{taskId:guid}")]
        public async Task<ActionResult<TaxInvoiceSyncJobDto>> InvoiceSyncJob(
            Guid accountSetId,
            Guid taskId,
            CancellationToken cancellationToken)
        {
            return Ok(await _invoiceJobs.GetAsync(CurrentKey(accountSetId), taskId, cancellationToken));
        }

        /// <summary>
        /// 插件通道「一键取票」落库：浏览器插件在已登录的数电发票平台上查全量发票、按与后端同一套口径
        /// 解析成票头行回传后，网页把行提交到这里写进发票池。不经服务端 Playwright，落库复用 Invoices 模块的导入器。
        /// 与 /invoices/sync（Playwright 兜底）产出同一份结果结构，页面刷新列表即可。
        /// </summary>
        [HttpPost("{accountSetId:guid}/invoices/import-from-extension")]
        public async Task<ActionResult<TaxInvoiceSyncResultDto>> ImportInvoicesFromExtension(
            Guid accountSetId,
            [FromBody] TaxInvoiceExtensionImportRequest request,
            CancellationToken cancellationToken)
        {
            if (request?.Rows is null || request.Rows.Count == 0)
            {
                return BadRequest(new { message = "插件没有回传可入库的发票。" });
            }

            var today = DateOnly.FromDateTime(DateTime.Today);
            var start = DateOnly.TryParse(request.Start, out var parsedStart)
                ? parsedStart
                : new DateOnly(today.Year, today.Month, 1);
            var end = DateOnly.TryParse(request.End, out var parsedEnd)
                ? parsedEnd
                : start.AddMonths(1).AddDays(-1);

            return Ok(await _invoiceJobs.ImportExtensionRowsAsync(
                accountSetId, request.Rows, start, end, cancellationToken));
        }

        /// <summary>
        /// 任务中心：本账套在服务端办过的税局操作，按提交时间区间（东八区自然日）倒序返回。
        /// 区间两端都可省略，省略即不限。
        /// </summary>
        [HttpGet("{accountSetId:guid}/tasks")]
        public async Task<ActionResult<TaxTasksResultDto>> Tasks(
            Guid accountSetId,
            [FromQuery] DateOnly? from,
            [FromQuery] DateOnly? to,
            CancellationToken cancellationToken)
        {
            return Ok(await _tasks.QueryAsync(accountSetId, from, to, cancellationToken));
        }

        /// <summary>
        /// 保存报税助手从电子税务局首页自动读取的纳税信用等级。只接受 A / B / M / C / D，传空串表示清除；
        /// 该字段由插件同步，不走账套管理员维护的账套资料更新接口。
        /// </summary>
        [HttpPut("{accountSetId:guid}/tax-credit-grade")]
        [RequirePermission("tax.edit")]
        public async Task<ActionResult<TaxCreditGradeDto>> SaveTaxCreditGrade(
            Guid accountSetId,
            [FromBody] SaveTaxCreditGradeRequest? request,
            CancellationToken cancellationToken)
        {
            var accountSet = await _accountSets.GetByIdAsync(accountSetId, cancellationToken);
            if (accountSet is null)
            {
                return NotFound();
            }

            try
            {
                accountSet.UpdateTaxCreditGrade(request?.TaxCreditGrade);
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }

            await _accountSets.SaveChangesAsync(cancellationToken);
            return Ok(new TaxCreditGradeDto(accountSet.TaxCreditGrade));
        }

        /// <summary>
        /// 登记浏览器插件的企业只读查询结果：插件在用户自己已登录的税局页面里取数，服务端只落一条任务中心台账。
        /// 台账里的「成功」仅代表浏览器查询本身拿到了结果，不代表正式申报 / 缴款已在服务器侧留下凭证。
        /// RequestId 由插件生成并作为台账主键去重；提交时间按服务器 UTC 减去耗时回推。
        /// </summary>
        [HttpPost("{accountSetId:guid}/tasks/browser-query")]
        [RequirePermission("tax.view")]
        public async Task<IActionResult> RecordBrowserQuery(
            Guid accountSetId,
            [FromBody] TaxBrowserQueryRecordRequest? request,
            CancellationToken cancellationToken)
        {
            if (request is null || request.RequestId == Guid.Empty)
            {
                return BadRequest(new { message = "缺少有效的请求标识，无法登记浏览器查询结果。" });
            }

            if (request.ElapsedMs < 0 || request.ElapsedMs > BrowserQueryMaxElapsedMs)
            {
                return BadRequest(new { message = "浏览器查询耗时超出允许范围，无法登记。" });
            }

            if (!BrowserQueryTitles.TryGetValue(request.Operation ?? string.Empty, out var title))
            {
                return BadRequest(new { message = "无法识别的浏览器查询操作。" });
            }

            if (!await _accountSets.ExistsAsync(accountSetId, cancellationToken))
            {
                return NotFound();
            }

            // 浏览器查询没成功，几乎都卡在「税局没登录 / 环境没就绪」这一关——这一趟等于没真正向税局办过事，
            // 不在任务中心留一行失败（与「没进税局就不留记录」的既有口径一致，见 TaxTaskStore.DeleteAsync）。
            if (!request.Succeeded)
            {
                return NoContent();
            }

            var submittedAt = DateTimeOffset.UtcNow.AddMilliseconds(-request.ElapsedMs);
            await _tasks.RecordAsync(
                CurrentKey(accountSetId),
                CurrentUserName(),
                title,
                true,
                null,
                submittedAt,
                requestId: request.RequestId,
                cancellationToken: cancellationToken);
            return NoContent();
        }

        /// <summary>
        /// 完税证明正式开具的服务器授权：校验账套纳税人识别号与凭证号后，
        /// 把 {账套、用户、税号、预览、凭证号} 打成 2 分钟时限的加密票据发给前端，
        /// 供插件通道兑换落库时校验。票据本身不含口令，也不落库。
        /// </summary>
        [HttpPost("{accountSetId:guid}/certificates/issue-grant")]
        [RequirePermission("tax.declare")]
        [RequireStepUp]
        public async Task<ActionResult<TaxCertificateIssueGrantDto>> CreateCertificateIssueGrant(
            Guid accountSetId,
            [FromBody] TaxCertificateIssueGrantRequest? request,
            [FromServices] IDataProtectionProvider dataProtection,
            CancellationToken cancellationToken)
        {
            var voucherNo = NormalizeVoucherNo(request?.VoucherNo);
            if (request is null || request.PreviewId == Guid.Empty || voucherNo is null)
            {
                return BadRequest(new { message = "请先生成税局预览，并核对原凭证号。" });
            }

            var accountSet = await _accountSets.GetByIdAsync(accountSetId, cancellationToken);
            if (accountSet is null)
            {
                return NotFound();
            }

            var taxpayerNumber = NormalizeTaxpayerNumber(accountSet.TaxpayerNumber);
            if (taxpayerNumber is null)
            {
                return BadRequest(new { message = "请先在账套的税务信息里补全统一社会信用代码，再开具完税证明。" });
            }

            var payload = new CertificateGrantPayload(
                accountSetId,
                CurrentKey(accountSetId).UserId,
                CurrentUserName(),
                taxpayerNumber,
                request!.PreviewId,
                voucherNo);

            if (!TryCreateGrant(dataProtection, payload, out var grant))
            {
                // 加密器不可用（未注册专用 purpose 支持时限保护）时失败关闭，绝不下发未受保护的票据。
                return StatusCode(500, new { message = "开具授权暂不可用，请稍后重试。" });
            }

            return Ok(new TaxCertificateIssueGrantDto(grant));
        }

        /// <summary>
        /// 兑换开具授权并落一行「进行中」台账：票据由本服务器签发，故本端点匿名可达，
        /// 但必须逐字校验票据的时限、预览号、税号、凭证号与账套现值一致才放行。
        /// 台账主键由 (账套, 凭证号) 用 SHA256 派生，保证同一原凭证即使换了预览也无法并发或重复线上开具；
        /// 只有插入成功才返回 204，冲突或写入异常一律失败关闭。凭证号与票据本身绝不落库。
        /// </summary>
        [HttpPost("certificates/consume-issue-grant")]
        [AllowAnonymous]
        public async Task<IActionResult> ConsumeCertificateIssueGrant(
            [FromBody] TaxCertificateIssueConsumeRequest? request,
            [FromServices] IDataProtectionProvider dataProtection,
            CancellationToken cancellationToken)
        {
            var outcome = await ResolveGrantAsync(dataProtection, request?.Grant, request?.PreviewId,
                request?.TaxpayerNumber, request?.VoucherNo, cancellationToken);
            switch (outcome.Status)
            {
                case GrantOutcome.Invalid:
                    return Unauthorized();
                case GrantOutcome.NotFound:
                    return NotFound();
            }

            var payload = outcome.Payload!;
            var taskId = DeriveCertificateIssueTaskId(payload.AccountSetId, payload.VoucherNo);
            var started = await _tasks.TryStartCertificateIssueAsync(
                taskId,
                new TaxPortalSessionKey(payload.AccountSetId, payload.UserId, TaxPortalKind.Enterprise),
                payload.UserName,
                CertificateAttemptTitle(payload.PreviewId),
                DateTimeOffset.UtcNow,
                cancellationToken);
            if (!started)
            {
                // 主键冲突说明该凭证号已有开具记录（并发或重复），失败关闭，不重复开具。
                return Conflict(new { message = "该完税凭证的开具已在进行中或已完成，请勿重复提交。" });
            }

            return NoContent();
        }

        /// <summary>
        /// 回填开具结果：以与兑换时同一套派生主键定位「进行中」记录，按账套、用户、固定标题与 Running 状态限定收口。
        /// 已是终态的记录幂等返回，不回改其它状态，也不覆盖非本流程的行。同样匿名 + 票据校验，凭证号与票据不落库。
        /// </summary>
        [HttpPost("certificates/complete-issue-grant")]
        [AllowAnonymous]
        public async Task<IActionResult> CompleteCertificateIssueGrant(
            [FromBody] TaxCertificateIssueCompleteRequest? request,
            [FromServices] IDataProtectionProvider dataProtection,
            CancellationToken cancellationToken)
        {
            var outcome = await ResolveGrantAsync(dataProtection, request?.Grant, request?.PreviewId,
                request?.TaxpayerNumber, request?.VoucherNo, cancellationToken);
            switch (outcome.Status)
            {
                case GrantOutcome.Invalid:
                    return Unauthorized();
                case GrantOutcome.NotFound:
                    return NotFound();
            }

            var payload = outcome.Payload!;
            var taskId = DeriveCertificateIssueTaskId(payload.AccountSetId, payload.VoucherNo);
            var done = await _tasks.TryCompleteCertificateIssueAsync(
                taskId,
                payload.AccountSetId,
                payload.UserId,
                CertificateAttemptTitle(payload.PreviewId),
                request!.Succeeded,
                request.Succeeded ? null : CertificateIssueFailureSuggestion,
                cancellationToken);
            if (!done)
            {
                return Conflict(new { message = "未找到对应的开具记录，无法更新状态。" });
            }

            return NoContent();
        }

        /// <summary>票据载荷：服务器签名的开具授权，兑换与回填时据此核对，绝不落库、不进日志。</summary>
        private sealed record CertificateGrantPayload(
            Guid AccountSetId,
            string UserId,
            string UserName,
            string TaxpayerNumber,
            Guid PreviewId,
            string VoucherNo);

        private enum GrantOutcome
        {
            Valid,
            Invalid,
            NotFound,
        }

        private sealed record GrantResult(GrantOutcome Status, CertificateGrantPayload? Payload);

        /// <summary>用专用 purpose 的时限保护器签发票据：载荷先转 JSON 再按字节加密，输出 Base64 供前端回传。</summary>
        private static bool TryCreateGrant(IDataProtectionProvider dataProtection, CertificateGrantPayload payload, out string grant)
        {
            grant = string.Empty;
            try
            {
                var protector = dataProtection.CreateProtector(CertificateIssueGrantPurpose).ToTimeLimitedDataProtector();
                var plaintext = JsonSerializer.SerializeToUtf8Bytes(payload);
                grant = Convert.ToBase64String(protector.Protect(plaintext, CertificateIssueGrantLifetime));
                return true;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return false;
            }
        }

        /// <summary>
        /// 解开并核对票据：任何解不开 / 过期 / 载荷缺失都归为无效授权（→401）；
        /// 载荷里的预览号、税号、凭证号须与请求逐项一致，且与账套现值一致（账套消失 →404，其余不一致 →401）。
        /// 全程只读取，不把凭证号或票据写日志。
        /// </summary>
        private async Task<GrantResult> ResolveGrantAsync(
            IDataProtectionProvider dataProtection,
            string? grant,
            Guid? previewId,
            string? taxpayerNumber,
            string? voucherNoRaw,
            CancellationToken cancellationToken)
        {
            var voucherNo = NormalizeVoucherNo(voucherNoRaw);
            if (grant is not { Length: > 0 and <= 4096 } || voucherNo is null ||
                previewId is null || previewId == Guid.Empty || NormalizeTaxpayerNumber(taxpayerNumber) is null)
            {
                return new GrantResult(GrantOutcome.Invalid, null);
            }

            CertificateGrantPayload? payload;
            try
            {
                var protector = dataProtection.CreateProtector(CertificateIssueGrantPurpose).ToTimeLimitedDataProtector();
                var plaintext = protector.Unprotect(Convert.FromBase64String(grant));
                payload = JsonSerializer.Deserialize<CertificateGrantPayload>(plaintext);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // 解不开、被篡改、已过期、非法 Base64 一律视为无效授权。
                return new GrantResult(GrantOutcome.Invalid, null);
            }

            if (payload is null
                || payload.PreviewId != previewId.Value
                || !string.Equals(payload.VoucherNo, voucherNo, StringComparison.Ordinal)
                || !string.Equals(payload.TaxpayerNumber, NormalizeTaxpayerNumber(taxpayerNumber), StringComparison.Ordinal))
            {
                return new GrantResult(GrantOutcome.Invalid, null);
            }

            var accountSet = await _accountSets.GetByIdAsync(payload.AccountSetId, cancellationToken);
            if (accountSet is null)
            {
                return new GrantResult(GrantOutcome.NotFound, null);
            }

            if (!string.Equals(NormalizeTaxpayerNumber(accountSet.TaxpayerNumber), payload.TaxpayerNumber, StringComparison.Ordinal))
            {
                return new GrantResult(GrantOutcome.Invalid, null);
            }

            return new GrantResult(GrantOutcome.Valid, payload);
        }

        /// <summary>凭证号归一：去空白后必须为 6~35 位纯数字，否则返回 null。</summary>
        private static string? NormalizeVoucherNo(string? value)
        {
            var text = value?.Trim();
            if (text is not { Length: >= VoucherNoMinLength and <= VoucherNoMaxLength }
                || !text.All(char.IsAsciiDigit))
            {
                return null;
            }

            return text;
        }

        private static string? NormalizeTaxpayerNumber(string? value)
        {
            var text = value?.Trim().ToUpperInvariant();
            return text is { Length: 18 } && text.All(char.IsAsciiLetterOrDigit) ? text : null;
        }

        private static string CertificateAttemptTitle(Guid previewId) => $"{CertificateIssueTitle} [{previewId:N}]";

        /// <summary>
        /// 由 (账套, 归一凭证号) 用标准 SHA256 派生出稳定的台账主键。
        /// 不含预览号，所以同一原凭证即便重开新预览也会撞同一主键，天然阻止并发与重复线上开具。
        /// </summary>
        private static Guid DeriveCertificateIssueTaskId(Guid accountSetId, string normalizedVoucherNo)
        {
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{accountSetId:N}|{normalizedVoucherNo}"));
            return new Guid(hash.AsSpan(0, 16));
        }

        private TaxPortalSessionKey CurrentKey(Guid accountSetId, TaxPortalKind kind = TaxPortalKind.Enterprise)
        {
            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                ?? User.Identity?.Name
                ?? "anonymous";
            return new TaxPortalSessionKey(accountSetId, userId, kind);
        }

        /// <summary>任务中心「操作人」列显示的名字。</summary>
        private string CurrentUserName()
        {
            return User.FindFirst("displayName")?.Value
                ?? User.Identity?.Name
                ?? "未知用户";
        }

        /// <summary>把日期区间归一到东八区自然日；两端省略即今年年初至今，起止颠倒时自动交换。</summary>
        private static (DateOnly From, DateOnly To) ResolveDateRange(DateOnly? from, DateOnly? to)
        {
            var today = DateOnly.FromDateTime(DateTime.Now);
            var start = from ?? new DateOnly(today.Year, 1, 1);
            var end = to ?? today;
            return end < start ? (end, start) : (start, end);
        }

        /// <summary>把 yyyyMM 归一到具体年月；缺省或非法时取当前自然月。</summary>
        private static (int Year, int Month) ResolvePeriod(string? period)
        {
            var now = DateTime.Now;
            if (period is { Length: 6 }
                && int.TryParse(period[..4], out var year)
                && int.TryParse(period[4..], out var month)
                && month is >= 1 and <= 12
                && year is >= 2000 and <= 2100)
            {
                return (year, month);
            }

            return (now.Year, now.Month);
        }

        /// <summary>所属期归一成「yyyy-MM」，兼容 2026-01 / 202601 / 2026-01-31；解析不出返回 null，让税局用默认区间。</summary>
        private static string? MonthOf(string? period)
        {
            var text = period?.Trim();
            if (text is not { Length: >= 6 } || !int.TryParse(text[..4], out var year) || year is < 2000 or > 2100)
            {
                return null;
            }

            var digits = new string(text.Where(char.IsDigit).ToArray());
            if (digits.Length < 6 || !int.TryParse(digits[4..6], out var month) || month is < 1 or > 12)
            {
                return null;
            }

            return $"{year:D4}-{month:D2}";
        }
    }

    /// <summary>插件回传一次企业只读浏览器查询的结果；除操作标识与成败外不接受任何税局数据。</summary>
    public sealed record TaxBrowserQueryRecordRequest(Guid RequestId, string Operation, bool Succeeded, int ElapsedMs);

    /// <summary>报税助手从税局首页读取的纳税信用等级（裸字母，传空串表示清除，不传表示保持）。</summary>
    public sealed record SaveTaxCreditGradeRequest(string? TaxCreditGrade);

    /// <summary>保存后账套当前的纳税信用等级。</summary>
    public sealed record TaxCreditGradeDto(string? TaxCreditGrade);

    /// <summary>申请完税证明正式开具授权：预览标识 + 税局开具凭证号（6~35 位纯数字）。</summary>
    public sealed record TaxCertificateIssueGrantRequest(Guid PreviewId, string VoucherNo);

    /// <summary>服务器签发的开具授权票据（2 分钟时限，仅前端持有，不落库）。</summary>
    public sealed record TaxCertificateIssueGrantDto(string Grant);

    /// <summary>兑换开具授权：须带回申请时的预览号、税号、凭证号与票据本身。</summary>
    public sealed record TaxCertificateIssueConsumeRequest(Guid PreviewId, string TaxpayerNumber, string VoucherNo, string Grant);

    /// <summary>回填开具结果：在兑换字段之外附带本次线上开具是否成功。</summary>
    public sealed record TaxCertificateIssueCompleteRequest(Guid PreviewId, string TaxpayerNumber, string VoucherNo, string Grant, bool Succeeded);
}
