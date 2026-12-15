namespace YunCai.Modules.Tickets.Domain;

/// <summary>
/// 通用工单：用户提交需求/建议/问题反馈，与管理员之间支持多轮对话（消息线程）。
/// 不挂账套，以登录用户为维度。开帖用 Title+Description，后续双方消息存 Messages。
/// </summary>
public class Ticket
{
    public const int MaxTitleLength = 200;
    public const int MaxDescriptionLength = 4000;

    public Guid Id { get; private set; }

    /// <summary>提交人用户 ID。</summary>
    public required string UserId { get; init; }

    public string Title { get; private set; } = string.Empty;

    public string Description { get; private set; } = string.Empty;

    public TicketCategory Category { get; private set; }

    public TicketStatus Status { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public DateTime UpdatedAt { get; private set; }

    /// <summary>提交人上次查看工单的时间；晚于它的管理员消息视为未读，用于红点提示。</summary>
    public DateTime UserLastReadAt { get; private set; }

    private readonly List<TicketMessage> _messages = new();

    /// <summary>对话消息线程（按创建时间）。</summary>
    public IReadOnlyCollection<TicketMessage> Messages => _messages;

    private Ticket() { }

    /// <summary>创建新工单。</summary>
    public static Ticket Create(string userId, string title, string description, TicketCategory category)
    {
        var trimmedTitle = (title ?? string.Empty).Trim();
        var trimmedDesc = (description ?? string.Empty).Trim();

        if (trimmedTitle.Length is < 1 or > MaxTitleLength)
            throw new ArgumentException($"标题需要 1～{MaxTitleLength} 个字符。");
        if (trimmedDesc.Length is < 1 or > MaxDescriptionLength)
            throw new ArgumentException($"描述需要 1～{MaxDescriptionLength} 个字符。");

        var now = DateTime.UtcNow;
        return new Ticket
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Title = trimmedTitle,
            Description = trimmedDesc,
            Category = category,
            Status = TicketStatus.Pending,
            CreatedAt = now,
            UpdatedAt = now,
            UserLastReadAt = now,
        };
    }

    /// <summary>提交人打开工单：把已读位置推到当前时间，清除用户侧未读。</summary>
    public void MarkRead()
    {
        var now = DateTime.UtcNow;
        if (now > UserLastReadAt)
            UserLastReadAt = now;
    }

    /// <summary>管理员回复：追加一条管理员消息（可带图片），置为已回复。</summary>
    public void AdminReply(string content, IReadOnlyList<(string FileName, string? ContentType, byte[] Content)>? images = null)
    {
        _messages.Add(TicketMessage.Create(Id, TicketSenderType.Admin, content, images));
        Status = TicketStatus.Replied;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>用户追问 / 补充：追加一条用户消息（可带图片）。已回复或已关闭的工单被追问后重新置为待处理（需再答复）。</summary>
    public void UserFollowUp(string content, IReadOnlyList<(string FileName, string? ContentType, byte[] Content)>? images = null)
    {
        _messages.Add(TicketMessage.Create(Id, TicketSenderType.User, content, images));
        if (Status is TicketStatus.Replied or TicketStatus.Closed)
            Status = TicketStatus.Pending;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>管理员开始处理。</summary>
    public void StartProgress()
    {
        if (Status is TicketStatus.Replied or TicketStatus.Closed)
            throw new InvalidOperationException("该工单已回复或已关闭，无需再标记处理中。");

        Status = TicketStatus.InProgress;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>关闭工单。</summary>
    public void Close()
    {
        if (Status == TicketStatus.Closed)
            return;

        Status = TicketStatus.Closed;
        UpdatedAt = DateTime.UtcNow;
    }
}
