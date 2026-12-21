using System.Security.Cryptography;
using System.Text.Json;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Invoices.Domain;
using YunCai.Modules.Vouchers.Domain;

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
        /// <summary>命中的统一凭证模板；正式出票时据此按取值来源 + 比例分摊多行。参与预览 Token 计算的内容见 <see cref="ComposedLines" />。</summary>
        public VoucherTemplate? Template { get; init; }

        /// <summary>模板成立时算出的完整分录行（科目 + 方向 + 金额 + 来源），供预览展示与 Token 核验；未成立为 null（走三档全额）。</summary>
        public IReadOnlyList<VoucherTemplate.VoucherTemplateAllocationLine>? ComposedLines { get; init; }

        public string? Error => CounterError ?? SubjectError ?? TaxError;
    }

    /// <summary>
    /// 预览标识：覆盖账套、发票内容、科目建议、模板分摊出的完整分录（科目 / 方向 / 金额 / 来源）与表头辅助核算。
    /// 任一项在确认前变化都会导致生成时校验失败并要求重新预览——包括他人改动了模板的比例 / 科目。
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
                s.Invoice.ProjectId,
                s.Invoice.DepartmentId,
                s.Invoice.EmployeeId,
                s.TemplateName,
                Counter = s.Counter?.Id,
                Subject = s.Subject?.Id,
                Tax = s.Tax?.Id,
                // 模板实际分摊出的每一行都进哈希：科目、方向、金额、来源任一变化都让令牌失效。
                Lines = s.ComposedLines is null
                    ? null
                    : s.ComposedLines
                        .Select(l => new { l.AccountId, l.IsDebit, l.Amount, Source = (int)l.Source, l.Summary })
                        .ToList(),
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
        Entries = s.ComposedLines is null
            ? null
            : s.ComposedLines
                .Select(l => new InvoiceVoucherEntryPreviewDto
                {
                    AccountId = l.AccountId,
                    IsDebit = l.IsDebit,
                    Amount = l.Amount,
                    Summary = l.Summary,
                    Source = (int)l.Source,
                })
                .ToList(),
    };

    private static string? Text(Account? account) => account is null ? null : $"{account.Code} {account.Name}";
}
