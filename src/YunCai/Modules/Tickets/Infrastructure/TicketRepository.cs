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
}
