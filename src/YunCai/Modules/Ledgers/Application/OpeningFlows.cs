using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Assist.Domain;

namespace YunCai.Modules.Ledgers.Application;

/// <summary>启用前的本年发生额只参与累计，不能再次计入余额。辅助维度按每条明细的实际归属统计。</summary>
internal static class OpeningFlows
{
    public static (decimal Debit, decimal Credit) PriorFlows(this LedgerDataSet data,
        IEnumerable<Guid> ids, AssistType? type = null, Guid? item = null)
    {
        if (data.StartDate.Year != data.AccountSet.StartYear || data.AccountSet.StartMonth == 1)
            return default;

        decimal debit = 0, credit = 0;
        foreach (var id in ids)
        {
            var account = data.AccountsById[id];
            if (!account.IsLeaf) continue;
            if (type is null)
            {
                var flows = account.OpeningFlows();
                debit += flows.Debit ?? 0;
                credit += flows.Credit ?? 0;
                continue;
            }

            foreach (var line in account.OpeningAssistLines)
            {
                if (!OpeningAssistCombo.Parse(line.ComboKey).Any(r => r.Type == type && r.ItemId == item)) continue;
                debit += line.DebitAccum ?? 0;
                credit += line.CreditAccum ?? 0;
            }
        }
        return (debit, credit);
    }
}
