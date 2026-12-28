using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using YunCai.Modules.FixedAssets.Domain;

namespace YunCai.Modules.FixedAssets.Application
{
    /// <summary>
    /// 资产 v2 盘点：按期间与范围冻结在账实物清单，逐行录入实盘、复核结论，
    /// 差异行生成处理单据（错位调拨 / 盘亏处置 / 盘盈建卡与盘盈单），全部落定方可完成。
    /// 所有查询与写入按账套过滤；卡片版本在冻结后变化时要求复盘。
    /// </summary>
    public sealed class AssetV2InventoryService
    {
        private readonly IAssetV2Store _store;
        private readonly AssetV2DocumentService _documents;

        public AssetV2InventoryService(IAssetV2Store store, AssetV2DocumentService documents)
        {
            _store = store;
            _documents = documents;
        }

        /// <summary>盘点单列表（按期间 / 状态过滤，分页与统计下推数据库）。</summary>
        public async Task<FaV2InventoryListDto> ListAsync(
            Guid accountSetId, int? period, int? status, int page, int pageSize, CancellationToken ct = default)
        {
            var safePage = Math.Max(1, page);
            var safeSize = Math.Clamp(pageSize, 1, 100);
            var query = _store.Query<AssetInventory>().AsNoTracking()
                .Where(i => i.AccountSetId == accountSetId);
            if (period.HasValue)
            {
                query = query.Where(i => i.Period == period.Value);
            }

            if (status.HasValue)
            {
                query = query.Where(i => (int)i.Status == status.Value);
            }

            var total = await query.CountAsync(ct);
            var heads = await query.OrderByDescending(i => i.Period).ThenByDescending(i => i.CreatedAt)
                .Skip((safePage - 1) * safeSize).Take(safeSize).ToListAsync(ct);
            var ids = heads.Select(i => i.Id).ToList();
            var stats = await _store.Query<AssetInventoryLine>().AsNoTracking()
                .Where(l => l.AccountSetId == accountSetId && ids.Contains(l.InventoryId))
                .GroupBy(l => l.InventoryId)
                .Select(g => new
                {
                    InventoryId = g.Key,
                    LineCount = g.Count(),
                    DifferenceCount = g.Count(l => l.Result == InventoryResult.Loss || l.Result == InventoryResult.Gain),
                    PendingReviewCount = g.Count(l => l.Decision == null),
                })
                .ToDictionaryAsync(x => x.InventoryId, ct);

            var items = heads.Select(h =>
            {
                stats.TryGetValue(h.Id, out var s);
                return new FaV2InventorySummaryDto(h.Id, h.Title, h.Period, (int)h.Status, h.FrozenAt,
                    h.ReviewedAt, h.FinishedAt, s?.LineCount ?? 0, s?.DifferenceCount ?? 0,
                    s?.PendingReviewCount ?? 0, h.Revision);
            }).ToList();
            return new FaV2InventoryListDto(items, total);
        }

