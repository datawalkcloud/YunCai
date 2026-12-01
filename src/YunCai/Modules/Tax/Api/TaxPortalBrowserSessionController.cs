using YunCai.TaxGateway.Contracts;
using YunCai.Modules.Tax.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace YunCai.Modules.Tax.Api
{
    /// <summary>
    /// 本机税务助手兑换浏览器会话票据的入口。
    /// 助手没有云财登录态，所以匿名开放；安全性由票据保证：32 字节随机、2 分钟过期、只可兑换一次，
    /// 且导出的内容只包含税局域名下的 Cookie 与 localStorage。
    ///
    /// 票据由税局服务（跑浏览器的那个进程）签发，兑换只能回到它那里，主站只转发。
    /// </summary>
    [ApiController]
    [Route("[controller]")]
    [AllowAnonymous]
    public class TaxPortalBrowserSessionController : ControllerBase
    {
        private const string InvalidTicketMessage = "登录态票据已失效，请回到网页重新点击「一键登录电子税务局」。";

        private readonly TaxPortalService _portal;

        public TaxPortalBrowserSessionController(TaxPortalService portal)
        {
            _portal = portal;
        }

        /// <summary>用网页转交的票据换回浏览器登录态；票据随即作废。</summary>
        [HttpPost("redeem")]
        public async Task<ActionResult<TaxPortalBrowserHandoffDto>> Redeem(
            [FromBody] TaxPortalBrowserTicketRedeemRequest request,
            CancellationToken cancellationToken)
        {
            if (!_portal.IsConfigured)
            {
                return BadRequest(new { message = InvalidTicketMessage });
            }

            var handoff = await _portal.RedeemBrowserHandoff(request?.Ticket, cancellationToken);
            if (handoff is null)
            {
                return BadRequest(new { message = InvalidTicketMessage });
            }

            return Ok(handoff);
        }
    }
}
