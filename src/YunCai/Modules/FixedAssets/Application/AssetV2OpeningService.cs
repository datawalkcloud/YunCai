using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Assist.Domain;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.FixedAssets.Domain;
using YunCai.Modules.Vouchers.Domain;

namespace YunCai.Modules.FixedAssets.Application
{
    /// <summary>
    /// 资产初始化（v2）应用服务：总账取数、期初卡片草稿、导入预检、科目期初建议与受限写入、
    /// 首月试算、确认启用与撤销。初始化全程不生成购入、折旧或调平凭证。
    /// </summary>
    public sealed partial class AssetV2OpeningService
    {
        private readonly IAssetV2Store _store;
        private readonly IAssetV2LedgerPort _ledger;

        public AssetV2OpeningService(IAssetV2Store store, IAssetV2LedgerPort ledger)
        {
            _store = store;
            _ledger = ledger;
        }

        /// <summary>工作台待办：全部计数与金额下推数据库聚合。</summary>
        public async Task<FaV2WorkbenchDto> GetWorkbenchAsync(Guid accountSetId, int period, CancellationToken ct = default)
        {
            var accountSet = await _store.FindAccountSetAsync(accountSetId, ct)
                             ?? throw new FaV2Exception("指定的账套不存在。", "ASSET_ACCOUNT_SET_NOT_FOUND", 404);
            var book = await _store.Query<FaBook>().AsNoTracking()
                .FirstOrDefaultAsync(b => b.AccountSetId == accountSetId, ct);
            var confirmedBatch = await _store.Query<FaOpeningBatch>().AsNoTracking()
                .FirstOrDefaultAsync(b => b.AccountSetId == accountSetId && b.State == FaOpeningBatchState.Confirmed, ct);
            var pendingDocs = await _store.Query<FaDocument>().AsNoTracking()
                .CountAsync(d => d.AccountSetId == accountSetId && d.Status == FaDocumentStatus.Pending, ct);
            var activeRun = await _store.Query<FaRun>().AsNoTracking()
                .FirstOrDefaultAsync(r => r.AccountSetId == accountSetId && r.Period == period && r.Status == FaRunStatus.Active, ct);
            var missingWorkload = await _store.Query<FaMonth>().AsNoTracking()
                .Where(m => m.AccountSetId == accountSetId && m.Period == period && m.Active && m.ZeroReason == null && m.Charge == 0m)
                .CountAsync(ct);
            var unreconciled = await _store.Query<FaOpeningBalance>().AsNoTracking()
                .CountAsync(b => b.AccountSetId == accountSetId
                                 && b.BatchId == (confirmedBatch != null ? confirmedBatch.Id : Guid.Empty)
                                 && b.GlAmount != b.CardAmount, ct);
            var toPost = await _store.Query<FaMovement>().AsNoTracking()
                .Where(m => m.AccountSetId == accountSetId && m.Period == period && m.RequiresPosting)
                .GroupJoin(
                    _store.Query<FaPostingLine>().AsNoTracking().Where(l => l.AccountSetId == accountSetId && l.Active),
                    m => m.Id, l => l.MovementId,
                    (m, lines) => new { m, Count = lines.Count() })
                .Where(x => x.Count == 0)
                .SumAsync(x => x.m.CostDelta + x.m.AccumDelta + x.m.ImpairDelta, ct);

            var nextAction = confirmedBatch is null ? "进入资产初始化"
                : pendingDocs > 0 ? "处理待执行单据"
                : activeRun is null ? "执行本月计提试算"
                : toPost != 0m ? "生成资产凭证"
                : "核对总账并封存期间";

            return new FaV2WorkbenchDto(
                period, book?.State == FaBookState.Active, confirmedBatch is not null,
                confirmedBatch?.StartPeriod ?? book?.StartPeriod ?? accountSet.StartYear * 100 + accountSet.StartMonth,
                pendingDocs, missingWorkload, activeRun is null ? 1 : 0, toPost, unreconciled,
                activeRun?.CreatedAt, nextAction);
        }

        /// <summary>从总账获取期初（只读）：返回应有余额、卡片合计、逐项差额与来源令牌。</summary>
        public async Task<FaV2OpeningPreviewDto> GetOpeningPreviewAsync(
            Guid accountSetId, FaV2OpeningPreviewRequest request, CancellationToken ct = default)
        {
            var accountSet = await _store.FindAccountSetAsync(accountSetId, ct)
                             ?? throw new FaV2Exception("指定的账套不存在。", "ASSET_ACCOUNT_SET_NOT_FOUND", 404);
            var startKey = accountSet.StartPeriodKey();
            var draft = await FindCurrentOpeningBatchAsync(accountSetId, ct);
            var confirmed = draft?.State == FaOpeningBatchState.Confirmed;
            var startPeriod = ResolveOpeningStartPeriod(startKey, request.StartPeriod, draft);
            var asOf = PreviousPeriod(startPeriod);
            var asOfDate = PeriodEndDate(asOf);
            var cards = draft is null ? [] : await LoadDraftCardsAsync(accountSetId, draft.Id, ct);
            if (confirmed)
            {
                var snapshot = await _store.Query<FaOpeningBalance>().AsNoTracking()
                    .Where(b => b.AccountSetId == accountSetId && b.BatchId == draft!.Id)
                    .OrderBy(b => b.Role).ThenBy(b => b.AccountLabel)
                    .Select(b => new FaV2BalanceLineDto(b.AccountId, (int)b.Role, (int)b.Scope,
                        b.AssistKey, b.AssistLabels, b.GlAmount, b.CardAmount, b.GlAmount - b.CardAmount, b.AccountLabel))
                    .ToListAsync(ct);
                return new(draft!.Id, draft.Revision, startPeriod, asOf, asOfDate, false, draft.SourceToken ?? "",
                    snapshot, cards.Count, cards.Sum(c => c.OriginValue), cards.Sum(c => c.Accumulated),
                    cards.Sum(c => c.Impairment), [], cards, true, startKey);
            }
            var glRows = await _ledger.GetOpeningSnapshotAsync(accountSetId, startKey, asOf, ct);
            var draftMappings = draft is null ? [] : await LoadMappingsAsync(accountSetId, draft.Id, ct);
            // 首次进入（无显式映射、无草稿映射）时按账套科目体系给出推荐映射，避免返回零行导致后续核对永远无法通过；
            // 推荐只用于展示与草稿保存，最终仍由会计核对确认。
            var mappings = request.Mappings is { Count: > 0 }
                ? request.Mappings
                : draftMappings.Count > 0
                    ? draftMappings
                    : await RecommendMappingsAsync(accountSetId, glRows, ct);
            var canWriteGl = await CanWriteGlAsync(accountSetId, accountSet, startPeriod, startKey, ct);
            var anomalies = new List<FaV2RowError>();
            var lines = new List<FaV2BalanceLineDto>();
            var accountIndex = glRows.Where(r => r.AssistKey.Length == 0).ToDictionary(r => r.AccountId);
            var categories = await _store.Query<FixedAssetCategory>().AsNoTracking()
                .Where(c => c.AccountSetId == accountSetId).ToDictionaryAsync(c => c.Id, ct);
            // 同一属性可以分设多个原值科目。即便客户端只提交默认值，也要核对类别绑定的其他末级。
            var effective = mappings.ToList();
            foreach (var category in categories.Values)
            {
                var id = category.SubjectAccountId;
                var role = CostRole(category.Attr);
                if (accountIndex.ContainsKey(id) && effective.All(m => m.AccountId != id))
                    effective.Add(new FaV2AccountMapping(id, role));
            }
            var amounts = OpeningAmounts(cards, categories, effective);
            foreach (var mapping in effective.GroupBy(m => (m.AccountId, AssistKey: m.AssistKey ?? "")))
            {
                var role = mapping.First().Role;
                if (!Enum.IsDefined((FaOpeningAccountRole)role) || mapping.Any(m => m.Role != role))
                {
                    anomalies.Add(new FaV2RowError(0, "映射", "同一科目不能用于多个角色。"));
                    continue;
                }

                if (!string.IsNullOrEmpty(mapping.Key.AssistKey))
                {
                    anomalies.Add(new FaV2RowError(0, "映射",
                        "控制科目启用辅助核算时，须到科目期初按完整辅助组合核对与录入，资产端不自动写入辅助组合。"));
                    continue;
                }

                if (!accountIndex.TryGetValue(mapping.Key.AccountId, out var gl))
                {
                    anomalies.Add(new FaV2RowError(0, "映射", "所选科目不是本账套末级科目，或辅助组合无总账数据。"));
                    continue;
                }

                var coefficient = IsCreditRole(role) ? -1m : 1m;
                var glAmount = coefficient * (gl.OpeningNet + gl.PostedDebit - gl.PostedCredit);
                var cardAmount = amounts.GetValueOrDefault((role, gl.AccountId));
                lines.Add(new FaV2BalanceLineDto(
                    gl.AccountId, role, (int)FaOpeningScope.Account, string.Empty, gl.AssistLabels,
                    glAmount, cardAmount, glAmount - cardAmount, gl.AssistLabels));
            }

            await AppendAssistLinesAsync(accountSetId, lines, glRows, cards, categories, ct);

            // 来源令牌只锚定只读的账套/期间/总账快照；用户的映射与卡片由 expectedRevision 控制并发，
            // 否则保存草稿后自身就会令令牌失效，导致后续核对与启用必然 409。
            var sourceToken = ComputeSourceToken(accountSetId, startKey, startPeriod, asOf,
                accountSet.ClosedPeriod, canWriteGl, glRows.OrderBy(r => r.AccountId).ThenBy(r => r.AssistKey, StringComparer.Ordinal));

            return new FaV2OpeningPreviewDto(
                draft?.Id, draft?.Revision ?? 0, startPeriod, asOf, asOfDate, canWriteGl, sourceToken,
                lines, cards.Count, cards.Sum(c => c.OriginValue), cards.Sum(c => c.Accumulated),
                cards.Sum(c => c.Impairment), anomalies, cards, false, startKey);
        }

