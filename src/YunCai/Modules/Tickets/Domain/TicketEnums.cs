namespace YunCai.Modules.Tickets.Domain;

/// <summary>工单分类。</summary>
public enum TicketCategory
{
    /// <summary>功能需求 / 建议</summary>
    Feature = 0,

    /// <summary>问题反馈 / Bug</summary>
    Bug = 1,

    /// <summary>使用咨询</summary>
    Question = 2,

    /// <summary>其他</summary>
    Other = 3,
}

/// <summary>工单状态。</summary>
public enum TicketStatus
{
    /// <summary>待处理（用户已提交，管理员尚未响应）</summary>
    Pending = 0,

    /// <summary>处理中（管理员已认领）</summary>
    InProgress = 1,

    /// <summary>已回复（管理员给出答复，等待用户确认）</summary>
    Replied = 2,

    /// <summary>已关闭</summary>
    Closed = 3,
}
