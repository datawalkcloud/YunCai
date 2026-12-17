using YunCai.Modules.Tickets.Domain;
using YunCai.SharedKernel.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace YunCai.Modules.Tickets.Infrastructure;

public class TicketRepository : ITicketRepository
{
    private readonly AppDbContext _context;

    public TicketRepository(AppDbContext context)
    {
        _context = context;
    }

    public Ticket? FindById(Guid id) => _context.Tickets.Include(t => t.Messages)
        .ThenInclude(m => m.Attachments)
        .SingleOrDefault(t => t.Id == id);

    public IReadOnlyList<Ticket> GetByUser(string userId)
        => _context.Tickets.AsNoTracking().Include(t => t.Messages)
            .Where(t => t.UserId == userId)
            .OrderByDescending(t => t.CreatedAt)
            .ToList();

    public IReadOnlyList<Ticket> GetAll(TicketStatus? status = null)
    {
        var query = _context.Tickets.AsNoTracking().Include(t => t.Messages).AsQueryable();
        if (status.HasValue)
            query = query.Where(t => t.Status == status.Value);
        return query.OrderByDescending(t => t.CreatedAt).ToList();
    }

    public void Add(Ticket ticket) => _context.Tickets.Add(ticket);

    public void SaveChanges() => _context.SaveChanges();

    public int CountUserUnread(string userId)
        => _context.Tickets
            .Where(t => t.UserId == userId)
            .Count(t => t.Messages.Any(m => m.Sender == TicketSenderType.Admin && m.CreatedAt > t.UserLastReadAt));

    public int CountPending()
        => _context.Tickets.Count(t => t.Status == TicketStatus.Pending);

    public (int Total, IReadOnlyList<AdminTicketRow> Rows) QueryAdminPage(
        TicketStatus? status, TicketCategory? category, string? keyword, int page, int pageSize)
    {
        var query = _context.Tickets.AsNoTracking().AsQueryable();
        if (status.HasValue)
            query = query.Where(t => t.Status == status.Value);
        if (category.HasValue)
            query = query.Where(t => t.Category == category.Value);

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var kw = keyword.Trim();
            var userIds = FindUserIdsByKeyword(kw);
            // Guid 文本化匹配在部分数据库上不支持 Contains，退化为仅在关键词形似 id 片段时参与；
            // 这里优先标题 + 提交人，编号匹配交给前端展示，服务端不做 guid 字符串 Contains 以保证可移植。
            query = query.Where(t =>
                t.Title.Contains(kw)
                || (userIds.Count > 0 && userIds.Contains(t.UserId)));
        }

        var total = query.Count();

        var rows = query
            // 待处理(0)→处理中(1)→已回复(2)→已关闭(3) 天然有序；同级内按提交时间升序，等待最久优先。
            .OrderBy(t => (int)t.Status)
            .ThenBy(t => t.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(t => new AdminTicketRow(
                t.Id,
                t.Title,
                t.Category,
                t.Status,
                t.UserId,
                _context.Users.Where(u => u.Id == t.UserId).Select(u => u.DisplayName).FirstOrDefault(),
                t.Messages.Count,
                t.CreatedAt,
                t.UpdatedAt,
                // 最近一条「其后没有管理员回复」的用户消息时间 = 等待起点。
                t.Messages
                    .Where(m => m.Sender == TicketSenderType.User
                        && !t.Messages.Any(a => a.Sender == TicketSenderType.Admin && a.CreatedAt > m.CreatedAt))
                    .Select(m => (DateTime?)m.CreatedAt)
                    .Max()))
            .ToList();

        return (total, rows);
    }

    public TicketStatusCounts CountByStatus(TicketCategory? category, string? keyword)
    {
        var query = _context.Tickets.AsNoTracking().AsQueryable();
        if (category.HasValue)
            query = query.Where(t => t.Category == category.Value);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var kw = keyword.Trim();
            var userIds = FindUserIdsByKeyword(kw);
            query = query.Where(t => t.Title.Contains(kw) || (userIds.Count > 0 && userIds.Contains(t.UserId)));
        }

        return new TicketStatusCounts(
            query.Count(t => t.Status == TicketStatus.Pending),
            query.Count(t => t.Status == TicketStatus.InProgress),
            query.Count(t => t.Status == TicketStatus.Replied),
            query.Count(t => t.Status == TicketStatus.Closed));
    }

    public IReadOnlyList<TicketHistoryRow> GetRequesterHistory(string userId, Guid excludeTicketId, int limit)
        => _context.Tickets.AsNoTracking()
            .Where(t => t.UserId == userId && t.Id != excludeTicketId)
            .OrderByDescending(t => t.UpdatedAt)
            .Take(limit)
            .Select(t => new TicketHistoryRow(t.Id, t.Title, t.Status, t.CreatedAt, t.UpdatedAt))
            .ToList();

    public (int Total, int Open) CountRequesterTickets(string userId)
    {
        var total = _context.Tickets.Count(t => t.UserId == userId);
        var open = _context.Tickets.Count(t => t.UserId == userId && t.Status != TicketStatus.Closed);
        return (total, open);
    }

    public IReadOnlyList<string> FindUserIdsByKeyword(string keyword)
    {
        var kw = keyword.Trim();
        if (kw.Length == 0) return [];
        return _context.Users.AsNoTracking()
            .Where(u => u.DisplayName.Contains(kw) || u.Phone == kw || u.Username == kw)
            .Select(u => u.Id)
            .ToList();
    }
}
