using YunCai.Modules.Announcements.Domain;

namespace YunCai.Modules.Announcements.Application;

/// <summary>平台公告业务逻辑：管理端增删改查与上下架，用户端按展示位取生效公告及已读状态。</summary>
public sealed class AnnouncementService
{
    private readonly IAnnouncementRepository _repo;

    public AnnouncementService(IAnnouncementRepository repo)
    {
        _repo = repo;
    }

    // —— 管理端 ——

    public IReadOnlyList<AnnouncementAdminDto> ListAll()
        => _repo.GetAll().Select(ToAdmin).ToList();

    public AnnouncementAdminDto? Create(AnnouncementRequest request)
    {
        var entity = Announcement.Create(
            request.Title, request.Content, request.DisplayModes,
            request.StartAt, request.EndAt, request.Priority, request.IsPublished);
        _repo.Add(entity);
        _repo.SaveChanges();
        return ToAdmin(entity);
    }

    public AnnouncementAdminDto? Update(Guid id, AnnouncementRequest request)
    {
        var entity = _repo.FindById(id);
        if (entity == null) return null;
        entity.Update(
            request.Title, request.Content, request.DisplayModes,
            request.StartAt, request.EndAt, request.Priority, request.IsPublished);
        _repo.SaveChanges();
        return ToAdmin(entity);
    }

    public bool SetPublished(Guid id, bool published)
    {
        var entity = _repo.FindById(id);
        if (entity == null) return false;
        entity.SetPublished(published);
        _repo.SaveChanges();
        return true;
    }

    public bool Delete(Guid id)
    {
        var entity = _repo.FindById(id);
        if (entity == null) return false;
        _repo.Remove(entity);
        _repo.SaveChanges();
        return true;
    }

    // —— 用户端 ——

    /// <summary>指定展示位的生效公告（顶部横幅 / 登录弹窗共用），不含已读状态。</summary>
    public IReadOnlyList<ActiveAnnouncementDto> GetActiveForMode(AnnouncementDisplayMode mode)
    {
        var now = DateTime.UtcNow;
        return _repo.GetActive(now)
            .Where(a => a.DisplayModes.HasFlag(mode))
            .Select(a => ToActive(a, null))
            .ToList();
    }

    /// <summary>右上角公告栏列表（每条带已读状态）。</summary>
    public IReadOnlyList<ActiveAnnouncementDto> GetBellList(string userId)
    {
        var now = DateTime.UtcNow;
        var read = _repo.GetReadIds(userId);
        return _repo.GetActive(now)
            .Where(a => a.DisplayModes.HasFlag(AnnouncementDisplayMode.Bell))
            .Select(a => ToActive(a, read.Contains(a.Id)))
            .ToList();
    }

    /// <summary>标记某条公告为当前用户已读（幂等）。</summary>
    public void MarkRead(Guid id, string userId)
    {
        if (_repo.HasRead(id, userId)) return;
        _repo.AddRead(AnnouncementRead.Create(id, userId));
        _repo.SaveChanges();
    }

    private static AnnouncementAdminDto ToAdmin(Announcement a) => new(
        a.Id, a.Title, a.Content, a.DisplayModes, a.IsPublished,
        a.StartAt, a.EndAt, a.Priority, a.CreatedAt, a.UpdatedAt);

    private static ActiveAnnouncementDto ToActive(Announcement a, bool? isRead) => new(
        a.Id, a.Title, a.Content, a.DisplayModes, a.StartAt, a.EndAt, a.Priority, a.CreatedAt, isRead);
}
