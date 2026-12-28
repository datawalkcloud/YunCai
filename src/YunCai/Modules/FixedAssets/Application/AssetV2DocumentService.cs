using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.FixedAssets.Domain;

namespace YunCai.Modules.FixedAssets.Application
{
    /// <summary>
    /// 资产 v2 通用业务单据：草稿 → 待执行 → 已生效，以及撤回与冲销。
    /// 生效时校验 expectedSeq 与未结账期间，同事务追加版本与流水并递增期间输入修订号。
    /// </summary>
    public sealed class AssetV2DocumentService
    {
        private readonly IAssetV2Store _store;

        public AssetV2DocumentService(IAssetV2Store store) => _store = store;

        public async Task<FaV2DocumentDto> CreateDocumentAsync(
            Guid accountSetId, FaV2CreateDocumentRequest request, Guid actor, string? idempotencyKey, CancellationToken ct = default)
            => await _store.ExecuteInTransactionAsync(
                () => CreateDocumentCoreAsync(accountSetId, request, actor, idempotencyKey, ct), ct);

        /// <summary>在调用方事务内创建单据（供盘点等流程复用，不另开事务）。</summary>
        internal async Task<FaV2DocumentDto> CreateDocumentCoreAsync(
            Guid accountSetId, FaV2CreateDocumentRequest request, Guid actor, string? idempotencyKey, CancellationToken ct = default)
        {
            await EnsureOpenPeriodAsync(accountSetId, request.Period, ct);
            if (request.Lines.Count == 0)
            {
                throw new FaV2Exception("单据至少包含一行资产。", "ASSET_DOCUMENT_EMPTY");
            }

            if (!string.IsNullOrWhiteSpace(idempotencyKey))
            {
                var existing = await _store.Query<FaCommand>().AsNoTracking()
                    .FirstOrDefaultAsync(c => c.AccountSetId == accountSetId
                        && c.Operation == "documents/create" && c.RequestKey == idempotencyKey, ct);
                if (existing is not null)
                {
                    if (!existing.Matches(actor, AssetV2OpeningService.ComputeDigest(request, "documents/create")))
                    {
                        throw new FaV2Exception("幂等键参数冲突。", "ASSET_IDEMPOTENCY_CONFLICT", 409);
                    }

                    return JsonSerializer.Deserialize<FaV2DocumentDto>(existing.Result)!;
                }
            }

            var seq = await _store.Query<FaDocument>().AsNoTracking()
                .Where(d => d.AccountSetId == accountSetId)
                .Select(d => d.DocNo).CountAsync(ct);
            var doc = FaDocument.Create(accountSetId, $"FA-{request.Period}-{seq + 1:D5}",
                (FaDocumentKind)request.Kind, request.Way, request.DocDate, request.Period,
                request.Reason, request.ReversesId, request.ExternalRef, actor);
            await _store.AddAsync(doc, ct);

            var disposalDefaults = new Dictionary<Guid, string>();
            if (doc.Kind == FaDocumentKind.Disposal)
            {
                var defaultCardIds = request.Lines.Where(line => line.CounterAccountId is null)
                    .Select(line => line.AssetId).Distinct().ToArray();
                if (defaultCardIds.Length > 0)
                {
                    var versions = _store.Query<FaVersion>().AsNoTracking()
                        .Where(version => version.AccountSetId == accountSetId && version.PolicyPeriod <= request.Period);
                    disposalDefaults = await versions.Where(version => defaultCardIds.Contains(version.AssetId) &&
                            !versions.Any(later => later.AssetId == version.AssetId && later.Seq > version.Seq))
                        .ToDictionaryAsync(version => version.AssetId, version => version.Profile, ct);
                }
            }

            for (var i = 0; i < request.Lines.Count; i++)
            {
                var lineInput = request.Lines[i];
                var asset = await _store.FindAsync<FixedAsset>(accountSetId, lineInput.AssetId, ct)
                            ?? throw new FaV2Exception($"第 {i + 1} 行引用的卡片不属于当前账套。",
                                "ASSET_CROSS_ACCOUNT_SET", 404, rowErrors:
                                [new FaV2RowError(i + 1, "资产", "卡片不存在或属于其他账套。")]);
                var line = FaDocumentLine.Create(accountSetId, doc.Id, i + 1, request.Period, asset.Id, actor);
                line.FillAmounts(lineInput.CostDelta, lineInput.AccumDelta, lineInput.ProceedsExTax,
                    lineInput.OutputTax, lineInput.Fee, lineInput.InputTax, lineInput.ImpairDelta);
                var counter = lineInput.CounterAccountId;
                if (counter is null && disposalDefaults.TryGetValue(asset.Id, out var profile) &&
                    Guid.TryParse(TryGetString(ParseAfter(profile), "disposalAccountId"), out var configured))
                    counter = configured;
                line.FillTargets(counter, lineInput.TargetCategoryId,
                    lineInput.TargetDeptId, lineInput.TargetProjectId, lineInput.ExpectedSeq);
                line.FillData(JsonSerializer.Serialize(new { asset.Code, asset.OriginValue, asset.AccumulatedDepreciation }),
                    lineInput.AfterJson ?? "{}");
                await _store.AddAsync(line, ct);
            }

            doc.Submit(actor);
            var dto = new FaV2DocumentDto(doc.Id, doc.DocNo, (int)doc.Kind, (int)doc.Status,
                doc.Period, request.Lines.Count, request.Lines.Sum(l => l.CostDelta));
            if (!string.IsNullOrWhiteSpace(idempotencyKey))
            {
                await _store.AddAsync(FaCommand.Create(accountSetId, "documents/create", idempotencyKey, actor,
                    AssetV2OpeningService.ComputeDigest(request, "documents/create"), doc.Id,
                    JsonSerializer.Serialize(dto), actor), ct);
            }

            return dto;
        }

