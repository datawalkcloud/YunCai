using Microsoft.EntityFrameworkCore;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.FixedAssets.Domain;
using YunCai.Modules.Vouchers.Domain;
using YunCai.SharedKernel.Infrastructure.Data;

namespace YunCai.Modules.FixedAssets.Infrastructure
{
    /// <summary>
    /// 资产 v2 与总账的跨模块契约实现：读侧复用「已过账凭证 + 自然月」口径，
    /// 聚合全部下推数据库；写侧只改空白末级科目期初，不跨模块调用 Accounting.Application。
    /// </summary>
    public sealed class AssetV2LedgerAdapter : IAssetV2LedgerPort
    {
        private readonly AppDbContext _db;

        public AssetV2LedgerAdapter(AppDbContext db) => _db = db;

        private sealed class PostedGroupRow
        {
            public Guid AccountId { get; set; }
            public string AssistKey { get; set; } = string.Empty;
            public string AssistLabels { get; set; } = string.Empty;
            public decimal PostedDebit { get; set; }
            public decimal PostedCredit { get; set; }
        }

        public async Task<IReadOnlyList<FaLedgerBalanceRow>> GetOpeningSnapshotAsync(
            Guid accountSetId, int startPeriod, int asOfPeriod, CancellationToken cancellationToken = default)
        {
            var accounts = await _db.Accounts
                .AsNoTracking()
                .Where(a => a.AccountSetId == accountSetId && a.IsLeaf)
                .OrderBy(a => a.Code)
                .Select(a => new { a.Id, a.Code, a.Name, a.Direction, a.OpeningBalance })
                .ToListAsync(cancellationToken);

            var start = new DateOnly(startPeriod / 100, startPeriod % 100, 1);
            var asOfStart = NextMonthFirstDay(asOfPeriod);
            var posted = await QueryPostedGroupsAsync(accountSetId, start, asOfStart, cancellationToken);

            var assists = (await _db.AccountOpeningAssistLines.AsNoTracking()
                .Where(l => l.AccountSetId == accountSetId && l.ComboKey != "")
                .Select(l => new { l.AccountId, l.ComboKey, l.OpeningBalance })
                .ToListAsync(cancellationToken)).ToLookup(l => l.AccountId);
            var result = new List<FaLedgerBalanceRow>();
            foreach (var account in accounts)
            {
                // 建账期初已按账套启用期录入，直接按方向折为借减贷净额；
                // 年中建账表的「本年累计」只用于还原年初余额，不能再从启用期初里重复扣减。
                var openingNet = SignedOpening(account.Direction, account.OpeningBalance);
                var rows = posted.Where(p => p.AccountId == account.Id).ToList();
                var totalDebit = rows.Sum(r => r.PostedDebit);
                var totalCredit = rows.Sum(r => r.PostedCredit);

                // 科目总行：期初净额 + 已过账借减贷；辅助组合行含期初和发生，不重复计入总计。
                result.Add(new FaLedgerBalanceRow(
                    account.Id, string.Empty, $"{account.Code} {account.Name}",
                    openingNet, totalDebit, totalCredit,
                    openingNet + totalDebit - totalCredit, 0m));

                var byCombo = rows.Where(r => r.AssistKey.Length != 0)
                    .ToLookup(r => OpeningAssistCombo.Normalize(OpeningAssistCombo.Parse(r.AssistKey.Replace('|', ';'))));
                var openingByCombo = assists[account.Id].ToLookup(a => a.ComboKey);
                foreach (var key in openingByCombo.Select(g => g.Key).Union(byCombo.Select(g => g.Key)))
                {
                    var net = SignedOpening(account.Direction, openingByCombo[key].Sum(a => a.OpeningBalance));
                    var debit = byCombo[key].Sum(x => x.PostedDebit);
                    var credit = byCombo[key].Sum(x => x.PostedCredit);
                    result.Add(new FaLedgerBalanceRow(account.Id, key, byCombo[key].FirstOrDefault()?.AssistLabels ?? key,
                        net, debit, credit, net + debit - credit, 0m));
                }
            }

            return result;
        }

        public async Task<FaTrialBalance> SimulateTrialBalanceAsync(
            Guid accountSetId, IReadOnlyList<FaTargetOpeningBalance> proposals, CancellationToken cancellationToken = default)
        {
            var accounts = await _db.Accounts
                .AsNoTracking()
                .Where(a => a.AccountSetId == accountSetId && a.IsLeaf)
                .Select(a => new { a.Id, a.Direction, a.OpeningBalance })
                .ToListAsync(cancellationToken);

            // 仅按科目总行代入建议（辅助明细不参与总计，避免重复计数）。
            // 建议的 NetAmount 为借减贷净额（贷方科目为负数），不能再当成借方金额直接相加。
            var proposalByAccount = proposals
                .Where(p => string.IsNullOrEmpty(p.AssistKey))
                .GroupBy(p => p.AccountId)
                .ToDictionary(g => g.Key, g => g.Sum(p => p.NetAmount));

            decimal debit = 0m, credit = 0m;
            foreach (var account in accounts)
            {
                var net = SignedOpening(account.Direction, account.OpeningBalance);
                if (proposalByAccount.TryGetValue(account.Id, out var proposed))
                {
                    net = proposed;
                }

                if (net > 0m) debit += net;
                else if (net < 0m) credit += -net;
            }

            return new FaTrialBalance(debit, credit, debit - credit);
        }

