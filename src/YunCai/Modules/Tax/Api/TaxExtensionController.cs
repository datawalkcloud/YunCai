using System.Security.Claims;
using System.IdentityModel.Tokens.Jwt;
using YunCai.TaxGateway.Contracts;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Tax.Domain;
using YunCai.Modules.Tax.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace YunCai.Modules.Tax.Api
{
    /// <summary>
    /// 浏览器插件通道入口（设计文档第 4 节）。分两类身份：
    ///
    /// 网页侧 [Authorize]，路由带 accountSetId，由全局 AccountSetAccessFilter 校验账套归属：
    ///   session/ticket  换取一次性票据，转交插件
    ///   tasks           创建取数任务
    ///   tasks/{id}/status  查询状态与原始报文
    ///   plugin/presence 查询插件是否在线（通道降级用）
    ///
    /// 插件侧 [AllowAnonymous]（插件没有云财登录态），凭一次性票据换短期 token、再凭 token 办事：
    ///   session/exchange / tasks/poll / tasks/{id}/progress / tasks/{id}/result / plugin/heartbeat
    ///   tasks/{id}/waiting-environment（环境没准备好，等续跑）
    ///   portal-url（按账套报税地区给出税局首页，插件据此自动开页面）
    ///   所有 token 都绑定「账套 + 用户」，插件只能操作票据签发时的那一份数据。
    ///
    /// 写操作（operations）属于 P3/P4，未实现：未经合规确认不做任何申报 / 缴款写端点。
    /// </summary>
    [ApiController]
    [Route("[controller]")]
    public class TaxExtensionController : ControllerBase
    {
        private readonly TaxExtensionSessionStore _sessions;
        private readonly TaxExtensionTaskStore _tasks;
        private readonly TaxExtensionPresenceStore _presence;
        private readonly IAccountSetRepository _accountSets;

        public TaxExtensionController(
            TaxExtensionSessionStore sessions,
            TaxExtensionTaskStore tasks,
            TaxExtensionPresenceStore presence,
            IAccountSetRepository accountSets)
        {
            _sessions = sessions;
            _tasks = tasks;
            _presence = presence;
            _accountSets = accountSets;
        }

        /// <summary>当前登录用户标识；JWT 由 [Authorize] 保护。</summary>
        private string CurrentUserId =>
            User.FindFirstValue(JwtRegisteredClaimNames.Sub)
            ?? User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.Identity?.Name
            ?? string.Empty;

        // ---------- 网页侧：需要云财登录态 ----------

        /// <summary>网页换取一次性票据，交给插件启动会话。</summary>
        [HttpPost("{accountSetId:guid}/session/ticket")]
        [Authorize]
        public ActionResult<TaxExtensionTicketDto> IssueTicket(
            Guid accountSetId,
            [FromBody] TaxExtensionTicketRequest request,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(request?.ExtensionId))
            {
                return BadRequest(new { message = "缺少插件扩展 ID。" });
            }

            var ticket = _sessions.IssueTicket(accountSetId, CurrentUserId, request.ExtensionId, DateTimeOffset.UtcNow);
            return Ok(ticket);
        }

        /// <summary>网页创建一条取数任务，落库后等插件领取。</summary>
        [HttpPost("{accountSetId:guid}/tasks")]
        [Authorize]
        public async Task<ActionResult<TaxExtensionTaskStatusDto>> CreateTask(
            Guid accountSetId,
            [FromBody] TaxExtensionCreateTaskRequest request,
            CancellationToken cancellationToken)
        {
            if (request is null || string.IsNullOrWhiteSpace(request.Payload))
            {
                return BadRequest(new { message = "任务参数不能为空。" });
            }

            var task = await _tasks.CreateAsync(accountSetId, CurrentUserId, request.Kind, request.Payload, cancellationToken);
            return Ok(ToStatusDto(task));
        }

        /// <summary>网页查询任务状态与原始报文；越权（账套/用户不符）返回 404。</summary>
        [HttpGet("{accountSetId:guid}/tasks/{taskId:guid}/status")]
        [Authorize]
        public async Task<ActionResult<TaxExtensionTaskStatusDto>> GetTaskStatus(
            Guid accountSetId,
            Guid taskId,
            CancellationToken cancellationToken)
        {
            var task = await _tasks.FindForUserAsync(taskId, accountSetId, CurrentUserId, cancellationToken);
            return task is null ? NotFound() : Ok(ToStatusDto(task));
        }

        /// <summary>
        /// 网页查插件是否在线：决定这条取数走插件通道还是回落到 Playwright 通道。
        /// 插件没装、被企业策略禁掉、浏览器刚重启都会导致不在线——这时必须能兜底。
        /// </summary>
        [HttpGet("{accountSetId:guid}/plugin/presence")]
        [Authorize]
        public ActionResult<TaxExtensionPresenceDto> GetPresence(
            Guid accountSetId,
            CancellationToken cancellationToken)
        {
            var (online, lastSeenAt, version) = _presence.Get(accountSetId, CurrentUserId, DateTimeOffset.UtcNow);
            return Ok(new TaxExtensionPresenceDto(online, lastSeenAt, version));
        }

        // ---------- 插件侧：无云财登录态，凭票据 / token ----------

        /// <summary>插件用一次性票据换短期 token；票据过期、扩展 ID 不符都返回 400。</summary>
        [HttpPost("session/exchange")]
        [AllowAnonymous]
        public ActionResult<TaxExtensionTokenDto> Exchange(
            [FromBody] TaxExtensionExchangeRequest request,
            CancellationToken cancellationToken)
        {
            var token = _sessions.RedeemTicket(request?.Ticket, request?.ExtensionId, DateTimeOffset.UtcNow);
            return token is null
                ? BadRequest(new { message = "插件会话票据已失效，请在网页上重新发起。" })
                : Ok(token);
        }

        /// <summary>插件领任务；token 决定能领「哪个账套 + 哪个用户」的任务。</summary>
        [HttpPost("tasks/poll")]
        [AllowAnonymous]
        public async Task<ActionResult<IReadOnlyList<TaxExtensionTaskDto>>> Poll(
            [FromBody] TaxExtensionPollRequest request,
            CancellationToken cancellationToken)
        {
            var session = _sessions.ValidateToken(request?.Token, DateTimeOffset.UtcNow);
            if (session is null)
            {
                return Unauthorized(new { message = "插件会话已过期，请在网页上重新发起。" });
            }

            var tasks = await _tasks.ClaimAsync(session.AccountSetId, session.UserId, request?.MaxTasks ?? 1, cancellationToken);
            return Ok(tasks.Select(t => new TaxExtensionTaskDto(
                t.Id, t.AccountSetId, t.Kind, t.Payload, t.IdempotencyKey, t.CreatedAt)).ToList());
        }

        /// <summary>插件查自己的任务历史；token 决定能看「哪个账套 + 哪个用户」的任务。</summary>
        [HttpPost("tasks/list")]
        [AllowAnonymous]
        public async Task<ActionResult<IReadOnlyList<TaxExtensionTaskStatusDto>>> ListTasks(
            [FromBody] TaxExtensionTaskListRequest request,
            CancellationToken cancellationToken)
        {
            var session = _sessions.ValidateToken(request?.Token, DateTimeOffset.UtcNow);
            if (session is null)
            {
                return Unauthorized(new { message = "插件会话已过期，请在网页上重新发起。" });
            }

            var tasks = await _tasks.ListForUserAsync(
                session.AccountSetId, session.UserId, request?.Take ?? 20, cancellationToken);
            return Ok(tasks.Select(ToStatusDto).ToList());
        }

        /// <summary>插件上报阶段性进度；只能操作 token 归属范围内的任务。</summary>
        [HttpPost("tasks/{taskId:guid}/progress")]
        [AllowAnonymous]
        public async Task<IActionResult> ReportProgress(
            Guid taskId,
            [FromBody] TaxExtensionProgressRequest request,
            CancellationToken cancellationToken)
        {
            var session = _sessions.ValidateToken(request?.Token, DateTimeOffset.UtcNow);
            if (session is null)
            {
                return Unauthorized(new { message = "插件会话已过期。" });
            }

            var task = await _tasks.FindForUserAsync(taskId, session.AccountSetId, session.UserId, cancellationToken);
            if (task is null)
            {
                return NotFound(new { message = "任务不存在或不属于当前会话。" });
            }

            await _tasks.UpdateSuggestionAsync(task, request?.Message, cancellationToken);
            return Ok(new TaxExtensionAckDto(taskId, true));
        }

        /// <summary>
        /// 插件上报「环境未就绪」：没有税局页面，或页面停在登录/验证环节。
        /// 任务转入 waiting_environment——不是失败，等用户把环境准备好后插件能重新领走续跑。
        /// </summary>
        [HttpPost("tasks/{taskId:guid}/waiting-environment")]
        [AllowAnonymous]
        public async Task<IActionResult> ReportWaitingEnvironment(
            Guid taskId,
            [FromBody] TaxExtensionWaitingEnvironmentRequest request,
            CancellationToken cancellationToken)
        {
            var session = _sessions.ValidateToken(request?.Token, DateTimeOffset.UtcNow);
            if (session is null)
            {
                return Unauthorized(new { message = "插件会话已过期。" });
            }

            var task = await _tasks.FindForUserAsync(taskId, session.AccountSetId, session.UserId, cancellationToken);
            if (task is null)
            {
                return NotFound(new { message = "任务不存在或不属于当前会话。" });
            }

            await _tasks.MarkWaitingEnvironmentAsync(task, request?.Message, cancellationToken);
            return Ok(new TaxExtensionAckDto(taskId, true));
        }

        /// <summary>
        /// 插件问「该打开哪个税局页面」：按账套里保存的报税地区解析出该省的电子税务局首页。
        /// 地区表在契约层（TaxPortalRegions），前后端共用一份口径，插件不必自己维护地区映射。
        /// </summary>
        [HttpPost("portal-url")]
        [AllowAnonymous]
        public async Task<ActionResult<TaxExtensionPortalUrlDto>> GetPortalUrl(
            [FromBody] TaxExtensionPortalUrlRequest request,
            CancellationToken cancellationToken)
        {
            var session = _sessions.ValidateToken(request?.Token, DateTimeOffset.UtcNow);
            if (session is null)
            {
                return Unauthorized(new { message = "插件会话已过期。" });
            }

            var accountSet = await _accountSets.GetByIdAsync(session.AccountSetId, cancellationToken);
            var region = accountSet?.TaxRegion?.Trim();
            // 一键取票（kind=Invoices）落在数电发票平台 dppt 的「全量发票查询」页，
            // 与企业门户 etax 是不同子域、不同登录态；其余种类仍回 etax 首页。
            var url = request?.Kind == (int)TaxExtensionTaskKind.Invoices
                ? TaxPortalRegions.ResolveInvoiceQueryUrl(region)
                : TaxPortalRegions.ResolveEtaxHomeUrl(region);
            return Ok(new TaxExtensionPortalUrlDto(url, string.IsNullOrEmpty(region) ? null : region));
        }

        /// <summary>
        /// 插件回传结果。按 taskId + 幂等键去重：重复回传返回 accepted=false，不覆盖已有结果。
        /// </summary>
        [HttpPost("tasks/{taskId:guid}/result")]
        [AllowAnonymous]
        public async Task<ActionResult<TaxExtensionAckDto>> SubmitResult(
            Guid taskId,
            [FromBody] TaxExtensionResultRequest request,
            CancellationToken cancellationToken)
        {
            var session = _sessions.ValidateToken(request?.Token, DateTimeOffset.UtcNow);
            if (session is null)
            {
                return Unauthorized(new { message = "插件会话已过期。" });
            }

            var task = await _tasks.FindForUserAsync(taskId, session.AccountSetId, session.UserId, cancellationToken);
            if (task is null)
            {
                return NotFound(new { message = "任务不存在或不属于当前会话。" });
            }

            if (string.IsNullOrWhiteSpace(request?.IdempotencyKey)
                || !string.Equals(request.IdempotencyKey, task.IdempotencyKey, StringComparison.Ordinal))
            {
                return BadRequest(new { message = "幂等键不匹配，拒绝回传。" });
            }

            var accepted = await _tasks.CompleteAsync(task, request, cancellationToken);
            return Ok(new TaxExtensionAckDto(taskId, accepted));
        }

        /// <summary>
        /// 插件检测到税局首页已登录后静默回传纳税信用等级。插件没有云财 JWT，凭票据换到的短期 token 定位账套；
        /// 回传的纳税人识别号必须与账套一致才写入，避免把别家企业的等级记到当前账套。
        /// </summary>
        [HttpPost("tax-credit-grade")]
        [AllowAnonymous]
        public async Task<ActionResult<TaxExtensionCreditGradeAckDto>> SaveTaxCreditGrade(
            [FromBody] TaxExtensionCreditGradeRequest request,
            CancellationToken cancellationToken)
        {
            var session = _sessions.ValidateToken(request?.Token, DateTimeOffset.UtcNow);
            if (session is null)
            {
                return Unauthorized(new { message = "插件会话已过期。" });
            }

            var accountSet = await _accountSets.GetByIdAsync(session.AccountSetId, cancellationToken);
            if (accountSet is null)
            {
                return NotFound();
            }

            var expectedTaxpayer = accountSet.TaxpayerNumber?.Trim().ToUpperInvariant() ?? string.Empty;
            var actualTaxpayer = request?.TaxpayerNumber?.Trim().ToUpperInvariant() ?? string.Empty;
            if (actualTaxpayer.Length != 18
                || !actualTaxpayer.All(c => char.IsAsciiDigit(c) || (c >= 'A' && c <= 'Z'))
                || !string.Equals(expectedTaxpayer, actualTaxpayer, StringComparison.Ordinal))
            {
                return Ok(new TaxExtensionCreditGradeAckDto(false, accountSet.TaxCreditGrade));
            }

            try
            {
                accountSet.UpdateTaxCreditGrade(request!.TaxCreditGrade);
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }

            await _accountSets.SaveChangesAsync(cancellationToken);
            return Ok(new TaxExtensionCreditGradeAckDto(true, accountSet.TaxCreditGrade));
        }

        /// <summary>插件心跳：上报在线状态与版本，供网页判断走哪条通道。带 token 时按账套登记。</summary>
        [HttpPost("plugin/heartbeat")]
        [AllowAnonymous]
        public ActionResult<TaxExtensionHeartbeatDto> Heartbeat(
            [FromBody] TaxExtensionHeartbeatRequest request,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(request?.ExtensionId))
            {
                return BadRequest(new { message = "缺少插件扩展 ID。" });
            }

            var now = DateTimeOffset.UtcNow;

            // 带 token 才能定位到具体账套与用户：网页侧只关心自己账套下的那个插件。
            if (!string.IsNullOrWhiteSpace(request.Token))
            {
                var session = _sessions.ValidateToken(request.Token, now);
                if (session is not null)
                {
                    _presence.Touch(session.AccountSetId, session.UserId, request.Version ?? string.Empty, now);
                }
            }

            return Ok(new TaxExtensionHeartbeatDto(now, request.Version ?? string.Empty));
        }

        private static TaxExtensionTaskStatusDto ToStatusDto(TaxExtensionTask task) => new(
            task.Id,
            task.Kind,
            task.Status,
            task.Status switch
            {
                TaxExtensionTaskStatus.Succeeded => true,
                TaxExtensionTaskStatus.Failed => false,
                _ => null,
            },
            task.ResultJson,
            task.Suggestion,
            task.CreatedAt,
            task.FinishedAt);
    }
}
