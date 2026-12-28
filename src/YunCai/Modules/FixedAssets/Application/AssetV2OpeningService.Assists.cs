using Microsoft.EntityFrameworkCore;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Assist.Domain;
using YunCai.Modules.FixedAssets.Domain;

namespace YunCai.Modules.FixedAssets.Application
{
    public sealed partial class AssetV2OpeningService
    {
        // 控制科目取卡片自身部门、项目，费用分摊另取分摊行。仅比较启用的维度。
        private async Task AppendAssistLinesAsync(Guid accountSetId, List<FaV2BalanceLineDto> lines,
            IReadOnlyList<FaLedgerBalanceRow> gl, IReadOnlyList<FaV2OpeningCardInput> cards,
            Dictionary<Guid, FixedAssetCategory> categories, CancellationToken ct)
        {
            var totals = lines.ToArray();
            var ids = totals.Select(l => l.AccountId).Distinct().ToArray();
            var accounts = await _store.Query<Account>().AsNoTracking().Include(a => a.AssistTypes)
                .Where(a => a.AccountSetId == accountSetId && ids.Contains(a.Id) && a.AssistTypes.Any())
                .ToListAsync(ct);
            if (accounts.Count == 0) return;
            var labels = await _store.Query<AssistItem>().AsNoTracking()
                .Where(a => a.AccountSetId == accountSetId).ToDictionaryAsync(a => a.Id, a => a.Name, ct);
            foreach (var account in accounts)
            {
                var line = totals.First(l => l.AccountId == account.Id);
                var siblings = totals.Where(l => l.Role == line.Role).Select(l => l.AccountId).ToArray();
                var amounts = new Dictionary<string, decimal>();
                foreach (var card in cards)
                {
                    if (!categories.TryGetValue(card.CategoryId, out var category)) continue;
                    var target = line.Role == CostRole(category.Attr) && siblings.Contains(category.SubjectAccountId)
                        ? category.SubjectAccountId : siblings[0];
                    if (target != account.Id) continue;
                    var amount = CardRoleAmount(card, line.Role, category.Attr);
                    if (amount == 0m) continue;
                    var refs = new List<AssistRef>();
                    foreach (var dim in account.AssistTypes)
                    {
                        var id = dim.Type switch
                        {
                            AssistType.Department => card.DeptId,
                            AssistType.Project => card.ProjectId,
                            _ => null,
                        };
                        if (id.HasValue) refs.Add(new(dim.Type, id.Value));
                    }
                    var key = OpeningAssistCombo.Normalize(refs);
                    amounts[key] = amounts.GetValueOrDefault(key) + amount;
                }
                var ledger = gl.Where(r => r.AccountId == account.Id && r.AssistKey.Length > 0)
                    .ToDictionary(r => r.AssistKey, r => (IsCreditRole(line.Role) ? -1m : 1m)
                        * (r.OpeningNet + r.PostedDebit - r.PostedCredit));
                var unassigned = line.GlAmount - ledger.Values.Sum();
                if (unassigned != 0) ledger[""] = unassigned;
                foreach (var key in ledger.Keys.Union(amounts.Keys).Order(StringComparer.Ordinal))
                {
                    var name = key.Length == 0 ? "未分配辅助" : string.Join(" / ", OpeningAssistCombo.Parse(key)
                        .Select(a => labels.GetValueOrDefault(a.ItemId, "失效档案")));
                    var left = ledger.GetValueOrDefault(key);
                    var right = amounts.GetValueOrDefault(key);
                    lines.Add(new(account.Id, line.Role, (int)FaOpeningScope.Assist, key, name,
                        left, right, left - right, line.AccountLabel));
                }
            }
        }
    }
}
