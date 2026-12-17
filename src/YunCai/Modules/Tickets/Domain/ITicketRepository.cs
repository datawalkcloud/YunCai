namespace YunCai.Modules.Tickets.Domain;

/// <summary>管理端列表的轻量投影行：在数据库侧完成 join / 计数 / 分页，避免逐条查询与加载完整对话。</summary>
public sealed record AdminTicketRow(
    Guid Id,
    string Title,
    TicketCategory Category,
    TicketStatus Status,
    string UserId,
    string? UserDisplayName,
    int MessageCount,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    /// <summary>最近一条尚未被管理员回复的用户消息时间；无则为 null。</summary>
    DateTime? WaitSince);

/// <summary>管理端按状态统计行。</summary>
public sealed record TicketStatusCounts(int Pending, int InProgress, int Replied, int Closed);

/// <summary>提交人历史工单投影行。</summary>
public sealed record TicketHistoryRow(Guid Id, string Title, TicketStatus Status, DateTime CreatedAt, DateTime UpdatedAt);

public interface ITicketRepository
{
    Ticket? FindById(Guid id);
    IReadOnlyList<Ticket> GetByUser(string userId);
    IReadOnlyList<Ticket> GetAll(TicketStatus? status = null);
    void Add(Ticket ticket);
    void SaveChanges();

    /// <summary>该用户名下「有管理员回复且未读」的工单数。</summary>
    int CountUserUnread(string userId);

    /// <summary>待处理（Pending）工单总数，供管理员角标。</summary>
    int CountPending();

    /// <summary>
    /// 管理端分页查询：数据库侧完成筛选（状态/分类/关键词）、排序与分页，投影为轻量行。
    /// 关键词命中工单标题、编号（GUID 片段）、提交人姓名（模糊）或手机号 / 登录名（精确）。
    /// </summary>
    (int Total, IReadOnlyList<AdminTicketRow> Rows) QueryAdminPage(
        TicketStatus? status, TicketCategory? category, string? keyword, int page, int pageSize);

    /// <summary>管理端各状态工单数量统计（可叠加分类 / 关键词过滤，与列表口径一致）。</summary>
    TicketStatusCounts CountByStatus(TicketCategory? category, string? keyword);

    /// <summary>提交人历史工单（排除当前工单），按最近更新倒序，取最近 limit 条。</summary>
    IReadOnlyList<TicketHistoryRow> GetRequesterHistory(string userId, Guid excludeTicketId, int limit);

    /// <summary>提交人全部工单数与未关闭工单数。</summary>
    (int Total, int Open) CountRequesterTickets(string userId);

    /// <summary>按手机号 / 登录名精确或姓名模糊反查用户 ID 集合，供列表关键词跨用户表匹配。</summary>
    IReadOnlyList<string> FindUserIdsByKeyword(string keyword);
}
