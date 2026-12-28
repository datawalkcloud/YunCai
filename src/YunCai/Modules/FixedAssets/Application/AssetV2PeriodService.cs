using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Assist.Domain;
using YunCai.Modules.FixedAssets.Domain;
using YunCai.Modules.Vouchers.Domain;

namespace YunCai.Modules.FixedAssets.Application
{
    /// <summary>
    /// 资产 v2 月末核算：试算（只读）、确认（单事务批次）、撤销、封存、
    /// 制证与对账。全部查询按账套 + 期间过滤并下推数据库聚合。
    /// </summary>
    public sealed class AssetV2PeriodService
    {
        private readonly IAssetV2Store _store;
        private readonly IAssetV2VoucherPort _vouchers;
        private readonly IAssetV2LedgerPort _ledger;

        public AssetV2PeriodService(IAssetV2Store store, IAssetV2VoucherPort vouchers, IAssetV2LedgerPort ledger)
        {
            _store = store;
            _vouchers = vouchers;
            _ledger = ledger;
        }

        /// <summary>只读试算：返回输入修订号、应处理卡片、金额、零额原因与阻断项。</summary>
        public async Task<FaV2PeriodPreviewDto> PreviewPeriodAsync(
            Guid accountSetId, int period, CancellationToken ct = default)
        {
            var faPeriod = await GetPeriodAsync(accountSetId, period, ct, readOnly: true);
            var context = await BuildCalculationContextAsync(accountSetId, period, ct);
            var lines = new List<FaV2PeriodPreviewLineDto>();
            var errors = new List<FaV2RowError>();

            foreach (var assetId in context.AssetIds)
            {
                try
                {
                    lines.Add(ComputeLine(context, assetId, period));
                }
                catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
                {
                    errors.Add(new FaV2RowError(0, "计提", ex.Message, assetId.ToString()));
                }
            }

            var workloads = context.Versions.Values.Where(v => v.Method == DepreciationMethod.Workload)
                .Select(v => new FaV2WorkloadResultItem(v.AssetId,
                    context.Workloads.GetValueOrDefault(v.AssetId)?.Quantity,
                    context.Workloads.GetValueOrDefault(v.AssetId)?.Unit, !context.Workloads.ContainsKey(v.AssetId),
                    $"{context.Cards[v.AssetId].Code} {v.Name}")).ToList();
            return new FaV2PeriodPreviewDto(period, faPeriod.InputRevision, context.AssetIds.Count,
                lines.Count(l => l.ZeroReason.HasValue), lines.Sum(l => l.Charge), lines, workloads, errors);
        }

        /// <summary>
        /// 录入/修订当月工作量。传入数量为 null 表示清除该卡当月工作量（回到缺失状态）；
        /// 修订会递增期间输入修订号，使旧试算失效。明确填零与未填分开保存。
        /// </summary>
        public async Task<FaV2WorkloadsDto> SaveWorkloadsAsync(
            Guid accountSetId, FaV2SaveWorkloadsRequest request, Guid actor, CancellationToken ct = default)
        {
            return await _store.ExecuteInTransactionAsync(async () =>
            {
                await _store.LockOpeningAsync(accountSetId, ct);
                return await SaveWorkloadsCoreAsync(accountSetId, request, actor, ct);
            }, ct);
        }

        private async Task<FaV2WorkloadsDto> SaveWorkloadsCoreAsync(
            Guid accountSetId, FaV2SaveWorkloadsRequest request, Guid actor, CancellationToken ct)
        {
            var period = await GetPeriodAsync(accountSetId, request.Period, ct);
            if (period.State != FaPeriodState.Open)
            {
                throw new FaV2Exception("该期间已计提或封存，禁止修改工作量。", "ASSET_PERIOD_SEALED", 409, request.Period);
            }

            if (request.InputRevision.HasValue && request.InputRevision.Value != period.InputRevision)
            {
                throw new FaV2Exception("期间输入已变化，请刷新试算后再保存工作量。", "ASSET_PREVIEW_STALE", 409, request.Period);
            }

            var duplicates = request.Items.GroupBy(i => i.AssetId).Any(g => g.Count() > 1);
            if (duplicates)
            {
                throw new FaV2Exception("同一张卡在同一月份只能提交一条工作量。", "ASSET_WORKLOAD_DUPLICATE", 400, request.Period);
            }

            var assetIds = (await ExpectedAssetIdsAsync(accountSetId, request.Period, ct)).ToHashSet();
            foreach (var item in request.Items)
            {
                if (!assetIds.Contains(item.AssetId))
                {
                    throw new FaV2Exception("工作量对应的卡片不在本期应处理范围内。", "ASSET_CARD_NOT_FOUND", 404, request.Period);
                }

                if (item.Quantity is < 0m)
                {
                    throw new FaV2Exception("工作量不能为负数。", "ASSET_WORKLOAD_NEGATIVE", 400, request.Period);
                }
            }

            foreach (var item in request.Items)
            {
                var existing = await _store.Query<FaWorkload>()
                    .Where(w => w.AccountSetId == accountSetId && w.AssetId == item.AssetId
                                && w.Period == request.Period && w.Active)
                    .ToListAsync(ct);
                foreach (var old in existing)
                {
                    old.Deactivate();
                }

                if (existing.Count != 0) await _store.SaveChangesAsync(ct);
                if (item.Quantity is null)
                {
                    continue;
                }

                var nextSeq = (await _store.Query<FaWorkload>().AsNoTracking()
                    .Where(w => w.AccountSetId == accountSetId && w.AssetId == item.AssetId && w.Period == request.Period)
                    .Select(w => (int?)w.Seq).MaxAsync(ct) ?? 0) + 1;
                await _store.AddAsync(FaWorkload.Create(accountSetId, item.AssetId, request.Period, nextSeq,
                    item.Quantity.Value, item.Unit ?? "次", Guid.Empty, actor), ct);
            }

            period.BumpInput(actor);
            await _store.SaveChangesAsync(ct);

            var context = await BuildCalculationContextAsync(accountSetId, request.Period, ct);
            var missing = context.AssetIds
                .Where(id => context.Versions.TryGetValue(id, out var v)
                             && v.Method == DepreciationMethod.Workload
                             && !context.Workloads.ContainsKey(id))
                .ToList();
            var items = context.AssetIds.Select(id => new FaV2WorkloadResultItem(
                id,
                context.Workloads.TryGetValue(id, out var w) ? w.Quantity : null,
                context.Workloads.TryGetValue(id, out var w2) ? w2.Unit : null,
                missing.Contains(id))).ToList();
            return new FaV2WorkloadsDto(request.Period, period.InputRevision, items, missing);
        }

