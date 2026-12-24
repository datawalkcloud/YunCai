using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using YunCai.Modules.AccountSets.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace YunCai.Modules.AccountSets.Api
{
    /// <summary>账套成员邀请接口：管理员发起 / 撤销，被邀请人登录后自助接受。</summary>
    [ApiController]
    [Authorize]
    public class InvitationsController : ControllerBase
    {
        private readonly InvitationService _invitationService;

        public InvitationsController(InvitationService invitationService)
        {
            _invitationService = invitationService;
        }

        private string? CurrentUserId =>
            User.FindFirstValue(JwtRegisteredClaimNames.Sub)
            ?? User.FindFirstValue(ClaimTypes.NameIdentifier);

        private string? CurrentPhone => User.FindFirstValue("phone");

        /// <summary>待接受邀请列表（管理员）。</summary>
        [HttpGet("accountsets/{accountSetId:guid}/invitations")]
        [RequireAccountSetAdmin]
        public async Task<ActionResult<IReadOnlyList<AccountSetInvitationDto>>> GetAll(Guid accountSetId, [FromQuery] bool pendingOnly, CancellationToken cancellationToken)
        {
            try
            {
                return Ok(await _invitationService.ListAsync(accountSetId, pendingOnly, cancellationToken));
            }
            catch (InvitationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>发起邀请（管理员）。</summary>
        [HttpPost("accountsets/{accountSetId:guid}/invitations")]
        [RequireAccountSetAdmin]
        public async Task<ActionResult<AccountSetInvitationDto>> Create(Guid accountSetId, [FromBody] CreateInvitationRequest request, CancellationToken cancellationToken)
        {
            try
            {
                var dto = await _invitationService.CreateAsync(accountSetId, request, CurrentUserId, cancellationToken);
                return CreatedAtAction(nameof(GetAll), new { accountSetId }, dto);
            }
            catch (InvitationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>撤销邀请（管理员）。</summary>
        [HttpDelete("accountsets/{accountSetId:guid}/invitations/{id:guid}")]
        [RequireAccountSetAdmin]
        public async Task<IActionResult> Cancel(Guid accountSetId, Guid id, CancellationToken cancellationToken)
        {
            try
            {
                await _invitationService.CancelAsync(accountSetId, id, cancellationToken);
                return NoContent();
            }
            catch (InvitationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>被邀请人接受邀请：核对令牌与登录手机号，登记为成员。返回账套标识供前端进入。</summary>
        [HttpPost("invitations/accept")]
        public async Task<ActionResult<object>> Accept([FromBody] AcceptInvitationRequest request, CancellationToken cancellationToken)
        {
            if (CurrentUserId is not { } userId)
            {
                return Unauthorized();
            }

            try
            {
                var result = await _invitationService.AcceptAsync(request.Token, userId, CurrentPhone, cancellationToken);
                return Ok(new { accountSetId = result.AccountSetId, roleName = result.RoleName });
            }
            catch (InvitationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }
    }
}
