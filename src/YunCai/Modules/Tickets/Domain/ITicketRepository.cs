namespace YunCai.Modules.Tickets.Domain;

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
}