        /// <summary>确认计提：核对输入修订号，单事务写批次、月结存、分摊与折旧流水。</summary>
        public async Task<FaV2PeriodConfirmDto> ConfirmPeriodAsync(
            Guid accountSetId, FaV2PeriodConfirmRequest request, Guid actor, string? idempotencyKey, CancellationToken ct = default)
        {
            var prior = await CheckIdempotencyAsync(accountSetId, "periods/confirm", idempotencyKey, actor, request, ct);
            if (prior is not null)
            {
                return JsonSerializer.Deserialize<FaV2PeriodConfirmDto>(prior.ResultJson)!;
            }

            return await _store.ExecuteInTransactionAsync(async () =>
            {
                await _store.LockOpeningAsync(accountSetId, ct);
                var receipt = await CheckIdempotencyAsync(accountSetId, "periods/confirm", idempotencyKey, actor, request, ct);
                if (receipt is not null)
                {
                    return JsonSerializer.Deserialize<FaV2PeriodConfirmDto>(receipt.ResultJson)!;
                }

                var period = await GetPeriodAsync(accountSetId, request.Period, ct);
                if (period.State == FaPeriodState.Sealed)
                {
                    throw new FaV2Exception("该期间已封存，禁止重复计提。", "ASSET_PERIOD_SEALED", 409, request.Period);
                }

                if (period.InputRevision != request.InputRevision)
                {
                    throw new FaV2Exception("期间输入已变化，请刷新试算后确认。", "ASSET_PREVIEW_STALE", 409, request.Period);
                }

                var preview = await PreviewPeriodAsync(accountSetId, request.Period, ct);
                if (preview.BlockingErrors.Count > 0)
                {
                    throw new FaV2Exception("存在阻断项，整批计提已拒绝。", "ASSET_PREVIEW_BLOCKED", 400,
                        request.Period, preview.BlockingErrors);
                }

                var activeRun = await _store.Query<FaRun>().AsNoTracking()
                    .FirstOrDefaultAsync(r => r.AccountSetId == accountSetId && r.Period == request.Period && r.Status == FaRunStatus.Active, ct);
                if (activeRun is not null)
                {
                    throw new FaV2Exception("该期间已有有效计提批次，如需重算请先撤销。", "ASSET_RUN_EXISTS", 409, request.Period);
                }

                var runNo = (await _store.Query<FaRun>().AsNoTracking()
                    .Where(r => r.AccountSetId == accountSetId && r.Period == request.Period)
                    .Select(r => (int?)r.RunNo).MaxAsync(ct) ?? 0) + 1;
                var run = FaRun.Create(accountSetId, period.Id, request.Period, runNo, period.InputRevision,
                    preview.ExpectedCount, preview.ZeroCount, preview.TotalCharge, actor);
                await _store.AddAsync(run, ct);

                var context = await BuildCalculationContextAsync(accountSetId, request.Period, ct);
                var seqByAsset = await _store.Query<FaMovement>().AsNoTracking()
                    .Where(m => m.AccountSetId == accountSetId && m.Period == request.Period)
                    .GroupBy(m => m.AssetId).Select(g => new { AssetId = g.Key, Max = g.Max(x => x.Seq) })
                    .ToDictionaryAsync(x => x.AssetId, x => x.Max, ct);

                foreach (var line in preview.Lines)
                {
                    var month = FaMonth.Create(accountSetId, run.Id, line.AssetId, request.Period,
                        context.Versions[line.AssetId].Id, context.Versions[line.AssetId].Id,
                        context.Workloads.GetValueOrDefault(line.AssetId)?.Id,
                        line.OpeningCost, line.OpeningAccum, line.OpeningImpair, actor);
                    var effect = context.DocEffects.GetValueOrDefault(line.AssetId)
                                 ?? new DocEffect(0m, 0m, 0m, 0m, 0m, 0m);
                    month.FillResult(effect.CostChange, effect.AccumChange, effect.ImpairChange,
                        line.Charge, effect.OutCost, effect.OutAccum, effect.OutImpair,
                        line.UsedMonths, line.UsedQty,
                        (FaZeroReason?)line.ZeroReason, JsonSerializer.Serialize(new { line.Formula }));
                    await _store.AddAsync(month, ct);

                    foreach (var expense in line.Expenses)
                    {
                        if (expense.Amount == 0m)
                        {
                            continue;
                        }

                        await _store.AddAsync(FaExpense.Create(accountSetId, month.Id,
                            expense.AllocationId, expense.Amount, false, actor), ct);
                    }

                    if (line.Charge == 0m)
                    {
                        continue;
                    }

                    seqByAsset.TryGetValue(line.AssetId, out var seq);
                    var movement = FaMovement.Create(accountSetId, line.AssetId, request.Period, seq + 1,
                        FaMovementKind.Depreciation, null, month.Id, null, context.Versions[line.AssetId].Id,
                        0m, line.Charge, 0m, true, createdBy: actor,
                        details: JsonSerializer.Serialize(new { runId = run.Id, formula = line.Formula }));
                    await _store.AddAsync(movement, ct);
                    seqByAsset[line.AssetId] = seq + 1;
                }

                period.MarkCalculated(actor);
                var dto = new FaV2PeriodConfirmDto(run.Id, request.Period, preview.ExpectedCount, preview.ZeroCount, preview.TotalCharge);
                await SaveCommandAsync(accountSetId, "periods/confirm", idempotencyKey, actor, request, run.Id, dto, ct);
                return dto;
            }, ct);
        }

        /// <summary>撤销计提批次：校验无后续依赖与有效制证，写反号流水并恢复开放态。</summary>
        public async Task UndoPeriodAsync(Guid accountSetId, FaV2PeriodUndoRequest request, Guid actor, CancellationToken ct = default)
        {
            var period = await GetPeriodAsync(accountSetId, request.Period, ct);
            var run = await _store.FindAsync<FaRun>(accountSetId, request.RunId, ct)
                      ?? throw new FaV2Exception("计提批次不存在。", "ASSET_RUN_NOT_FOUND", 404);
            if (run.Status == FaRunStatus.Voided)
            {
                throw new FaV2Exception("该批次已撤销。", "ASSET_RUN_VOIDED", 409);
            }

            var laterSealed = await _store.Query<FaPeriod>().AsNoTracking()
                .AnyAsync(p => p.AccountSetId == accountSetId && p.Period > request.Period && p.State == FaPeriodState.Sealed, ct);
            var linkedPostings = await _store.Query<FaPostingLine>().AsNoTracking()
                .Where(l => l.AccountSetId == accountSetId && l.Active)
                .Join(_store.Query<FaMovement>().AsNoTracking().Where(m => m.AccountSetId == accountSetId && m.MonthId != null),
                    l => l.MovementId, m => m.Id, (l, m) => new { l, m })
                .Join(_store.Query<FaMonth>().AsNoTracking().Where(x => x.AccountSetId == accountSetId && x.RunId == run.Id),
                    x => x.m.MonthId, xm => xm.Id, (x, xm) => x.l.Id)
                .AnyAsync(ct);
            if (laterSealed || linkedPostings)
            {
                throw new FaV2Exception("存在后续封存期间或有效制证，不能直接撤销计提。",
                    "ASSET_UNDO_BLOCKED", 409, request.Period);
            }

            await _store.ExecuteInTransactionAsync(async () =>
            {
                await _store.LockOpeningAsync(accountSetId, ct);
                var months = await _store.Query<FaMonth>()
                    .Where(m => m.AccountSetId == accountSetId && m.RunId == run.Id && m.Active)
                    .ToListAsync(ct);
                var monthIds = months.Select(m => m.Id).ToList();
                var movements = await _store.Query<FaMovement>()
                    .Where(m => m.AccountSetId == accountSetId && monthIds.Contains(m.MonthId!.Value))
                    .ToListAsync(ct);
                var seqByAsset = await _store.Query<FaMovement>().AsNoTracking()
                    .Where(m => m.AccountSetId == accountSetId && m.Period == request.Period)
                    .GroupBy(m => m.AssetId).Select(g => new { AssetId = g.Key, Max = g.Max(x => x.Seq) })
                    .ToDictionaryAsync(x => x.AssetId, x => x.Max, ct);

                foreach (var movement in movements)
                {
                    var before = await _store.FindAsync<FaMovement>(accountSetId, movement.ReversalOf ?? Guid.Empty, ct);
                    if (before is not null)
                    {
                        continue;
                    }

                    seqByAsset.TryGetValue(movement.AssetId, out var seq);
                    await _store.AddAsync(FaMovement.Create(accountSetId, movement.AssetId, request.Period, seq + 1,
                        FaMovementKind.Reversal, movement.DocumentLineId, movement.MonthId,
                        movement.AfterVersionId, movement.AfterVersionId,
                        -movement.CostDelta, -movement.AccumDelta, -movement.ImpairDelta, false,
                        reversalOf: movement.Id, createdBy: actor,
                        details: JsonSerializer.Serialize(new { reason = request.Reason })), ct);
                    seqByAsset[movement.AssetId] = seq + 1;
                }

                foreach (var month in months)
                {
                    month.Deactivate();
                }

                run.Void(actor, request.Reason);
                period.ReopenToOpen(actor);
                await _store.SaveChangesAsync(ct);
                return true;
            }, ct);
        }