        /// <summary>生效单据：按卡升序加锁口径校验 expectedSeq，追加版本与流水。</summary>
        public async Task<FaV2DocumentDto> ApplyDocumentAsync(
            Guid accountSetId, Guid documentId, long? expectedRevision, Guid actor, CancellationToken ct = default)
            => await _store.ExecuteInTransactionAsync(
                () => ApplyDocumentCoreAsync(accountSetId, documentId, expectedRevision, actor, ct), ct);

        /// <summary>在调用方事务内生效单据。</summary>
        internal async Task<FaV2DocumentDto> ApplyDocumentCoreAsync(
            Guid accountSetId, Guid documentId, long? expectedRevision, Guid actor, CancellationToken ct = default)
        {
            var doc = await _store.FindAsync<FaDocument>(accountSetId, documentId, ct)
                      ?? throw new FaV2Exception("单据不存在。", "ASSET_DOCUMENT_NOT_FOUND", 404);
            if (doc.Status is not (FaDocumentStatus.Draft or FaDocumentStatus.Pending))
            {
                throw new FaV2Exception("当前单据状态不允许生效。", "ASSET_DOCUMENT_STATUS", 409);
            }

            if (expectedRevision.HasValue && doc.Revision != expectedRevision)
            {
                throw new FaV2Exception("单据已被其他人修改。", "ASSET_DOCUMENT_CONFLICT", 409);
            }

            var lines = await _store.Query<FaDocumentLine>().AsNoTracking()
                .Where(l => l.AccountSetId == accountSetId && l.DocumentId == doc.Id)
                .OrderBy(l => l.LineNo).ToListAsync(ct);
            var faPeriod = await _store.Query<FaPeriod>()
                .FirstOrDefaultAsync(p => p.AccountSetId == accountSetId && p.Period == doc.Period, ct)
                ?? throw new FaV2Exception("资产期间尚未建立。", "ASSET_PERIOD_NOT_FOUND", 404, doc.Period);
            if (faPeriod.State == FaPeriodState.Sealed)
            {
                throw new FaV2Exception("期间已封存，不能生效单据。", "ASSET_PERIOD_SEALED", 409, doc.Period);
            }

            if (faPeriod.State == FaPeriodState.Calculated
                || await _store.Query<FaRun>().AsNoTracking().AnyAsync(
                    r => r.AccountSetId == accountSetId && r.Period == doc.Period && r.Status == FaRunStatus.Active, ct))
            {
                throw new FaV2Exception("该期间已计提，请先撤销计提批次后再生效单据。",
                    "ASSET_PERIOD_CALCULATED", 409, doc.Period);
            }

            var seqByAsset = await _store.Query<FaVersion>().AsNoTracking()
                .Where(v => v.AccountSetId == accountSetId && lines.Select(l => l.AssetId).Contains(v.AssetId))
                .GroupBy(v => v.AssetId).Select(g => new { AssetId = g.Key, Max = g.Max(v => v.Seq) })
                .ToDictionaryAsync(x => x.AssetId, x => x.Max, ct);

            foreach (var line in lines)
            {
                if (!line.AssetId.HasValue)
                {
                    throw new FaV2Exception("生效前必须确定每行对应的卡片。", "ASSET_DOCUMENT_LINE_NO_ASSET", 400,
                        rowErrors: [new FaV2RowError(line.LineNo, "资产", "缺少卡片。")]);
                }

                seqByAsset.TryGetValue(line.AssetId.Value, out var seq);
                if (line.ExpectedSeq.HasValue && line.ExpectedSeq.Value != seq)
                {
                    throw new FaV2Exception("卡片版本已变化，请重新核对单据。", "ASSET_VERSION_CONFLICT", 409,
                        doc.Period, [new FaV2RowError(line.LineNo, "版本", $"期望 {line.ExpectedSeq}，实际 {seq}")]);
                }

                var version = await _store.Query<FaVersion>()
                    .Where(v => v.AccountSetId == accountSetId && v.AssetId == line.AssetId && v.Seq == seq)
                    .FirstOrDefaultAsync(ct)
                    ?? throw new FaV2Exception("找不到卡片当前版本。", "ASSET_VERSION_NOT_FOUND", 404);
                var after = ParseAfter(line.AfterData);
                var nextVersion = FaVersion.Create(accountSetId, version.AssetId, seq + 1, line.Id,
                    doc.DocDate, doc.Period, line.TargetCategoryId ?? version.CategoryId, version.Attr,
                    version.Name, version.CostAccountId, version.PolicySegmentId, actor);
                var method = TryGetInt(after, "method") is { } m ? (DepreciationMethod)m : version.Method;
                var months = TryGetInt(after, "months") ?? version.Months;
                var residualRate = TryGetDecimal(after, "residualRate") ?? version.ResidualRate;
                var residual = decimal.Round((version.BaseAmount + line.CostDelta + version.Residual) * residualRate / 100m,
                    2, MidpointRounding.AwayFromZero);
                nextVersion.FillPolicy(method, version.FirstPeriod, months, residualRate,
                    residual, version.BaseAmount + line.CostDelta, version.TotalQty, version.Paused,
                    version.Algorithm, version.SegmentUsedMonths, version.SegmentUsedQty,
                    version.ServiceYearStart, version.YearOpenBookValue);
                nextVersion.FillPhysical(line.TargetDeptId ?? version.DeptId, line.TargetProjectId ?? version.ProjectId,
                    TryGetString(after, "location") ?? version.Location,
                    TryGetString(after, "manager") ?? version.Manager,
                    TryGetString(after, "occupant") ?? version.Occupant,
                    version.PhysicalState,
                    version.AccumAccountId, version.ImpairAccountId, version.Profile, version.Labels,
                    version.CostAssistKey, version.AccumAssistKey, version.ImpairAssistKey);
                await _store.AddAsync(nextVersion, ct);
                // 资产变更生成新版本，原有费用分摊随版本结转。
                var allocations = await _store.Query<FaAllocation>().AsNoTracking()
                    .Where(a => a.AccountSetId == accountSetId && a.VersionId == version.Id).ToListAsync(ct);
                foreach (var allocation in allocations)
                    await _store.AddAsync(FaAllocation.Create(accountSetId, nextVersion.Id, allocation.LineNo,
                        allocation.DebitAccountId, allocation.Weight, allocation.Source, allocation.DeptId,
                        allocation.ProjectId, allocation.Labels, actor), ct);
                seqByAsset[line.AssetId.Value] = seq + 1;

                if (!await _store.Query<FaMovement>().AsNoTracking()
                        .AnyAsync(m => m.AccountSetId == accountSetId && m.DocumentLineId == line.Id && m.ReversalOf == null, ct))
                {
                    var movementSeq = await _store.Query<FaMovement>().AsNoTracking()
                        .Where(m => m.AccountSetId == accountSetId && m.AssetId == line.AssetId && m.Period == doc.Period)
                        .Select(m => (int?)m.Seq).MaxAsync(ct) ?? 0;
                    var movementKind = doc.Kind switch
                    {
                        FaDocumentKind.Purchase or FaDocumentKind.CountGain => FaMovementKind.Purchase,
                        FaDocumentKind.Disposal or FaDocumentKind.CountLoss => FaMovementKind.Disposal,
                        FaDocumentKind.Impairment => FaMovementKind.ImpairAdjust,
                        FaDocumentKind.ValueAdjust or FaDocumentKind.Correction =>
                            line.ImpairDelta != 0m && line.CostDelta == 0m && line.AccumDelta == 0m
                                ? FaMovementKind.ImpairAdjust
                                : line.CostDelta >= 0m ? FaMovementKind.CostAdjust : FaMovementKind.AccumAdjust,
                        _ => FaMovementKind.Transfer,
                    };
                    var requiresPosting = doc.Kind is not (FaDocumentKind.Transfer
                        or FaDocumentKind.EstimateChange or FaDocumentKind.DepreciationPolicyChange)
                        && (line.CostDelta != 0m || line.AccumDelta != 0m || line.ImpairDelta != 0m);
                    await _store.AddAsync(FaMovement.Create(accountSetId, line.AssetId.Value, doc.Period, movementSeq + 1,
                        movementKind, line.Id, null, version.Id, nextVersion.Id,
                        line.CostDelta, line.AccumDelta, line.ImpairDelta, requiresPosting,
                        createdBy: actor), ct);
                }

                await ApplyCardEffectAsync(accountSetId, doc, line, after, ct);
            }

            doc.Apply(actor);
            faPeriod.BumpInput(actor);
            await _store.SaveChangesAsync(ct);
            return new FaV2DocumentDto(doc.Id, doc.DocNo, (int)doc.Kind, (int)doc.Status,
            doc.Period, lines.Count, lines.Sum(l => l.CostDelta));
        }

