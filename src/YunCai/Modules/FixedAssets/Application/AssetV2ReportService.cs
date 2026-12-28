using Microsoft.EntityFrameworkCore;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.FixedAssets.Domain;

namespace YunCai.Modules.FixedAssets.Application
{
    /// <summary>
    /// 资产 v2 报表查询：卡片汇总、逐期折旧明细、按费用科目汇总、变动流水与逐期核对。
    /// 所有明细与合计均按账套 + 起止月下推数据库聚合，只对当前结果集补充卡片编码/名称。
    /// </summary>
    public sealed class AssetV2ReportService
    {
        private readonly IAssetV2Store _store;

        public AssetV2ReportService(IAssetV2Store store) => _store = store;

        public async Task<FaV2ReportDto> GetReportAsync(
            Guid accountSetId, string kind, int fromPeriod, int toPeriod, string? dept, Guid? accountId,
            CancellationToken ct = default)
        {
            var normalizedKind = (kind ?? string.Empty).Trim().ToLowerInvariant();
            if (normalizedKind is not ("summary" or "depreciation" or "dep-summary" or "change-ledger" or "check"))
            {
                throw new FaV2Exception("不支持的报表类型。", "ASSET_REPORT_KIND", 400);
            }

            GuardPeriod(fromPeriod);
            GuardPeriod(toPeriod);
            if (fromPeriod > toPeriod)
            {
                throw new FaV2Exception("起始月不能晚于结束月。", "ASSET_REPORT_RANGE", 400);
            }

            var monthQuery = _store.Query<FaMonth>().AsNoTracking()
                .Where(m => m.AccountSetId == accountSetId && m.Active
                            && m.Period >= fromPeriod && m.Period <= toPeriod);
            if (!string.IsNullOrWhiteSpace(dept))
            {
                var deptValue = dept.Trim();
                monthQuery = monthQuery.Where(m => _store.Query<FixedAsset>().AsNoTracking()
                    .Any(a => a.AccountSetId == accountSetId && a.Id == m.AssetId && a.Dept == deptValue));
            }

            return normalizedKind switch
            {
                "summary" => await SummaryAsync(accountSetId, monthQuery, normalizedKind, fromPeriod, toPeriod, ct),
                "depreciation" => await DepreciationDetailAsync(accountSetId, monthQuery, normalizedKind, fromPeriod, toPeriod, ct),
                "dep-summary" => await DepSummaryAsync(accountSetId, monthQuery, normalizedKind, fromPeriod, toPeriod, accountId, ct),
                "change-ledger" => await ChangeLedgerAsync(accountSetId, normalizedKind, fromPeriod, toPeriod, dept, accountId, ct),
                _ => await CheckAsync(monthQuery, normalizedKind, fromPeriod, toPeriod, ct),
            };
        }

        private async Task<FaV2ReportDto> SummaryAsync(Guid accountSetId, IQueryable<FaMonth> monthQuery,
            string kind, int fromPeriod, int toPeriod, CancellationToken ct)
        {
            var totals = await monthQuery
                .GroupBy(m => m.AssetId)
                .Select(g => new
                {
                    AssetId = g.Key,
                    CostChange = g.Sum(m => m.CostChange),
                    Depreciation = g.Sum(m => m.Charge),
                    OutCost = g.Sum(m => m.OutCost),
                    OutAccum = g.Sum(m => m.OutAccum),
                    OutImpair = g.Sum(m => m.OutImpair),
                    AccumChange = g.Sum(m => m.AccumChange),
                    ImpairChange = g.Sum(m => m.ImpairChange),
                })
                .ToListAsync(ct);
            if (totals.Count == 0)
            {
                return new FaV2ReportDto(kind, fromPeriod, toPeriod, [], 0m, 0);
            }

            // 期末取区间内最后一期的结存（NOT EXISTS 下推，避免拉全部明细）。
            var last = await monthQuery
                .Where(m => !monthQuery.Any(n => n.AssetId == m.AssetId && n.Period > m.Period))
                .Select(m => new { m.AssetId, m.ClosingCost, m.ClosingAccum, m.ClosingImpair })
                .ToListAsync(ct);
            var lastByAsset = last.GroupBy(x => x.AssetId)
                .ToDictionary(g => g.Key, g => g.First());
            var labels = await AssetLabelsAsync(accountSetId, totals.Select(t => t.AssetId).ToList(), ct);

            var rows = totals.Select(t =>
            {
                lastByAsset.TryGetValue(t.AssetId, out var closing);
                var closingCost = closing?.ClosingCost ?? 0m;
                var closingAccum = closing?.ClosingAccum ?? 0m;
                var closingImpair = closing?.ClosingImpair ?? 0m;
                var openingCost = closingCost - t.CostChange + t.OutCost;
                labels.TryGetValue(t.AssetId, out var label);
                return new FaV2ReportRowDto(t.AssetId, null, null, null, label ?? t.AssetId.ToString(),
                    openingCost, t.CostChange, t.Depreciation, t.OutCost,
                    closingCost, closingAccum, closingImpair,
                    closingCost - closingAccum - closingImpair);
            })
            .OrderBy(r => r.Label, StringComparer.Ordinal)
            .ToList();
            return new FaV2ReportDto(kind, fromPeriod, toPeriod, rows, rows.Sum(r => r.Amount), rows.Count);
        }

