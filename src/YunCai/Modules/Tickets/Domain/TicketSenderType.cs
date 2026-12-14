namespace YunCai.Modules.Tickets.Domain;

/// <summary>工单内一条对话消息的发送方。</summary>
public enum TicketSenderType
{
    /// <summary>提交工单的用户。</summary>
    User = 0,

    /// <summary>平台管理员。</summary>
    Admin = 1,
}