        /// <summary>创建盘点单并冻结清单：冻结在账实物卡号、版本与位置。</summary>
        public async Task<FaV2InventoryDetailDto> CreateAsync(
            Guid accountSetId, FaV2InventoryCreateRequest request, Guid actor, CancellationToken ct = default)
        {
            var accountSet = await _store.FindAccountSetAsync(accountSetId, ct)
                             ?? throw new FaV2Exception("指定的账套不存在。", "ASSET_ACCOUNT_SET_NOT_FOUND", 404);
            var book = await _store.Query<FaBook>().AsNoTracking()
                .FirstOrDefaultAsync(b => b.AccountSetId == accountSetId, ct);
            if (book is null || book.State != FaBookState.Active)
            {
                throw new FaV2Exception("请先完成资产初始化启用。", "ASSET_NOT_ACTIVATED", 409);
            }

            if (request.Period <= accountSet.ClosedPeriod)
            {
                throw new FaV2Exception("该期间总账已结账，禁止发起盘点。", "ASSET_PERIOD_CLOSED", 409, request.Period);
            }

            var faPeriod = await _store.Query<FaPeriod>().AsNoTracking()
                .FirstOrDefaultAsync(p => p.AccountSetId == accountSetId && p.Period == request.Period, ct);
            if (faPeriod?.State == FaPeriodState.Sealed)
            {
                throw new FaV2Exception("该期间已封存，禁止发起盘点。", "ASSET_PERIOD_SEALED", 409, request.Period);
            }

            var query = from asset in _store.Query<FixedAsset>().AsNoTracking()
                        join category in _store.Query<FixedAssetCategory>().AsNoTracking() on asset.CategoryId equals category.Id
                        where asset.AccountSetId == accountSetId && category.AccountSetId == accountSetId
                              && category.Attr == FixedAssetAttr.Fixed
                              && asset.Status != FixedAssetStatus.Cleared
                              && asset.PhysicalState != FaPhysicalState.Disposed
                        select asset;
            if (!string.IsNullOrWhiteSpace(request.DeptFilter))
            {
                var dept = request.DeptFilter.Trim();
                query = query.Where(a => a.Dept == dept);
            }

            if (!string.IsNullOrWhiteSpace(request.LocationFilter))
            {
                var location = request.LocationFilter.Trim();
                query = query.Where(a => a.Location == location);
            }

            var assets = await query.OrderBy(a => a.Code).ThenBy(a => a.Id).ToListAsync(ct);
            if (assets.Count == 0)
            {
                throw new FaV2Exception("筛选范围内没有在账实物卡片。", "ASSET_INVENTORY_EMPTY", 400, request.Period);
            }

            var inventory = new AssetInventory(Guid.NewGuid(), accountSetId, request.Title, request.Period,
                request.DeptFilter, request.LocationFilter, actor.ToString(), request.Remark);
            var ids = assets.Select(a => a.Id).ToList();
            var versions = await _store.Query<FaVersion>().AsNoTracking()
                .Where(v => v.AccountSetId == accountSetId && ids.Contains(v.AssetId) && v.PolicyPeriod <= request.Period)
                .OrderByDescending(v => v.Seq).ToListAsync(ct);
            var latest = versions.GroupBy(v => v.AssetId)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(v => v.Seq).First());
            foreach (var asset in assets)
            {
                var line = new AssetInventoryLine(Guid.NewGuid(), inventory.Id, accountSetId, asset.Id,
                    asset.Code, asset.Name, asset.Model, asset.Dept, asset.Location, asset.Status.ToString());
                if (latest.TryGetValue(asset.Id, out var version))
                {
                    line.FreezeVersion(version.Id);
                }

                inventory.AddLine(line);
            }

            inventory.FreezeSnapshot();
            await _store.AddAsync(inventory, ct);
            await _store.SaveChangesAsync(ct);
            return await GetAsync(accountSetId, inventory.Id, ct);
        }

        /// <summary>盘点单详情（含明细）。</summary>
        public async Task<FaV2InventoryDetailDto> GetAsync(Guid accountSetId, Guid inventoryId, CancellationToken ct = default)
        {
            var inventory = await LoadInventoryAsync(accountSetId, inventoryId, tracking: false, ct)
                            ?? throw new FaV2Exception("盘点单不存在或不属于当前账套。", "ASSET_INVENTORY_NOT_FOUND", 404);
            return ToDetail(inventory);
        }

        /// <summary>登记盘盈候选行（账上无、实物有），不自动建卡。</summary>
        public async Task<FaV2InventoryLineDto> AddGainLineAsync(
            Guid accountSetId, Guid inventoryId, FaV2InventoryGainLineRequest request, CancellationToken ct = default)
        {
            var inventory = await LoadInventoryAsync(accountSetId, inventoryId, tracking: true, ct)
                            ?? throw new FaV2Exception("盘点单不存在或不属于当前账套。", "ASSET_INVENTORY_NOT_FOUND", 404);
            if (inventory.Status != InventoryStatus.Counting)
            {
                throw new FaV2Exception("盘点单已完成，不能再增加明细。", "ASSET_INVENTORY_FINISHED", 409, inventory.Period);
            }

            if (string.IsNullOrWhiteSpace(request.Name))
            {
                throw new FaV2Exception("盘盈候选须填写资产名称。", "ASSET_INVENTORY_GAIN_NAME", 400);
            }

            if (!string.IsNullOrWhiteSpace(request.Code))
            {
                var code = request.Code.Trim();
                var existsInBook = await _store.Query<FixedAsset>().AsNoTracking()
                    .AnyAsync(a => a.AccountSetId == accountSetId && a.Code == code, ct);
                var existsInInventory = inventory.Lines.Any(l => l.AssetId is null
                    && string.Equals(l.Code, code, StringComparison.OrdinalIgnoreCase));
                if (existsInBook || existsInInventory)
                {
                    throw new FaV2Exception("盘盈候选编码已在账上或本盘点单中登记。", "ASSET_CODE_DUPLICATE", 400,
                        rowErrors: [new FaV2RowError(0, "编号", "编码已存在。", code)]);
                }
            }

            var line = new AssetInventoryLine(Guid.NewGuid(), inventory.Id, accountSetId, null,
                request.Code, request.Name, request.Model, request.Dept, request.Location, "盘盈候选");
            if (!string.IsNullOrWhiteSpace(request.Note))
            {
                line.Record(InventoryResult.Gain, request.Note);
            }

            inventory.AddLine(line);
            await _store.AddAsync(line, ct);
            await _store.SaveChangesAsync(ct);
            return ToLine(line);
        }

