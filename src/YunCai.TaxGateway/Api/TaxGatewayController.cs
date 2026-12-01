using YunCai.TaxGateway.Application;
using YunCai.TaxGateway.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace YunCai.TaxGateway.Api
{
    /// <summary>
    /// 税局浏览器通道的内部接口：只有主 API 能调（鉴权在 Program 的中间件里按共享密钥校验），
    /// 不对外暴露、不映射宿主端口。这里只做参数绑定与转发，登录态与任务台账都在主 API。
    ///
    /// 会话是有状态的：浏览器上下文与登录流程推进都留在本进程内存里，所以本服务只能单副本部署，
    /// 且同一「账套 + 用户 + 通道」的连续请求必须落到同一个实例。
    /// </summary>
    [ApiController]
    [Route("internal/tax")]
    public sealed class TaxGatewayController : ControllerBase
    {
        private readonly TaxPortalService _portal;
        private readonly TaxPortalBrowserHandoffStore _handoffs;

        public TaxGatewayController(TaxPortalService portal, TaxPortalBrowserHandoffStore handoffs)
        {
            _portal = portal;
            _handoffs = handoffs;
        }

        private static TaxPortalSessionKey KeyOf(TaxGatewayRequestBase request) =>
            new(request.AccountSetId, request.UserId, request.Kind);

        /// <summary>发起企业门户登录：立即返回会话状态，登录过程在后台推进。</summary>
        [HttpPost("login")]
        public TaxPortalLoginStatusDto StartLogin([FromBody] StartLoginRequest request) =>
            _portal.StartLogin(KeyOf(request), request.Credentials);

        /// <summary>查询登录流程进展（网页每 2 秒轮询）。</summary>
        [HttpPost("login/status")]
        public TaxPortalLoginStatusDto GetStatus([FromBody] SessionKeyRequest request) =>
            _portal.GetStatus(KeyOf(request));

        /// <summary>进入税局相关页面时确认登录态是否还能用。</summary>
        [HttpPost("login/resume")]
        public async Task<TaxPortalLoginStatusDto> Resume([FromBody] SessionKeyRequest request, CancellationToken cancellationToken) =>
            await _portal.ResumeAsync(KeyOf(request), cancellationToken);

        /// <summary>回填短信验证码。</summary>
        [HttpPost("login/verify")]
        public async Task<TaxPortalLoginStatusDto> Verify([FromBody] VerifyRequest request, CancellationToken cancellationToken) =>
            await _portal.VerifyAsync(KeyOf(request), request.Code, cancellationToken);

        /// <summary>提交「点选式」图形验证码坐标。</summary>
        [HttpPost("login/captcha")]
        public TaxPortalLoginStatusDto SubmitCaptcha([FromBody] SubmitCaptchaRequest request) =>
            _portal.SubmitCaptcha(KeyOf(request), request.Clicks);

        /// <summary>退出登录：销毁浏览器上下文并通知主站作废登录态。</summary>
        [HttpPost("logout")]
        public async Task Logout([FromBody] SessionKeyRequest request) =>
            await _portal.LogoutAsync(KeyOf(request));

        /// <summary>
        /// 把浏览器登录态换成一次性票据给本机税务助手。票据必须在签发进程里兑换，
        /// 所以签发与兑换都留在这里，主 API 只负责转发。
        /// </summary>
        [HttpPost("browser-session-ticket")]
        public async Task<ActionResult<TaxPortalBrowserTicketDto>> CreateBrowserHandoff(
            [FromBody] CreateBrowserHandoffRequest request,
            CancellationToken cancellationToken)
        {
            var handoff = await _portal.CreateBrowserHandoffAsync(KeyOf(request), request.LandingUrl, cancellationToken);
            if (handoff is null)
            {
                return Conflict(new { message = "税局登录状态已失效，请先重新登录电子税务局。" });
            }

            return Ok(new TaxPortalBrowserTicketDto
            {
                Ticket = _handoffs.Issue(handoff),
                Url = request.LandingUrl,
                ExpiresInSeconds = (int)TaxPortalBrowserHandoffStore.Ttl.TotalSeconds
            });
        }

        /// <summary>税费种认定取数。</summary>
        [HttpPost("tax-kinds")]
        public async Task<TaxKindsResultDto> FetchTaxKinds([FromBody] FetchTaxKindsRequest request, CancellationToken cancellationToken) =>
            await _portal.FetchTaxKindsAsync(KeyOf(request), request.Profile, cancellationToken);

        /// <summary>申报记录取数（按属期）。</summary>
        [HttpPost("declarations")]
        public async Task<TaxDeclarationsResultDto> FetchDeclarations([FromBody] FetchDeclarationsRequest request, CancellationToken cancellationToken) =>
            await _portal.FetchDeclarationsAsync(KeyOf(request), request.Year, request.Month, cancellationToken);

        /// <summary>申报表查询取数（按申报日期）。</summary>
        [HttpPost("declaration-reports")]
        public async Task<TaxDeclarationsResultDto> FetchDeclarationReports(
            [FromBody] FetchDeclarationReportsRequest request,
            CancellationToken cancellationToken) =>
            await _portal.FetchDeclarationReportsAsync(KeyOf(request), request.DeclareFrom, request.DeclareTo, cancellationToken);

        /// <summary>未申报情况探查。</summary>
        [HttpPost("probe-undeclared")]
        public async Task<TaxDeclarationsResultDto> ProbeUndeclared([FromBody] SessionKeyRequest request, CancellationToken cancellationToken) =>
            await _portal.ProbeUndeclaredAsync(KeyOf(request), cancellationToken);

        /// <summary>缴款信息取数。</summary>
        [HttpPost("payments")]
        public async Task<TaxPaymentsResultDto> FetchPayments([FromBody] FetchPaymentsRequest request, CancellationToken cancellationToken) =>
            await _portal.FetchPaymentsAsync(KeyOf(request), request.From, request.To, cancellationToken);

        /// <summary>应缴税款取数。</summary>
        [HttpPost("payables")]
        public async Task<TaxPayablesResultDto> FetchPayables([FromBody] FetchPayablesRequest request, CancellationToken cancellationToken) =>
            await _portal.FetchPayablesAsync(KeyOf(request), request.Year, request.Month, cancellationToken);

        /// <summary>已开具完税证明取数。</summary>
        [HttpPost("certificates")]
        public async Task<TaxCertificatesResultDto> FetchIssuedCertificates(
            [FromBody] FetchIssuedCertificatesRequest request,
            CancellationToken cancellationToken) =>
            await _portal.FetchIssuedCertificatesAsync(KeyOf(request), request.From, request.To, cancellationToken);

        /// <summary>发起个税（自然人电子税务局）登录。</summary>
        [HttpPost("iit/login")]
        public TaxPortalLoginStatusDto StartIitLogin([FromBody] StartIitLoginRequest request) =>
            _portal.StartIitLogin(KeyOf(request), request.Mode, request.Account, request.Password);

        /// <summary>回填个税登录的短信验证码。</summary>
        [HttpPost("iit/login/verify")]
        public async Task<TaxPortalLoginStatusDto> VerifyIit([FromBody] VerifyRequest request, CancellationToken cancellationToken) =>
            await _portal.VerifyIitAsync(KeyOf(request), request.Code, cancellationToken);

        /// <summary>个税人员报送取数。</summary>
        [HttpPost("iit/personnel")]
        public async Task<TaxIitPersonnelResultDto> FetchIitPersonnel([FromBody] FetchIitPersonnelRequest request, CancellationToken cancellationToken) =>
            await _portal.FetchIitPersonnelAsync(KeyOf(request), request.CompanyName, cancellationToken);

        /// <summary>个税专项附加扣除取数。</summary>
        [HttpPost("iit/deductions")]
        public async Task<TaxIitDeductionResultDto> FetchIitDeductions([FromBody] FetchIitDeductionsRequest request, CancellationToken cancellationToken) =>
            await _portal.FetchIitDeductionsAsync(KeyOf(request), request.CompanyName, cancellationToken);

        /// <summary>个税报表申报记录取数。</summary>
        [HttpPost("iit/filings")]
        public async Task<TaxIitFilingResultDto> FetchIitFilings([FromBody] FetchIitFilingsRequest request, CancellationToken cancellationToken) =>
            await _portal.FetchIitFilingsAsync(KeyOf(request), request.CompanyName, request.Start, request.End, cancellationToken);

        /// <summary>个税缴税记录取数。</summary>
        [HttpPost("iit/payments")]
        public async Task<TaxIitPaymentResultDto> FetchIitPayments([FromBody] FetchIitPaymentsRequest request, CancellationToken cancellationToken) =>
            await _portal.FetchIitPaymentsAsync(
                KeyOf(request),
                request.CompanyName,
                request.DateField,
                request.Start,
                request.End,
                cancellationToken);

        /// <summary>一键取票：按税号与开票日期区间查全量发票，落库由主 API 的 Invoices 模块完成。</summary>
        [HttpPost("invoices")]
        public async Task<TaxInvoiceFetchResultDto> FetchInvoices([FromBody] FetchInvoicesRequest request, CancellationToken cancellationToken) =>
            await _portal.FetchInvoicesAsync(
                KeyOf(request),
                request.OwnTaxpayerNumber,
                request.Start,
                request.End,
                cancellationToken);

        /// <summary>诊断：个税页面加解密路径探查。</summary>
        [HttpPost("debug/iit-plain")]
        public async Task<object> DebugIitPlain([FromBody] DebugIitPlainRequest request, CancellationToken cancellationToken) =>
            await _portal.DebugIitPlainAsync(KeyOf(request), request.CompanyName, request.Menu, cancellationToken);

        /// <summary>诊断：任意税局页面路径探查。</summary>
        [HttpPost("debug/explore")]
        public async Task<object> Explore([FromBody] ExploreGatewayRequest request, CancellationToken cancellationToken) =>
            await _portal.ExploreAsync(KeyOf(request), request.Request, cancellationToken);

        /// <summary>诊断：取票接口报文抓取。</summary>
        [HttpPost("debug/invoice-query")]
        public async Task<object> DebugInvoiceQuery([FromBody] DebugInvoiceQueryRequest request, CancellationToken cancellationToken) =>
            await _portal.DebugInvoiceQueryAsync(
                KeyOf(request),
                request.Start,
                request.End,
                cancellationToken,
                request.ResetFilters);

        /// <summary>本机税务助手用一次性票据换回浏览器登录态。</summary>
        [HttpPost("handoff/redeem")]
        public ActionResult<TaxPortalBrowserHandoffDto> RedeemHandoff([FromBody] RedeemBrowserHandoffRequest request)
        {
            var handoff = _handoffs.Redeem(request?.Ticket);
            return handoff is null
                ? BadRequest(new { message = "登录态票据已失效，请回到网页重新点击「一键登录电子税务局」。" })
                : Ok(handoff);
        }
    }
}
