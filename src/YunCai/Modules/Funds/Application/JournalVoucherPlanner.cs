using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Funds.Domain;
using YunCai.Modules.Vouchers.Domain;

namespace YunCai.Modules.Funds.Application;

/// <summary>在账套内为流水匹配对方科目，预览时只分配拟新建科目的编码。</summary>
internal static class JournalVoucherPlanner
{
    private sealed record Rule(
        JournalType? JournalType, bool IsIncome, string Parent, string Name, string[] Keywords, string[] Aliases);

    private static readonly Rule[] Rules =
    [
        new(JournalType.BankDeposit, false, "财务费用", "手续费",
            ["银行手续费", "转账手续费", "网银手续费", "银行账户管理费"], ["银行手续费"]),
        new(JournalType.BankDeposit, true, "财务费用", "存款利息收入",
            ["银行结息", "存款结息", "存款利息"], ["存款利息", "利息收入"]),
        new(null, false, "管理费用", "办公费",
            ["行政办公费", "行政办公用品", "管理部门办公费"], []),
        new(null, false, "管理费用", "差旅费",
            ["行政差旅费", "管理部门差旅费"], []),
        new(null, false, "销售费用", "差旅费",
            ["销售差旅费", "销售部门差旅费"], []),
        new(null, false, "销售费用", "业务招待费",
            ["销售招待费", "销售部门招待费"], ["招待费"]),
    ];

    internal sealed record Suggestion(JournalEntry Entry, Account? Account, ProposedAccount? NewAccount, string Reason)
    {
        /// <summary>命中的统一凭证模板（仅当按摘要/备注命中模板时非空），供多行按比例拆分出票。</summary>
        public VoucherTemplate? Template { get; init; }

        public JournalVoucherSuggestionDto ToDto() => new(
            Entry.Id, Entry.Sequence, Entry.Date, Entry.Summary, Entry.Income, Entry.Expense,
            Account?.Id, Account?.Code ?? NewAccount?.Code, Account?.Name ?? NewAccount?.Name,
            NewAccount is { } proposal ? $"{proposal.Parent.Code} {proposal.Parent.Name}" : null, Reason);
    }

    internal sealed record ProposedAccount(Account Parent, string Code, string Name);

    internal static bool CanUse(Account account) =>
        account.IsEnabled && account.IsLeaf && HasSimpleAccounting(account);

    /// <summary>
    /// 能否作为日记账出票的「对方科目」：普通末级科目直接可用；
    /// 外币核算科目仅当已启用「与日记账同一币别」时可用（数量/辅助核算科目仍排除，流水不承载这些附加信息）。
    /// 外币对方科目出票时会与货币资金行同样挂原币，保证两侧原币与本位币都平衡。
    /// </summary>
    internal static bool CanUseAsCounter(Account account, Guid? journalCurrencyId)
    {
        if (!account.IsEnabled || !account.IsLeaf)
        {
            return false;
        }

        if (account.IsQuantityAccounted || account.AssistTypes.Count > 0)
        {
            return false;
        }

        if (account.IsForeignCurrencyAccounted)
        {
            return journalCurrencyId is { } currencyId
                   && account.Currencies.Any(c => c.CurrencyId == currencyId);
        }

        return true;
    }

    private static bool HasSimpleAccounting(Account account) =>
        !account.IsQuantityAccounted && !account.IsForeignCurrencyAccounted && account.AssistTypes.Count == 0;

