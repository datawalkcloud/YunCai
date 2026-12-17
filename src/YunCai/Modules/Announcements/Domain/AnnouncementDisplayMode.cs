namespace YunCai.Modules.Announcements.Domain;

/// <summary>
/// 公告展示位（位标志，可组合）。一条公告可同时勾选多个展示位。
/// 数值与前端 <c>AnnouncementDisplayMode</c> 常量严格对齐。
/// </summary>
[Flags]
public enum AnnouncementDisplayMode
{
    /// <summary>顶部横幅。</summary>
    TopBanner = 1,

    /// <summary>登录成功后首页模态框。</summary>
    LoginModal = 2,

    /// <summary>右上角公告栏。</summary>
    Bell = 4,
}
