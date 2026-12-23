using System.IdentityModel.Tokens.Jwt;
using YunCai.Modules.AccountSets.Application;
using YunCai.SharedKernel.Infrastructure.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace YunCai.Modules.AccountSets.Api
{
    /// <summary>
    /// 账套复制接口：先预览复制范围与各表行数，再复制进一个全新账套。
    /// 属高权限操作——只允许账套管理员，实际复制还需二次身份确认。
    /// 路由须用 accountSetId 供账套访问过滤器识别；源账套即路由里的 {accountSetId}。
    /// </summary>
    [ApiController]
    [Route("accountsets/{accountSetId:guid}/copy")]
    [Authorize]
    [RequireAccountSetAdmin]
    public class AccountSetCopyController : ControllerBase
    {
        private readonly AccountSetCopyService _copyService;
        private readonly AccountSetCopyJobRunner _jobRunner;

        public AccountSetCopyController(AccountSetCopyService copyService, AccountSetCopyJobRunner jobRunner)
        {
            _copyService = copyService;
            _jobRunner = jobRunner;
        }

        private string? CurrentUserId => User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;

        private string? CurrentPhone => User.FindFirst("phone")?.Value;

        private string CurrentDisplayName => User.FindFirst("displayName")?.Value ?? "账套管理员";

        /// <summary>预览复制规模（各表将复制的行数、锁定的启用期间）。</summary>
        [HttpPost("preview")]
        public async Task<ActionResult<CopyPreviewDto>> Preview(
            Guid accountSetId, [FromBody] CopyAccountSetRequest request, CancellationToken cancellationToken)
        {
            try
            {
                return Ok(await _copyService.PreviewAsync(accountSetId, request, cancellationToken));
            }
            catch (AccountSetCopyException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>执行复制。新建目标账套并复制配置 / 业务数据；需账套管理员 + 二次验证。</summary>
        [HttpPost]
        [RequireStepUp]
        public async Task<ActionResult<CopyAccountSetResultDto>> Copy(
            Guid accountSetId, [FromBody] CopyAccountSetRequest request, CancellationToken cancellationToken)
        {
            if (CurrentUserId is not { } userId)
            {
                return Unauthorized();
            }

            try
            {
                return Ok(await _copyService.CopyAsync(
                    accountSetId, request, userId, CurrentPhone, CurrentDisplayName, cancellationToken: cancellationToken));
            }
            catch (AccountSetCopyException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>
        /// 提交一次异步复制：立刻返回作业标识，后台执行，页面轮询 copy/jobs/{jobId} 看进度。
        /// 大账套走这条，避免同步请求被网关超时掐断。需账套管理员 + 二次验证。
        /// </summary>
        [HttpPost("jobs")]
        [RequireStepUp]
        public ActionResult<CopyJobDto> Submit(Guid accountSetId, [FromBody] CopyAccountSetRequest request)
        {
            if (CurrentUserId is not { } userId)
            {
                return Unauthorized();
            }

            // 参数级校验在提交前挡掉，避免起一个注定失败的后台作业。
            if (string.IsNullOrWhiteSpace(request.Name))
            {
                return BadRequest(new { message = "请填写新账套名称。" });
            }

            var snapshot = _jobRunner.Submit(accountSetId, request, userId, CurrentPhone, CurrentDisplayName);
            return Accepted(snapshot);
        }

        /// <summary>轮询复制作业进度与结果。仅作业归属者（同来源账套 + 同提交人）可见。</summary>
        [HttpGet("jobs/{jobId:guid}")]
        public ActionResult<CopyJobDto> GetJob(Guid accountSetId, Guid jobId)
        {
            if (CurrentUserId is not { } userId)
            {
                return Unauthorized();
            }

            var snapshot = _jobRunner.Get(jobId, accountSetId, userId);
            return snapshot is null
                ? NotFound(new { message = "该复制任务不存在、已失效（可能服务重启），或不属于当前账套。" })
                : Ok(snapshot);
        }

        /// <summary>重试一个失败的复制作业（用原参数重新入队）。仅归属者可触发，需二次验证。</summary>
        [HttpPost("jobs/{jobId:guid}/retry")]
        [RequireStepUp]
        public ActionResult<CopyJobDto> Retry(Guid accountSetId, Guid jobId)
        {
            if (CurrentUserId is not { } userId)
            {
                return Unauthorized();
            }

            var snapshot = _jobRunner.Retry(jobId, accountSetId, userId);
            return snapshot is null
                ? BadRequest(new { message = "找不到该任务、它不属于当前账套，或当前不可重试。" })
                : Accepted(snapshot);
        }
    }
}
