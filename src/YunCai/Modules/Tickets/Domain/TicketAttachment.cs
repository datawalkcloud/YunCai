namespace YunCai.Modules.Tickets.Domain;

/// <summary>
/// 工单消息的图片附件：随消息一起留存（用户粘贴/上传，或管理员回复时附带）。
/// 内容以二进制存储，删除工单/消息时级联清理。仅用于工单沟通截图，非账套业务附件。
/// </summary>
public class TicketAttachment
{
    /// <summary>单张图片字节上限（5MB）。</summary>
    public const long MaxBytes = 5 * 1024 * 1024;

    public Guid Id { get; private set; }

    public Guid TicketId { get; private set; }

    /// <summary>所属消息标识。</summary>
    public Guid MessageId { get; private set; }

    public string FileName { get; private set; } = string.Empty;

    public string ContentType { get; private set; } = string.Empty;

    public long SizeBytes { get; private set; }

    public byte[] Content { get; private set; } = [];

    public DateTime UploadedAt { get; private set; }

    private TicketAttachment() { }

    /// <summary>创建图片附件。仅接受图片类型，空内容或超限直接拒绝。</summary>
    public static TicketAttachment Create(Guid ticketId, Guid messageId, string fileName, string? contentType, byte[] content)
    {
        if (content is null || content.Length == 0)
            throw new ArgumentException("图片内容为空。");
        if (content.Length > MaxBytes)
            throw new ArgumentException("单张图片不超过 5MB。");

        var mime = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType.Trim();
        if (!mime.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("工单附件仅支持图片。");

        var name = string.IsNullOrWhiteSpace(fileName) ? "图片" : fileName.Trim();
        if (name.Length > 200)
            name = name[..200];

        return new TicketAttachment
        {
            Id = Guid.NewGuid(),
            TicketId = ticketId,
            MessageId = messageId,
            FileName = name,
            ContentType = mime,
            SizeBytes = content.Length,
            Content = content,
            UploadedAt = DateTime.UtcNow,
        };
    }
}