        /// <summary>封存期间：须已计提、无漏提、无未制证来源且对账无差异。</summary>
        public async Task SealPeriodAsync(Guid accountSetId, FaV2PeriodSealRequest request, Guid actor, CancellationToken ct = default)
        {
            var period = await GetPeriodAsync(accountSetId, request.Period, ct);
            if (period.State != FaPeriodState.Calculated)
            {
                throw new FaV2Exception("只有已计提期间可以封存。", "ASSET_PERIOD_NOT_CALCULATED", 409, request.Period);
            }

            var preview = await PreviewPeriodAsync(accountSetId, request.Period, ct);
            var reconciliation = await GetReconciliationAsync(accountSetId, request.Period, ct);
            if (preview.BlockingErrors.Count > 0 || reconciliation.Differences.Count > 0 || reconciliation.UnpostedAmount != 0m)
            {
                throw new FaV2Exception("期间存在阻断项、对账差异或未制证金额，不能封存。",
                    "ASSET_SEAL_BLOCKED", 409, request.Period, reconciliation.Differences);
            }

            period.Seal(actor, JsonSerializer.Serialize(new { preview.TotalCharge, reconciliation.ClosingCost }));
            await _store.SaveChangesAsync(ct);
        }

        /// <summary>解封期间（需 unseal 权限），退回已计提状态。</summary>
        public async Task UnsealPeriodAsync(Guid accountSetId, int periodValue, Guid actor, CancellationToken ct = default)
        {
            var period = await GetPeriodAsync(accountSetId, periodValue, ct);
            period.Unseal(actor);
            await _store.SaveChangesAsync(ct);
        }