    internal static async Task<IReadOnlyList<Suggestion>> BuildAsync(
        AccountSet accountSet, Journal journal, IReadOnlyList<JournalEntry> entries,
        IReadOnlyDictionary<Guid, Account> accountsById, IReadOnlyList<EntryCategory> categories,
        IReadOnlyList<VoucherTemplate> templates,
        IVoucherRepository vouchers, CancellationToken cancellationToken)
    {
        var result = new List<Suggestion>(entries.Count);
        var proposals = new Dictionary<(Guid ParentId, string Name), ProposedAccount>();
        var usedCodes = accountsById.Values.Select(a => a.Code).ToHashSet(StringComparer.Ordinal);
        var otherAccounts = accountsById.Values.Where(a => a.Id != journal.AccountId).ToList();
        var scheme = AccountSet.ParseCodingScheme(accountSet.AccountCodingScheme);

        foreach (var entry in entries)
        {
            var isIncome = entry.Income > 0m;
            var type = isIncome ? EntryCategoryType.Income : EntryCategoryType.Expense;
            // 关键词匹配同时看摘要与备注（对齐成熟系统：模板靠摘要和备注关键词命中）。
            var text = MatchText(entry);

            // 优先按「摘要 + 备注」命中统一凭证模板：模板里非货币资金科目的那一行即对方科目；
            // 命中即把模板带到建议上，批量出票时若模板有多个非货币资金行则按取值比例拆成多行。
            var matchedTemplate = MatchTemplate(text, templates);
            if (matchedTemplate?.JournalCounterAccountId(journal.AccountId) is { } templateCounterId)
            {
                var templateAccount = accountsById.GetValueOrDefault(templateCounterId);
                if (templateAccount is not null && CanUseAsCounter(templateAccount, null))
                {
                    var multi = matchedTemplate.JournalSplitLines(journal.AccountId).Count >= 2;
                    var reason = multi
                        ? $"命中凭证模板「{matchedTemplate.Name}」（按取值比例拆分多行）"
                        : $"命中凭证模板「{matchedTemplate.Name}」";
                    result.Add(new Suggestion(entry, templateAccount, null, reason) { Template = matchedTemplate });
                    continue;
                }
            }

            var subjectId = string.IsNullOrWhiteSpace(entry.Category)
                ? MatchKeywordSubject(categories, text, type)
                : categories.FirstOrDefault(c => c.Type == type && c.Name == entry.Category)?.VoucherSubjectId;
            if (subjectId is { } subject)
            {
                var account = accountsById.GetValueOrDefault(subject);
                result.Add(account is not null && account.Id != journal.AccountId && CanUse(account)
                    ? new(entry, account, null, string.IsNullOrWhiteSpace(entry.Category) ? "摘要/备注命中收支类别的默认科目" : "收支类别的默认科目")
                    : new(entry, null, null, "收支类别的默认科目当前无法直接使用，请改选科目"));
                continue;
            }

            var rules = Rules.Where(r => (r.JournalType is null || r.JournalType == journal.Type)
                && r.IsIncome == isIncome && r.Keywords.Any(word => text.Contains(word, StringComparison.Ordinal))).ToList();
            if (rules.Count == 1)
            {
                var rule = rules[0];
                var parents = accountsById.Values.Where(a => a.ParentId is null && a.Name == rule.Parent
                    && a.Category == AccountCategory.ProfitAndLoss && a.IsEnabled && HasSimpleAccounting(a)).ToList();
                if (parents.Count == 1)
                {
                    var parent = parents[0];
                    var existing = accountsById.Values.Where(a => a.ParentId == parent.Id
                        && (a.Name == rule.Name || rule.Aliases.Contains(a.Name))).ToList();
                    if (existing.Count == 1 && CanUse(existing[0]))
                    {
                        result.Add(new(entry, existing[0], null, $"摘要/备注匹配「{rule.Parent}」下的明细科目"));
                        continue;
                    }

                    if (existing.Count == 0)
                    {
                        var key = (parent.Id, rule.Name);
                        if (!proposals.TryGetValue(key, out var proposal))
                        {
                            var code = NextChildCode(parent, scheme, usedCodes);
                            if (code is not null && (!parent.IsLeaf || (parent.OpeningBalance == 0m
                                && !await vouchers.HasEntriesForAccountAsync(accountSet.Id, parent.Id, cancellationToken))))
                            {
                                proposal = new(parent, code, rule.Name);
                                proposals.Add(key, proposal);
                                usedCodes.Add(code);
                            }
                        }

                        if (proposal is not null)
                        {
                            result.Add(new(entry, null, proposal, "摘要/备注匹配，确认后新建明细科目"));
                            continue;
                        }
                    }
                }

                result.Add(new(entry, null, null, $"「{rule.Parent}」下无法唯一匹配或新建明细，请选择科目"));
                continue;
            }

            var exact = otherAccounts.Where(a => a.Name == entry.Category || a.Name == entry.Summary).ToList();
            result.Add(rules.Count == 0 && exact.Count == 1 && CanUse(exact[0])
                ? new(entry, exact[0], null, "科目名称与类别或摘要一致")
                : new(entry, null, null, "无法确定对方科目，请选择科目"));
        }

        return result;
    }

