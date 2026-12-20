using System.Security.Cryptography;
using System.Text.Json;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Invoices.Domain;

namespace YunCai.Modules.Invoices.Application;

/// <summary>
/// 发票生成凭证的试算规划：统一承载「可出票性判定 + 三档科目解析结果」与预览标识（Token）的计算，
/// 让预览、批量生成与单张出票共用同一套口径，避免前端展示的科目与最终出票不一致。
/// </summary>
internal static class InvoiceVoucherPlanner
{
    /// <summary>一张发票的试算结果。三档科目的解析错误分别保留，批量出票时据此给出可操作的失败原因。</summary>
    internal sealed record Suggestion(
        Invoice Invoice,
        bool Eligible,
        string? IneligibleReason,
        string? TemplateName,
        Account? Counter,
        string? CounterError,
        Account? Subject,
        string? SubjectError,
        Account? Tax,
        string? TaxError,
        string Reason)
    {
        public string? Error => CounterError ?? SubjectError ?? TaxError;
    }

    /// <summary>
    /// 预览标识：覆盖账套、发票内容与科目建议；任一项在确认前变化都会导致生成时校验失败并要求重新预览。
    /// 与凭证字 / 日期无关——日期落在已结账期间属于逐张出票失败，不要求重新匹配科目。
    /// </summary>
    internal static string Token(Guid accountSetId, IReadOnlyList<Suggestion> suggestions)
    {
        var rows = suggestions
            .OrderBy(s => s.Invoice.Id.ToString("N"), StringComparer.Ordinal)
            .Select(s => new
            {
                Id = s.Invoice.Id,
                Status = (int)s.Invoice.Status,
                s.Invoice.TotalAmount,
                s.Invoice.TotalTax,
                s.Invoice.IssueDate,
                s.TemplateName,
                Counter = s.Counter?.Id,
                Subject = s.Subject?.Id,
                Tax = s.Tax?.Id,
            })
            .ToList();
        var data = JsonSerializer.SerializeToUtf8Bytes(new { AccountSetId = accountSetId, Rows = rows });
        return Convert.ToHexString(SHA256.HashData(data));
    }

    internal static InvoiceVoucherPreviewDto ToDto(Suggestion s) => new()
    {
        InvoiceId = s.Invoice.Id,
        InvoiceNo = s.Invoice.InvoiceNo,
        PartnerName = s.Invoice.PartnerName,
        IssueDate = s.Invoice.IssueDate,
        Direction = (int)s.Invoice.Direction,
        Amount = s.Invoice.TotalAmount,
        Tax = s.Invoice.TotalTax,
        TotalWithTax = s.Invoice.TotalWithTax,
        Eligible = s.Eligible,
        IneligibleReason = s.IneligibleReason,
        TemplateName = s.TemplateName,
        CounterAccountId = s.Counter?.Id,
        SubjectAccountId = s.Subject?.Id,
        TaxAccountId = s.Tax?.Id,
        CounterAccountText = Text(s.Counter),
        SubjectAccountText = Text(s.Subject),
        TaxAccountText = Text(s.Tax),
        Reason = s.Reason,
    };

    private static string? Text(Account? account) => account is null ? null : $"{account.Code} {account.Name}";
}