        public async Task WithdrawDocumentAsync(Guid accountSetId, Guid documentId, Guid actor, CancellationToken ct = default)
        {
            var doc = await _store.FindAsync<FaDocument>(accountSetId, documentId, ct)
                      ?? throw new FaV2Exception("单据不存在。", "ASSET_DOCUMENT_NOT_FOUND", 404);
            doc.Withdraw(actor);
            await _store.SaveChangesAsync(ct);
        }

        public async Task ReverseDocumentAsync(Guid accountSetId, Guid documentId, string reason, Guid actor, CancellationToken ct = default)
        {
            await _store.ExecuteInTransactionAsync(async () =>
            {
                var doc = await _store.FindAsync<FaDocument>(accountSetId, documentId, ct)
                          ?? throw new FaV2Exception("单据不存在。", "ASSET_DOCUMENT_NOT_FOUND", 404);
                var faPeriod = await _store.Query<FaPeriod>().AsNoTracking()
                    .FirstOrDefaultAsync(p => p.AccountSetId == accountSetId && p.Period == doc.Period, ct);
                if (faPeriod?.State == FaPeriodState.Sealed)
                {
                    throw new FaV2Exception("期间已封存，不能冲销单据。", "ASSET_PERIOD_SEALED", 409, doc.Period);
                }

                if (faPeriod?.State == FaPeriodState.Calculated
                    || await _store.Query<FaRun>().AsNoTracking().AnyAsync(
                        r => r.AccountSetId == accountSetId && r.Period == doc.Period && r.Status == FaRunStatus.Active, ct))
                {
                    throw new FaV2Exception("该期间已计提，请先撤销计提批次后再冲销单据。",
                        "ASSET_PERIOD_CALCULATED", 409, doc.Period);
                }

                var lines = await _store.Query<FaDocumentLine>().AsNoTracking()
                    .Where(l => l.AccountSetId == accountSetId && l.DocumentId == doc.Id).ToListAsync(ct);
                var movements = await _store.Query<FaMovement>()
                    .Where(m => m.AccountSetId == accountSetId && lines.Select(l => l.Id).Contains(m.DocumentLineId!.Value)
                                && m.ReversalOf == null)
                    .ToListAsync(ct);
                foreach (var movement in movements)
                {
                    var seq = await _store.Query<FaMovement>().AsNoTracking()
                        .Where(m => m.AccountSetId == accountSetId && m.AssetId == movement.AssetId && m.Period == movement.Period)
                        .Select(m => (int?)m.Seq).MaxAsync(ct) ?? 0;
                    await _store.AddAsync(FaMovement.Create(accountSetId, movement.AssetId, movement.Period, seq + 1,
                        FaMovementKind.Reversal, movement.DocumentLineId, movement.MonthId,
                        movement.BeforeVersionId, movement.AfterVersionId,
                        -movement.CostDelta, -movement.AccumDelta, -movement.ImpairDelta, false,
                        reversalOf: movement.Id, createdBy: actor,
                        details: JsonSerializer.Serialize(new { reason })), ct);

                    var card = await _store.FindAsync<FixedAsset>(accountSetId, movement.AssetId, ct);
                    if (card is not null)
                    {
                        card.ApplyV2Delta(-movement.CostDelta, -movement.AccumDelta, -movement.ImpairDelta);
                        if (doc.Kind is FaDocumentKind.Disposal or FaDocumentKind.CountLoss)
                        {
                            card.RestoreV2();
                        }
                    }
                }

                doc.Reverse(actor);
                if (await _store.Query<FaPeriod>()
                        .FirstOrDefaultAsync(p => p.AccountSetId == accountSetId && p.Period == doc.Period, ct) is { } period)
                {
                    period.BumpInput(actor);
                }

                await _store.SaveChangesAsync(ct);
                return true;
            }, ct);
        }