    /// <summary>
    /// 预览标识：覆盖账套 / 货币资金科目 / 每张流水的对方科目建议（含拟新建科目父级）与命中模板实际拆出的完整分摊行
    /// （科目 / 方向 / 比例 / 摘要）。任一在确认前变化都会让正式出票时校验失败、要求重新预览——
    /// 包括他人改动了模板的第二个科目或拆分比例。
    /// </summary>
    internal static string Token(Journal journal, Account moneyAccount, IReadOnlyList<Suggestion> suggestions)
    {
        var data = JsonSerializer.SerializeToUtf8Bytes(new
        {
            journal.Id, MoneyAccountId = moneyAccount.Id,
            Suggestions = suggestions.Select(s => new
            {
                Row = s.ToDto(),
                ParentId = s.NewAccount?.Parent.Id,
                // 命中模板的完整拆分行进哈希：比例 / 科目 / 方向 / 摘要任一变化都让令牌失效（对齐发票预览口径）。
                Split = s.Template?.JournalSplitLines(moneyAccount.Id)
                    .Select(x => new { x.AccountId, x.IsDebit, x.Ratio, x.Summary }).ToList(),
            }),
        });
        return Convert.ToHexString(SHA256.HashData(data));
    }

    internal static string? NextChildCode(Account parent, int[] scheme, IReadOnlySet<string> usedCodes)
    {
        if (parent.Level >= scheme.Length || parent.Code.Length != scheme.Take(parent.Level).Sum())
        {
            return null;
        }

        var width = scheme[parent.Level];
        var suffixLength = parent.Code.Length + width;
        var maxSuffix = usedCodes
            .Where(c => c.Length == suffixLength && c.StartsWith(parent.Code, StringComparison.Ordinal))
            .Select(c => long.TryParse(c.AsSpan(parent.Code.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0)
            .DefaultIfEmpty().Max();
        var next = (maxSuffix + 1).ToString($"D{width}", CultureInfo.InvariantCulture);
        return next.Length == width ? parent.Code + next : null;
    }

    /// <summary>匹配文本：摘要与备注合并（备注为空时只用摘要），使关键词命中不局限于摘要。</summary>
    private static string MatchText(JournalEntry entry) =>
        string.IsNullOrWhiteSpace(entry.Remark) ? entry.Summary : entry.Summary + " " + entry.Remark;

    /// <summary>
    /// 按一笔流水的「摘要 + 备注」命中统一凭证模板（供批量出票的非智能路径复用，口径同智能试算）。
    /// </summary>
    internal static VoucherTemplate? MatchTemplateForEntry(JournalEntry entry, IReadOnlyList<VoucherTemplate> templates) =>
        MatchTemplate(MatchText(entry), templates);

    /// <summary>
    /// 按「摘要 + 备注」文本挑选最佳凭证模板：候选＝启用 + 摘要关键字命中；
    /// 多张命中按「优先级升序、命中得分降序」择一。无命中返回 null。
    /// </summary>
    private static VoucherTemplate? MatchTemplate(string text, IReadOnlyList<VoucherTemplate> templates)
    {
        if (string.IsNullOrWhiteSpace(text) || templates.Count == 0)
        {
            return null;
        }

        VoucherTemplate? best = null;
        var bestScore = 0;
        foreach (var template in templates)
        {
            if (!template.IsEnabled)
            {
                continue;
            }

            var score = template.JournalMatchScore(text);
            if (score == 0)
            {
                continue;
            }

            if (best is null
                || template.Priority < best.Priority
                || (template.Priority == best.Priority && score > bestScore))
            {
                best = template;
                bestScore = score;
            }
        }

        return best;
    }

    private static Guid? MatchKeywordSubject(IReadOnlyList<EntryCategory> categories, string text, EntryCategoryType type)
    {
        var matches = categories.Where(c => c.Type == type && c.IsEnabled)
            .SelectMany(c => c.KeywordList().Where(word => text.Contains(word, StringComparison.OrdinalIgnoreCase))
                .Select(word => (Length: word.Length, c.VoucherSubjectId)))
            .ToList();
        if (matches.Count == 0)
        {
            return null;
        }

        var longest = matches.Max(m => m.Length);
        var subjects = matches.Where(m => m.Length == longest).Select(m => m.VoucherSubjectId).Distinct().ToList();
        return subjects.Count == 1 ? subjects[0] : null;
    }
}