        private async Task<FaV2ReportDto> DepreciationDetailAsync(Guid accountSetId, IQueryable<FaMonth> monthQuery,
            string kind, int fromPeriod, int toPeriod, CancellationToken ct)
        {
            var grouped = await monthQuery
                .GroupBy(m => new { m.AssetId, m.Period })
                .Select(g => new
                {
                    g.Key.AssetId,
                    g.Key.Period,
                    Charge = g.Sum(m => m.Charge),
                    OpeningCost = g.Sum(m => m.OpeningCost),
                    CostChange = g.Sum(m => m.CostChange),
                    OutCost = g.Sum(m => m.OutCost),
                    ClosingCost = g.Sum(m => m.ClosingCost),
                    ClosingAccum = g.Sum(m => m.ClosingAccum),
                    ClosingImpair = g.Sum(m => m.ClosingImpair),
                })
                .OrderBy(x => x.Period).ThenBy(x => x.AssetId)
                .ToListAsync(ct);
            var labels = await AssetLabelsAsync(accountSetId, grouped.Select(g => g.AssetId).Distinct().ToList(), ct);
            var rows = grouped.Select(g =>
            {
                labels.TryGetValue(g.AssetId, out var label);
                return new FaV2ReportRowDto(g.AssetId, g.Period, null, null, label ?? g.AssetId.ToString(),
                    g.OpeningCost, g.CostChange, g.Charge, g.OutCost,
                    g.ClosingCost, g.ClosingAccum, g.ClosingImpair, g.Charge);
            }).ToList();
            return new FaV2ReportDto(kind, fromPeriod, toPeriod, rows, rows.Sum(r => r.Amount), rows.Count);
        }

        private async Task<FaV2ReportDto> DepSummaryAsync(Guid accountSetId, IQueryable<FaMonth> monthQuery,
            string kind, int fromPeriod, int toPeriod, Guid? accountId, CancellationToken ct)
        {
            var expenseQuery = from expense in _store.Query<FaExpense>().AsNoTracking()
                               join month in monthQuery on expense.MonthId equals month.Id
                               join allocation in _store.Query<FaAllocation>().AsNoTracking() on expense.AllocationId equals allocation.Id
                               where expense.AccountSetId == accountSetId && allocation.AccountSetId == accountSetId
                               select new { month.Period, allocation.DebitAccountId, expense.Amount };
            if (accountId.HasValue)
            {
                var filter = accountId.Value;
                expenseQuery = expenseQuery.Where(x => x.DebitAccountId == filter);
            }

            var grouped = await expenseQuery
                .GroupBy(x => new { x.Period, x.DebitAccountId })
                .Select(g => new { g.Key.Period, AccountId = g.Key.DebitAccountId, Amount = g.Sum(x => x.Amount) })
                .OrderBy(x => x.Period).ThenBy(x => x.AccountId)
                .ToListAsync(ct);
            var accountIds = grouped.Select(g => g.AccountId).Distinct().ToList();
            var accounts = await _store.Query<Account>().AsNoTracking()
                .Where(a => a.AccountSetId == accountSetId && accountIds.Contains(a.Id))
                .Select(a => new { a.Id, a.Code, a.Name })
                .ToDictionaryAsync(a => a.Id, ct);

            var rows = grouped.Select(g =>
            {
                accounts.TryGetValue(g.AccountId, out var account);
                var label = account is null ? g.AccountId.ToString() : $"{account.Code} {account.Name}";
                return new FaV2ReportRowDto(null, g.Period, g.AccountId, null, label,
                    0m, 0m, g.Amount, 0m, 0m, 0m, 0m, g.Amount);
            }).ToList();
            return new FaV2ReportDto(kind, fromPeriod, toPeriod, rows, rows.Sum(r => r.Amount), rows.Count);
        }

