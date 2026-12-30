using System.Security.Cryptography;
using System.Text;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Funds.Domain;

namespace YunCai.Modules.Funds.Application;

public sealed record BankConnectionInfo(string BankCode, string AccountNo, DateOnly From, DateOnly To);
public sealed record BankStatementRow(string Serial, string AccountNo, string Currency, DateOnly Date,
    string Summary, string? Counterparty, decimal Income, decimal Expense, string? Remark);
/// <summary>From/To 省略时沿用账套启用月至今天；传入时后端按所选范围再次校验流水日期。</summary>
public sealed record BankImportRequest(string BankCode, string AccountNo, IReadOnlyList<BankStatementRow> Rows,
    DateOnly? From = null, DateOnly? To = null);
public sealed record BankPreviewRow(BankStatementRow Row, bool AlreadyImported);
public sealed record BankImportResult(int Imported, int Skipped);

/// <summary>银行流水只进入指定资金日记账；预览不落库，确认时重新校验并原子登记。</summary>
public sealed class BankJournalService(IJournalRepository journals, IAccountSetRepository accountSets,
    IEntryCategoryRepository categories)
{
    public const int MaxRows = 10_000;

    public async Task<BankConnectionInfo> ConnectionAsync(Guid accountSetId, Guid journalId,
        DateOnly? from, DateOnly? to, CancellationToken ct)
        => (await LoadAsync(accountSetId, journalId, from, to, ct)).Info;

    public async Task<IReadOnlyList<BankPreviewRow>> PreviewAsync(Guid accountSetId, Guid journalId,
        BankImportRequest request, CancellationToken ct)
    {
        var (journal, info) = await LoadAsync(accountSetId, journalId, request.From, request.To, ct);
        return Plan(journal, info, request).Select(p => new BankPreviewRow(p.Row, p.Exists)).ToList();
    }

    public Task<BankImportResult> ImportAsync(Guid accountSetId, Guid journalId, BankImportRequest request,
        CancellationToken ct) => journals.ExecuteBankImportAsync(async () =>
    {
        var (journal, info) = await LoadAsync(accountSetId, journalId, request.From, request.To, ct);
        var plan = Plan(journal, info, request);
        var allCategories = await categories.GetAllAsync(accountSetId, ct);
        var pending = plan.Where(p => !p.Exists).Select(item =>
        {
            var row = item.Row;
            var category = JournalImportService.MatchCategory(allCategories,
                JournalImportService.MatchText(row.Summary, row.Remark), row.Income > 0)?.Name;
            return new BankJournalLine(row.Date, row.Summary, row.Income, row.Expense, category,
                row.Counterparty, row.Remark, row.Serial, item.Key);
        }).ToList();
        journal.AddBankEntries(pending);
        var count = pending.Count;
        if (count > 0) await journals.SaveChangesAsync(ct);
        return new BankImportResult(count, plan.Count - count);
    }, ct);

    private async Task<(Journal Journal, BankConnectionInfo Info)> LoadAsync(Guid accountSetId, Guid journalId,
        DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        var journal = await journals.GetByIdAsync(accountSetId, journalId, ct)
            ?? throw new JournalException("指定的日记账不存在。");
        if (journal.Type != JournalType.BankDeposit || !journal.IsEnabled)
            throw new JournalException("只有已启用的银行存款日记账可以使用银企互联。");
        if (journal.BankCode != BankCatalog.Hangzhou)
            throw new JournalException("目前银企互联仅支持杭州银行，请在资金账户设置中选择银行。");
        if (journal.Currency != Journal.DefaultCurrency)
            throw new JournalException("目前银企互联仅支持人民币账户。");
        var accountNo = Journal.NormalizeBankAccount(journal.BankAccountNo);
        if (accountNo.Length is < 6 or > 50 || !accountNo.All(char.IsAsciiDigit))
            throw new JournalException("请在资金账户设置中填写完整的银行账号。");
        var accountSet = await accountSets.GetByIdAsync(accountSetId, ct)
            ?? throw new JournalException("指定的账套不存在。");
        var minFrom = new DateOnly(accountSet.StartYear, accountSet.StartMonth, 1);
        var maxTo = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8));
        if (minFrom > maxTo) throw new JournalException("账套启用期间晚于今天，暂无可查询流水。");
        var effectiveFrom = from ?? minFrom;
        var effectiveTo = to ?? maxTo;
        if (effectiveFrom < minFrom || effectiveTo > maxTo || effectiveFrom > effectiveTo)
            throw new JournalException($"查询日期须在 {minFrom:yyyy-MM-dd} 至 {maxTo:yyyy-MM-dd} 之间，且开始日期不能晚于结束日期。");
        return (journal, new BankConnectionInfo(journal.BankCode, accountNo, effectiveFrom, effectiveTo));
    }

    private sealed record Planned(BankStatementRow Row, string Key, bool Exists);

    private static List<Planned> Plan(Journal journal, BankConnectionInfo info, BankImportRequest request)
    {
        if (request.BankCode != info.BankCode || Journal.NormalizeBankAccount(request.AccountNo) != info.AccountNo)
            throw new JournalException("资金账户的银行或账号已经变更，请重新查询。");
        if (request.Rows is null || request.Rows.Count > MaxRows)
            throw new JournalException("银行流水数量超过限制，请分批查询。");
        var existingKeys = journal.Entries.Where(e => e.BankImportKey is not null)
            .Select(e => e.BankImportKey!).ToHashSet(StringComparer.Ordinal);
        var existingSerials = journal.Entries.Where(e => e.BankImportKey is null && !string.IsNullOrWhiteSpace(e.TransactionNo))
            .ToLookup(e => e.TransactionNo!, StringComparer.Ordinal);
        var seen = new Dictionary<string, BankStatementRow>(StringComparer.Ordinal);
        var plan = new List<Planned>();
        foreach (var raw in request.Rows)
        {
            if (raw is null || string.IsNullOrWhiteSpace(raw.Serial) || raw.Serial.Trim().Length > JournalEntry.MaxTransactionNoLength
                || Journal.NormalizeBankAccount(raw.AccountNo) != info.AccountNo || raw.Currency != Journal.DefaultCurrency
                || raw.Date < info.From || raw.Date > info.To
                || string.IsNullOrWhiteSpace(raw.Summary) || raw.Summary.Trim().Length > 200
                || raw.Counterparty?.Length > 100 || raw.Remark?.Length > 200
                || !ValidAmount(raw.Income) || !ValidAmount(raw.Expense) || (raw.Income > 0) == (raw.Expense > 0))
                throw new JournalException("银行流水账号、币种、日期、摘要或金额无效，本次流水未导入。");
            var row = raw with { Serial = raw.Serial.Trim(), AccountNo = info.AccountNo, Summary = raw.Summary.Trim() };
            if (seen.TryGetValue(row.Serial, out var prior))
            {
                if (prior != row) throw new JournalException("银行返回相同流水号但内容不一致，请重新查询。");
                continue;
            }
            seen.Add(row.Serial, row);
            var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{info.BankCode}\n{info.AccountNo}\n{row.Serial}")));
            var exists = existingKeys.Contains(key);
            if (!exists && existingSerials.Contains(row.Serial))
            {
                // 兼容以前通过 Excel 登记且带银行流水号的记录；不覆盖历史流水。
                if (!existingSerials[row.Serial].Any(e => e.Date == row.Date && e.Income == row.Income && e.Expense == row.Expense))
                    throw new JournalException("账内存在相同银行流水号但日期或金额不一致，请先核对账内流水。");
                exists = true;
            }
            plan.Add(new Planned(row, key, exists));
        }
        return plan.OrderBy(p => p.Row.Date).ThenBy(p => p.Row.Serial, StringComparer.Ordinal).ToList();
    }

    private static bool ValidAmount(decimal amount) => amount >= 0 && amount < 10_000_000_000_000_000m
        && decimal.Round(amount, 2) == amount;
}
