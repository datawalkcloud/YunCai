namespace YunCai.Modules.Announcements.Domain;

/// <summary>某用户对某条公告的已读记录，用于右上角公告栏的红点 / 未读数。</summary>
public class AnnouncementRead
{
    public Guid Id { get; private set; }

    public Guid AnnouncementId { get; private set; }

    public string UserId { get; private set; } = string.Empty;

    public DateTime ReadAt { get; private set; }

    private AnnouncementRead() { }

    public static AnnouncementRead Create(Guid announcementId, string userId)
    {
        return new AnnouncementRead
        {
            Id = Guid.NewGuid(),
            AnnouncementId = announcementId,
            UserId = userId,
            ReadAt = DateTime.UtcNow,
        };
    }
}