        /// <summary>录入实盘结果与实物信息；已处理行不可修改。</summary>
        public async Task<FaV2InventoryLineDto> RecordLineAsync(
            Guid accountSetId, Guid inventoryId, Guid lineId, FaV2InventoryRecordLineRequest request, CancellationToken ct = default)
        {
            var inventory = await LoadInventoryAsync(accountSetId, inventoryId, tracking: true, ct)
                            ?? throw new FaV2Exception("盘点单不存在或不属于当前账套。", "ASSET_INVENTORY_NOT_FOUND", 404);
            var line = inventory.Lines.FirstOrDefault(l => l.Id == lineId)
                       ?? throw new FaV2Exception("盘点明细不存在。", "ASSET_INVENTORY_LINE_NOT_FOUND", 404);
            if (inventory.Status != InventoryStatus.Counting)
            {
                throw new FaV2Exception("盘点单已完成，不能再修改明细。", "ASSET_INVENTORY_FINISHED", 409, inventory.Period);
            }

            if (request.ExpectedRevision.HasValue && line.Revision != request.ExpectedRevision.Value)
            {
                throw new FaV2Exception("盘点明细已被其他人修改，请刷新后重试。", "ASSET_INVENTORY_CONFLICT", 409);
            }

            if (line.Processed)
            {
                throw new FaV2Exception("该明细差异已处理，不能再录入实盘结果。", "ASSET_INVENTORY_PROCESSED", 409);
            }

            line.RecordPhysical(request.ActualLocation, request.ActualOccupant, request.EvidenceRef);
            if (request.Result.HasValue)
            {
                if (!Enum.IsDefined(typeof(InventoryResult), request.Result.Value))
                {
                    throw new FaV2Exception("实盘结果取值不正确。", "ASSET_INVENTORY_RESULT", 400);
                }

                line.Record((InventoryResult)request.Result.Value, request.Note);
            }
            else if (!string.IsNullOrWhiteSpace(request.Note))
            {
                line.Record(line.Result, request.Note);
            }

            await _store.SaveChangesAsync(ct);
            return ToLine(line);
        }

        /// <summary>批量记录复核结论：确认 / 驳回 / 要求复盘。</summary>
        public async Task<FaV2InventoryDetailDto> ReviewAsync(
            Guid accountSetId, Guid inventoryId, FaV2InventoryReviewRequest request, Guid actor, CancellationToken ct = default)
        {
            var inventory = await LoadInventoryAsync(accountSetId, inventoryId, tracking: true, ct)
                            ?? throw new FaV2Exception("盘点单不存在或不属于当前账套。", "ASSET_INVENTORY_NOT_FOUND", 404);
            if (inventory.Status != InventoryStatus.Counting)
            {
                throw new FaV2Exception("盘点单已完成，不能再复核。", "ASSET_INVENTORY_FINISHED", 409, inventory.Period);
            }

            if (request.Items.Count == 0)
            {
                throw new FaV2Exception("复核至少包含一行。", "ASSET_INVENTORY_REVIEW_EMPTY", 400);
            }

            foreach (var item in request.Items)
            {
                var line = inventory.Lines.FirstOrDefault(l => l.Id == item.LineId)
                           ?? throw new FaV2Exception("盘点明细不存在。", "ASSET_INVENTORY_LINE_NOT_FOUND", 404);
                if (line.Revision != item.ExpectedRevision)
                {
                    throw new FaV2Exception("盘点明细已被其他人修改，请刷新后重试。", "ASSET_INVENTORY_CONFLICT", 409);
                }

                if (line.Processed)
                {
                    throw new FaV2Exception("已生成处理单据的差异行不能再改复核结论。", "ASSET_INVENTORY_PROCESSED", 409);
                }

                var decision = (FaInventoryDecision)item.Decision;
                if (decision is not (FaInventoryDecision.Confirmed or FaInventoryDecision.Rejected or FaInventoryDecision.Recount))
                {
                    throw new FaV2Exception("复核结论只能是确认、驳回或要求复盘。", "ASSET_INVENTORY_DECISION", 400);
                }

                if (decision == FaInventoryDecision.Rejected && string.IsNullOrWhiteSpace(item.Reason))
                {
                    throw new FaV2Exception("驳回必须填写理由。", "ASSET_INVENTORY_REJECT_REASON", 400);
                }

                var previousDecision = line.Decision;
                line.Review(decision);
                if (!string.IsNullOrWhiteSpace(item.Reason))
                {
                    line.Record(line.Result, item.Reason);
                }

                // 复盘后重新确认：以当前最新卡片版本刷新冻结版本，后续差异处理按新版本校验。
                if (decision == FaInventoryDecision.Confirmed && previousDecision == FaInventoryDecision.Recount
                    && line.AssetId is { } assetId)
                {
                    var latestVersionId = await _store.Query<FaVersion>().AsNoTracking()
                        .Where(v => v.AccountSetId == accountSetId && v.AssetId == assetId
                                    && v.PolicyPeriod <= inventory.Period)
                        .OrderByDescending(v => v.Seq)
                        .Select(v => (Guid?)v.Id).FirstOrDefaultAsync(ct);
                    if (latestVersionId is not null)
                    {
                        line.FreezeVersion(latestVersionId.Value);
                    }
                }
            }

            inventory.MarkReviewed(actor);
            await _store.SaveChangesAsync(ct);
            return ToDetail(inventory);
        }

