using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YunCai.Modules.Diagnostics.Application;

namespace YunCai.Modules.Diagnostics.Api;

/// <summary>
/// 异常日志查询接口（系统管理员）。数据由 Serilog 入库管线写入，这里只读。
/// </summary>
[ApiController]
[Route("admin/error-logs")]
[Authorize(Policy = "SystemAdmin")]
public sealed class AdminErrorLogsController : ControllerBase
{
    private readonly ErrorLogQueryService _service;

    public AdminErrorLogsController(ErrorLogQueryService service)
    {
        _service = service;
    }

    /// <summary>分页列表：时间窗（UTC）+ 级别 + 关键词（消息/异常模糊）+ 请求路径前缀，时间倒序。</summary>
    [HttpGet("page")]
    public async Task<IActionResult> Page(
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] string? level,
        [FromQuery] string? keyword,
        [FromQuery] string? path,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
        => Ok(await _service.PageAsync(from, to, level, keyword, path, page, pageSize, cancellationToken));

    /// <summary>单条详情（含完整异常堆栈）。</summary>
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Detail(Guid id, CancellationToken cancellationToken)
    {
        var dto = await _service.DetailAsync(id, cancellationToken);
        return dto == null ? NotFound() : Ok(dto);
    }
}
