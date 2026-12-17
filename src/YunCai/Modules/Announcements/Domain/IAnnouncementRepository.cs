namespace YunCai.Modules.Announcements.Domain;

public interface IAnnouncementRepository
{
    Announcement? FindById(Guid id);

    /// <summary>全部公告（管理端），按优先级降序、创建时间降序。</summary>
    IReadOnlyList<Announcement> GetAll();

    /// <summary>当前生效（已发布且落在时间窗内）的公告，按优先级降序、创建时间降序。</summary>
    IReadOnlyList<Announcement> GetActive(DateTime now);

    void Add(Announcement announcement);

    void Remove(Announcement announcement);

    void AddRead(AnnouncementRead read);

    /// <summary>该用户已读的公告 id 集合。</summary>
    IReadOnlyCollection<Guid> GetReadIds(string userId);

    bool HasRead(Guid announcementId, string userId);

    void SaveChanges();
}