        /// <summary>
        /// 处理复核确认的差异行：confirm 正常核实、transfer 错位调拨、gain 盘盈建卡、loss 盘亏处置。
        /// 单事务内生成并生效对应单据，回写明细已处理。
        /// </summary>
        public async Task<FaV2InventoryResolveDto> ResolveAsync(
            Guid accountSetId, Guid inventoryId, Guid lineId, FaV2InventoryResolveRequest request,
            Guid actor, CancellationToken ct = default)
        {
            var handling = (request.Handling ?? string.Empty).Trim().ToLowerInvariant();
            if (handling is not ("confirm" or "transfer" or "gain" or "loss"))
            {
                throw new FaV2Exception("处理方式只能是 confirm / transfer / gain / loss。", "ASSET_INVENTORY_HANDLING", 400);
            }

            return await _store.ExecuteInTransactionAsync(async () =>
            {
                var inventory = await LoadInventoryAsync(accountSetId, inventoryId, tracking: true, ct)
                                ?? throw new FaV2Exception("盘点单不存在或不属于当前账套。", "ASSET_INVENTORY_NOT_FOUND", 404);
                if (inventory.Status != InventoryStatus.Counting)
                {
                    throw new FaV2Exception("盘点单已完成，不能再处理差异。", "ASSET_INVENTORY_FINISHED", 409, inventory.Period);
                }

                var line = inventory.Lines.FirstOrDefault(l => l.Id == lineId)
                           ?? throw new FaV2Exception("盘点明细不存在。", "ASSET_INVENTORY_LINE_NOT_FOUND", 404);
                if (line.Revision != request.ExpectedRevision)
                {
                    throw new FaV2Exception("盘点明细已被其他人修改，请刷新后重试。", "ASSET_INVENTORY_CONFLICT", 409);
                }

                if (line.Processed)
                {
                    throw new FaV2Exception("该明细差异已处理。", "ASSET_INVENTORY_PROCESSED", 409);
                }

                if (line.Decision != FaInventoryDecision.Confirmed)
                {
                    throw new FaV2Exception("差异处理前须先经复核确认。", "ASSET_INVENTORY_NOT_REVIEWED", 409);
                }

                var docDate = PeriodEnd(inventory.Period);
                switch (handling)
                {
                    case "confirm":
                        return new FaV2InventoryResolveDto(line.Id, (int)line.Result, line.Processed,
                            line.ChangeId, line.AssetId, "已确认核实，无需生成单据。");
                    case "transfer":
                        return await TransferAsync(accountSetId, inventory, line, request, docDate, actor, ct);
                    case "gain":
                        return await GainAsync(accountSetId, inventory, line, request, docDate, actor, ct);
                    default:
                        return await LossAsync(accountSetId, inventory, line, request, docDate, actor, ct);
                }
            }, ct);
        }

