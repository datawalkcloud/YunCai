namespace YunCai.Modules.Uninvoiced.Domain
{
    /// <summary>无票业务附件元数据投影（不含文件内容），用于列表与详情展示。</summary>
    public sealed record UninvoicedAttachmentInfo(
        Guid Id,
        Guid DocId,
        string FileName,
        string ContentType,
        long SizeBytes,
        DateTimeOffset UploadedAt);
}
