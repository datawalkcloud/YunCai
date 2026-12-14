namespace YunCai.Modules.Tickets.Domain;

/// <summary>
/// 工单对话线程里的一条消息。开帖的标题+描述记在 Ticket 上，后续双方追问/回复都存这里。
/// </summary>
public class TicketMessage
{
    public const int MaxContentLength = 4000;

    public Guid Id { get; private set; }

    public Guid TicketId { get; private set; }

    public TicketSenderType Sender { get; private set; }

    public string Content { get; private set; } = string.Empty;

    public DateTime CreatedAt { get; private set; }

    private TicketMessage() { }

    public static TicketMessage Create(Guid ticketId, TicketSenderType sender, string content)
    {
        var text = (content ?? string.Empty).Trim();
        if (text.Length is < 1 or > MaxContentLength)
            throw new ArgumentException($"消息需要 1～{MaxContentLength} 个字符。");

        return new TicketMessage
        {
            Id = Guid.NewGuid(),
            TicketId = ticketId,
            Sender = sender,
            Content = text,
            CreatedAt = DateTime.UtcNow,
        };
    }
}