        /// <summary>完成盘点：全部行已实盘、已复核，差异行已生成生效单据（或驳回并留理由）。</summary>
        public async Task<FaV2InventoryDetailDto> CompleteAsync(
            Guid accountSetId, Guid inventoryId, Guid actor, CancellationToken ct = default)
        {
            var inventory = await LoadInventoryAsync(accountSetId, inventoryId, tracking: true, ct)
                            ?? throw new FaV2Exception("盘点单不存在或不属于当前账套。", "ASSET_INVENTORY_NOT_FOUND", 404);
            if (inventory.Status == InventoryStatus.Finished)
            {
                throw new FaV2Exception("盘点单已完成。", "ASSET_INVENTORY_FINISHED", 409, inventory.Period);
            }

            var errors = new List<FaV2RowError>();
            var row = 0;
            foreach (var line in inventory.Lines)
            {
                row++;
                if (line.Result == InventoryResult.Pending)
                {
                    errors.Add(new FaV2RowError(row, "实盘", "尚未录入实盘结果。", line.Id.ToString()));
                }

                if (line.Decision is null)
                {
                    errors.Add(new FaV2RowError(row, "复核", "尚未记录复核结论。", line.Id.ToString()));
                }
                else if (line.Decision == FaInventoryDecision.Recount)
                {
                    errors.Add(new FaV2RowError(row, "复核", "复核要求复盘，尚未重新核实。", line.Id.ToString()));
                }
                else if (line.Decision == FaInventoryDecision.Rejected && string.IsNullOrWhiteSpace(line.Note))
                {
                    errors.Add(new FaV2RowError(row, "复核", "驳回须填写理由。", line.Id.ToString()));
                }

                if (line.Result is InventoryResult.Loss or InventoryResult.Gain
                    && !line.Processed && line.Decision != FaInventoryDecision.Rejected)
                {
                    errors.Add(new FaV2RowError(row, "处理", "差异行尚未生成生效处理单据。", line.Id.ToString()));
                }
            }

            if (errors.Count > 0)
            {
                throw new FaV2Exception("盘点单尚不满足完成条件。", "ASSET_INVENTORY_NOT_READY", 400,
                    inventory.Period, errors);
            }

            inventory.MarkReviewed(actor);
            inventory.Finish();
            await _store.SaveChangesAsync(ct);
            return ToDetail(inventory);
        }

        // —— 差异处理分支 ——

        private async Task<FaV2InventoryResolveDto> TransferAsync(Guid accountSetId, AssetInventory inventory,
            AssetInventoryLine line, FaV2InventoryResolveRequest request, DateOnly docDate, Guid actor, CancellationToken ct)
        {
            var assetId = line.AssetId
                          ?? throw new FaV2Exception("盘盈候选行不能发调拨，请走盘盈建卡。", "ASSET_INVENTORY_HANDLING", 400);
            var version = await EnsureVersionUnchangedAsync(accountSetId, inventory.Period, line, ct);
            if (request.TargetDeptId is null && request.TargetProjectId is null
                && string.IsNullOrWhiteSpace(request.TargetLocation) && string.IsNullOrWhiteSpace(request.TargetOccupant))
            {
                throw new FaV2Exception("调拨须至少指定目标部门、项目、地点或使用人之一。", "ASSET_INVENTORY_TRANSFER_TARGET", 400);
            }

            var after = JsonSerializer.Serialize(new
            {
                location = request.TargetLocation,
                occupant = request.TargetOccupant,
            });
            var created = await _documents.CreateDocumentCoreAsync(accountSetId, new FaV2CreateDocumentRequest(
                (int)FaDocumentKind.Transfer, "盘点错位调拨", docDate, inventory.Period,
                request.Reason ?? $"盘点错位调拨：{inventory.Title}",
                [new FaV2DocumentLineInput(assetId, version?.Seq, TargetDeptId: request.TargetDeptId,
                    TargetProjectId: request.TargetProjectId, AfterJson: after)],
                ExternalRef: inventory.Title), actor, null, ct);
            await _store.SaveChangesAsync(ct);
            await _documents.ApplyDocumentCoreAsync(accountSetId, created.Id, null, actor, ct);
            await BindInventoryLineAsync(accountSetId, created.Id, line.Id, ct);
            line.MarkProcessed(null, created.Id);
            await _store.SaveChangesAsync(ct);
            return new FaV2InventoryResolveDto(line.Id, (int)line.Result, line.Processed, created.Id, assetId,
                "错位调拨单已生成并生效。");
        }