        /// <summary>生成凭证预览：按分摊行汇总借方、按贷方政策汇总累计/摊销/待摊本金。</summary>
        public async Task<FaV2PostingPreviewDto> PreviewPostingsAsync(
            Guid accountSetId, int periodValue, CancellationToken ct = default)
        {
            var run = await _store.Query<FaRun>().AsNoTracking()
                .FirstOrDefaultAsync(r => r.AccountSetId == accountSetId && r.Period == periodValue && r.Status == FaRunStatus.Active, ct)
                ?? throw new FaV2Exception("该期间尚无有效计提批次。", "ASSET_RUN_NOT_FOUND", 404, periodValue);
            var months = await _store.Query<FaMonth>().AsNoTracking()
                .Where(m => m.AccountSetId == accountSetId && m.RunId == run.Id && m.Active && m.Charge > 0m)
                .Select(m => new { m.Id, m.AssetId, m.PolicyVersionId, m.Charge }).ToListAsync(ct);
            var monthIds = months.Select(m => m.Id).ToList();
            // 只取未制证的 FaMovement 作为来源；FaPostingLine.MovementId 指向流水而非月结存，
            // 与对账工作台的未制证口径严格一致。
            var movements = await _store.Query<FaMovement>().AsNoTracking()
                .Where(m => m.AccountSetId == accountSetId && m.Period == periodValue && m.RequiresPosting
                            && m.MonthId != null && monthIds.Contains(m.MonthId.Value))
                .GroupJoin(
                    _store.Query<FaPostingLine>().AsNoTracking().Where(l => l.AccountSetId == accountSetId && l.Active),
                    m => m.Id, l => l.MovementId,
                    (m, lines) => new { m, Count = lines.Count() })
                .Where(x => x.Count == 0)
                .Select(x => x.m)
                .ToListAsync(ct);
            var movementByMonth = movements.Where(m => m.MonthId.HasValue)
                .ToDictionary(m => m.MonthId!.Value);
            var expenses = await _store.Query<FaExpense>().AsNoTracking()
                .Where(e => e.AccountSetId == accountSetId && monthIds.Contains(e.MonthId))
                .Join(_store.Query<FaAllocation>().AsNoTracking().Where(a => a.AccountSetId == accountSetId),
                    e => e.AllocationId, a => a.Id,
                    (e, a) => new { e.MonthId, a.DebitAccountId, a.DeptId, a.ProjectId, e.Amount })
                .ToListAsync(ct);
            var versions = await _store.Query<FaVersion>().AsNoTracking()
                .Where(v => v.AccountSetId == accountSetId && months.Select(m => m.PolicyVersionId).Contains(v.Id))
                .ToDictionaryAsync(v => v.Id, ct);

            var sources = new List<FaV2PostingSourceDto>();
            var blocking = new List<FaV2RowError>();
            foreach (var month in months)
            {
                if (!movementByMonth.TryGetValue(month.Id, out var movement))
                {
                    continue;
                }

                var version = versions[month.PolicyVersionId];
                var creditAccount = version.AccumAccountId ?? version.CostAccountId;
                var monthExpenses = expenses.Where(e => e.MonthId == month.Id).ToList();
                if (monthExpenses.Sum(e => e.Amount) != month.Charge)
                {
                    blocking.Add(new FaV2RowError(0, "分摊", "分摊合计与月计提金额不等。", month.AssetId.ToString()));
                }

                foreach (var expense in monthExpenses)
                {
                    sources.Add(new FaV2PostingSourceDto(movement.Id, month.AssetId, (int)movement.Kind,
                        expense.DebitAccountId, (int)FaRuleSide.Debit, expense.Amount,
                        $"{periodValue:0000-00} 折旧/摊销借方") { DeptId = expense.DeptId, ProjectId = expense.ProjectId });
                }

                sources.Add(new FaV2PostingSourceDto(movement.Id, month.AssetId, (int)movement.Kind,
                    creditAccount, (int)FaRuleSide.Credit, movement.AccumDelta, $"{periodValue:0000-00} 折旧/摊销贷方") { DeptId = version.DeptId, ProjectId = version.ProjectId });
            }

            // 单据来源：已生效且需制证的流水（购入、价值/减值调整、处置、盘盈等），
            // 与计提来源共用同一「未制证」口径；缺对方科目或对应科目进入阻断项，整批不能制证。
            var activePostingLines = _store.Query<FaPostingLine>().AsNoTracking()
                .Where(l => l.AccountSetId == accountSetId && l.Active);
            // 仅已生效单据（未冲销）的流水进入制证来源；冲销后的原单不再产生未制证来源。
            var appliedDocLineIds = from line in _store.Query<FaDocumentLine>().AsNoTracking()
                                    join doc in _store.Query<FaDocument>().AsNoTracking() on line.DocumentId equals doc.Id
                                    where line.AccountSetId == accountSetId && doc.AccountSetId == accountSetId
                                          && doc.Status == FaDocumentStatus.Applied
                                    select line.Id;
            var docMovements = await _store.Query<FaMovement>().AsNoTracking()
                .Where(m => m.AccountSetId == accountSetId && m.Period == periodValue
                            && m.RequiresPosting && m.DocumentLineId != null
                            && appliedDocLineIds.Contains(m.DocumentLineId.Value))
                .GroupJoin(activePostingLines, m => m.Id, l => l.MovementId,
                    (m, lines) => new { m, Count = lines.Count() })
                .Where(x => x.Count == 0)
                .Select(x => x.m)
                .ToListAsync(ct);
            if (docMovements.Count > 0)
            {
                var lineIds = docMovements.Select(m => m.DocumentLineId!.Value).Distinct().ToList();
                var docLines = await _store.Query<FaDocumentLine>().AsNoTracking()
                    .Where(l => l.AccountSetId == accountSetId && lineIds.Contains(l.Id))
                    .ToDictionaryAsync(l => l.Id, ct);
                var docIds = docLines.Values.Select(l => l.DocumentId).Distinct().ToList();
                var docs = await _store.Query<FaDocument>().AsNoTracking()
                    .Where(d => d.AccountSetId == accountSetId && docIds.Contains(d.Id))
                    .ToDictionaryAsync(d => d.Id, ct);
                var versionIds = docMovements.Select(m => m.AfterVersionId).Distinct().ToList();
                var docVersions = await _store.Query<FaVersion>().AsNoTracking()
                    .Where(v => v.AccountSetId == accountSetId && versionIds.Contains(v.Id))
                    .ToDictionaryAsync(v => v.Id, ct);

                foreach (var movement in docMovements)
                {
                    if (!docLines.TryGetValue(movement.DocumentLineId!.Value, out var line)
                        || !docs.TryGetValue(line.DocumentId, out var doc)
                        || !docVersions.TryGetValue(movement.AfterVersionId, out var version))
                    {
                        blocking.Add(new FaV2RowError(0, "单据", "单据来源缺少行、单据头或卡片版本。", movement.AssetId.ToString()));
                        continue;
                    }

                    AddCounterSource(sources, blocking, movement, version.CostAccountId, FaRuleSide.Debit,
                        movement.CostDelta, line.CounterAccountId, $"{doc.DocNo} 原值", line.LineNo);
                    if (movement.AccumDelta != 0m)
                    {
                        if (version.AccumAccountId is null)
                        {
                            blocking.Add(new FaV2RowError(line.LineNo, "科目",
                                $"卡片缺少累计折旧（摊销）科目，无法生成 {doc.DocNo} 的凭证。", line.Id.ToString()));
                        }
                        else
                        {
                            AddCounterSource(sources, blocking, movement, version.AccumAccountId.Value, FaRuleSide.Credit,
                                movement.AccumDelta, line.CounterAccountId, $"{doc.DocNo} 累计折旧", line.LineNo);
                        }
                    }

                    if (movement.ImpairDelta != 0m)
                    {
                        if (version.ImpairAccountId is null)
                        {
                            blocking.Add(new FaV2RowError(line.LineNo, "科目",
                                $"卡片缺少减值准备科目，无法生成 {doc.DocNo} 的凭证。", line.Id.ToString()));
                        }
                        else
                        {
                            AddCounterSource(sources, blocking, movement, version.ImpairAccountId.Value, FaRuleSide.Credit,
                                movement.ImpairDelta, line.CounterAccountId, $"{doc.DocNo} 减值准备", line.LineNo);
                        }
                    }
                }
            }

            var debit = sources.Where(s => s.Side == (int)FaRuleSide.Debit).Sum(s => s.Amount);
            var credit = sources.Where(s => s.Side == (int)FaRuleSide.Credit).Sum(s => s.Amount);
            return new FaV2PostingPreviewDto(periodValue, sources, debit, credit, blocking);
        }

        /// <summary>
        /// 生成一条「业务科目 + 对方科目」的成对来源：正数按科目自然方向记，负数反方向记，
        /// 对方科目取单据行指定的清算/待处理科目；缺对方科目时记录阻断项而不是静默丢分录。
        /// </summary>
        private static void AddCounterSource(
            List<FaV2PostingSourceDto> sources, List<FaV2RowError> blocking, FaMovement movement,
            Guid accountId, FaRuleSide positiveSide, decimal delta, Guid? counterAccountId,
            string label, int lineNo)
        {
            if (delta == 0m)
            {
                return;
            }

            var side = delta > 0m
                ? positiveSide
                : positiveSide == FaRuleSide.Debit ? FaRuleSide.Credit : FaRuleSide.Debit;
            if (counterAccountId is null || counterAccountId == Guid.Empty)
            {
                blocking.Add(new FaV2RowError(lineNo, "对方科目", $"{label}缺少对方科目（清理/待处理科目）。",
                    movement.DocumentLineId?.ToString()));
                return;
            }

            var amount = Math.Abs(delta);
            sources.Add(new FaV2PostingSourceDto(movement.Id, movement.AssetId, (int)movement.Kind,
                accountId, (int)side, amount, label));
            var counterSide = side == FaRuleSide.Debit ? FaRuleSide.Credit : FaRuleSide.Debit;
            sources.Add(new FaV2PostingSourceDto(movement.Id, movement.AssetId, (int)movement.Kind,
                counterAccountId.Value, (int)counterSide, amount, $"{label}·对方科目"));
        }

