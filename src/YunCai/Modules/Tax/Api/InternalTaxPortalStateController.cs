using YunCai.TaxGateway.Contracts;
using YunCai.Modules.Tax.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace YunCai.Modules.Tax.Api
{
    /// <summary>
    /// 税局登录态的内部读写接口：数据库只属于主站，拆出去的税局服务（Playwright + Chromium）
    /// 不连库，登录推进、闲置回收这些后台流程要落登录态时回调这里。
    ///
    /// 不走用户 JWT，改用双方约定的内部共享密钥（YunCai:TaxGateway:InternalKey）认证；
    /// nginx 只反代 /api，这个前缀不会外露，也不进 OpenAPI 契约。
    /// </summary>
    [ApiController]
    [Route("Internal/TaxPortalState")]
    [AllowAnonymous]
    [ApiExplorerSettings(IgnoreApi = true)]
    public class InternalTaxPortalStateController : ControllerBase
    {
        private readonly TaxPortalSessionStore _sessions;
        private readonly IConfiguration _config;

        public InternalTaxPortalStateController(TaxPortalSessionStore sessions, IConfiguration config)
        {
            _sessions = sessions;
            _config = config;
        }

        /// <summary>读取某个「账套 + 用户 + 通道」的登录态明文。</summary>
        [HttpPost("load")]
        public async Task<ActionResult<TaxPortalStateLoadResponse>> Load(
            [FromBody] TaxPortalStateLoadRequest request,
            CancellationToken cancellationToken)
        {
            if (!Authorized())
            {
                return Unauthorized();
            }

            var key = new TaxPortalSessionKey(request.AccountSetId, request.UserId, request.Kind);
            var state = await _sessions.LoadAsync(key, cancellationToken);
            return Ok(new TaxPortalStateLoadResponse { State = state });
        }

        /// <summary>保存税局服务刷新出来的登录态（加密后落库）。</summary>
        [HttpPost("save")]
        public async Task<IActionResult> Save(
            [FromBody] TaxPortalStateSaveRequest request,
            CancellationToken cancellationToken)
        {
            if (!Authorized())
            {
                return Unauthorized();
            }

            if (string.IsNullOrWhiteSpace(request.StorageState))
            {
                return BadRequest(new { message = "storageState 不能为空。" });
            }

            var key = new TaxPortalSessionKey(request.AccountSetId, request.UserId, request.Kind);
            await _sessions.SaveAsync(key, request.StorageState, request.HomeUrl, cancellationToken);
            return NoContent();
        }

        /// <summary>作废登录态存档（退出登录、会话被清理）。</summary>
        [HttpPost("delete")]
        public async Task<IActionResult> Delete(
            [FromBody] TaxPortalStateDeleteRequest request,
            CancellationToken cancellationToken)
        {
            if (!Authorized())
            {
                return Unauthorized();
            }

            var key = new TaxPortalSessionKey(request.AccountSetId, request.UserId, request.Kind);
            await _sessions.DeleteAsync(key, cancellationToken);
            return NoContent();
        }

        private bool Authorized()
        {
            var expected = _config["YunCai:TaxGateway:InternalKey"];
            if (string.IsNullOrWhiteSpace(expected))
            {
                // 没配密钥说明这套部署根本没启用税局服务，接口一律拒绝。
                return false;
            }

            var provided = Request.Headers[TaxGatewayAuth.HeaderName].ToString();
            return TaxGatewayAuth.KeyMatches(provided, expected);
        }
    }
}
