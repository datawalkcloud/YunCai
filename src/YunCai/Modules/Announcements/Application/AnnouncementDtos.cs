using YunCai.Modules.Announcements.Domain;

namespace YunCai.Modules.Announcements.Application;

/// <summary>新建 / 编辑公告请求（管理端表单一次性提交，含发布状态）。</summary>
public sealed record AnnouncementRequest(
    string Title,
    string Content,
    AnnouncementDisplayMode DisplayModes,
    DateTime? StartAt,
    DateTime? EndAt,
    int Priority,
    bool IsPublished);

/// <summary>管理端公告 DTO（全字段）。</summary>
public sealed record AnnouncementAdminDto(
    Guid Id,
    string Title,
    string Content,
    AnnouncementDisplayMode DisplayModes,
    bool IsPublished,
    DateTime? StartAt,
    DateTime? EndAt,
    int Priority,
    DateTime CreatedAt,
    DateTime UpdatedAt);

/// <summary>
/// 用户端展示用公告 DTO。
/// <paramref name="IsRead"/> 仅右上角公告栏列表填充，横幅 / 登录弹窗为 null。
/// </summary>
public sealed record ActiveAnnouncementDto(
    Guid Id,
    string Title,
    string Content,
    AnnouncementDisplayMode DisplayModes,
    DateTime? StartAt,
    DateTime? EndAt,
    int Priority,
    DateTime CreatedAt,
    bool? IsRead);
