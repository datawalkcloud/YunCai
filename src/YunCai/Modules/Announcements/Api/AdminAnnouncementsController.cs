using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YunCai.Modules.Announcements.Application;

namespace YunCai.Modules.Announcements.Api;

/// <summary>
/// 公告管理接口（系统管理员）：发布、编辑、上下架、删除平台公告。
/// </summary>
[ApiController]
[Route("admin/announcements")]
[Authorize(Policy = "SystemAdmin")]
public sealed class AdminAnnouncementsController : ControllerBase
{
    private readonly AnnouncementService _service;

    public AdminAnnouncementsController(AnnouncementService service)
    {
        _service = service;
    }

    /// <summary>查看全部公告。</summary>
    [HttpGet]
    public IActionResult List() => Ok(_service.ListAll());

    /// <summary>新建公告。</summary>
    [HttpPost]
    public IActionResult Create([FromBody] AnnouncementRequest request)
    {
        try
        {
            return Ok(_service.Create(request));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>编辑公告。</summary>
    [HttpPut("{id:guid}")]
    public IActionResult Update(Guid id, [FromBody] AnnouncementRequest request)
    {
        try
        {
            var dto = _service.Update(id, request);
            return dto == null ? NotFound() : Ok(dto);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>上架 / 下架公告。</summary>
    [HttpPut("{id:guid}/published")]
    public IActionResult SetPublished(Guid id, [FromQuery] bool published)
        => _service.SetPublished(id, published) ? NoContent() : NotFound();

    /// <summary>删除公告。</summary>
    [HttpDelete("{id:guid}")]
    public IActionResult Delete(Guid id)
        => _service.Delete(id) ? NoContent() : NotFound();
}