        /// <summary>生成并过账计提凭证；按同一批次的未分配来源一次提交。</summary>
        public async Task<FaV2GeneratePostingDto> GeneratePostingsAsync(
            Guid accountSetId, FaV2GeneratePostingRequest request, Guid actor, string? idempotencyKey, CancellationToken ct = default)
        {
            var prior = await CheckIdempotencyAsync(accountSetId, "postings/generate", idempotencyKey, actor, request, ct);
            if (prior is not null)
            {
                return JsonSerializer.Deserialize<FaV2GeneratePostingDto>(prior.ResultJson)!;
            }

            return await _store.ExecuteInTransactionAsync(async () =>
            {
                await _store.LockOpeningAsync(accountSetId, ct);
                var receipt = await CheckIdempotencyAsync(accountSetId, "postings/generate", idempotencyKey, actor, request, ct);
                if (receipt is not null)
                {
                    return JsonSerializer.Deserialize<FaV2GeneratePostingDto>(receipt.ResultJson)!;
                }

                var preview = await PreviewPostingsAsync(accountSetId, request.Period, ct);
                if (preview.BlockingErrors.Count > 0 || preview.Sources.Count == 0)
                {
                    throw new FaV2Exception("没有可制证的来源或存在分摊错误。", "ASSET_POSTING_EMPTY",
                        400, request.Period, preview.BlockingErrors);
                }

                var accountIds = preview.Sources.Select(s => s.AccountId).Distinct().ToArray();
                var accounts = await _store.Query<Account>().AsNoTracking().Include(a => a.AssistTypes)
                    .Where(a => a.AccountSetId == accountSetId && accountIds.Contains(a.Id) && a.IsLeaf && a.IsEnabled)
                    .ToDictionaryAsync(a => a.Id, ct);
                var itemIds = preview.Sources.SelectMany(s => new[] { s.DeptId, s.ProjectId }).OfType<Guid>().Distinct().ToArray();
                var items = await _store.Query<AssistItem>().AsNoTracking()
                    .Where(a => a.AccountSetId == accountSetId && a.IsEnabled && itemIds.Contains(a.Id))
                    .ToDictionaryAsync(a => a.Id, a => a.Type, ct);
                string Combo(FaV2PostingSourceDto source)
                {
                    if (!accounts.TryGetValue(source.AccountId, out var account))
                        throw new FaV2Exception("凭证科目已停用或非末级。", "ASSET_POSTING_ACCOUNT_INVALID");
                    var refs = new List<AssistRef>();
                    foreach (var dim in account.AssistTypes)
                    {
                        var id = dim.Type switch
                        {
                            AssistType.Department => source.DeptId,
                            AssistType.Project => source.ProjectId,
                            _ => null,
                        };
                        if (id == null && !dim.IsRequired) continue;
                        if (id == null || items.GetValueOrDefault(id.Value) != dim.Type)
                            throw new FaV2Exception($"科目「{account.Name}」辅助档案缺失或已停用。", "ASSET_POSTING_ASSIST_INVALID");
                        refs.Add(new(dim.Type, id.Value));
                    }
                    return OpeningAssistCombo.Normalize(refs);
                }

                var groups = preview.Sources.Where(s => s.Amount != 0m)
                    .GroupBy(s => (s.AccountId, s.Side, Key: Combo(s)))
                    .Select(g => new FaVoucherLine(g.Key.AccountId, g.Key.Side == (int)FaRuleSide.Debit,
                        g.Sum(s => s.Amount), request.Summary ?? $"{request.Period:0000-00} 资产折旧摊销",
                        OpeningAssistCombo.Parse(g.Key.Key).Select(a => (a.ItemId, (int)a.Type)).ToList()))
                    .ToList();
                var (voucherId, voucherRef) = await _vouchers.PostVoucherAsync(
                    accountSetId, request.Period, request.Date, request.Word,
                    request.Summary ?? $"{request.Period:0000-00} 资产折旧摊销", groups, null, ct);

                var posting = FaPosting.Create(accountSetId, request.Period, voucherId, voucherRef,
                    FaPostingOrigin.Auto, JsonSerializer.Serialize(new { voucherId, voucherRef, debit = preview.TotalDebit }), actor);
                await _store.AddAsync(posting, ct);
                var seq = 1;
                foreach (var source in preview.Sources)
                {
                    await _store.AddAsync(FaPostingLine.Create(accountSetId, posting.Id, source.MovementId, null,
                        seq, seq, null, source.AccountId, (FaRuleSide)source.Side, source.Amount,
                        "{}", actor), ct);
                    seq++;
                }

                var dto = new FaV2GeneratePostingDto(posting.Id, voucherId, voucherRef,
                    preview.Sources.Count, preview.TotalDebit);
                await SaveCommandAsync(accountSetId, "postings/generate", idempotencyKey, actor, request, posting.Id, dto, ct);
                return dto;
            }, ct);
        }

        /// <summary>撤销自动凭证与来源关联（整组处理）。</summary>
        public async Task ReversePostingAsync(Guid accountSetId, Guid postingId, Guid actor, CancellationToken ct = default)
        {
            var posting = await _store.FindAsync<FaPosting>(accountSetId, postingId, ct)
                          ?? throw new FaV2Exception("凭证关联不存在。", "ASSET_POSTING_NOT_FOUND", 404);
            if (posting.Status != FaPostingStatus.Active)
            {
                throw new FaV2Exception("该凭证关联已解除。", "ASSET_POSTING_DETACHED", 409);
            }

            await _store.ExecuteInTransactionAsync(async () =>
            {
                await _store.LockOpeningAsync(accountSetId, ct);
                var lines = await _store.Query<FaPostingLine>()
                    .Where(l => l.AccountSetId == accountSetId && l.PostingId == postingId && l.Active)
                    .ToListAsync(ct);
                foreach (var line in lines)
                {
                    line.Deactivate();
                }

                if (posting.VoucherId.HasValue)
                {
                    await _vouchers.ReverseAutoVoucherAsync(accountSetId, posting.VoucherId.Value, ct);
                }

                posting.Detach(actor, "资产端撤销凭证关联");
                await _store.SaveChangesAsync(ct);
                return true;
            }, ct);
        }

        /// <summary>对账：上期结存 + 本期发生与期末勾稽，以及未制证来源检查（聚合下推）。</summary>
        public async Task<FaV2ReconciliationDto> GetReconciliationAsync(Guid accountSetId, int periodValue, CancellationToken ct = default)
        {
            var months = await _store.Query<FaMonth>().AsNoTracking()
                .Where(m => m.AccountSetId == accountSetId && m.Period == periodValue && m.Active)
                .GroupBy(m => 1)
                .Select(g => new
                {
                    OpeningCost = g.Sum(m => m.OpeningCost),
                    CostChange = g.Sum(m => m.CostChange),
                    Depreciation = g.Sum(m => m.Charge),
                    OutCost = g.Sum(m => m.OutCost),
                    ClosingCost = g.Sum(m => m.ClosingCost),
                    ClosingAccum = g.Sum(m => m.ClosingAccum),
                    ClosingImpair = g.Sum(m => m.ClosingImpair),
                    Count = g.Count(),
                }).FirstOrDefaultAsync(ct) ?? new { OpeningCost = 0m, CostChange = 0m, Depreciation = 0m, OutCost = 0m, ClosingCost = 0m, ClosingAccum = 0m, ClosingImpair = 0m, Count = 0 };

            var expected = await ExpectedAssetIdsAsync(accountSetId, periodValue, ct);
            var actual = await _store.Query<FaMonth>().AsNoTracking()
                .Where(m => m.AccountSetId == accountSetId && m.Period == periodValue && m.Active)
                .Select(m => m.AssetId).Distinct().CountAsync(ct);
            // 只统计当前有效月结存或已生效单据产生的流水；已撤销批次与已冲销单据的流水不能再算未制证。
            var activeMonthIds = _store.Query<FaMonth>().AsNoTracking()
                .Where(m => m.AccountSetId == accountSetId && m.Period == periodValue && m.Active)
                .Select(m => m.Id);
            var appliedDocLineIds = from line in _store.Query<FaDocumentLine>().AsNoTracking()
                                    join doc in _store.Query<FaDocument>().AsNoTracking() on line.DocumentId equals doc.Id
                                    where line.AccountSetId == accountSetId && doc.AccountSetId == accountSetId
                                          && doc.Status == FaDocumentStatus.Applied
                                    select line.Id;
            var unposted = await _store.Query<FaMovement>().AsNoTracking()
                .Where(m => m.AccountSetId == accountSetId && m.Period == periodValue && m.RequiresPosting
                            && ((m.MonthId != null && activeMonthIds.Contains(m.MonthId.Value))
                                || (m.MonthId == null && m.DocumentLineId != null
                                    && appliedDocLineIds.Contains(m.DocumentLineId.Value))))
                .GroupJoin(
                    _store.Query<FaPostingLine>().AsNoTracking().Where(l => l.AccountSetId == accountSetId && l.Active),
                    m => m.Id, l => l.MovementId,
                    (m, lines) => new { m, Count = lines.Count() })
                .Where(x => x.Count == 0)
                .SumAsync(x => x.m.CostDelta + x.m.AccumDelta + x.m.ImpairDelta, ct);

            var differences = new List<FaV2RowError>();
            if (expected.Count != actual)
            {
                differences.Add(new FaV2RowError(0, "覆盖", $"应处理 {expected.Count} 张卡，实际结果 {actual} 张卡。"));
            }

            if (unposted != 0m)
            {
                differences.Add(new FaV2RowError(0, "制证", $"存在未制证来源金额 {unposted:0.00}。"));
            }

            return new FaV2ReconciliationDto(periodValue, months.OpeningCost, months.CostChange,
                months.Depreciation, months.OutCost, months.ClosingCost, months.ClosingAccum,
                months.ClosingImpair, expected.Count, actual, Math.Max(0, expected.Count - actual), unposted, differences);
        }

