namespace YunCai.Modules.Announcements.Domain;

/// <summary>
/// 平台公告：由系统管理员发布，支持多种展示位（顶部横幅 / 登录弹窗 / 右上角公告栏）。
/// 不挂账套，面向全体登录用户。生效区间为空表示不限起止；未发布的公告任何展示位都不出现。
/// </summary>
public class Announcement
{
    public const int MaxTitleLength = 200;
    public const int MaxContentLength = 5000;

    public Guid Id { get; private set; }

    public string Title { get; private set; } = string.Empty;

    public string Content { get; private set; } = string.Empty;

    /// <summary>展示位（位标志组合）。</summary>
    public AnnouncementDisplayMode DisplayModes { get; private set; }

    /// <summary>是否已发布（上架）。未发布则不展示。</summary>
    public bool IsPublished { get; private set; }

    /// <summary>生效开始时间（UTC），为空表示立即生效。</summary>
    public DateTime? StartAt { get; private set; }

    /// <summary>生效结束时间（UTC），为空表示长期有效。</summary>
    public DateTime? EndAt { get; private set; }

    /// <summary>排序优先级，越大越靠前。</summary>
    public int Priority { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public DateTime UpdatedAt { get; private set; }

    private Announcement() { }

    /// <summary>新建公告。</summary>
    public static Announcement Create(
        string title,
        string content,
        AnnouncementDisplayMode displayModes,
        DateTime? startAt,
        DateTime? endAt,
        int priority,
        bool isPublished)
    {
        var now = DateTime.UtcNow;
        var entity = new Announcement
        {
            Id = Guid.NewGuid(),
            CreatedAt = now,
            UpdatedAt = now,
        };
        entity.ApplyFields(title, content, displayModes, startAt, endAt, priority);
        entity.IsPublished = isPublished;
        return entity;
    }

    /// <summary>编辑公告内容（含发布状态，管理端表单一次性提交）。</summary>
    public void Update(
        string title,
        string content,
        AnnouncementDisplayMode displayModes,
        DateTime? startAt,
        DateTime? endAt,
        int priority,
        bool isPublished)
    {
        ApplyFields(title, content, displayModes, startAt, endAt, priority);
        IsPublished = isPublished;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>上架 / 下架。</summary>
    public void SetPublished(bool published)
    {
        IsPublished = published;
        UpdatedAt = DateTime.UtcNow;
    }

    private void ApplyFields(
        string title,
        string content,
        AnnouncementDisplayMode displayModes,
        DateTime? startAt,
        DateTime? endAt,
        int priority)
    {
        var trimmedTitle = (title ?? string.Empty).Trim();
        var trimmedContent = (content ?? string.Empty).Trim();

        if (trimmedTitle.Length is < 1 or > MaxTitleLength)
            throw new ArgumentException($"标题需要 1～{MaxTitleLength} 个字符。");
        if (trimmedContent.Length is < 1 or > MaxContentLength)
            throw new ArgumentException($"内容需要 1～{MaxContentLength} 个字符。");
        if (displayModes == 0)
            throw new ArgumentException("请至少选择一个展示位。");
        if (startAt.HasValue && endAt.HasValue && endAt.Value <= startAt.Value)
            throw new ArgumentException("结束时间需晚于开始时间。");

        Title = trimmedTitle;
        Content = trimmedContent;
        DisplayModes = displayModes;
        StartAt = startAt;
        EndAt = endAt;
        Priority = priority;
    }
}