        /// <summary>保存期初草稿：不落正式卡片、不改总账、不生成凭证；每次保存生成新版本，旧版只读。</summary>
        public async Task<FaV2OpeningDraftDto> SaveOpeningDraftAsync(
            Guid accountSetId, FaV2SaveOpeningDraftRequest request, Guid actor, string? idempotencyKey, CancellationToken ct = default)
        {
            // 先认领幂等回执，再校验来源与版本：同一请求的重复提交在状态推进后仍需返回原回执。
            var prior = await CheckIdempotencyAsync(accountSetId, "openings/draft", idempotencyKey, actor, request, ct);
            if (prior is not null)
            {
                return JsonSerializer.Deserialize<FaV2OpeningDraftDto>(prior.ResultJson)!;
            }

            var preview = await GetOpeningPreviewAsync(accountSetId,
                new FaV2OpeningPreviewRequest(request.StartPeriod, request.Mappings), ct);
            if (!string.IsNullOrWhiteSpace(request.SourceToken) && request.SourceToken != preview.SourceToken)
            {
                throw new FaV2Exception("总账或期间已变化，请重新获取期初后再保存。", "ASSET_OPENING_STALE", 409);
            }

            if (request.Mappings.Any(m => !string.IsNullOrWhiteSpace(m.AssistKey)))
            {
                throw new FaV2Exception(
                    "控制科目启用辅助核算时，须到科目期初按完整辅助组合核对与录入，资产端不写入辅助组合。",
                    "ASSET_OPENING_ASSIST_UNSUPPORTED", 400);
            }

            return await _store.ExecuteInTransactionAsync(async () =>
            {
                await _store.LockOpeningAsync(accountSetId, ct);
                var receipt = await CheckIdempotencyAsync(accountSetId, "openings/draft", idempotencyKey, actor,
                    request, ct);
                if (receipt is not null)
                {
                    var parsed = JsonSerializer.Deserialize<FaV2OpeningDraftDto>(receipt.ResultJson)!;
                    return parsed;
                }

                // 事务内重新读取最新总账快照并复核来源令牌，防止保存期间并发记账/改期被放行。
                var freshPreview = await GetOpeningPreviewAsync(accountSetId,
                    new FaV2OpeningPreviewRequest(request.StartPeriod, request.Mappings), ct);
                if (!string.IsNullOrWhiteSpace(request.SourceToken) && request.SourceToken != freshPreview.SourceToken)
                {
                    throw new FaV2Exception("总账或期间已变化，请重新获取期初后再保存。", "ASSET_OPENING_STALE", 409);
                }

                var now = await _store.Query<FaOpeningBatch>().AsNoTracking()
                    .Where(b => b.AccountSetId == accountSetId)
                    .Select(b => (int?)b.BatchNo).MaxAsync(ct) ?? 0;
                var previous = await _store.Query<FaOpeningBatch>()
                    .Where(b => b.AccountSetId == accountSetId && b.State == FaOpeningBatchState.Draft)
                    .OrderByDescending(b => b.BatchNo).FirstOrDefaultAsync(ct);
                if (freshPreview.Confirmed)
                    throw new FaV2Exception("资产已启用，请先撤销启用再修改。", "ASSET_OPENING_LOCKED", 409);
                if (freshPreview.Anomalies.Count > 0)
                    throw new FaV2Exception("请修正科目映射。", "ASSET_MAPPING_INVALID", rowErrors: freshPreview.Anomalies);
                if ((previous?.Revision ?? 0) != (request.ExpectedRevision ?? 0))
                {
                    throw new FaV2Exception("期初草稿已被其他人修改，请刷新后重试。", "ASSET_OPENING_CONFLICT", 409);
                }

                if (previous is not null)
                {
                    previous.Supersede(actor);
                    await _store.SaveChangesAsync(ct);
                }
                var batch = FaOpeningBatch.Create(accountSetId, now + 1, freshPreview.StartPeriod, freshPreview.AsOf, actor);
                batch.BindSource(freshPreview.SourceToken, 1, DateTime.UtcNow, request.Cards.Count, null, previous?.Id,
                    FaOpeningBatchOrigin.Normal);
                batch.SetNoAssets(request.NoAssets);
                await _store.AddAsync(batch, ct);

                var doc = FaDocument.Create(accountSetId, $"QCF-{freshPreview.StartPeriod}-{batch.BatchNo:D4}",
                    FaDocumentKind.OpeningDraft, "期初", freshPreview.AsOfDate, freshPreview.StartPeriod,
                    "资产初始化草稿", createdBy: actor);
                await _store.AddAsync(doc, ct);
                batch.BindSource(freshPreview.SourceToken, 1, DateTime.UtcNow, request.Cards.Count, doc.Id, previous?.Id,
                    FaOpeningBatchOrigin.Normal);

                for (var i = 0; i < request.Cards.Count; i++)
                {
                    var card = request.Cards[i];
                    var line = FaDocumentLine.Create(accountSetId, doc.Id, i + 1, freshPreview.StartPeriod, createdBy: actor);
                    line.FillTargets(counterAccountId: card.DebitAccountId, targetDeptId: card.DeptId,
                        targetProjectId: card.ProjectId);
                    line.FillData("{}", JsonSerializer.Serialize(card));
                    await _store.AddAsync(line, ct);
                }

                // 前端首次进入可能尚无显式映射（preview 返回的是推荐映射）；保存时把预览确定的有效映射一并落库，
                // 否则草稿没有映射、后续核对必然零行。
                var lines = freshPreview.Lines.Where(l => l.Scope == (int)FaOpeningScope.Account && l.Role > 0).ToList();
                var categories = await _store.Query<FixedAssetCategory>().AsNoTracking()
                    .Where(c => c.AccountSetId == accountSetId).ToDictionaryAsync(c => c.Id, ct);
                var amounts = OpeningAmounts(request.Cards, categories,
                    lines.Select(l => new FaV2AccountMapping(l.AccountId, l.Role)).ToList());
                foreach (var line in lines)
                {
                    var cardAmount = amounts.GetValueOrDefault((line.Role, line.AccountId));
                    var balance = FaOpeningBalance.Create(accountSetId, batch.Id, line.AccountId,
                        (FaOpeningAccountRole)line.Role, FaOpeningScope.Account, string.Empty,
                        line.AssistLabels, line.GlAmount, cardAmount,
                        IsCreditRole(line.Role) ? -line.GlAmount : line.GlAmount, 0m, 0m, line.AccountLabel, actor);
                    await _store.AddAsync(balance, ct);
                }

                var dto = new FaV2OpeningDraftDto(batch.Id, batch.Revision, request.Cards.Count, batch.SourceToken);
                await SaveCommandAsync(accountSetId, "openings/draft", idempotencyKey, actor, request, batch.Id, dto, ct);
                return dto;
            }, ct);
        }