        /// <summary>期间状态与有效计提批次（只读）。</summary>
        public async Task<FaV2PeriodStateDto> GetPeriodStateAsync(
            Guid accountSetId, int period, CancellationToken ct = default)
        {
            var faPeriod = await _store.Query<FaPeriod>().AsNoTracking()
                .FirstOrDefaultAsync(p => p.AccountSetId == accountSetId && p.Period == period, ct)
                ?? throw new FaV2Exception("资产期间尚未建立。", "ASSET_PERIOD_NOT_FOUND", 404, period);
            var runs = await _store.Query<FaRun>().AsNoTracking()
                .Where(r => r.AccountSetId == accountSetId && r.Period == period)
                .Select(r => new { r.Id, r.Status })
                .ToListAsync(ct);
            var active = runs.FirstOrDefault(r => r.Status == FaRunStatus.Active);
            return new FaV2PeriodStateDto(period, (int)faPeriod.State, faPeriod.InputRevision,
                faPeriod.SealedAt, runs.Count, active?.Id);
        }

        /// <summary>按期间分页查询卡片（含截至该期的最近有效版本），全部条件与分页下推数据库。</summary>
        public async Task<FaV2CardListDto> GetCardsAsync(
            Guid accountSetId, int period, string? keyword, string? dept, int? attr,
            int page, int pageSize, CancellationToken ct = default)
        {
            var safePage = Math.Max(1, page);
            var safeSize = Math.Clamp(pageSize, 1, 200);
            var query = from a in _store.Query<FixedAsset>().AsNoTracking()
                        join c in _store.Query<FixedAssetCategory>().AsNoTracking() on a.CategoryId equals c.Id
                        where a.AccountSetId == accountSetId && c.AccountSetId == accountSetId
                        select new { Card = a, CategoryAttr = c.Attr };
            if (!string.IsNullOrWhiteSpace(keyword))
            {
                var k = keyword.Trim();
                query = query.Where(x => x.Card.Code.Contains(k) || x.Card.Name.Contains(k));
            }
            if (!string.IsNullOrWhiteSpace(dept))
            {
                var d = dept.Trim();
                query = query.Where(x => x.Card.Dept == d);
            }
            if (attr.HasValue)
            {
                query = query.Where(x => (int)x.CategoryAttr == attr.Value);
            }

            var total = await query.CountAsync(ct);
            var rows = await query.OrderBy(x => x.Card.Code).ThenBy(x => x.Card.Id)
                .Skip((safePage - 1) * safeSize).Take(safeSize).ToListAsync(ct);
            var ids = rows.Select(x => x.Card.Id).ToList();
            var versions = await _store.Query<FaVersion>().AsNoTracking()
                .Where(v => v.AccountSetId == accountSetId && ids.Contains(v.AssetId) && v.PolicyPeriod <= period)
                .OrderByDescending(v => v.Seq).ToListAsync(ct);
            var latest = versions.GroupBy(v => v.AssetId)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(v => v.Seq).First());
            var items = rows.Select(row =>
            {
                var a = row.Card;
                latest.TryGetValue(a.Id, out var v);
                return new FaV2CardDto(a.Id, a.Code, a.Name, a.CategoryId, (int)row.CategoryAttr,
                    a.Dept, a.Location, a.Manager, a.Occupant, a.StartDate,
                    a.OriginValue, a.AccumulatedDepreciation, a.Impairment,
                    (int)a.Status, (int)a.PhysicalState, a.PendingDisposal, a.Revision,
                    v?.Id, v?.Seq, v is null ? null : (int)v.Method, v?.Months, v?.ResidualRate, v?.BaseAmount, v?.Paused);
            }).ToList();
            return new FaV2CardListDto(items, total, safePage, safeSize);
        }

        /// <summary>单张卡片及其截至指定期间的最近有效版本。</summary>
        public async Task<FaV2CardDto> GetCardAsync(
            Guid accountSetId, Guid cardId, int period, CancellationToken ct = default)
        {
            var row = await (from card in _store.Query<FixedAsset>().AsNoTracking()
                             join cat in _store.Query<FixedAssetCategory>().AsNoTracking() on card.CategoryId equals cat.Id
                             where card.AccountSetId == accountSetId && cat.AccountSetId == accountSetId && card.Id == cardId
                             select new { Card = card, CategoryAttr = cat.Attr }).FirstOrDefaultAsync(ct)
                      ?? throw new FaV2Exception("卡片不存在或不属于当前账套。", "ASSET_CARD_NOT_FOUND", 404);
            var cardRow = row.Card;
            var v = await _store.Query<FaVersion>().AsNoTracking()
                .Where(x => x.AccountSetId == accountSetId && x.AssetId == cardId && x.PolicyPeriod <= period)
                .OrderByDescending(x => x.Seq).FirstOrDefaultAsync(ct);
            return new FaV2CardDto(cardRow.Id, cardRow.Code, cardRow.Name, cardRow.CategoryId, (int)row.CategoryAttr,
                cardRow.Dept, cardRow.Location, cardRow.Manager, cardRow.Occupant, cardRow.StartDate,
                cardRow.OriginValue, cardRow.AccumulatedDepreciation, cardRow.Impairment,
                (int)cardRow.Status, (int)cardRow.PhysicalState, cardRow.PendingDisposal, cardRow.Revision,
                v?.Id, v?.Seq, v is null ? null : (int)v.Method, v?.Months, v?.ResidualRate, v?.BaseAmount, v?.Paused);
        }