        public async Task<FaApplyOpeningResult> ApplyBlankOpeningBalancesAsync(
            Guid accountSetId, IReadOnlyList<FaTargetOpeningBalance> targets, CancellationToken cancellationToken = default)
        {
            var applied = new List<string>();
            var accountIds = targets.Select(t => t.AccountId).Distinct().ToList();
            if (targets.Select(t => t.AccountId).Distinct().Count() != targets.Count)
            {
                throw new InvalidOperationException("同一目标科目在写入清单中重复出现。");
            }

            // 载入全部末级科目（跟踪），试算直接基于内存中写入后的余额，不重新查询写入前的数据库快照。
            var leafAccounts = await _db.Accounts.Include(a => a.AssistTypes)
                .Where(a => a.AccountSetId == accountSetId && a.IsLeaf)
                .ToListAsync(cancellationToken);
            var accountIndex = leafAccounts.ToDictionary(a => a.Id);

            var assistUsed = await _db.Set<AccountOpeningAssistLine>()
                .Where(l => l.AccountSetId == accountSetId && accountIds.Contains(l.AccountId))
                .Select(l => l.AccountId)
                .Distinct()
                .ToListAsync(cancellationToken);
            var assistSet = assistUsed.ToHashSet();

            var foreignUsed = await _db.Set<AccountCurrency>()
                .Where(c => accountIds.Contains(c.AccountId) && c.ForeignAmount != 0m)
                .Select(c => c.AccountId)
                .Distinct()
                .ToListAsync(cancellationToken);
            var foreignSet = foreignUsed.ToHashSet();

            var planned = new List<(Account Account, FaTargetOpeningBalance Target)>();
            foreach (var target in targets)
            {
                if (!string.IsNullOrEmpty(target.AssistKey))
                {
                    throw new InvalidOperationException($"科目「{target.AccountLabel}」涉及辅助组合，须在科目期初按完整组合人工确认后重新核对。");
                }

                if (!accountIndex.TryGetValue(target.AccountId, out var account))
                {
                    throw new InvalidOperationException($"目标科目「{target.AccountLabel}」不属于当前账套或不是末级科目。");
                }

                if (account.OpeningBalance != 0m
                    || (account.OpeningDebitAccum ?? 0m) != 0m
                    || (account.OpeningCreditAccum ?? 0m) != 0m
                    || account.OpeningQuantity != 0m
                    || assistSet.Contains(account.Id)
                    || foreignSet.Contains(account.Id))
                {
                    throw new InvalidOperationException($"目标科目「{target.AccountLabel}」已有期初数据或累计发生，不能由资产端覆盖。");
                }

                var hasPosted = await (from e in _db.VoucherEntries.AsNoTracking()
                                       join v in _db.Vouchers.AsNoTracking() on e.VoucherId equals v.Id
                                       where e.AccountId == account.Id && v.AccountSetId == accountSetId
                                             && v.Status == VoucherStatus.Posted && v.DeletedAt == null
                                       select e.Id).AnyAsync(cancellationToken);
                if (hasPosted)
                {
                    throw new InvalidOperationException($"目标科目「{target.AccountLabel}」已有已过账发生额，不能由资产端写入期初。");
                }

                planned.Add((account, target));
            }

            // 按「写入后」口径试算：目标科目替换为建议净额，其余科目只取账套期初。
            var targetByAccount = planned.ToDictionary(p => p.Account.Id, p => p.Target);
            decimal debit = 0m, credit = 0m;
            foreach (var account in leafAccounts)
            {
                var net = targetByAccount.TryGetValue(account.Id, out var target)
                    ? target.NetAmount
                    : SignedOpening(account.Direction, account.OpeningBalance);
                if (net > 0m) debit += net;
                else if (net < 0m) credit += -net;
            }

            var trial = new FaTrialBalance(debit, credit, debit - credit);
            if (!trial.IsBalanced)
            {
                throw new InvalidOperationException($"写入后全账套期初试算不平（借 {trial.DebitTotal:0.00} / 贷 {trial.CreditTotal:0.00}），请补录其他科目后再确认写入。");
            }

            // 校验全部通过后才修改跟踪实体，失败时不会留下未保存的脏数据。
            foreach (var (account, target) in planned)
            {
                // 期初余额按科目余额方向为正、反方向为负；不能用 Abs 抹掉异常方向。
                var directionAmount = account.Direction == BalanceDirection.Debit
                    ? target.NetAmount
                    : -target.NetAmount;
                if (account.AssistTypes.Count != 0)
                {
                    if (target.AssistAmounts is not { Count: > 0 } details || details.Values.Sum() != directionAmount
                        || details.Keys.Any(string.IsNullOrEmpty))
                        throw new InvalidOperationException($"科目「{account.Name}」辅助明细不完整，请核对后再写入。");
                    foreach (var (key, amount) in details)
                    {
                        var line = account.GetOrCreateOpeningAssistLine(OpeningAssistCombo.LocalCurrencyId, key);
                        line.SetAmounts(amount, 0m);
                        _db.AccountOpeningAssistLines.Add(line);
                    }
                }
                account.SetOpeningBalance(directionAmount);
                applied.Add($"{account.Code} {account.Name}：{directionAmount:0.00}");
            }

            return new FaApplyOpeningResult(applied, trial);
        }

        public async Task CloseOpeningWriteEligibilityAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            var accountSet = await _db.AccountSets.SingleAsync(s => s.Id == accountSetId, cancellationToken);
            accountSet.CloseOpeningWriteEligibility();
        }

        private async Task<List<PostedGroupRow>> QueryPostedGroupsAsync(
            Guid accountSetId, DateOnly start, DateOnly asOfStart, CancellationToken cancellationToken)
        {
            var agg = _db.Database.IsNpgsql()
                ? """
                  SELECT ve.account_id AS "AccountId",
                         COALESCE(agg.assist_key, '') AS "AssistKey",
                         COALESCE(agg.assist_labels, '') AS "AssistLabels",
                         SUM(ve.debit) AS "PostedDebit",
                         SUM(ve.credit) AS "PostedCredit"
                  FROM voucher_entries ve
                  JOIN vouchers v ON v.id = ve.voucher_id
                  LEFT JOIN (
                      SELECT vea.voucher_entry_id,
                             string_agg(CAST(vea.type AS text) || ':' || CAST(vea.assist_item_id AS text), '|' ORDER BY vea.type, vea.assist_item_id) AS assist_key,
                             string_agg(COALESCE(ai.name, CAST(vea.assist_item_id AS text)), '|' ORDER BY vea.type, vea.assist_item_id) AS assist_labels
                      FROM voucher_entry_assists vea
                      LEFT JOIN assist_items ai ON ai.id = vea.assist_item_id
                      GROUP BY vea.voucher_entry_id
                  ) agg ON agg.voucher_entry_id = ve.id
                  WHERE v.account_set_id = {0} AND v.status = 3 AND v.deleted_at IS NULL
                    AND v.date >= {1} AND v.date < {2}
                  GROUP BY ve.account_id, agg.assist_key, agg.assist_labels
                  """
                : """
                  SELECT ve.account_id AS "AccountId",
                         COALESCE(agg.assist_key, '') AS "AssistKey",
                         COALESCE(agg.assist_labels, '') AS "AssistLabels",
                         SUM(ve.debit) AS "PostedDebit",
                         SUM(ve.credit) AS "PostedCredit"
                  FROM voucher_entries ve
                  JOIN vouchers v ON v.id = ve.voucher_id
                  LEFT JOIN (
                      SELECT vea.voucher_entry_id,
                             group_concat(CAST(vea.type AS text) || ':' || CAST(vea.assist_item_id AS text), '|') AS assist_key,
                             group_concat(COALESCE(ai.name, CAST(vea.assist_item_id AS text)), '|') AS assist_labels
                      FROM voucher_entry_assists vea
                      LEFT JOIN assist_items ai ON ai.id = vea.assist_item_id
                      GROUP BY vea.voucher_entry_id
                  ) agg ON agg.voucher_entry_id = ve.id
                  WHERE v.account_set_id = {0} AND v.status = 3 AND v.deleted_at IS NULL
                    AND v.date >= {1} AND v.date < {2}
                  GROUP BY ve.account_id, agg.assist_key, agg.assist_labels
                  """;

            return await _db.Database.SqlQueryRaw<PostedGroupRow>(agg, accountSetId, start, asOfStart)
                .ToListAsync(cancellationToken);
        }

        private static DateOnly NextMonthFirstDay(int period)
            => period % 100 == 12
                ? new DateOnly(period / 100 + 1, 1, 1)
                : new DateOnly(period / 100, period % 100 + 1, 1);

        private static decimal SignedOpening(BalanceDirection direction, decimal opening)
            => direction == BalanceDirection.Debit ? opening : -opening;
    }
}
