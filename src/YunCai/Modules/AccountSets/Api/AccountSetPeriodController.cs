using System.IdentityModel.Tokens.Jwt;
using YunCai.Modules.AccountSets.Application;
using YunCai.SharedKernel.Infrastructure.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace YunCai.Modules.AccountSets.Api
{
    /// <summary>
    /// 修改账套启用期间接口：先预览数据检查影响，再在服务端复核后落库。
    /// 属高危操作——只允许账套管理员，实际修改还需二次身份确认。
    /// 路由须用 accountSetId 供账套访问过滤器识别。
    /// </summary>
    [ApiController]
    [Route("accountsets/{accountSetId:guid}/start-period")]
    [Authorize]
    [RequireAccountSetAdmin]
    public class AccountSetPeriodController : ControllerBase
    {
        private readonly AccountSetPeriodService _periodService;

        public AccountSetPeriodController(AccountSetPeriodService periodService)
        {
            _periodService = periodService;
        }

        private string? CurrentUserId => User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;

        private string CurrentDisplayName => User.FindFirst("displayName")?.Value ?? "账套管理员";

        /// <summary>预览修改到指定启用期间的影响：结转结账闸门、最早业务期间、期初余额。</summary>
        [HttpPost("preview")]
        public async Task<ActionResult<StartPeriodPreviewDto>> Preview(
            Guid accountSetId, [FromBody] ChangeStartPeriodRequest request, CancellationToken cancellationToken)
        {
            try
            {
                return Ok(await _periodService.PreviewAsync(accountSetId, request.Year, request.Month, cancellationToken));
            }
            catch (AccountSetPeriodException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>执行修改启用期间。服务端重算检查，无阻断项才落库；需账套管理员 + 二次验证。</summary>
        [HttpPut]
        [RequireStepUp]
        public async Task<ActionResult<AccountSetDto>> Change(
            Guid accountSetId, [FromBody] ChangeStartPeriodRequest request, CancellationToken cancellationToken)
        {
            try
            {
                return Ok(await _periodService.ChangeAsync(
                    accountSetId, request.Year, request.Month,
                    CurrentUserId ?? string.Empty, CurrentDisplayName, cancellationToken));
            }
            catch (AccountSetPeriodException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }
    }
}
