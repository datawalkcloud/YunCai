namespace YunCai.Modules.Tickets.Domain;

/// <summary>
/// 工单对话线程里的一条消息。开帖的标题+描述记在 Ticket 上，后续双方追问/回复都存这里。
/// 消息可附带图片（用户粘贴/上传或管理员回复时附带）。
/// </summary>
public class TicketMessage
{
    public const int MaxContentLength = 4000;
    public const int MaxAttachments = 9;

    public Guid Id { get; private set; }

    public Guid TicketId { get; private set; }

    public TicketSenderType Sender { get; private set; }

    public string Content { get; private set; } = string.Empty;

    public DateTime CreatedAt { get; private set; }

    private readonly List<TicketAttachment> _attachments = new();

    /// <summary>该消息附带的图片附件。</summary>
    public IReadOnlyCollection<TicketAttachment> Attachments => _attachments;

    private TicketMessage() { }

    /// <summary>
    /// 创建消息。文本与图片至少有一项（允许只发图）；文本仍受长度上限约束。
    /// <paramref name="images"/> 为 (文件名, MIME, 字节) 列表。
    /// </summary>
    public static TicketMessage Create(
        Guid ticketId,
        TicketSenderType sender,
        string content,
        IReadOnlyList<(string FileName, string? ContentType, byte[] Content)>? images = null)
    {
        var text = (content ?? string.Empty).Trim();
        if (text.Length > MaxContentLength)
            throw new ArgumentException($"消息不能超过 {MaxContentLength} 个字符。");

        var files = images ?? [];
        if (files.Count > MaxAttachments)
            throw new ArgumentException($"一条消息最多 {MaxAttachments} 张图片。");
        if (text.Length < 1 && files.Count < 1)
            throw new ArgumentException("消息内容或图片至少填一项。");

        var message = new TicketMessage
        {
            Id = Guid.NewGuid(),
            TicketId = ticketId,
            Sender = sender,
            Content = text,
            CreatedAt = DateTime.UtcNow,
        };

        foreach (var (fileName, contentType, bytes) in files)
        {
            message._attachments.Add(TicketAttachment.Create(ticketId, message.Id, fileName, contentType, bytes));
        }

        return message;
    }
}
