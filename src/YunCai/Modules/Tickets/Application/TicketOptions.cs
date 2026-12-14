namespace YunCai.Modules.Tickets.Application;

/// <summary>工单通知配置（复用企业微信机器人 webhook）。</summary>
public sealed class TicketOptions
{
    public const string SectionName = "YunCai:Ticket";
    public string? Webhook { get; set; }
}
