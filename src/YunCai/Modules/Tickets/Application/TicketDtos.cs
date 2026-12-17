using YunCai.Modules.Tickets.Domain;

namespace YunCai.Modules.Tickets.Application;

/// <summary>提交工单请求。</summary>
public sealed record CreateTicketRequest(
    string Title,
    string Description,
    TicketCategory Category);

/// <summary>追加对话消息请求（管理员回复 / 用户追问共用，纯文本场景）。图片走 multipart 表单，不用本 DTO。</summary>
public sealed record TicketMessageRequest(string Content);

/// <summary>工单消息的图片附件（下载用 id + 展示用元信息，不含字节）。</summary>
public sealed record TicketAttachmentDto(Guid Id, string FileName, string ContentType, long SizeBytes);

/// <summary>红点汇总 DTO。</summary>
/// <param name="UserUnread">提交人名下「有管理员回复且未读」的工单数。</param>
/// <param name="AdminPending">待处理工单总数；仅系统管理员返回，否则为 null。</param>
public sealed record TicketSummaryDto(int UserUnread, int? AdminPending);

/// <summary>工单内一条对话消息 DTO。</summary>
public sealed record TicketMessageDto(
    TicketSenderType Sender,
    string Content,
    DateTime CreatedAt,
    IReadOnlyList<TicketAttachmentDto> Attachments);

/// <summary>工单输出 DTO（用户视角）。</summary>
public sealed record TicketDto(
    Guid Id,
    string Title,
    string Description,
    TicketCategory Category,
    TicketStatus Status,
    IReadOnlyList<TicketMessageDto> Messages,
    DateTime CreatedAt,
    DateTime UpdatedAt);

/// <summary>带提交人信息的工单 DTO（管理端用）。</summary>
public sealed record TicketAdminDto(
    Guid Id,
    string UserId,
    string? UserDisplayName,
    string Title,
    string Description,
    TicketCategory Category,
    TicketStatus Status,
    IReadOnlyList<TicketMessageDto> Messages,
    DateTime CreatedAt,
    DateTime UpdatedAt);

/// <summary>管理端工单列表项：轻量投影，不含完整对话与附件字节，供分页表格使用。</summary>
public sealed record TicketAdminListItemDto(
    Guid Id,
    string Title,
    TicketCategory Category,
    TicketStatus Status,
    string UserId,
    string? UserDisplayName,
    int MessageCount,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    /// <summary>最近一条「用户发出、管理员尚未回复」的消息时间；无则为 null，用于估算等待时长。</summary>
    DateTime? WaitSince);

/// <summary>管理端状态统计：各状态工单数量。</summary>
public sealed record TicketAdminSummaryDto(int Pending, int InProgress, int Replied, int Closed, int Total);

/// <summary>管理端提交人资料卡片（手机号默认脱敏；完整号码单独走授权接口）。不含密码哈希、令牌等敏感字段。</summary>
public sealed record TicketRequesterDto(
    string UserId,
    string DisplayName,
    string? MaskedPhone,
    bool IsActive,
    bool IsSystemAdmin,
    DateTime CreatedAt,
    DateTime? LastLoginAt,
    int TotalTicketCount,
    int OpenTicketCount);

/// <summary>提交人历史工单条目。</summary>
public sealed record TicketHistoryItemDto(
    Guid Id,
    string Title,
    TicketStatus Status,
    DateTime CreatedAt,
    DateTime UpdatedAt);

/// <summary>通用分页结果。</summary>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);