        private async Task<FaV2InventoryResolveDto> LossAsync(Guid accountSetId, AssetInventory inventory,
            AssetInventoryLine line, FaV2InventoryResolveRequest request, DateOnly docDate, Guid actor, CancellationToken ct)
        {
            if (line.AssetId is not { } assetId)
            {
                throw new FaV2Exception("盘盈候选行不能按盘亏处理。", "ASSET_INVENTORY_HANDLING", 400);
            }

            if (request.CounterAccountId is null)
            {
                throw new FaV2Exception("盘亏处置须指定清理科目（对方科目）。", "ASSET_INVENTORY_COUNTER", 400);
            }

            var version = await EnsureVersionUnchangedAsync(accountSetId, inventory.Period, line, ct);
            var card = await _store.FindAsync<FixedAsset>(accountSetId, assetId, ct)
                       ?? throw new FaV2Exception("卡片不存在或不属于当前账套。", "ASSET_CARD_NOT_FOUND", 404);
            var created = await _documents.CreateDocumentCoreAsync(accountSetId, new FaV2CreateDocumentRequest(
                (int)FaDocumentKind.Disposal, "盘亏处置", docDate, inventory.Period,
                request.Reason ?? $"盘点盘亏：{inventory.Title}",
                [new FaV2DocumentLineInput(assetId, version?.Seq,
                    CostDelta: -card.OriginValue,
                    AccumDelta: -card.AccumulatedDepreciation,
                    ImpairDelta: -card.Impairment,
                    CounterAccountId: request.CounterAccountId)],
                ExternalRef: inventory.Title), actor, null, ct);
            await _store.SaveChangesAsync(ct);
            await _documents.ApplyDocumentCoreAsync(accountSetId, created.Id, null, actor, ct);
            await BindInventoryLineAsync(accountSetId, created.Id, line.Id, ct);
            line.MarkProcessed(null, created.Id);
            await _store.SaveChangesAsync(ct);
            return new FaV2InventoryResolveDto(line.Id, (int)line.Result, line.Processed, created.Id, assetId,
                "盘亏处置单已生成并生效。");
        }

        private async Task<FaV2InventoryResolveDto> GainAsync(Guid accountSetId, AssetInventory inventory,
            AssetInventoryLine line, FaV2InventoryResolveRequest request, DateOnly docDate, Guid actor, CancellationToken ct)
        {
            if (line.AssetId is not null)
            {
                throw new FaV2Exception("账上已有卡片的行不能按盘盈建卡。", "ASSET_INVENTORY_HANDLING", 400);
            }

            if (line.Result != InventoryResult.Gain)
            {
                throw new FaV2Exception("盘盈建卡仅适用于盘盈候选行。", "ASSET_INVENTORY_HANDLING", 400);
            }

            if (request.CategoryId is null || request.Cost is null or <= 0m || request.CounterAccountId is null)
            {
                throw new FaV2Exception("盘盈建卡须提供类别、估值原值与对方科目（待处理财产损溢）。",
                    "ASSET_INVENTORY_GAIN_INPUT", 400,
                    rowErrors: [new FaV2RowError(0, "盘盈", "估值依据不完整。", line.Id.ToString())]);
            }

            var category = await _store.FindAsync<FixedAssetCategory>(accountSetId, request.CategoryId.Value, ct)
                           ?? throw new FaV2Exception("指定的资产类别不存在。", "ASSET_CATEGORY_NOT_FOUND", 404);
            var code = string.IsNullOrWhiteSpace(request.Code) ? line.Code?.Trim() : request.Code!.Trim();
            if (string.IsNullOrWhiteSpace(code))
            {
                throw new FaV2Exception("盘盈建卡须填写资产编号。", "ASSET_INVENTORY_GAIN_CODE", 400);
            }

            if (await _store.Query<FixedAsset>().AsNoTracking()
                    .AnyAsync(a => a.AccountSetId == accountSetId && a.Code == code, ct))
            {
                throw new FaV2Exception("资产编号已存在。", "ASSET_CODE_DUPLICATE", 400,
                    rowErrors: [new FaV2RowError(0, "编号", "编码已存在。", code)]);
            }

            var name = string.IsNullOrWhiteSpace(request.Name) ? line.Name.Trim() : request.Name!.Trim();
            var startDate = request.StartDate ?? new DateOnly(inventory.Period / 100, inventory.Period % 100, 1);
            var cost = request.Cost!.Value;
            var card = FixedAsset.Create(accountSetId, code, category.Id, name, line.Model,
                line.Dept, startDate, cost);
            card.SetV2Physical(line.Dept, request.TargetLocation ?? line.Location, null,
                request.TargetOccupant ?? line.ActualOccupant);
            card.SyncV2Balances(cost, 0m, 0m);
            await _store.AddAsync(card, ct);

            var rate = category.ResidualRate;
            var residual = decimal.Round(cost * rate / 100m, 2, MidpointRounding.AwayFromZero);
            var (accumAccountId, impairAccountId) = await ResolveAccumImpairAccountsAsync(accountSetId, category, ct);
            var version = FaVersion.Create(accountSetId, card.Id, 1, null, startDate, inventory.Period,
                category.Id, category.Attr, name, category.SubjectAccountId, Guid.NewGuid(), actor);
            // 固定资产盘盈建卡当月不计提、次月起提；无形资产与长期待摊费用从建卡当期开始摊销。
            var firstPeriod = category.Attr == FixedAssetAttr.Fixed ? NextPeriod(inventory.Period) : inventory.Period;
            version.FillPolicy(DepreciationMethod.StraightLine, firstPeriod, category.Months, rate,
                residual, Math.Max(0m, cost - residual), null, false);
            version.FillPhysical(request.TargetDeptId, request.TargetProjectId,
                request.TargetLocation ?? line.Location, null,
                request.TargetOccupant ?? line.ActualOccupant, FaPhysicalState.InUse,
                accumAccountId, impairAccountId,
                JsonSerializer.Serialize(new { source = "inventory-gain", inventoryId = inventory.Id }),
                JsonSerializer.Serialize(new { categoryCode = category.Code, categoryName = category.Name }));
            await _store.AddAsync(version, ct);
            var debitAccount = request.DebitAccountId ?? category.SubjectAccountId;
            await _store.AddAsync(FaAllocation.Create(accountSetId, version.Id, 1, debitAccount, 1m,
                FaAllocationSource.Manual, request.TargetDeptId, request.TargetProjectId, createdBy: actor), ct);

            var docNo = await NextDocNoAsync(accountSetId, inventory.Period, ct);
            var doc = FaDocument.Create(accountSetId, docNo, FaDocumentKind.CountGain, "盘盈建卡", docDate,
                inventory.Period, request.Reason ?? $"盘点盘盈：{inventory.Title}", null, inventory.Title, actor);
            doc.Submit(actor);
            doc.Apply(actor);
            await _store.AddAsync(doc, ct);

            var docLine = FaDocumentLine.Create(accountSetId, doc.Id, 1, inventory.Period, card.Id, actor);
            docLine.FillAmounts(cost, 0m);
            docLine.FillTargets(request.CounterAccountId, null, request.TargetDeptId, request.TargetProjectId,
                null, line.Id);
            docLine.FillData(JsonSerializer.Serialize(new { code, name, originValue = cost }),
                JsonSerializer.Serialize(new { cost, impaired = 0m }));
            await _store.AddAsync(docLine, ct);
            await _store.AddAsync(FaMovement.Create(accountSetId, card.Id, inventory.Period, 1,
                FaMovementKind.Gain, docLine.Id, null, version.Id, version.Id, cost, 0m, 0m, true,
                createdBy: actor, details: JsonSerializer.Serialize(new { docNo, inventoryId = inventory.Id })), ct);
            if (await _store.Query<FaPeriod>()
                    .FirstOrDefaultAsync(p => p.AccountSetId == accountSetId && p.Period == inventory.Period, ct) is { } faPeriod)
            {
                faPeriod.BumpInput(actor);
            }

            line.MarkProcessed(card.Id, doc.Id);
            await _store.SaveChangesAsync(ct);
            return new FaV2InventoryResolveDto(line.Id, (int)line.Result, line.Processed, doc.Id, card.Id,
                "盘盈卡片已建立，盘盈单已生成并生效。");
        }

