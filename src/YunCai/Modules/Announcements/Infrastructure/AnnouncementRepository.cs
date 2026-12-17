using Microsoft.EntityFrameworkCore;
using YunCai.Modules.Announcements.Domain;
using YunCai.SharedKernel.Infrastructure.Data;

namespace YunCai.Modules.Announcements.Infrastructure;

public class AnnouncementRepository : IAnnouncementRepository
{
    private readonly AppDbContext _context;

    public AnnouncementRepository(AppDbContext context)
    {
        _context = context;
    }

    public Announcement? FindById(Guid id) => _context.Announcements.SingleOrDefault(a => a.Id == id);

    public IReadOnlyList<Announcement> GetAll()
        => _context.Announcements.AsNoTracking()
            .OrderByDescending(a => a.Priority)
            .ThenByDescending(a => a.CreatedAt)
            .ToList();

    public IReadOnlyList<Announcement> GetActive(DateTime now)
        => _context.Announcements.AsNoTracking()
            .Where(a => a.IsPublished
                        && (a.StartAt == null || a.StartAt <= now)
                        && (a.EndAt == null || a.EndAt >= now))
            .OrderByDescending(a => a.Priority)
            .ThenByDescending(a => a.CreatedAt)
            .ToList();

    public void Add(Announcement announcement) => _context.Announcements.Add(announcement);

    public void Remove(Announcement announcement) => _context.Announcements.Remove(announcement);

    public void AddRead(AnnouncementRead read) => _context.AnnouncementReads.Add(read);

    public IReadOnlyCollection<Guid> GetReadIds(string userId)
        => _context.AnnouncementReads.AsNoTracking()
            .Where(r => r.UserId == userId)
            .Select(r => r.AnnouncementId)
            .ToList();

    public bool HasRead(Guid announcementId, string userId)
        => _context.AnnouncementReads.Any(r => r.AnnouncementId == announcementId && r.UserId == userId);

    public void SaveChanges() => _context.SaveChanges();
}
