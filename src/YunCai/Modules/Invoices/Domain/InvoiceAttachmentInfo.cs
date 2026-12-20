namespace YunCai.Modules.Invoices.Domain
{
    /// <summary>发票附件元数据投影（不含文件内容），用于列表与详情展示。</summary>
    public sealed record InvoiceAttachmentInfo(
        Guid Id,
        Guid InvoiceId,
        string FileName,
        string ContentType,
        long SizeBytes,
        DateTimeOffset UploadedAt);
}