        // —— 内部工具 ——

        /// <summary>盘盈建卡沿用账套期初映射确定的累计/减值科目（按资产属性区分固定/无形）。</summary>
        private async Task<(Guid? Accum, Guid? Impair)> ResolveAccumImpairAccountsAsync(
            Guid accountSetId, FixedAssetCategory category, CancellationToken ct)
        {
            var accumRole = category.Attr == FixedAssetAttr.Intangible
                ? FaOpeningAccountRole.IntangibleAccum
                : FaOpeningAccountRole.FixedAccum;
            var impairRole = category.Attr == FixedAssetAttr.Intangible
                ? FaOpeningAccountRole.IntangibleImpair
                : FaOpeningAccountRole.FixedImpair;
            var batchId = await _store.Query<FaOpening>().AsNoTracking()
                .Where(o => o.AccountSetId == accountSetId && o.Active)
                .OrderByDescending(o => o.AsOf)
                .Select(o => (Guid?)o.BatchId).FirstOrDefaultAsync(ct);
            if (batchId is not null)
            {
                var roles = await _store.Query<FaOpeningBalance>().AsNoTracking()
                    .Where(b => b.AccountSetId == accountSetId && b.BatchId == batchId.Value
                                && b.Scope == FaOpeningScope.Account)
                    .Select(b => new { b.Role, b.AccountId }).ToListAsync(ct);
                var accum = roles.Where(r => r.Role == accumRole).Select(r => (Guid?)r.AccountId).FirstOrDefault();
                var impair = roles.Where(r => r.Role == impairRole).Select(r => (Guid?)r.AccountId).FirstOrDefault();
                if (accum is not null || impair is not null)
                {
                    return (accum, impair);
                }
            }

            var template = await _store.Query<FaVersion>().AsNoTracking()
                .Where(v => v.AccountSetId == accountSetId && v.CategoryId == category.Id
                            && (v.AccumAccountId != null || v.ImpairAccountId != null))
                .OrderByDescending(v => v.Seq)
                .Select(v => new { v.AccumAccountId, v.ImpairAccountId }).FirstOrDefaultAsync(ct);
            return (template?.AccumAccountId, template?.ImpairAccountId);
        }