        private async Task ApplyCardEffectAsync(Guid accountSetId, FaDocument doc, FaDocumentLine line,
            JsonElement after, CancellationToken ct)
        {
            var card = await _store.FindAsync<FixedAsset>(accountSetId, line.AssetId!.Value, ct);
            if (card is null)
            {
                return;
            }

            switch (doc.Kind)
            {
                case FaDocumentKind.Transfer:
                    card.SetV2Physical(
                        TryGetString(after, "dept") ?? card.Dept,
                        TryGetString(after, "location") ?? card.Location,
                        TryGetString(after, "manager") ?? card.Manager,
                        TryGetString(after, "occupant") ?? card.Occupant);
                    if (line.TargetDeptId.HasValue || line.TargetProjectId.HasValue)
                    {
                        card.SetAssistLinks(line.TargetDeptId ?? card.DeptAssistItemId,
                            line.TargetProjectId ?? card.ProjectAssistItemId);
                    }

                    break;
                case FaDocumentKind.EstimateChange:
                case FaDocumentKind.DepreciationPolicyChange:
                    break;
                default:
                    card.ApplyV2Delta(line.CostDelta, line.AccumDelta, line.ImpairDelta);
                    if (doc.Kind is FaDocumentKind.Disposal or FaDocumentKind.CountLoss)
                    {
                        card.DisposeV2(doc.DocDate);
                    }

                    break;
            }
        }