        private async Task<FaV2ReportDto> ChangeLedgerAsync(Guid accountSetId, string kind,
            int fromPeriod, int toPeriod, string? dept, Guid? accountId, CancellationToken ct)
        {
            var ledgerQuery = from movement in _store.Query<FaMovement>().AsNoTracking()
                              join line in _store.Query<FaDocumentLine>().AsNoTracking() on movement.DocumentLineId equals line.Id
                              join document in _store.Query<FaDocument>().AsNoTracking() on line.DocumentId equals document.Id
                              where movement.AccountSetId == accountSetId && line.AccountSetId == accountSetId
                                    && document.AccountSetId == accountSetId
                                    && movement.Period >= fromPeriod && movement.Period <= toPeriod
                                    && document.Status == FaDocumentStatus.Applied
                              select new
                              {
                                  movement.AssetId,
                                  movement.Period,
                                  movement.CostDelta,
                                  movement.AccumDelta,
                                  movement.ImpairDelta,
                                  document.Id,
                                  document.DocNo,
                                  document.Kind,
                                  DocumentDate = document.DocDate,
                              };
            var rowsRaw = await ledgerQuery
                .OrderBy(x => x.Period).ThenBy(x => x.DocumentDate).ThenBy(x => x.DocNo)
                .ToListAsync(ct);
            if (!string.IsNullOrWhiteSpace(dept))
            {
                var deptValue = dept.Trim();
                var assetIds = rowsRaw.Select(r => r.AssetId).Distinct().ToList();
                var allowed = await _store.Query<FixedAsset>().AsNoTracking()
                    .Where(a => a.AccountSetId == accountSetId && assetIds.Contains(a.Id) && a.Dept == deptValue)
                    .Select(a => a.Id).ToListAsync(ct);
                var set = allowed.ToHashSet();
                rowsRaw = rowsRaw.Where(r => set.Contains(r.AssetId)).ToList();
            }

            var labels = await AssetLabelsAsync(accountSetId, rowsRaw.Select(r => r.AssetId).Distinct().ToList(), ct);
            var rows = rowsRaw.Select(r =>
            {
                labels.TryGetValue(r.AssetId, out var label);
                return new FaV2ReportRowDto(r.AssetId, r.Period, null, r.Id,
                    $"{r.DocNo} {DocumentKindLabel(r.Kind)} {label}",
                    0m, r.CostDelta, 0m, 0m,
                    r.CostDelta, r.AccumDelta, r.ImpairDelta,
                    r.CostDelta + r.AccumDelta + r.ImpairDelta);
            }).ToList();
            return new FaV2ReportDto(kind, fromPeriod, toPeriod, rows, rows.Sum(r => r.Amount), rows.Count);
        }

        private async Task<FaV2ReportDto> CheckAsync(IQueryable<FaMonth> monthQuery,
            string kind, int fromPeriod, int toPeriod, CancellationToken ct)
        {
            var grouped = await monthQuery
                .GroupBy(m => m.Period)
                .Select(g => new
                {
                    Period = g.Key,
                    OpeningCost = g.Sum(m => m.OpeningCost),
                    CostChange = g.Sum(m => m.CostChange),
                    Depreciation = g.Sum(m => m.Charge),
                    OutCost = g.Sum(m => m.OutCost),
                    ClosingCost = g.Sum(m => m.ClosingCost),
                    ClosingAccum = g.Sum(m => m.ClosingAccum),
                    ClosingImpair = g.Sum(m => m.ClosingImpair),
                })
                .OrderBy(x => x.Period)
                .ToListAsync(ct);
            var rows = grouped.Select(g => new FaV2ReportRowDto(null, g.Period, null, null, $"{g.Period:0000-00}",
                g.OpeningCost, g.CostChange, g.Depreciation, g.OutCost,
                g.ClosingCost, g.ClosingAccum, g.ClosingImpair,
                g.ClosingCost - g.ClosingAccum - g.ClosingImpair)).ToList();
            return new FaV2ReportDto(kind, fromPeriod, toPeriod, rows, rows.Sum(r => r.Depreciation), rows.Count);
        }

        private async Task<Dictionary<Guid, string>> AssetLabelsAsync(Guid accountSetId, List<Guid> assetIds, CancellationToken ct)
        {
            if (assetIds.Count == 0)
            {
                return [];
            }

            return await _store.Query<FixedAsset>().AsNoTracking()
                .Where(a => a.AccountSetId == accountSetId && assetIds.Contains(a.Id))
                .Select(a => new { a.Id, a.Code, a.Name })
                .ToDictionaryAsync(a => a.Id, a => $"{a.Code} {a.Name}", ct);
        }

        private static string DocumentKindLabel(FaDocumentKind kind) => kind switch
        {
            FaDocumentKind.Purchase => "购入",
            FaDocumentKind.Transfer => "调拨",
            FaDocumentKind.ValueAdjust => "价值调整",
            FaDocumentKind.EstimateChange => "估计变更",
            FaDocumentKind.DepreciationPolicyChange => "折旧政策变更",
            FaDocumentKind.Impairment => "减值",
            FaDocumentKind.Disposal => "处置",
            FaDocumentKind.CountGain => "盘盈",
            FaDocumentKind.CountLoss => "盘亏",
            FaDocumentKind.Correction => "更正",
            _ => kind.ToString(),
        };

        private static void GuardPeriod(int period)
        {
            var year = period / 100;
            var month = period % 100;
            if (year is < 1900 or > 9999 || month is < 1 or > 12)
            {
                throw new FaV2Exception("会计期间格式不正确，应为 yyyyMM。", "ASSET_REPORT_PERIOD", 400);
            }
        }
    }
}
