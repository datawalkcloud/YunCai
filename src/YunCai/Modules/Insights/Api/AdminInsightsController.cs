using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YunCai.Modules.Inights.Application;

namespace YunCai.Modules.Inights.Api;

/// <summary>
/// 平台运营报表（系统管理员）：用户增长、活跃度、账套增长、功能热度、活跃账套榜。
/// </summary>
[ApiController]
[Route("admin/insights")]
[Authorize(Policy = "SystemAdmin")]
public sealed class AdminInsightsController : ControllerBase
{
    private readonly InsightsService _service;

    public AdminInsightsController(InsightsService service)
    {
        _service = service;
    }

    /// <summary>运营看板总览。<paramref name="range"/> 支持 7 / 30 / 90 天，默认 7 天。
    /// <paramref name="refresh"/> 为兼容前端手动刷新参数保留，服务端无结果缓存，始终实时聚合。</summary>
    [HttpGet("overview")]
    public async Task<ActionResult<InsightsOverviewDto>> Overview(
        [FromQuery] int range = 7,
        [FromQuery] bool refresh = false,
        CancellationToken cancellationToken = default)
    {
        _ = refresh;
        return Ok(await _service.GetOverviewAsync(range, cancellationToken));
    }
}
