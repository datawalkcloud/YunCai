using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YunCai.Modules.Announcements.Application;
using YunCai.Modules.Announcements.Domain;

namespace YunCai.Modules.Announcements.Api;

/// <summary>
/// 公告读取接口（已登录用户）：按展示位取生效公告，供顶部横幅 / 登录弹窗 / 右上角公告栏消费。
/// </summary>
[ApiController]
[Route("announcements")]
[Authorize]
public sealed class AnnouncementsController : ControllerBase
{
    private readonly AnnouncementService _service;

    public AnnouncementsController(AnnouncementService service)
    {
        _service = service;
    }

    /// <summary>顶部横幅生效公告。</summary>
    [HttpGet("banner")]
    public IActionResult Banner()
        => Ok(_service.GetActiveForMode(AnnouncementDisplayMode.TopBanner));

    /// <summary>登录成功后首页弹窗的生效公告。</summary>
    [HttpGet("login-modal")]
    public IActionResult LoginModal()
        => Ok(_service.GetActiveForMode(AnnouncementDisplayMode.LoginModal));

    /// <summary>右上角公告栏列表（每条带已读状态）。</summary>
    [HttpGet("bell")]
    public IActionResult Bell()
        => Ok(_service.GetBellList(CurrentUserId));

    /// <summary>标记某条公告为当前用户已读。</summary>
    [HttpPut("{id:guid}/read")]
    public IActionResult MarkRead(Guid id)
    {
        _service.MarkRead(id, CurrentUserId);
        return NoContent();
    }

    private string CurrentUserId =>
        User.FindFirst("sub")?.Value ?? User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value!;
}