        // —— 内部工具 ——

        private sealed record DocEffect(decimal CostChange, decimal AccumChange, decimal ImpairChange,
            decimal OutCost, decimal OutAccum, decimal OutImpair);

        private sealed class CalculationContext
        {
            public List<Guid> AssetIds = [];
            public Dictionary<Guid, FaVersion> Versions = new();
            public Dictionary<Guid, List<FaAllocation>> Allocations = new();
            public Dictionary<Guid, FaMonth> PriorMonths = new();
            public Dictionary<Guid, FaWorkload> Workloads = new();
            public Dictionary<Guid, FixedAsset> Cards = new();
            public Dictionary<Guid, FaOpening> OpeningAnchors = new();
            public Dictionary<Guid, DocEffect> DocEffects = new();
            public HashSet<Guid> Disposed = new();
        }

        private async Task<CalculationContext> BuildCalculationContextAsync(Guid accountSetId, int period, CancellationToken ct)
        {
            var context = new CalculationContext();
            context.AssetIds = await ExpectedAssetIdsAsync(accountSetId, period, ct);
            if (context.AssetIds.Count == 0)
            {
                return context;
            }

            var ids = context.AssetIds;
            context.Cards = await _store.Query<FixedAsset>().AsNoTracking()
                .Where(a => a.AccountSetId == accountSetId && ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
            var versions = await _store.Query<FaVersion>().AsNoTracking()
                .Where(v => v.AccountSetId == accountSetId && ids.Contains(v.AssetId) && v.PolicyPeriod <= period)
                .OrderByDescending(v => v.Seq).ToListAsync(ct);
            context.Versions = versions.GroupBy(v => v.AssetId)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(v => v.Seq).First());
            var versionIds = context.Versions.Values.Select(v => v.Id).ToList();
            context.Allocations = (await _store.Query<FaAllocation>().AsNoTracking()
                .Where(a => a.AccountSetId == accountSetId && versionIds.Contains(a.VersionId))
                .OrderBy(a => a.LineNo).ToListAsync(ct))
                .GroupBy(a => a.VersionId).ToDictionary(g => g.Key, g => g.ToList());

            var prior = await _store.Query<FaMonth>().AsNoTracking()
                .Where(m => m.AccountSetId == accountSetId && m.Active && m.Period < period && ids.Contains(m.AssetId))
                .OrderByDescending(m => m.Period).ToListAsync(ct);
            context.PriorMonths = prior.GroupBy(m => m.AssetId)
                .ToDictionary(g => g.Key, g => g.First());

            context.Workloads = (await _store.Query<FaWorkload>().AsNoTracking()
                .Where(w => w.AccountSetId == accountSetId && w.Active && w.Period == period && ids.Contains(w.AssetId))
                .ToListAsync(ct)).ToDictionary(w => w.AssetId);

            context.OpeningAnchors = (await _store.Query<FaOpening>().AsNoTracking()
                .Where(o => o.AccountSetId == accountSetId && o.Active && ids.Contains(o.AssetId))
                .ToListAsync(ct)).ToDictionary(o => o.AssetId);

            context.Disposed = (await _store.Query<FaDocumentLine>().AsNoTracking()
                .Where(l => l.AccountSetId == accountSetId && l.AssetId.HasValue && ids.Contains(l.AssetId.Value))
                .Join(_store.Query<FaDocument>().AsNoTracking()
                        .Where(d => d.AccountSetId == accountSetId && d.Period == period
                                    && d.Status == FaDocumentStatus.Applied
                                    && (d.Kind == FaDocumentKind.Disposal || d.Kind == FaDocumentKind.CountLoss)),
                    l => l.DocumentId, d => d.Id, (l, d) => l.AssetId!.Value)
                .Distinct().ToListAsync(ct)).ToHashSet();

            // 本期已生效（未冲销）单据对原值/累计/减值的影响，按流水汇总下推数据库，用于月结存三式勾稽。
            var appliedDocLines = from line in _store.Query<FaDocumentLine>().AsNoTracking()
                                  join document in _store.Query<FaDocument>().AsNoTracking() on line.DocumentId equals document.Id
                                  where line.AccountSetId == accountSetId && document.AccountSetId == accountSetId
                                        && document.Status == FaDocumentStatus.Applied
                                  select line.Id;
            var docMovements = await _store.Query<FaMovement>().AsNoTracking()
                .Where(m => m.AccountSetId == accountSetId && m.Period == period && m.DocumentLineId != null
                            && m.Kind != FaMovementKind.Reversal
                            && appliedDocLines.Contains(m.DocumentLineId.Value)
                            && ids.Contains(m.AssetId))
                .Select(m => new { m.AssetId, m.Kind, m.CostDelta, m.AccumDelta, m.ImpairDelta })
                .ToListAsync(ct);
            foreach (var group in docMovements.GroupBy(m => m.AssetId))
            {
                decimal costChange = 0m, accumChange = 0m, impairChange = 0m;
                decimal outCost = 0m, outAccum = 0m, outImpair = 0m;
                foreach (var movement in group)
                {
                    if (movement.Kind == FaMovementKind.Disposal)
                    {
                        outCost += -movement.CostDelta;
                        outAccum += -movement.AccumDelta;
                        outImpair += -movement.ImpairDelta;
                    }
                    else
                    {
                        costChange += movement.CostDelta;
                        accumChange += movement.AccumDelta;
                        impairChange += movement.ImpairDelta;
                    }
                }

                if (costChange != 0m || accumChange != 0m || impairChange != 0m
                    || outCost != 0m || outAccum != 0m || outImpair != 0m)
                {
                    context.DocEffects[group.Key] = new DocEffect(costChange, accumChange, impairChange,
                        outCost, outAccum, outImpair);
                }
            }

            return context;
        }

        private async Task<List<Guid>> ExpectedAssetIdsAsync(Guid accountSetId, int period, CancellationToken ct)
        {
            var prior = PreviousPeriod(period);
            var opening = _store.Query<FaOpening>().AsNoTracking()
                .Where(o => o.AccountSetId == accountSetId && o.Active).Select(o => o.AssetId);
            var lastMonth = _store.Query<FaMonth>().AsNoTracking()
                .Where(m => m.AccountSetId == accountSetId && m.Active && m.Period == prior).Select(m => m.AssetId);
            var purchases = from movement in _store.Query<FaMovement>().AsNoTracking()
                            join line in _store.Query<FaDocumentLine>().AsNoTracking() on movement.DocumentLineId equals line.Id
                            join document in _store.Query<FaDocument>().AsNoTracking() on line.DocumentId equals document.Id
                            where movement.AccountSetId == accountSetId && line.AccountSetId == accountSetId
                                && document.AccountSetId == accountSetId && document.Status == FaDocumentStatus.Applied
                                && movement.Period == period && (movement.Kind == FaMovementKind.Purchase || movement.Kind == FaMovementKind.Gain)
                            select movement.AssetId;
            // 以前期间已处置（含盘亏处置）转出的卡片不再进入本期应处理范围。
            var disposedBefore = _store.Query<FaDocumentLine>().AsNoTracking()
                .Where(l => l.AccountSetId == accountSetId && l.AssetId != null)
                .Join(_store.Query<FaDocument>().AsNoTracking()
                        .Where(d => d.AccountSetId == accountSetId && d.Status == FaDocumentStatus.Applied
                                    && (d.Kind == FaDocumentKind.Disposal || d.Kind == FaDocumentKind.CountLoss)
                                    && d.Period < period),
                    l => l.DocumentId, d => d.Id, (l, d) => l.AssetId!.Value);
            return await opening.Concat(lastMonth).Concat(purchases).Distinct()
                .Where(id => !disposedBefore.Contains(id))
                .OrderBy(id => id).ToListAsync(ct);
        }

