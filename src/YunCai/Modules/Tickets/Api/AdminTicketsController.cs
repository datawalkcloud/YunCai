using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YunCai.Modules.Tickets.Application;
using YunCai.Modules.Tickets.Domain;

namespace YunCai.Modules.Tickets.Api;

/// <summary>
/// 工单管理接口（系统管理员）。查看所有工单、回复、变更状态。
/// </summary>
[ApiController]
[Route("admin/tickets")]
[Authorize(Policy = "SystemAdmin")]
public sealed class AdminTicketsController : ControllerBase
{
    private readonly TicketService _service;

    public AdminTicketsController(TicketService service)
    {
        _service = service;
    }

    /// <summary>查看所有工单列表，可按状态筛选。</summary>
    [HttpGet]
    public IActionResult List([FromQuery] TicketStatus? status)
    {
        var list = _service.GetAll(status);
        return Ok(list);
    }

    /// <summary>查看单个工单详情（含对话线程，不限归属）。</summary>
    [HttpGet("{id:guid}")]
    public IActionResult Get(Guid id)
    {
        var dto = _service.GetTicketAdmin(id);
        return dto == null ? NotFound() : Ok(dto);
    }

    /// <summary>回复工单（追加一条管理员消息）。</summary>
    [HttpPut("{id:guid}/reply")]
    public IActionResult Reply(Guid id, [FromBody] TicketMessageRequest request)
    {
        var dto = _service.Reply(id, request.Content);
        return dto == null ? NotFound() : Ok(dto);
    }

    /// <summary>标记工单为处理中。</summary>
    [HttpPut("{id:guid}/start")]
    public IActionResult Start(Guid id)
    {
        var dto = _service.StartProgress(id);
        return dto == null ? NotFound() : Ok(dto);
    }

    /// <summary>关闭工单。</summary>
    [HttpPut("{id:guid}/close")]
    public IActionResult Close(Guid id)
    {
        var dto = _service.Close(id);
        return dto == null ? NotFound() : Ok(dto);
    }
}