        private static JsonElement ParseAfter(string json)
        {
            try
            {
                using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json);
                return document.RootElement.Clone();
            }
            catch (JsonException)
            {
                return default;
            }
        }

        private static string? TryGetString(JsonElement element, string name)
            => element.ValueKind == JsonValueKind.Object
               && element.TryGetProperty(name, out var value)
               && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;

        private static int? TryGetInt(JsonElement element, string name)
            => element.ValueKind == JsonValueKind.Object
               && element.TryGetProperty(name, out var value)
               && value.ValueKind == JsonValueKind.Number
               && value.TryGetInt32(out var number)
                ? number
                : null;

        private static decimal? TryGetDecimal(JsonElement element, string name)
            => element.ValueKind == JsonValueKind.Object
               && element.TryGetProperty(name, out var value)
               && value.ValueKind == JsonValueKind.Number
               && value.TryGetDecimal(out var number)
                ? number
                : null;

        private async Task EnsureOpenPeriodAsync(Guid accountSetId, int period, CancellationToken ct)
        {
            var accountSet = await _store.FindAccountSetAsync(accountSetId, ct)
                             ?? throw new FaV2Exception("指定的账套不存在。", "ASSET_ACCOUNT_SET_NOT_FOUND", 404);
            if (period <= accountSet.ClosedPeriod)
            {
                throw new FaV2Exception("所选期间已结账，禁止发起单据。", "ASSET_PERIOD_CLOSED", 409, period);
            }

            var faPeriod = await _store.Query<FaPeriod>().AsNoTracking()
                .FirstOrDefaultAsync(p => p.AccountSetId == accountSetId && p.Period == period, ct);
            if (faPeriod?.State == FaPeriodState.Sealed)
            {
                throw new FaV2Exception("所选期间已封存，禁止发起单据。", "ASSET_PERIOD_SEALED", 409, period);
            }
        }
    }
}
