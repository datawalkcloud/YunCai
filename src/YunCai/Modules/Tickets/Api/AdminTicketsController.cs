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

    /// <summary>管理端分页列表：服务端筛选 / 排序 / 分页，仅返回轻量列表项。</summary>
    [HttpGet("page")]
    public IActionResult Page(
        [FromQuery] TicketStatus? status,
        [FromQuery] TicketCategory? category,
        [FromQuery] string? keyword,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
        => Ok(_service.GetAdminPaged(status, category, keyword, page, pageSize));

    /// <summary>管理端状态统计卡片数量（可叠加分类 / 关键词，口径与列表一致）。</summary>
    [HttpGet("summary")]
    public IActionResult Summary([FromQuery] TicketCategory? category, [FromQuery] string? keyword)
        => Ok(_service.GetAdminSummary(category, keyword));

    /// <summary>按工单反查提交人资料（手机号脱敏，附带历史工单计数）。</summary>
    [HttpGet("{id:guid}/requester")]
    public IActionResult Requester(Guid id)
    {
        var dto = _service.GetRequester(id);
        return dto == null ? NotFound() : Ok(dto);
    }

    /// <summary>按权限查看提交人完整手机号；调用会单独审计，日志不记录号码明文。</summary>
    [HttpGet("{id:guid}/requester/phone")]
    public IActionResult RequesterPhone(Guid id)
    {
        var phone = _service.GetRequesterPhone(id);
        return phone == null ? NotFound() : Ok(new { phone });
    }

    /// <summary>提交人历史工单（排除当前工单），默认最近 5 条。</summary>
    [HttpGet("{id:guid}/requester/history")]
    public IActionResult RequesterHistory(Guid id, [FromQuery] int limit = 5)
        => Ok(_service.GetRequesterHistory(id, limit));

    /// <summary>查看单个工单详情（含对话线程，不限归属）。</summary>
    [HttpGet("{id:guid}")]
    public IActionResult Get(Guid id)
    {
        var dto = _service.GetTicketAdmin(id);
        return dto == null ? NotFound() : Ok(dto);
    }

    /// <summary>回复工单（追加一条管理员消息，支持随回复上传的图片：multipart 表单 content + files）。</summary>
    [HttpPut("{id:guid}/reply")]
    [RequestSizeLimit(TicketAttachment.MaxBytes * TicketMessage.MaxAttachments)]
    public async Task<IActionResult> Reply(Guid id, CancellationToken cancellationToken)
    {
        var (content, images) = await TicketsController.ReadFormAsync(Request, cancellationToken);
        var dto = _service.Reply(id, content, images);
        return dto == null ? NotFound() : Ok(dto);
    }

    /// <summary>下载工单消息里的图片（管理员可取任意工单）。</summary>
    [HttpGet("{id:guid}/attachments/{attachmentId:guid}")]
    public async Task<IActionResult> DownloadAttachment(Guid id, Guid attachmentId, CancellationToken cancellationToken)
    {
        var userId = User.FindFirst("sub")?.Value ?? User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? string.Empty;
        var attachment = await Task.Run(() => _service.GetAttachment(id, attachmentId, userId, isAdmin: true), cancellationToken);
        return attachment == null ? NotFound() : File(attachment.Content, attachment.ContentType);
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