        private async Task<FaVersion?> EnsureVersionUnchangedAsync(
            Guid accountSetId, int period, AssetInventoryLine line, CancellationToken ct)
        {
            if (line.AssetId is not { } assetId)
            {
                return null;
            }

            var latest = await _store.Query<FaVersion>().AsNoTracking()
                .Where(v => v.AccountSetId == accountSetId && v.AssetId == assetId && v.PolicyPeriod <= period)
                .OrderByDescending(v => v.Seq).FirstOrDefaultAsync(ct);
            if (line.FrozenVersionId.HasValue && latest is not null && line.FrozenVersionId != latest.Id)
            {
                throw new FaV2Exception("卡片在盘点冻结后已发生变化，请复盘后再处理。",
                    "ASSET_INVENTORY_RECOUNT", 409, period,
                    [new FaV2RowError(0, "版本", "卡片版本已变化。", line.Id.ToString())]);
            }

            return latest;
        }

        private async Task BindInventoryLineAsync(Guid accountSetId, Guid documentId, Guid inventoryLineId, CancellationToken ct)
        {
            var docLine = await _store.Query<FaDocumentLine>().AsNoTracking()
                .FirstOrDefaultAsync(l => l.AccountSetId == accountSetId && l.DocumentId == documentId, ct);
            if (docLine is null)
            {
                return;
            }

            var tracked = await _store.Query<FaDocumentLine>()
                .FirstOrDefaultAsync(l => l.AccountSetId == accountSetId && l.Id == docLine.Id, ct);
            tracked?.FillTargets(docLine.CounterAccountId, docLine.TargetCategoryId, docLine.TargetDeptId,
                docLine.TargetProjectId, docLine.ExpectedSeq, inventoryLineId);
        }

        private async Task<string> NextDocNoAsync(Guid accountSetId, int period, CancellationToken ct)
        {
            var count = await _store.Query<FaDocument>().AsNoTracking()
                .CountAsync(d => d.AccountSetId == accountSetId && d.Period == period, ct);
            return $"FA-{period}-{count + 1:D5}";
        }

        private Task<AssetInventory?> LoadInventoryAsync(Guid accountSetId, Guid inventoryId, bool tracking, CancellationToken ct)
        {
            var query = _store.Query<AssetInventory>()
                .Include(i => i.Lines)
                .Where(i => i.AccountSetId == accountSetId && i.Id == inventoryId);
            if (!tracking)
            {
                query = query.AsNoTracking();
            }

            return query.FirstOrDefaultAsync(ct);
        }

        private static DateOnly PeriodEnd(int period)
            => new(period / 100, period % 100, DateTime.DaysInMonth(period / 100, period % 100));

        /// <summary>下一会计期间（yyyyMM，12 月跨年到次年 1 月）。</summary>
        private static int NextPeriod(int period)
            => period % 100 == 12 ? (period / 100 + 1) * 100 + 1 : period + 1;

        private static FaV2InventoryDetailDto ToDetail(AssetInventory inventory)
            => new(inventory.Id, inventory.Title, inventory.Period, inventory.DeptFilter, inventory.LocationFilter,
                inventory.Remark, (int)inventory.Status, inventory.FrozenAt, inventory.ReviewedAt, inventory.FinishedAt,
                inventory.Revision, inventory.Lines.OrderBy(l => l.Code).ThenBy(l => l.Id).Select(ToLine).ToList());

        private static FaV2InventoryLineDto ToLine(AssetInventoryLine line)
            => new(line.Id, line.AssetId, line.Code, line.Name, line.Model, line.Dept, line.Location,
                line.BookStatusText, (int)line.Result, line.Processed, line.ChangeId, line.FrozenVersionId,
                line.ActualLocation, line.ActualOccupant, line.EvidenceRef,
                line.Decision.HasValue ? (int)line.Decision.Value : null, line.Note, line.Revision);
    }
}
