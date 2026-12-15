using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json;
using YunCai.Modules.Tickets.Application;
using YunCai.Modules.Tickets.Domain;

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

    /// <summary>提交新工单（支持随帖上传图片：multipart 表单 title/description/category + files；也兼容纯 JSON）。</summary>
    [HttpPost]
    [RequestSizeLimit(TicketAttachment.MaxBytes * TicketMessage.MaxAttachments)]
    public async Task<IActionResult> Create(CancellationToken cancellationToken)
    {
        var userId = CurrentUserId;
        CreateTicketRequest request;
        List<(string FileName, string? ContentType, byte[] Content)> images = new();

        if (Request.HasFormContentType)
        {
            var form = await Request.ReadFormAsync(cancellationToken);
            int.TryParse(form["category"].ToString(), out var category);
            request = new CreateTicketRequest(form["title"].ToString(), form["description"].ToString(), (TicketCategory)category);
            foreach (var file in form.Files)
            {
                using var buffer = new MemoryStream();
                await file.CopyToAsync(buffer, cancellationToken);
                images.Add((file.FileName, file.ContentType, buffer.ToArray()));
            }
        }
        else
        {
            request = await System.Text.Json.JsonSerializer.DeserializeAsync<CreateTicketRequest>(
                Request.Body, new System.Text.Json.JsonSerializerOptions(JsonSerializerDefaults.Web), cancellationToken)
                ?? new CreateTicketRequest(string.Empty, string.Empty, TicketCategory.Other);
        }

        try
        {
            var dto = _service.Create(userId, request, images);
            return Ok(dto);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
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

    /// <summary>在工单里追问 / 补充（支持随消息上传的图片：粘贴或附件，multipart 表单 content + files）。</summary>
    [HttpPost("{id:guid}/messages")]
    [RequestSizeLimit(TicketAttachment.MaxBytes * TicketMessage.MaxAttachments)]
    public async Task<IActionResult> AddMessage(Guid id, CancellationToken cancellationToken)
    {
        var userId = CurrentUserId;
        var (content, images) = await ReadFormAsync(Request, cancellationToken);
        var dto = _service.AddUserMessage(id, userId, content, images);
        return dto == null ? NotFound() : Ok(dto);
    }

    /// <summary>下载工单消息里的图片（仅提交人本人或管理员可取）。</summary>
    [HttpGet("{id:guid}/attachments/{attachmentId:guid}")]
    public async Task<IActionResult> DownloadAttachment(Guid id, Guid attachmentId, CancellationToken cancellationToken)
    {
        var isAdmin = string.Equals(User.FindFirst("sysadmin")?.Value, "true", StringComparison.OrdinalIgnoreCase);
        var attachment = await Task.Run(() => _service.GetAttachment(id, attachmentId, CurrentUserId, isAdmin), cancellationToken);
        return attachment == null ? NotFound() : File(attachment.Content, attachment.ContentType);
    }

    private string CurrentUserId =>
        User.FindFirst("sub")?.Value ?? User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value!;

    /// <summary>读取 multipart 表单里的文本与图片文件。</summary>
    internal static async Task<(string Content, List<(string FileName, string? ContentType, byte[] Content)>)> ReadFormAsync(
        HttpRequest request, CancellationToken cancellationToken)
    {
        var content = request.HasFormContentType ? (request.Form["content"].ToString() ?? string.Empty) : string.Empty;
        var images = new List<(string, string?, byte[])>();
        if (request.HasFormContentType)
        {
            foreach (var file in request.Form.Files)
            {
                using var buffer = new MemoryStream();
                await file.CopyToAsync(buffer, cancellationToken);
                images.Add((file.FileName, file.ContentType, buffer.ToArray()));
            }
        }
        return (content, images);
    }
}