        /// <summary>导入期初明细预检：按卡号区分新增、相同、冲突、待补，不写库、不覆盖草稿。</summary>
        public async Task<FaV2ImportPreviewDto> ImportPreviewAsync(
            Guid accountSetId, FaV2ImportPreviewRequest request, CancellationToken ct = default)
        {
            var existing = request.BatchId.HasValue
                ? await LoadDraftCardsAsync(accountSetId, request.BatchId.Value, ct)
                : [];
            var byCode = existing.GroupBy(c => c.Code, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            var results = new List<FaV2ImportRowResultDto>();
            var validCards = new List<FaV2OpeningCardInput>();
            var errors = new List<FaV2RowError>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var categoryIds = (await _store.Query<FixedAssetCategory>().AsNoTracking()
                .Where(c => c.AccountSetId == accountSetId)
                .Select(c => c.Id).ToListAsync(ct)).ToHashSet();
            var leafAccountIds = (await _store.Query<Account>().AsNoTracking()
                .Where(a => a.AccountSetId == accountSetId && a.IsLeaf)
                .Select(a => a.Id).ToListAsync(ct)).ToHashSet();
            var accountSet = await _store.FindAccountSetAsync(accountSetId, ct)
                             ?? throw new FaV2Exception("指定的账套不存在。", "ASSET_ACCOUNT_SET_NOT_FOUND", 404);
            var batch = await FindCurrentOpeningBatchAsync(accountSetId, ct);
            var startPeriod = ResolveOpeningStartPeriod(accountSet.StartPeriodKey(),
                request.StartPeriod == 0 ? null : request.StartPeriod, batch);

            foreach (var row in request.Rows)
            {
                var rowErrors = new List<FaV2RowError>();
                var rowNo = row.ExcelRow > 0 ? row.ExcelRow : results.Count + 1;
                if (string.IsNullOrWhiteSpace(row.Code))
                {
                    rowErrors.Add(new FaV2RowError(rowNo, "资产编号", "资产编号不能为空。", row.Code));
                }
                else if (!seen.Add(row.Code.Trim()))
                {
                    rowErrors.Add(new FaV2RowError(rowNo, "资产编号", "文件内资产编号重复。", row.Code));
                }

                ValidateOpeningCardPeriod(row, startPeriod, false,
                    (column, message) => rowErrors.Add(new FaV2RowError(rowNo, column, message)));
                ValidateOpeningCardDetails(row,
                    (column, message) => rowErrors.Add(new FaV2RowError(rowNo, column, message)));

                if (row.CategoryId == Guid.Empty || !categoryIds.Contains(row.CategoryId))
                {
                    rowErrors.Add(new FaV2RowError(rowNo, "资产类别", "资产类别不存在或编码未匹配。", row.CategoryId.ToString()));
                }

                if (row.DebitAccountId is { } debitId && !leafAccountIds.Contains(debitId))
                {
                    rowErrors.Add(new FaV2RowError(rowNo, "折旧对应科目", "折旧（摊销）对应科目不存在或不是末级科目。"));
                }

                if (row.OriginValue < 0m || row.Accumulated < 0m || row.Impairment < 0m)
                {
                    rowErrors.Add(new FaV2RowError(rowNo, "金额", "原值、累计和减值不能为负数。"));
                }
                else if (row.Accumulated + row.Impairment > row.OriginValue)
                {
                    rowErrors.Add(new FaV2RowError(rowNo, "累计", "累计与减值之和不能超过原值。"));
                }

                if (row.TotalMonths is <= 0)
                {
                    rowErrors.Add(new FaV2RowError(rowNo, "折旧月数", "预计总月数必须大于零。"));
                }

                var missingYtd = startPeriod % 100 != 1 && row.YtdCharge is null;
                string action;
                if (rowErrors.Count > 0)
                {
                    action = "异常";
                }
                else if (!byCode.TryGetValue(row.Code.Trim(), out var current))
                {
                    var missingPolicy = row.Method == (int)DepreciationMethod.Workload
                        ? row.TotalQty is null or <= 0 : row.TotalMonths is null;
                    action = missingPolicy || missingYtd || Allocations(row).Count == 0 ? "待补" : "新增";
                }
                else if (SameCard(current, row))
                {
                    action = missingYtd ? "待补" : "相同";
                }
                else if (current.OriginValue != row.OriginValue || current.Accumulated != row.Accumulated)
                {
                    action = "冲突";
                }
                else
                {
                    action = missingYtd ? "待补" : "变更草稿";
                }

                var message = action == "待补" && missingYtd
                    ? OpeningYtdRequiredMessage
                    : string.Join("；", rowErrors.Select(e => e.Message));
                results.Add(new FaV2ImportRowResultDto(rowNo, row.Code, action, message, rowErrors));
                errors.AddRange(rowErrors);
                if (rowErrors.Count == 0)
                {
                    validCards.Add(row with { ExcelRow = rowNo });
                }
            }

            return new FaV2ImportPreviewDto(results,
                results.Count(r => r.Action is "新增" or "变更草稿"), results.Count(r => r.Action == "相同"),
                results.Count(r => r.Action == "冲突"), results.Count(r => r.Action == "待补"), errors, validCards);
        }

        /// <summary>逐项核对、首月政策试算（只读，不落正式折旧）。</summary>
        public async Task<FaV2OpeningValidateDto> ValidateAsync(
            Guid accountSetId, FaV2OpeningValidateRequest request, CancellationToken ct = default)
        {
            var batch = await _store.FindAsync<FaOpeningBatch>(accountSetId, request.BatchId, ct)
                        ?? throw new FaV2Exception("期初批次不存在。", "ASSET_OPENING_NOT_FOUND", 404);
            var preview = await GetOpeningPreviewAsync(accountSetId,
                new FaV2OpeningPreviewRequest(batch.StartPeriod), ct);
            if (preview.BatchId != batch.Id || batch.Revision != request.Revision || preview.SourceToken != request.SourceToken)
            {
                throw new FaV2Exception("来源已变化，请重新获取期初。", "ASSET_OPENING_STALE", 409);
            }

            // 以当前草稿卡片与有效映射重新计算的核对行为准；旧草稿即使未落核对行也能继续核对。
            var lines = preview.Lines
                .Where(l => l.Scope == (int)FaOpeningScope.Account && l.Role > 0)
                .OrderBy(l => l.AccountId)
                .ToList();
            var cards = await LoadDraftCardsAsync(accountSetId, batch.Id, ct);
            var categories = await _store.Query<FixedAssetCategory>().AsNoTracking()
                .Where(c => c.AccountSetId == accountSetId).ToDictionaryAsync(c => c.Id, ct);
            var accounts = await _store.Query<Account>().AsNoTracking().Include(a => a.AssistTypes)
                .Where(a => a.AccountSetId == accountSetId && a.IsLeaf && a.IsEnabled)
                .ToDictionaryAsync(a => a.Id, ct);
            var assistIds = cards.SelectMany(c => Allocations(c)
                .SelectMany(a => new[] { a.DeptId, a.ProjectId }).Concat([c.DeptId, c.ProjectId, c.VendorAssistItemId]))
                .OfType<Guid>().Distinct().ToArray();
            var assists = await _store.Query<AssistItem>().AsNoTracking()
                .Where(i => i.AccountSetId == accountSetId && i.IsEnabled && assistIds.Contains(i.Id))
                .ToDictionaryAsync(i => i.Id, i => i.Type, ct);
            var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            decimal firstMonthCharge = 0;
            var mappedRoles = lines.Select(l => l.Role).ToHashSet();
            var rowErrors = new List<FaV2RowError>();
            for (var i = 0; i < cards.Count; i++)
            {
                var card = cards[i];
                var rowNo = card.ExcelRow > 0 ? card.ExcelRow : i + 1;
                void Error(string column, string message) => rowErrors.Add(new(rowNo, column, message, card.Code));
                if (!categories.TryGetValue(card.CategoryId, out var category))
                {
                    Error("资产类别", "类别不存在或不属于当前账套。");
                    continue;
                }
                var attr = category.Attr;
                var before = rowErrors.Count;
                if (string.IsNullOrWhiteSpace(card.Code) || !codes.Add(card.Code.Trim()) || string.IsNullOrWhiteSpace(card.Name))
                    Error("资产编号", "编号及名称不能为空，编号不可重复。");
                ValidateOpeningCardPeriod(card, batch.StartPeriod, true, Error);
                ValidateOpeningCardDetails(card, Error);
                var months = card.TotalMonths ?? category.Months;
                var rate = card.ResidualRate ?? category.ResidualRate;
                var method = (DepreciationMethod)card.Method;
                if (!Enum.IsDefined(method) || rate is < 0 or > 100 || months <= 0 || card.UsedMonths < 0)
                {
                    Error("折旧参数", "请检查折旧方法、月数及净残值率。");
                    continue;
                }
                var residual = decimal.Round(card.OriginValue * rate / 100m, 2, MidpointRounding.AwayFromZero);
                var remaining = card.OriginValue - card.Accumulated - card.Impairment - residual;
                if (card.OriginValue < 0 || card.Accumulated < 0 || card.Impairment < 0 || remaining < 0)
                    Error("累计", "原值、累计、减值及残值不一致。");
                if (method == DepreciationMethod.Workload)
                {
                    if (card.TotalQty is null or <= 0 || card.UsedQty < 0 || card.UsedQty > card.TotalQty ||
                        (card.UsedQty == card.TotalQty && remaining > 0))
                        Error("工作量", "请核对预计总工作量及已用工作量。");
                }
                else if (card.UsedMonths > months || (card.UsedMonths == months && remaining > 0))
                    Error("已提月数", "已提月数超过期限或已到期仍有未提金额。");
                var splits = Allocations(card);
                if (splits.Count == 0 || (card.Allocations is { Count: > 0 } && card.DebitAccountId != null) ||
                    splits.Any(a => a.Percent is <= 0 or > 100) || splits.Sum(a => a.Percent) != 100m)
                    Error("折旧分摊", "请选择单一借方科目或填写合计 100% 的正比例分摊。");
                bool Invalid(Guid? id, AssistType type) => id.HasValue && assists.GetValueOrDefault(id.Value) != type;
                if (Invalid(card.DeptId, AssistType.Department) || Invalid(card.ProjectId, AssistType.Project))
                    Error("使用部门", "部门或项目不属于本账套或已停用。");
                if (card.VendorAssistItemId is { } vendorId && vendorId != Guid.Empty
                    && assists.GetValueOrDefault(vendorId) != AssistType.Vendor)
                    Error("供应商", "供应商档案不存在、已停用或不属于本账套。");
                foreach (var split in splits)
                {
                    if (!accounts.TryGetValue(split.DebitAccountId, out var account))
                        Error("折旧对应科目", "请选择本账套启用的末级科目。");
                    else if (Invalid(split.DeptId, AssistType.Department) || Invalid(split.ProjectId, AssistType.Project)
                        || account.AssistTypes.Where(t => t.IsRequired).Any(t => t.Type switch
                        {
                            AssistType.Department => !split.DeptId.HasValue,
                            AssistType.Project => !split.ProjectId.HasValue,
                            _ => true,
                        }))
                        Error("费用辅助", "分摊行的辅助档案无效或缺少必填维度。");
                }
                if (rowErrors.Count == before && method != DepreciationMethod.Workload)
                    firstMonthCharge += FaDepreciationCalculator.Calculate(new FaChargeInput(
                        attr, method, 2, batch.StartPeriod, batch.StartPeriod, months, residual,
                        card.OriginValue, card.Accumulated, card.Impairment, card.UsedMonths, card.UsedMonths,
                        card.TotalQty, card.UsedQty, 0, null, null, null, false, false, false, remaining)).Charge;

                // 控制科目必须覆盖卡片实际存在的金额，避免没有映射的累计/减值被静默漏核对。
                var required = attr switch
                {
                    FixedAssetAttr.Fixed => new List<(int Role, string Label)>
                    {
                        (1, "固定资产原值科目"), (2, "累计折旧科目"),
                    },
                    FixedAssetAttr.Intangible => new List<(int Role, string Label)>
                    {
                        (4, "无形资产原值科目"), (5, "累计摊销科目"),
                    },
                    _ => new List<(int Role, string Label)> { (7, "长期待摊费用科目") },
                };
                if (attr == FixedAssetAttr.Fixed && card.Impairment != 0m) required.Add((3, "固定资产减值准备科目"));
                if (attr == FixedAssetAttr.Intangible && card.Impairment != 0m) required.Add((6, "无形资产减值准备科目"));
                foreach (var (role, label) in required)
                {
                    if (!mappedRoles.Contains(role))
                    {
                        rowErrors.Add(new FaV2RowError(rowNo, "科目映射", $"缺少{label}映射。", card.Code));
                    }
                }
            }

            var trial = await _ledger.SimulateTrialBalanceAsync(accountSetId, [], ct);
            var difference = lines.Sum(l => l.Difference);
            var details = preview.Lines.Where(l => l.Scope == (int)FaOpeningScope.Assist).ToList();
            foreach (var detail in details)
            {
                if (!accounts.TryGetValue(detail.AccountId, out var control)) continue;
                var dimensions = OpeningAssistCombo.Parse(detail.AssistKey);
                if (detail.CardAmount != 0 && (dimensions.Count == 0 || control.AssistTypes.Any(d =>
                    d.IsRequired && !dimensions.Any(a => a.Type == d.Type))))
                    rowErrors.Add(new(0, "控制科目辅助", $"请补齐「{detail.AccountLabel}」的辅助档案。"));
            }
            rowErrors.AddRange(preview.Anomalies);
            foreach (var line in lines)
                if (!accounts.TryGetValue(line.AccountId, out var account) ||
                    (account.Direction == BalanceDirection.Credit) != IsCreditRole(line.Role))
                    rowErrors.Add(new(0, "控制科目", $"科目「{line.AccountLabel}」已停用或余额方向与角色不符。"));
            return new FaV2OpeningValidateDto(
                rowErrors.Count == 0 && lines.Count > 0 && preview.Lines.All(l => l.Difference == 0m) && trial.IsBalanced,
                difference, trial.IsBalanced, trial.DebitTotal, trial.CreditTotal, firstMonthCharge, preview.Lines, rowErrors);
        }

        /// <summary>生成科目期初建议：只读预览，不写总账。</summary>
        public async Task<FaV2GlPreviewDto> GlPreviewAsync(Guid accountSetId, Guid batchId, long revision, Guid actor, CancellationToken ct = default)
        {
            var batch = await _store.FindAsync<FaOpeningBatch>(accountSetId, batchId, ct)
                        ?? throw new FaV2Exception("期初批次不存在。", "ASSET_OPENING_NOT_FOUND", 404);
            if (batch.State is not (FaOpeningBatchState.Draft or FaOpeningBatchState.Confirmed) || batch.Revision != revision)
            {
                throw new FaV2Exception("草稿版本已过期。", "ASSET_PREVIEW_STALE", 409);
            }

            var accountSet = await _store.FindAccountSetAsync(accountSetId, ct)
                             ?? throw new FaV2Exception("指定的账套不存在。", "ASSET_ACCOUNT_SET_NOT_FOUND", 404);
            var startKey = accountSet.StartYear * 100 + accountSet.StartMonth;
            if (!await CanWriteGlAsync(accountSetId, accountSet, batch.StartPeriod, startKey, ct))
            {
                throw new FaV2Exception("当前账套已不满足建账阶段条件（已记账、结账或已结束建账），不能生成科目期初反写建议。",
                    "ASSET_GL_WRITE_CLOSED", 409);
            }

            var current = await GetOpeningPreviewAsync(accountSetId, new(batch.StartPeriod), ct);
            if (current.BatchId != batch.Id)
                throw new FaV2Exception("期初批次已变化，请重新获取。", "ASSET_OPENING_STALE", 409);
            var lines = current.Lines.Where(l => l.Scope == (int)FaOpeningScope.Account)
                .OrderBy(l => l.AccountId).ToList();
            var roleByAccount = lines.GroupBy(l => l.AccountId).ToDictionary(g => g.Key, g => (int)g.First().Role);
            var proposals = lines.Select(l => new FaV2GlProposalDto(
                    l.AccountId, l.AccountLabel, l.AssistKey, l.AssistLabels, l.GlAmount, l.CardAmount,
                    l.GlAmount == l.CardAmount ? "已一致" : l.GlAmount == 0m && l.CardAmount != 0m ? "可写入" : "已有数据冲突"))
                .Where(p => p.Action != "已一致")
                .ToList();

            var targets = proposals
                .Where(p => p.Action == "可写入")
                .Select(p => new FaTargetOpeningBalance(p.AccountId, p.AssistKey,
                    IsCreditRole(roleByAccount.GetValueOrDefault(p.AccountId)) ? -p.TargetAmount : p.TargetAmount,
                    p.AccountLabel, p.AssistLabels))
                .ToList();
            var trial = await _ledger.SimulateTrialBalanceAsync(accountSetId, targets, ct);
            var token = ComputeSourceToken(accountSetId, batch.StartPeriod, batch.AsOf, batch.Id,
                batch.Revision, actor, current.SourceToken, current.Lines.OrderBy(l => l.AccountId).ThenBy(l => l.AssistKey), trial.DebitTotal, trial.CreditTotal, proposals.Select(p => $"{p.AccountId}:{p.TargetAmount}"));
            return new FaV2GlPreviewDto(batch.Id, batch.Revision, trial.DebitTotal, trial.CreditTotal,
                trial.Difference, token, proposals);
        }

        /// <summary>确认写入空白科目期初：独立事务、独立确认，不隐式启用资产。</summary>
        public async Task<FaV2GlApplyDto> GlApplyAsync(
            Guid accountSetId, FaV2GlApplyRequest request, Guid actor, string? idempotencyKey, CancellationToken ct = default)
        {
            var prior = await CheckIdempotencyAsync(accountSetId, "openings/gl-apply", idempotencyKey, actor, request, ct);
            if (prior is not null)
            {
                return JsonSerializer.Deserialize<FaV2GlApplyDto>(prior.ResultJson)!;
            }

            var preview = await GlPreviewAsync(accountSetId, request.BatchId, request.Revision, actor, ct);
            if (preview.ProposalToken != request.ProposalToken)
            {
                throw new FaV2Exception("建议过期，请重新预览科目期初。", "ASSET_OPENING_STALE", 409);
            }

            return await _store.ExecuteInTransactionAsync(async () =>
            {
                await _store.LockOpeningAsync(accountSetId, ct);
                var receipt = await CheckIdempotencyAsync(accountSetId, "openings/gl-apply", idempotencyKey, actor,
                    request, ct);
                if (receipt is not null)
                {
                    return JsonSerializer.Deserialize<FaV2GlApplyDto>(receipt.ResultJson)!;
                }

                // 事务内按最新数据重新校验资格、版本与试算令牌，防止预览后并发记账或他人改卡被放行。
                var accountSet = await _store.FindAccountSetAsync(accountSetId, ct)
                                 ?? throw new FaV2Exception("指定的账套不存在。", "ASSET_ACCOUNT_SET_NOT_FOUND", 404);
                var oldBatch = await _store.FindAsync<FaOpeningBatch>(accountSetId, request.BatchId, ct)
                               ?? throw new FaV2Exception("期初批次不存在。", "ASSET_OPENING_NOT_FOUND", 404);
                if (oldBatch.State != FaOpeningBatchState.Draft || oldBatch.Revision != request.Revision)
                {
                    throw new FaV2Exception("期初草稿版本已变化，请刷新后重试。", "ASSET_PREVIEW_STALE", 409);
                }

                var freshPreview = await GlPreviewAsync(accountSetId, request.BatchId, request.Revision, actor, ct);
                if (freshPreview.ProposalToken != request.ProposalToken)
                {
                    throw new FaV2Exception("建议过期，请重新预览科目期初。", "ASSET_OPENING_STALE", 409);
                }

                var roles = await _store.Query<FaOpeningBalance>().AsNoTracking()
                    .Where(b => b.AccountSetId == accountSetId && b.BatchId == oldBatch.Id && b.Scope == FaOpeningScope.Account)
                    .GroupBy(b => b.AccountId)
                    .Select(g => new { AccountId = g.Key, Role = g.First().Role })
                    .ToDictionaryAsync(x => x.AccountId, x => (int)x.Role, ct);

                var confirmed = freshPreview.Proposals
                    .Where(p => p.Action == "可写入" && request.ConfirmedAccountIds.Contains(p.AccountId))
                    .Select(p => new FaTargetOpeningBalance(p.AccountId, p.AssistKey,
                        IsCreditRole(roles.GetValueOrDefault(p.AccountId)) ? -p.TargetAmount : p.TargetAmount,
                        p.AccountLabel, p.AssistLabels))
                    .ToList();
                if (freshPreview.Proposals.Any(p => p.Action != "可写入") || confirmed.Count == 0
                    || confirmed.Count != freshPreview.Proposals.Count || confirmed.Count != request.ConfirmedAccountIds.Count)
                {
                    throw new FaV2Exception("确认目标与预览可写集合不一致，请重新预览。", "ASSET_OPENING_STALE", 409);
                }

                if (freshPreview.TrialDifference != 0)
                    throw new FaV2Exception("写入后全账套期初试算不平，请先补录其他科目。", "ASSET_GL_WRITE_REJECTED");
                var current = await GetOpeningPreviewAsync(accountSetId, new(oldBatch.StartPeriod), ct);
                var validation = await ValidateAsync(accountSetId, new(oldBatch.Id, oldBatch.Revision, current.SourceToken), ct);
                if (validation.RowErrors.Count != 0)
                    throw new FaV2Exception("期初卡片资料有误。", "ASSET_GL_WRITE_REJECTED", rowErrors: validation.RowErrors);
                FaApplyOpeningResult appliedResult;
                try
                {
                    var targets = confirmed.Select(target => target with
                    {
                        AssistAmounts = current.Lines.Where(l => l.AccountId == target.AccountId &&
                            l.Scope == (int)FaOpeningScope.Assist && l.CardAmount != 0m)
                            .ToDictionary(l => l.AssistKey, l => l.CardAmount),
                    }).ToList();
                    appliedResult = await _ledger.ApplyBlankOpeningBalancesAsync(accountSetId, targets, ct);
                }
                catch (InvalidOperationException ex)
                {
                    throw new FaV2Exception(ex.Message, "ASSET_GL_WRITE_REJECTED", 400);
                }

                oldBatch.Supersede(actor);
                await _store.SaveChangesAsync(ct);
                var now = await _store.Query<FaOpeningBatch>().AsNoTracking()
                    .Where(b => b.AccountSetId == accountSetId).Select(b => (int?)b.BatchNo).MaxAsync(ct) ?? 0;
                var newBatch = FaOpeningBatch.Create(accountSetId, now + 1, oldBatch.StartPeriod, oldBatch.AsOf, actor);
                newBatch.BindSource(null, oldBatch.MappingRevision + 1, null, oldBatch.CardCount,
                    oldBatch.DraftDocId, oldBatch.Id, FaOpeningBatchOrigin.AfterGlApply);
                newBatch.SetNoAssets(oldBatch.NoAssets);
                await _store.AddAsync(newBatch, ct);

                // 新批次完整继承原草稿的科目映射与核对明细，避免反写成功后再次核对变成零行；
                // 本次已写入的目标科目同时刷新为写入后的总账金额，后续再次预览才显示「已一致」而不是重复建议可写入。
                var confirmedNetByAccount = confirmed
                    .GroupBy(t => t.AccountId)
                    .ToDictionary(g => g.Key, g => g.Sum(t => t.NetAmount));
                var oldBalances = await _store.Query<FaOpeningBalance>().AsNoTracking()
                    .Where(b => b.AccountSetId == accountSetId && b.BatchId == oldBatch.Id)
                    .ToListAsync(ct);
                foreach (var old in oldBalances)
                {
                    var glAmount = old.GlAmount;
                    var openingNet = old.OpeningNet;
                    if (confirmedNetByAccount.TryGetValue(old.AccountId, out var targetNet))
                    {
                        glAmount = IsCreditRole((int)old.Role) ? -targetNet : targetNet;
                        openingNet = targetNet;
                    }

                    var balance = FaOpeningBalance.Create(accountSetId, newBatch.Id, old.AccountId, old.Role,
                        old.Scope, old.AssistKey, old.AssistLabels, glAmount, old.CardAmount,
                        openingNet, old.PostedDebit, old.PostedCredit, old.AccountLabel, actor);
                    await _store.AddAsync(balance, ct);
                }

                // 先把新批次与总账写入落盘，再按最新快照刷新新批次的来源令牌（仍在同一事务内）。
                await _store.SaveChangesAsync(ct);
                var refreshed = await GetOpeningPreviewAsync(accountSetId,
                    new FaV2OpeningPreviewRequest(oldBatch.StartPeriod), ct);
                newBatch.BindSource(refreshed.SourceToken, oldBatch.MappingRevision + 1, DateTime.UtcNow,
                    oldBatch.CardCount, oldBatch.DraftDocId, oldBatch.Id, FaOpeningBatchOrigin.AfterGlApply);

                var dto = new FaV2GlApplyDto(newBatch.Id, newBatch.Revision, appliedResult.Applied.Count,
                    freshPreview.Proposals.Count - appliedResult.Applied.Count, appliedResult.Applied,
                    appliedResult.Trial.DebitTotal, appliedResult.Trial.CreditTotal);
                await SaveCommandAsync(accountSetId, "openings/gl-apply", idempotencyKey, actor, request, newBatch.Id, dto, ct);
                return dto;
            }, ct);
        }

        /// <summary>确认启用资产：冻结正式期初、首版、分配与首个开放月；不生成凭证。</summary>
        public async Task<FaV2OpeningActivateDto> ActivateAsync(
            Guid accountSetId, FaV2OpeningActivateRequest request, Guid actor, string? idempotencyKey, CancellationToken ct = default)
        {
            var prior = await CheckIdempotencyAsync(accountSetId, "openings/activate", idempotencyKey, actor, request, ct);
            if (prior is not null)
            {
                return JsonSerializer.Deserialize<FaV2OpeningActivateDto>(prior.ResultJson)!;
            }

            var batch = await _store.FindAsync<FaOpeningBatch>(accountSetId, request.BatchId, ct)
                        ?? throw new FaV2Exception("期初批次不存在。", "ASSET_OPENING_NOT_FOUND", 404);
            var preview = await GetOpeningPreviewAsync(accountSetId, new FaV2OpeningPreviewRequest(batch.StartPeriod), ct);
            if (preview.BatchId != batch.Id || preview.Confirmed || batch.Revision != request.Revision || preview.SourceToken != request.SourceToken)
            {
                throw new FaV2Exception("总账来源已变化，请重新获取期初后启用。", "ASSET_OPENING_STALE", 409);
            }

            if (batch.Revision != request.Revision)
            {
                throw new FaV2Exception("期初草稿版本已变化，请刷新后启用。", "ASSET_OPENING_STALE", 409);
            }

            var validate = await ValidateAsync(accountSetId,
                new FaV2OpeningValidateRequest(batch.Id, batch.Revision, request.SourceToken), ct);
            var cards = await LoadDraftCardsAsync(accountSetId, batch.Id, ct);
            if (request.NoAssets && cards.Count > 0)
            {
                throw new FaV2Exception("已有期初卡片，不能勾选「无期初资产」。", "ASSET_OPENING_NOT_EMPTY");
            }

            if (!request.NoAssets && cards.Count == 0)
            {
                throw new FaV2Exception("没有期初卡片时须明确勾选「无期初资产」后才能启用。", "ASSET_OPENING_NO_ASSETS_REQUIRED",
                    400, batch.StartPeriod);
            }

            if (request.NoAssets)
            {
                // 「无期初资产」必须同时满足：没有在账卡，且总账相关资产科目没有任何余额，不能只查卡片绕过。
                await EnsureNoAssetBalancesAsync(accountSetId, batch, preview, cards, ct);
            }

            if (!request.NoAssets && !validate.Ready)
            {
                throw new FaV2Exception("期初核对未通过，存在差额或待补资料，不能启用。", "ASSET_OPENING_NOT_READY",
                    400, batch.StartPeriod, validate.RowErrors);
            }

            return await _store.ExecuteInTransactionAsync(async () =>
            {
                await _store.LockOpeningAsync(accountSetId, ct);
                var receipt = await CheckIdempotencyAsync(accountSetId, "openings/activate", idempotencyKey, actor,
                    request, ct);
                if (receipt is not null)
                {
                    return JsonSerializer.Deserialize<FaV2OpeningActivateDto>(receipt.ResultJson)!;
                }

                // 事务内重新校验批次状态、版本、来源令牌、核对结果与无期初余额，避免并发保存/记账被放行。
                batch = await _store.FindAsync<FaOpeningBatch>(accountSetId, request.BatchId, ct)
                        ?? throw new FaV2Exception("期初批次不存在。", "ASSET_OPENING_NOT_FOUND", 404);
                if (batch.State != FaOpeningBatchState.Draft)
                {
                    throw new FaV2Exception("期初批次状态已变化，请刷新后重试。", "ASSET_OPENING_STALE", 409);
                }

                if (batch.Revision != request.Revision)
                {
                    throw new FaV2Exception("期初草稿版本已变化，请刷新后启用。", "ASSET_OPENING_STALE", 409);
                }

                var freshPreview = await GetOpeningPreviewAsync(accountSetId,
                    new FaV2OpeningPreviewRequest(batch.StartPeriod), ct);
                if (freshPreview.SourceToken != request.SourceToken)
                {
                    throw new FaV2Exception("总账来源已变化，请重新获取期初后启用。", "ASSET_OPENING_STALE", 409);
                }

                var owner = await _store.FindAccountSetAsync(accountSetId, ct)
                    ?? throw new FaV2Exception("账套不存在。", "ASSET_ACCOUNT_SET_NOT_FOUND", 404);
                var expectedClosed = batch.StartPeriod == owner.StartPeriodKey() ? 0 : batch.AsOf;
                if (owner.ClosedPeriod != expectedClosed || owner.CarriedPeriod >= batch.StartPeriod)
                    throw new FaV2Exception("请选择首个开放月，启用前须连续结账至上月且本月尚未结转。", "ASSET_OPENING_PERIOD_LOCKED", 409);
                cards = await LoadDraftCardsAsync(accountSetId, batch.Id, ct);
                if (request.NoAssets)
                {
                    if (cards.Count > 0)
                    {
                        throw new FaV2Exception("已有期初卡片，不能勾选「无期初资产」。", "ASSET_OPENING_NOT_EMPTY");
                    }

                    await EnsureNoAssetBalancesAsync(accountSetId, batch, freshPreview, cards, ct);
                    if (!(await _ledger.SimulateTrialBalanceAsync(accountSetId, [], ct)).IsBalanced)
                        throw new FaV2Exception("全账套期初试算不平，不能启用。", "ASSET_OPENING_NOT_READY");
                }
                else
                {
                    if (cards.Count == 0)
                    {
                        throw new FaV2Exception("没有期初卡片时须明确勾选「无期初资产」后才能启用。", "ASSET_OPENING_NO_ASSETS_REQUIRED",
                            400, batch.StartPeriod);
                    }

                    var freshValidate = await ValidateAsync(accountSetId,
                        new FaV2OpeningValidateRequest(batch.Id, batch.Revision, request.SourceToken), ct);
                    if (!freshValidate.Ready)
                    {
                        throw new FaV2Exception("期初核对未通过，存在差额或待补资料，不能启用。", "ASSET_OPENING_NOT_READY",
                            400, batch.StartPeriod, freshValidate.RowErrors);
                    }
                }

                var book = await _store.Query<FaBook>().FirstOrDefaultAsync(b => b.AccountSetId == accountSetId, ct);
                if (book is null)
                {
                    book = FaBook.Create(accountSetId, batch.StartPeriod, owner.BaseCurrency, actor);
                    await _store.AddAsync(book, ct);
                }

                var savedLines = await _store.Query<FaOpeningBalance>().AsNoTracking()
                    .Where(b => b.AccountSetId == accountSetId && b.BatchId == batch.Id && b.Scope == FaOpeningScope.Account)
                    .ToListAsync(ct);
                var totals = freshPreview.Lines.Where(l => l.Scope == (int)FaOpeningScope.Account).ToList();
                if (totals.Count != savedLines.Count || totals.Any(l => !savedLines.Any(b => b.AccountId == l.AccountId
                    && (int)b.Role == l.Role && b.GlAmount == l.GlAmount && b.CardAmount == l.CardAmount)))
                    throw new FaV2Exception("期初科目或余额已变化，请重新保存草稿。", "ASSET_OPENING_STALE", 409);
                foreach (var detail in freshPreview.Lines.Where(l => l.Scope == (int)FaOpeningScope.Assist))
                    await _store.AddAsync(FaOpeningBalance.Create(accountSetId, batch.Id, detail.AccountId,
                        (FaOpeningAccountRole)detail.Role, FaOpeningScope.Assist, detail.AssistKey,
                        detail.AssistLabels, detail.GlAmount, detail.CardAmount,
                        IsCreditRole(detail.Role) ? -detail.GlAmount : detail.GlAmount, 0m, 0m, detail.AccountLabel, actor), ct);
                var segmentId = Guid.NewGuid();
                var deptIds = cards.Select(c => c.DeptId).OfType<Guid>().Distinct().ToArray();
                var deptNames = deptIds.Length == 0
                    ? new Dictionary<Guid, string>()
                    : await _store.Query<AssistItem>().AsNoTracking()
                        .Where(i => i.AccountSetId == accountSetId && deptIds.Contains(i.Id))
                        .ToDictionaryAsync(i => i.Id, i => i.Name, ct);
                // 期初映射确定的三类科目（原值/累计/减值）随卡片版本固化，供后续计提、处置与制证使用。
                var roleAccounts = await _store.Query<FaOpeningBalance>().AsNoTracking()
                    .Where(b => b.AccountSetId == accountSetId && b.BatchId == batch.Id)
                    .Where(b => b.Scope == FaOpeningScope.Account)
                    .Select(b => new { b.Role, b.AccountId }).ToListAsync(ct);
                Guid? RoleAccount(FaOpeningAccountRole role)
                    => roleAccounts.Where(b => b.Role == role).Select(b => (Guid?)b.AccountId).FirstOrDefault();
                var fixedCost = RoleAccount(FaOpeningAccountRole.FixedCost);
                var fixedAccum = RoleAccount(FaOpeningAccountRole.FixedAccum);
                var fixedImpair = RoleAccount(FaOpeningAccountRole.FixedImpair);
                var intangibleCost = RoleAccount(FaOpeningAccountRole.IntangibleCost);
                var intangibleAccum = RoleAccount(FaOpeningAccountRole.IntangibleAccum);
                var intangibleImpair = RoleAccount(FaOpeningAccountRole.IntangibleImpair);
                var longTermCost = RoleAccount(FaOpeningAccountRole.LongTermCost);
                foreach (var card in cards)
                {
                    var category = await _store.FindAsync<FixedAssetCategory>(accountSetId, card.CategoryId, ct)
                                   ?? throw new FaV2Exception($"卡片「{card.Code}」的类别不存在。", "ASSET_CATEGORY_NOT_FOUND");
                    // 已有卡按 sourceRef 或同编号复用（撤销启用后重新启用不重复建卡）；新卡由领域工厂创建。
                    FixedAsset? asset = null;
                    if (Guid.TryParse(card.SourceRef, out var reusedId))
                    {
                        asset = await _store.FindAsync<FixedAsset>(accountSetId, reusedId, ct);
                    }

                    asset ??= await _store.Query<FixedAsset>()
                        .FirstOrDefaultAsync(a => a.AccountSetId == accountSetId && a.Code == card.Code.Trim(), ct);
                    var deptName = card.DeptId is { } cardDeptId ? deptNames.GetValueOrDefault(cardDeptId) : null;
                    if (asset is null)
                    {
                        asset = FixedAsset.Create(accountSetId, card.Code.Trim(), card.CategoryId,
                            card.Name.Trim(), card.Model, deptName, card.StartDate, card.OriginValue, isInitial: true);
                        await _store.AddAsync(asset, ct);
                    }

                    var rate = card.ResidualRate ?? category.ResidualRate;
                    var months = card.TotalMonths ?? category.Months;
                    asset.MarkAsInitial();
                    // 期初与日常新增共用同一卡片模型：规格型号、使用部门/地点/责任人/使用人及购置信息
                    // （增加方式、供应商、备注）都写到正式卡片，资产列表与后续变更单口径一致。
                    asset.Update(card.Code.Trim(), card.CategoryId, card.Name.Trim(), card.Model, deptName,
                        card.StartDate, card.OriginValue, card.Location, card.Manager, card.Occupant,
                        (DepreciationMethod)card.Method, months, rate,
                        card.Method == (int)DepreciationMethod.Workload ? card.TotalQty : null,
                        card.DeptId, card.ProjectId);
                    asset.SetAcquisitionDetails(card.AcquisitionMethod, card.VendorAssistItemId, card.Remark);
                    asset.SyncV2Balances(card.OriginValue, card.Accumulated, card.Impairment);
                    var costAccountId = roleAccounts.Any(r => (int)r.Role == CostRole(category.Attr) && r.AccountId == category.SubjectAccountId)
                        ? category.SubjectAccountId : category.Attr switch
                    {
                        FixedAssetAttr.Fixed => fixedCost,
                        FixedAssetAttr.Intangible => intangibleCost,
                        _ => longTermCost,
                    } ?? category.SubjectAccountId;
                    var accumAccountId = category.Attr switch
                    {
                        FixedAssetAttr.Fixed => fixedAccum,
                        FixedAssetAttr.Intangible => intangibleAccum,
                        _ => null,
                    };
                    var impairAccountId = category.Attr switch
                    {
                        FixedAssetAttr.Fixed => fixedImpair,
                        FixedAssetAttr.Intangible => intangibleImpair,
                        _ => null,
                    };
                    // 保留旧快照：重复启用时版本号顺延，最新版本供后续计提与单据使用。
                    var maxSeq = await _store.Query<FaVersion>().AsNoTracking()
                        .Where(v => v.AccountSetId == accountSetId && v.AssetId == asset.Id)
                        .Select(v => (int?)v.Seq).MaxAsync(ct) ?? 0;
                    var policyVersion = FaVersion.Create(accountSetId, asset.Id, maxSeq + 1, null,
                        card.StartDate, batch.StartPeriod, card.CategoryId, category.Attr, card.Name,
                        costAccountId, segmentId, actor);
                    var residual = decimal.Round(card.OriginValue * rate / 100m, 2, MidpointRounding.AwayFromZero);
                    policyVersion.FillPolicy(
                        (DepreciationMethod)card.Method, batch.StartPeriod, months, rate, residual,
                        Math.Max(0m, card.OriginValue - card.Accumulated - card.Impairment - residual),
                        card.Method == (int)DepreciationMethod.Workload ? card.TotalQty : null, false, algorithm: 2,
                        segmentUsedMonths: card.UsedMonths, segmentUsedQty: card.UsedQty);
                    policyVersion.FillPhysical(card.DeptId, card.ProjectId, card.Location, card.Manager, card.Occupant,
                        FaPhysicalState.InUse, accumAccountId, impairAccountId,
                        JsonSerializer.Serialize(new { categoryDefaultRate = category.ResidualRate, categoryDefaultMonths = category.Months }),
                        JsonSerializer.Serialize(new { categoryCode = category.Code, categoryName = category.Name }));
                    await _store.AddAsync(policyVersion, ct);

                    var lineNo = 0;
                    foreach (var split in Allocations(card))
                        await _store.AddAsync(FaAllocation.Create(accountSetId, policyVersion.Id, ++lineNo,
                            split.DebitAccountId, split.Percent, FaAllocationSource.Manual,
                            split.DeptId, split.ProjectId, createdBy: actor), ct);
                    await _store.AddAsync(FaOpening.Create(accountSetId, batch.Id, asset.Id, null, batch.AsOf,
                        card.OriginValue, card.Accumulated, card.Impairment, card.YtdCharge ?? 0m,
                        card.UsedMonths, card.UsedQty, months - card.UsedMonths, policyVersion.Id,
                        card.SourceRef ?? card.Code, actor), ct);
                }

                if (!await _store.Query<FaPeriod>().AsNoTracking()
                        .AnyAsync(p => p.AccountSetId == accountSetId && p.Period == batch.StartPeriod, ct))
                {
                    await _store.AddAsync(FaPeriod.Create(accountSetId, batch.StartPeriod, actor), ct);
                }

                batch.Confirm(actor);
                book.Activate(actor, $"batch:{batch.BatchNo}", batch.StartPeriod);
                var dto = new FaV2OpeningActivateDto(batch.Id, batch.StartPeriod, cards.Count,
                    cards.Sum(c => c.OriginValue), cards.Sum(c => c.Accumulated), cards.Sum(c => c.Impairment));
                await SaveCommandAsync(accountSetId, "openings/activate", idempotencyKey, actor, request, batch.Id, dto, ct);
                return dto;
            }, ct);
        }

        /// <summary>撤销启用：无后续依赖时回到草稿；不自动撤销已确认的科目期初。</summary>
        public async Task ReopenAsync(Guid accountSetId, FaV2OpeningReopenRequest request, Guid actor, CancellationToken ct = default)
        {
            await _store.ExecuteInTransactionAsync(async () =>
            {
                await _store.LockOpeningAsync(accountSetId, ct);
                var owner = await _store.FindAccountSetAsync(accountSetId, ct);
                var batch = await _store.FindAsync<FaOpeningBatch>(accountSetId, request.BatchId, ct)
                            ?? throw new FaV2Exception("期初批次不存在。", "ASSET_OPENING_NOT_FOUND", 404);
                if (batch.State != FaOpeningBatchState.Confirmed)
                {
                    throw new FaV2Exception("只有已确认批次可以撤销启用。", "ASSET_OPENING_NOT_CONFIRMED", 409);
                }

                // 兼容刚启用时页面持有的草稿版本，与重新加载后的确认版本。
                if (request.Revision != batch.Revision && request.Revision != batch.Revision - 1)
                    throw new FaV2Exception("期初版本已过期。", "ASSET_PREVIEW_STALE", 409);
                if (string.IsNullOrWhiteSpace(request.Reason))
                    throw new FaV2Exception("请填写撤销启用原因。", "ASSET_REOPEN_REASON_REQUIRED");
                var runs = await _store.Query<FaRun>().AsNoTracking()
                    .CountAsync(r => r.AccountSetId == accountSetId, ct);
                var docs = await _store.Query<FaDocument>().AsNoTracking()
                    .CountAsync(d => d.AccountSetId == accountSetId && d.Kind != FaDocumentKind.OpeningDraft, ct);
                if (runs > 0 || docs > 0)
                {
                    throw new FaV2Exception("已有计提批次或业务单据，不能直接撤销启用，请按依赖逆序处理。",
                        "ASSET_OPENING_DEPENDENT", 409, blockingIds: [$"runs:{runs}", $"documents:{docs}"]);
                }

                if (owner is null || owner.ClosedPeriod >= batch.StartPeriod || owner.CarriedPeriod >= batch.StartPeriod ||
                    await _store.Query<FaPeriod>().AnyAsync(p => p.AccountSetId == accountSetId && p.State == FaPeriodState.Sealed, ct))
                    throw new FaV2Exception("已有封存、结转或结账，不能撤销启用。", "ASSET_OPENING_DEPENDENT", 409);
                var openings = await _store.Query<FaOpening>()
                    .Where(o => o.AccountSetId == accountSetId && o.BatchId == batch.Id && o.Active)
                    .ToListAsync(ct);
                foreach (var opening in openings)
                {
                    opening.Deactivate(actor);
                }

                batch.Reopen(actor, request.Reason);
                var book = await _store.Query<FaBook>().FirstOrDefaultAsync(b => b.AccountSetId == accountSetId, ct);
                if (book is not null)
                {
                    book.Reopen(actor);
                }

                // 撤销启用后恢复一份可编辑草稿：保留旧批次与其快照，新建草稿批次继承原卡片与科目映射，
                // 避免页面回到“没有草稿”状态或重新启用时重复建卡。
                var maxBatchNo = await _store.Query<FaOpeningBatch>().AsNoTracking()
                    .Where(b => b.AccountSetId == accountSetId)
                    .Select(b => (int?)b.BatchNo).MaxAsync(ct) ?? batch.BatchNo;
                var draft = FaOpeningBatch.Create(accountSetId, maxBatchNo + 1, batch.StartPeriod, batch.AsOf, actor);
                draft.BindSource(null, batch.MappingRevision + 1, null, batch.CardCount,
                    batch.DraftDocId, batch.Id, FaOpeningBatchOrigin.Reopened);
                draft.SetNoAssets(batch.NoAssets);
                await _store.AddAsync(draft, ct);

                var balances = await _store.Query<FaOpeningBalance>().AsNoTracking()
                    .Where(b => b.AccountSetId == accountSetId && b.BatchId == batch.Id && b.Scope == FaOpeningScope.Account)
                    .ToListAsync(ct);
                foreach (var old in balances)
                {
                    var copy = FaOpeningBalance.Create(accountSetId, draft.Id, old.AccountId, old.Role,
                        old.Scope, old.AssistKey, old.AssistLabels, old.GlAmount, old.CardAmount,
                        old.OpeningNet, old.PostedDebit, old.PostedCredit, old.AccountLabel, actor);
                    await _store.AddAsync(copy, ct);
                }

                await _store.SaveChangesAsync(ct);
                return true;
            }, ct);
        }

        // —— 内部工具 ——

        private async Task<List<FaV2OpeningCardInput>> LoadDraftCardsAsync(Guid accountSetId, Guid batchId, CancellationToken ct)
        {
            var batch = await _store.FindAsync<FaOpeningBatch>(accountSetId, batchId, ct);
            if (batch?.DraftDocId is not { } docId)
            {
                return [];
            }

            var payloads = await _store.Query<FaDocumentLine>().AsNoTracking()
                .Where(l => l.AccountSetId == accountSetId && l.DocumentId == docId)
                .OrderBy(l => l.LineNo)
                .Select(l => l.AfterData)
                .ToListAsync(ct);
            return payloads.Select(p => JsonSerializer.Deserialize<FaV2OpeningCardInput>(p))
                .Where(c => c is not null).Select(c => c!).ToList();
        }

        private async Task<List<FaV2AccountMapping>> LoadMappingsAsync(Guid accountSetId, Guid batchId, CancellationToken ct)
            => await _store.Query<FaOpeningBalance>().AsNoTracking()
                .Where(b => b.AccountSetId == accountSetId && b.BatchId == batchId && b.Scope == FaOpeningScope.Account)
                .Select(b => new FaV2AccountMapping(b.AccountId, (int)b.Role, b.AssistKey))
                .ToListAsync(ct);

        /// <summary>
        /// 首次进入且没有任何映射时的推荐：优先取资产类别绑定的原值科目，再按科目表里的常见名称/编码推荐累计、减值等；
        /// 仅用于生成可编辑的预览与草稿，不能替代会计确认，也绝不凭推荐直接写总账。
        /// </summary>
        private async Task<List<FaV2AccountMapping>> RecommendMappingsAsync(
            Guid accountSetId, IReadOnlyList<FaLedgerBalanceRow> glRows, CancellationToken ct)
        {
            var categories = await _store.Query<FixedAssetCategory>().AsNoTracking()
                .Where(c => c.AccountSetId == accountSetId)
                .Select(c => new { c.Attr, c.SubjectAccountId })
                .ToListAsync(ct);
            var leafRows = glRows.Where(r => r.AssistKey.Length == 0).ToList();
            var leafIds = leafRows.Select(r => r.AccountId).ToHashSet();
            var labelById = leafRows.ToDictionary(r => r.AccountId, r => r.AssistLabels);
            var result = new List<FaV2AccountMapping>();

            void Add(int role, Guid? accountId)
            {
                if (accountId is { } id && leafIds.Contains(id) && result.All(m => m.Role != role))
                {
                    result.Add(new FaV2AccountMapping(id, role));
                }
            }

            Guid? FromCategory(FixedAssetAttr attr)
            {
                var ids = categories.Where(c => c.Attr == attr).Select(c => c.SubjectAccountId).Distinct().ToList();
                return ids.Count == 0 ? null : ids.OrderBy(id => id).First();
            }

            Guid? FindLeaf(string name, string? codePrefix)
            {
                var exact = leafIds.Where(id => labelById[id].EndsWith(" " + name, StringComparison.Ordinal)).ToList();
                if (exact.Count == 1)
                {
                    return exact[0];
                }

                if (!string.IsNullOrEmpty(codePrefix))
                {
                    var byCode = leafIds.Where(id => labelById[id].StartsWith(codePrefix, StringComparison.Ordinal)).ToList();
                    if (byCode.Count == 1)
                    {
                        return byCode[0];
                    }
                }

                return null;
            }

            Add(1, FromCategory(FixedAssetAttr.Fixed) ?? FindLeaf("固定资产", "1601"));
            Add(2, FindLeaf("累计折旧", "1602"));
            Add(3, FindLeaf("固定资产减值准备", "1603"));
            Add(4, FromCategory(FixedAssetAttr.Intangible) ?? FindLeaf("无形资产", "1701"));
            Add(5, FindLeaf("累计摊销", "1702"));
            Add(6, FindLeaf("无形资产减值准备", "1703"));
            Add(7, FromCategory(FixedAssetAttr.LongTermExpense) ?? FindLeaf("长期待摊费用", "1801"));
            return result;
        }

        private async Task<bool> CanWriteGlAsync(
            Guid accountSetId, AccountSet accountSet, int startPeriod, int startKey, CancellationToken ct)
        {
            if (startPeriod != startKey
                || accountSet.OpeningWriteClosedAt is not null
                || accountSet.ClosedPeriod != 0
                || accountSet.CarriedPeriod != 0)
            {
                return false;
            }

            return !await _store.Query<Voucher>().AsNoTracking()
                .AnyAsync(v => v.AccountSetId == accountSetId
                               && v.Status == VoucherStatus.Posted
                               && v.DeletedAt == null, ct);
        }

        /// <summary>无期初资产启用前的总账兜底校验：相关资产控制科目不能有任何余额。</summary>
        private async Task EnsureNoAssetBalancesAsync(
            Guid accountSetId, FaOpeningBatch batch, FaV2OpeningPreviewDto preview,
            IReadOnlyList<FaV2OpeningCardInput> cards, CancellationToken ct)
        {
            var accountSet = await _store.FindAccountSetAsync(accountSetId, ct);
            var startKey = accountSet is null ? batch.StartPeriod : accountSet.StartYear * 100 + accountSet.StartMonth;
            var glRows = await _ledger.GetOpeningSnapshotAsync(accountSetId, startKey, preview.AsOf, ct);

            if (await _store.Query<FixedAsset>().AsNoTracking().AnyAsync(a => a.AccountSetId == accountSetId &&
                    a.Status != FixedAssetStatus.Cleared &&
                    a.StartDate < new DateOnly(batch.StartPeriod / 100, batch.StartPeriod % 100, 1), ct))
                throw new FaV2Exception("存在在账卡片，不可按无期初启用。", "ASSET_OPENING_NOT_EMPTY");
            var categoryAccounts = await _store.Query<FixedAssetCategory>().AsNoTracking()
                .Where(c => c.AccountSetId == accountSetId)
                .Select(c => c.SubjectAccountId)
                .ToListAsync(ct);
            var mappedAccounts = await _store.Query<FaOpeningBalance>().AsNoTracking()
                .Where(b => b.AccountSetId == accountSetId && b.BatchId == batch.Id)
                .Select(b => b.AccountId)
                .ToListAsync(ct);
            var relevant = categoryAccounts.Concat(mappedAccounts).ToHashSet();
            string[] keywords = ["固定资产", "累计折旧", "无形资产", "累计摊销", "长期待摊", "减值准备"];

            var nonzero = glRows
                .Where(r => r.AssistKey.Length == 0)
                .Where(r => relevant.Contains(r.AccountId)
                            || keywords.Any(k => r.AssistLabels.Contains(k, StringComparison.Ordinal)))
                .Where(r => r.OpeningNet + r.PostedDebit - r.PostedCredit != 0m)
                .ToList();
            if (nonzero.Count > 0)
            {
                var detail = string.Join("；", nonzero.Take(3).Select(r =>
                    $"{r.AssistLabels}：{r.OpeningNet + r.PostedDebit - r.PostedCredit:0.00}"));
                throw new FaV2Exception(
                    $"总账相关资产科目仍有余额（{detail}），不能按「无期初资产」启用；请通过期初卡片承接或更正总账后再试。",
                    "ASSET_OPENING_NOT_EMPTY", 400, batch.StartPeriod);
            }
        }

        private static int CostRole(FixedAssetAttr attr) => attr switch
        {
            FixedAssetAttr.Fixed => 1,
            FixedAssetAttr.Intangible => 4,
            _ => 7,
        };

        private Task<FaOpeningBatch?> FindCurrentOpeningBatchAsync(Guid accountSetId, CancellationToken ct)
            => _store.Query<FaOpeningBatch>().AsNoTracking()
                .Where(b => b.AccountSetId == accountSetId &&
                    (b.State == FaOpeningBatchState.Confirmed || b.State == FaOpeningBatchState.Draft))
                .OrderByDescending(b => b.State == FaOpeningBatchState.Confirmed).ThenByDescending(b => b.BatchNo)
                .FirstOrDefaultAsync(ct);

        private static int ResolveOpeningStartPeriod(int startKey, int? requested, FaOpeningBatch? batch)
        {
            var startPeriod = batch?.State == FaOpeningBatchState.Confirmed
                ? batch.StartPeriod : requested ?? batch?.StartPeriod ?? startKey;
            if (startPeriod < startKey || startPeriod % 100 is < 1 or > 12 || startPeriod > 999912)
                throw new FaV2Exception("资产启用月无效或早于账套启用月。", "ASSET_OPENING_PERIOD_INVALID");
            return startPeriod;
        }

        private const string OpeningYtdRequiredMessage = "请填写截至启用月上月底的当年已提额，确无发生请填写 0。";

        /// <summary>期初卡片购置信息校验：口径与日常新增卡片一致（规格型号 / 增加方式 / 备注）。</summary>
        private static void ValidateOpeningCardDetails(FaV2OpeningCardInput card, Action<string, string> report)
        {
            if (card.Model is { } model && model.Trim().Length > FixedAsset.MaxTextLength)
                report("规格型号", $"规格型号不能超过 {FixedAsset.MaxTextLength} 个字符。");
            if (card.AcquisitionMethod is { } method && method is < 1 or > 5)
                report("增加方式", "增加方式无效，应为 1 购入 / 2 自行建造 / 3 投资者投入 / 4 接受捐赠 / 5 其他。");
            if (card.Remark is { } remark && remark.Trim().Length > FixedAsset.MaxRemarkLength)
                report("备注", $"备注不能超过 {FixedAsset.MaxRemarkLength} 个字符。");
        }

        private static void ValidateOpeningCardPeriod(
            FaV2OpeningCardInput card, int startPeriod, bool missingYtdIsError, Action<string, string> report)
        {
            if (card.StartDate.Year < 1900)
                report("开始使用日期", "开始使用日期无效，请使用 yyyy-MM-dd。");
            else if (card.StartDate.Year * 100 + card.StartDate.Month >= startPeriod)
                report("开始使用日期", "开始使用月须早于启用月；同月或以后开始使用的资产请通过日常新增处理。");

            if (card.YtdCharge is null)
            {
                if (missingYtdIsError && startPeriod % 100 != 1)
                    report("当年已提", OpeningYtdRequiredMessage);
            }
            else if (card.YtdCharge < 0 || card.YtdCharge > card.Accumulated ||
                     (startPeriod % 100 == 1 && card.YtdCharge != 0))
                report("当年已提", "当年已提无效：不得为负数或超过累计折旧（摊销）；启用月为 1 月时应为 0 或留空。");
        }

        private static Dictionary<(int, Guid), decimal> OpeningAmounts(
            IEnumerable<FaV2OpeningCardInput> cards, Dictionary<Guid, FixedAssetCategory> categories,
            IReadOnlyList<FaV2AccountMapping> mappings)
        {
            var result = new Dictionary<(int, Guid), decimal>();
            foreach (var role in mappings.GroupBy(m => m.Role))
            {
                var ids = role.Select(m => m.AccountId).Distinct().ToArray();
                foreach (var card in cards)
                {
                    if (!categories.TryGetValue(card.CategoryId, out var category)) continue;
                    var id = role.Key == CostRole(category.Attr) && ids.Contains(category.SubjectAccountId)
                        ? category.SubjectAccountId : ids[0];
                    var key = (role.Key, id);
                    result[key] = result.GetValueOrDefault(key) + CardRoleAmount(card, role.Key, category.Attr);
                }
            }
            return result;
        }

        private static bool IsCreditRole(int role) => role is 2 or 3 or 5 or 6;

        private static decimal CardRoleAmount(FaV2OpeningCardInput card, int role, FixedAssetAttr attr) => role switch
        {
            1 => attr == FixedAssetAttr.Fixed ? card.OriginValue : 0m,
            2 => attr == FixedAssetAttr.Fixed ? card.Accumulated : 0m,
            3 => attr == FixedAssetAttr.Fixed ? card.Impairment : 0m,
            4 => attr == FixedAssetAttr.Intangible ? card.OriginValue : 0m,
            5 => attr == FixedAssetAttr.Intangible ? card.Accumulated : 0m,
            6 => attr == FixedAssetAttr.Intangible ? card.Impairment : 0m,
            7 => attr == FixedAssetAttr.LongTermExpense ? card.OriginValue - card.Accumulated : 0m,
            _ => 0m,
        };

        private static bool SameCard(FaV2OpeningCardInput a, FaV2OpeningCardInput b)
            => a.Name == b.Name && a.CategoryId == b.CategoryId && a.StartDate == b.StartDate
               && a.OriginValue == b.OriginValue && a.Accumulated == b.Accumulated
               && a.Impairment == b.Impairment && a.TotalMonths == b.TotalMonths
               && a.ResidualRate == b.ResidualRate && a.Method == b.Method
               && a.DebitAccountId == b.DebitAccountId && a.UsedMonths == b.UsedMonths
               && a.YtdCharge == b.YtdCharge && a.UsedQty == b.UsedQty && a.TotalQty == b.TotalQty
               && a.DeptId == b.DeptId && a.ProjectId == b.ProjectId && a.Location == b.Location
               && a.Manager == b.Manager && a.Occupant == b.Occupant
               && NormalizeText(a.Model) == NormalizeText(b.Model)
               && a.AcquisitionMethod == b.AcquisitionMethod
               && a.VendorAssistItemId == b.VendorAssistItemId
               && NormalizeText(a.Remark) == NormalizeText(b.Remark)
               && Allocations(a).SequenceEqual(Allocations(b));

        private static string? NormalizeText(string? value)
            => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        private static IReadOnlyList<FaV2OpeningAllocationInput> Allocations(FaV2OpeningCardInput card)
            => card.Allocations is { Count: > 0 } rows ? rows
                : card.DebitAccountId is { } id ? [new(id, 100m, card.DeptId, card.ProjectId)] : [];

        private static int PreviousPeriod(int period)
            => period % 100 == 1 ? (period / 100 - 1) * 100 + 12 : period - 1;

        private static DateOnly PeriodEndDate(int period)
        {
            var year = period / 100;
            var month = period % 100;
            return month == 12 ? new DateOnly(year, 12, 31) : new DateOnly(year, month + 1, 1).AddDays(-1);
        }

        internal static string ComputeDigest(object? payload, string operation)
            => ComputeSourceToken(payload, operation);

        private static string ComputeSourceToken(params object?[] parts)
        {
            var json = JsonSerializer.Serialize(parts);
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)))[..32].ToLowerInvariant();
        }

        private async Task<FaV2CommandReceipt?> CheckIdempotencyAsync<T>(
            Guid accountSetId, string operation, string? key, Guid actor, T payload, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                return null;
            }

            var digest = ComputeSourceToken(payload, operation);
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
                ComputeSourceToken(payload, operation), resourceId, JsonSerializer.Serialize(result), actor), ct);
        }
    }
}