        private FaV2PeriodPreviewLineDto ComputeLine(CalculationContext context, Guid assetId, int period)
        {
            var version = context.Versions[assetId];
            var effect = context.DocEffects.GetValueOrDefault(assetId)
                         ?? new DocEffect(0m, 0m, 0m, 0m, 0m, 0m);
            var prior = context.PriorMonths.GetValueOrDefault(assetId);
            (decimal Cost, decimal Accum, decimal Impair, int UsedMonths, decimal UsedQty) opening;
            if (prior is not null)
            {
                opening = (prior.ClosingCost, prior.ClosingAccum, prior.ClosingImpair, prior.UsedMonths, prior.UsedQty);
            }
            else if (context.OpeningAnchors.TryGetValue(assetId, out var anchor))
            {
                opening = (anchor.Cost, anchor.Accum, anchor.Impairment, anchor.UsedMonths, anchor.UsedQty);
            }
            else
            {
                opening = (0m, 0m, 0m, 0, 0m);
            }

            var workload = context.Workloads.GetValueOrDefault(assetId);
            // 新增当期（无上月结存且非期初承接卡）计提基数按本期原值变动计入成本，供当期起提的卡片使用；
            // 起提期间统一由 FirstPeriod 控制：固定资产默认次月，录入时选择当期折旧或无形资产/待摊新增当期的
            // 首个计提期间为录入当期。
            var chargeCost = prior is null && !context.OpeningAnchors.ContainsKey(assetId)
                ? effect.CostChange : opening.Cost;
            var input = new FaChargeInput(
                version.Attr, version.Method, version.Algorithm, version.FirstPeriod, period,
                version.Months, version.Residual, chargeCost, opening.Accum, opening.Impair,
                opening.UsedMonths, version.SegmentUsedMonths, version.TotalQty, opening.UsedQty,
                version.SegmentUsedQty, workload?.Quantity, version.ServiceYearStart,
                version.YearOpenBookValue, version.Paused, context.Disposed.Contains(assetId),
                false, version.BaseAmount);
            var result = FaDepreciationCalculator.Calculate(input);
            var allocations = context.Allocations.GetValueOrDefault(version.Id) ?? [];
            var expenses = new List<FaV2ExpenseLineDto>();
            if (result.Charge > 0m)
            {
                if (allocations.Count == 0)
                {
                    throw new InvalidOperationException($"卡片缺少折旧（摊销）对应科目分配行。");
                }

                var amounts = FaDepreciationCalculator.Allocate(result.Charge, allocations.Select(a => a.Weight).ToList());
                expenses = allocations.Select((a, i) => new FaV2ExpenseLineDto(a.Id, a.DebitAccountId,
                    a.DeptId, a.ProjectId, amounts[i])).ToList();
            }

            return new FaV2PeriodPreviewLineDto(assetId, context.Cards[assetId].Code, version.Name, version.Id,
                opening.Cost, opening.Accum, opening.Impair,
                effect.CostChange, effect.AccumChange, effect.ImpairChange, effect.OutCost,
                result.Charge,
                opening.Cost + effect.CostChange - effect.OutCost,
                opening.Accum + effect.AccumChange + result.Charge - effect.OutAccum,
                opening.Impair + effect.ImpairChange - effect.OutImpair,
                (int?)result.ZeroReason, result.Formula, expenses) { UsedMonths = result.UsedMonths, UsedQty = result.UsedQty };
        }

        private async Task<FaPeriod> GetPeriodAsync(Guid accountSetId, int period, CancellationToken ct, bool readOnly = false)
        {
            var accountSet = await _store.FindAccountSetAsync(accountSetId, ct)
                             ?? throw new FaV2Exception("指定的账套不存在。", "ASSET_ACCOUNT_SET_NOT_FOUND", 404);
            var book = await _store.Query<FaBook>().AsNoTracking()
                .FirstOrDefaultAsync(b => b.AccountSetId == accountSetId, ct)
                ?? throw new FaV2Exception("请先完成资产初始化启用。", "ASSET_NOT_ACTIVATED", 409);
            if (book.State != FaBookState.Active)
                throw new FaV2Exception("资产账簿尚未启用或已转只读。", "ASSET_NOT_ACTIVATED", 409);
            if (period < book.StartPeriod)
            {
                throw new FaV2Exception("期间早于资产启用月，仅可查阅。", "ASSET_PERIOD_BEFORE_START", 400, period);
            }

            if (!readOnly && period <= accountSet.ClosedPeriod)
            {
                throw new FaV2Exception("该期间总账已结账，禁止资产写入。", "ASSET_PERIOD_CLOSED", 409, period);
            }

            var existing = await _store.Query<FaPeriod>()
                .FirstOrDefaultAsync(p => p.AccountSetId == accountSetId && p.Period == period, ct);
            if (existing is not null)
            {
                return existing;
            }

            existing = FaPeriod.Create(accountSetId, period);
            if (readOnly) return existing;
            await _store.AddAsync(existing, ct);
            await _store.SaveChangesAsync(ct);
            return existing;
        }

        private static int PreviousPeriod(int period)
            => period % 100 == 1 ? (period / 100 - 1) * 100 + 12 : period - 1;

        private async Task<FaV2CommandReceipt?> CheckIdempotencyAsync<T>(
            Guid accountSetId, string operation, string? key, Guid actor, T payload, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                return null;
            }

            var digest = AssetV2OpeningService.ComputeDigest(payload, operation);
            var existing = await _store.Query<FaCommand>().AsNoTracking()
                .FirstOrDefaultAsync(c => c.AccountSetId == accountSetId && c.Operation == operation && c.RequestKey == key, ct);
            if (existing is null)
            {
                return null;
            }

            if (!existing.Matches(actor, digest))
            {
                throw new FaV2Exception("幂等键已被不同参数或不同操作人使用。", "ASSET_IDEMPOTENCY_CONFLICT", 409);
            }

            return new FaV2CommandReceipt(existing.Operation, existing.ResourceId, existing.Result);
        }

        private async Task SaveCommandAsync<T>(
            Guid accountSetId, string operation, string? key, Guid actor, T payload,
            Guid resourceId, object result, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                return;
            }

            await _store.AddAsync(FaCommand.Create(accountSetId, operation, key, actor,
                AssetV2OpeningService.ComputeDigest(payload, operation), resourceId,
                JsonSerializer.Serialize(result), actor), ct);
        }
    }

    internal static class BoolDecimalExtensions
    {
        public static decimal ToDecimal(this bool value) => value ? 1m : 0m;
    }
}
