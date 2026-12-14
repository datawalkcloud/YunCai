using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YunCai.Modules.Tickets.Application;

namespace YunCai.Modules.Tickets.Api;

/// <summary>
/// 工单接口（已登录用户）。提交需求、查看自己的工单及处理进度。
/// </summary>
[ApiController]
[Route("tickets")]
[Authorize]
public sealed class TicketsController : ControllerBase
{
    private readonly TicketService _service;

    public TicketsController(TicketService service)
    {
        _service = service;
    }

    /// <summary>提交新工单。</summary>
    [HttpPost]
    public IActionResult Create([FromBody] CreateTicketRequest request)
    {
        var userId = User.FindFirst("sub")?.Value ?? User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value!;
        var dto = _service.Create(userId, request);
        return Ok(dto);
    }

    /// <summary>查看我的工单列表。</summary>
    [HttpGet]
    public IActionResult List()
    {
        var userId = User.FindFirst("sub")?.Value ?? User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value!;
        var list = _service.GetMyTickets(userId);
        return Ok(list);
    }

    /// <summary>红点汇总：未读回复数 +（管理员）待处理数。轮询用。</summary>
    [HttpGet("summary")]
    public IActionResult Summary()
    {
        var userId = User.FindFirst("sub")?.Value ?? User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value!;
        var isAdmin = string.Equals(User.FindFirst("sysadmin")?.Value, "true", StringComparison.OrdinalIgnoreCase);
        return Ok(_service.GetSummary(userId, isAdmin));
    }

    /// <summary>查看单个工单详情（含对话线程）。</summary>
    [HttpGet("{id:guid}")]
    public IActionResult Get(Guid id)
    {
        var userId = User.FindFirst("sub")?.Value ?? User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value!;
        var dto = _service.GetTicket(id, userId);
        return dto == null ? NotFound() : Ok(dto);
    }

    /// <summary>在工单里追问 / 补充。</summary>
    [HttpPost("{id:guid}/messages")]
    public IActionResult AddMessage(Guid id, [FromBody] TicketMessageRequest request)
    {
        var userId = User.FindFirst("sub")?.Value ?? User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value!;
        var dto = _service.AddUserMessage(id, userId, request.Content);
        return dto == null ? NotFound() : Ok(dto);
    }
}
