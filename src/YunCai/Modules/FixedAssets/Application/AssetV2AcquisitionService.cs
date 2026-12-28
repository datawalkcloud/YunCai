using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Assist.Domain;
using YunCai.Modules.FixedAssets.Domain;

namespace YunCai.Modules.FixedAssets.Application
{
    /// <summary>
    /// 资产 V2 日常新增（购入建卡）应用服务。沿用盘盈直接建卡的原子模式：单事务内锁账套、
    /// 校验 V2 有效账簿与所属开放期间、验证科目方向与辅助档案、创建 FixedAsset + 首版版本 + 分摊、
    /// 追加已生效购入单据 + 行 + 需制证流水，并递增期间输入修订号。凭证由既有制证流程按未制证流水生成，
    /// 本服务不直接制证；新资产不接收历史折旧，初始累计与减值恒为 0，不改变现有折旧适用期规则。
    /// </summary>
    public sealed class AssetV2AcquisitionService
    {
        private const string Operation = "cards/acquire";

        private readonly IAssetV2Store _store;

        public AssetV2AcquisitionService(IAssetV2Store store) => _store = store;

        public async Task<FaV2AcquiredAssetDto> AcquireAsync(
            Guid accountSetId, FaV2AcquireAssetRequest request, Guid actor, string? idempotencyKey, CancellationToken ct = default)
        {
            // 先认领幂等回执，再进入事务：同 key + actor + request 的重复提交直接返回原结果，冲突返回 409。
            var prior = await CheckIdempotencyAsync(accountSetId, idempotencyKey, actor, request, ct);
            if (prior is not null)
            {
                return JsonSerializer.Deserialize<FaV2AcquiredAssetDto>(prior.ResultJson)!;
            }

            return await _store.ExecuteInTransactionAsync(async () =>
            {
                // 事务内锁账套：与期初、计提、单据生效互斥，保证编号序号与期间修订号的一致性。
                await _store.LockOpeningAsync(accountSetId, ct);
                var receipt = await CheckIdempotencyAsync(accountSetId, idempotencyKey, actor, request, ct);
                if (receipt is not null)
                {
                    return JsonSerializer.Deserialize<FaV2AcquiredAssetDto>(receipt.ResultJson)!;
                }

                var accountSet = await _store.FindAccountSetAsync(accountSetId, ct)
                                 ?? throw new FaV2Exception("指定的账套不存在。", "ASSET_ACCOUNT_SET_NOT_FOUND", 404);
                var book = await _store.Query<FaBook>().AsNoTracking()
                    .FirstOrDefaultAsync(b => b.AccountSetId == accountSetId, ct);
                if (book is null || book.State != FaBookState.Active)
                {
                    throw new FaV2Exception("请先完成资产初始化启用，再进行日常新增。", "ASSET_NOT_ACTIVATED", 409);
                }

                // StartDate 决定所属期间；期间不得早于启用月，且总账未结转/结账、资产期间未封存未计提。
                var period = request.StartDate.Year * 100 + request.StartDate.Month;
                if (period < book.StartPeriod)
                {
                    throw new FaV2Exception("开始使用月早于资产启用月，请通过期初承接或调整启用月。",
                        "ASSET_PERIOD_BEFORE_START", 400, period);
                }

                if (period <= accountSet.ClosedPeriod)
                {
                    throw new FaV2Exception("该期间总账已结账，禁止登记资产。", "ASSET_PERIOD_CLOSED", 409, period);
                }

                if (accountSet.CarriedPeriod >= period)
                {
                    throw new FaV2Exception("该期间总账已结转，禁止登记资产。", "ASSET_PERIOD_CARRIED", 409, period);
                }

                var faPeriod = await _store.Query<FaPeriod>()
                    .FirstOrDefaultAsync(p => p.AccountSetId == accountSetId && p.Period == period, ct);
                if (faPeriod is null)
                {
                    // 用现有工厂创建合规开放期间（沿用启用 / 计提流程同款 FaPeriod.Create）。
                    faPeriod = FaPeriod.Create(accountSetId, period, actor);
                    await _store.AddAsync(faPeriod, ct);
                }

                if (faPeriod.State == FaPeriodState.Sealed)
                {
                    throw new FaV2Exception("该期间已封存，禁止登记资产。", "ASSET_PERIOD_SEALED", 409, period);
                }

                if (faPeriod.State == FaPeriodState.Calculated
                    || await _store.Query<FaRun>().AsNoTracking().AnyAsync(
                        r => r.AccountSetId == accountSetId && r.Period == period && r.Status == FaRunStatus.Active, ct))
                {
                    throw new FaV2Exception("该期间已计提，请先撤销计提批次后再登记资产。",
                        "ASSET_PERIOD_CALCULATED", 409, period);
                }

                var category = await _store.FindAsync<FixedAssetCategory>(accountSetId, request.CategoryId, ct)
                               ?? throw new FaV2Exception("指定的资产类别不存在或不属于当前账套。", "ASSET_CATEGORY_NOT_FOUND", 404);
                if (request.OriginValue <= 0m)
                {
                    throw new FaV2Exception("资产原值必须大于零。", "ASSET_ORIGIN_INVALID", 400);
                }

                if (string.IsNullOrWhiteSpace(request.Name))
                {
                    throw new FaV2Exception("资产名称不能为空。", "ASSET_NAME_REQUIRED", 400);
                }

                var code = await ResolveCodeAsync(accountSetId, category, request.Code, ct);

                // 折旧参数：卡片覆盖优先，未覆盖取类别默认；工作量法须具备正的预计总工作量。
                var method = request.MethodOverride is { } methodValue ? (DepreciationMethod)methodValue : category.Method;
                var months = request.MonthsOverride ?? category.Months;
                var rate = request.ResidualRateOverride ?? category.ResidualRate;
                if (!Enum.IsDefined(method) || months <= 0 || rate < 0m || rate > 100m)
                {
                    throw new FaV2Exception("折旧月数须大于零，净残值率须在 0-100 之间。", "ASSET_POLICY_INVALID", 400);
                }

                if (method == DepreciationMethod.Workload && request.TotalWorkload is not > 0m)
                {
                    throw new FaV2Exception("工作量法资产须填写大于零的预计总工作量。", "ASSET_WORKLOAD_REQUIRED", 400);
                }

                // 校验并收集本次涉及的全部启用末级科目（资产/累计/费用/对方）及其辅助维度要求。
                var allocations = ResolveAllocations(request);
                var costAccountId = request.CostAccountId ?? category.SubjectAccountId;
                if (category.Attr != FixedAssetAttr.Fixed && request.DisposalAccountId.HasValue)
                    throw new FaV2Exception("资产清理科目仅适用于固定资产。", "ASSET_DISPOSAL_ACCOUNT_INVALID", 400);
                var accumAccountId = category.Attr == FixedAssetAttr.LongTermExpense
                    ? null : request.AccumAccountId ?? await ResolveOpeningAccumAsync(accountSetId, category, ct);
                if (category.Attr != FixedAssetAttr.LongTermExpense && accumAccountId is null)
                    throw new FaV2Exception("请选择累计折旧或摊销科目。", "ASSET_ACCUM_ACCOUNT_REQUIRED", 400);
                var accountIds = allocations.Select(a => a.DebitAccountId)
                    .Append(costAccountId).Append(request.CounterAccountId)
                    .Concat(accumAccountId is { } acc ? new[] { acc } : Array.Empty<Guid>())
                    .Concat(request.DisposalAccountId is { } disposal ? new[] { disposal } : Array.Empty<Guid>())
                    .Where(id => id != Guid.Empty).Distinct().ToArray();
                var accounts = await _store.Query<Account>().AsNoTracking().Include(a => a.AssistTypes)
                    .Where(a => a.AccountSetId == accountSetId && accountIds.Contains(a.Id) && a.IsLeaf && a.IsEnabled)
                    .ToDictionaryAsync(a => a.Id, ct);

                void DemandAccount(Guid id, string label, BalanceDirection? expected)
                {
                    if (id == Guid.Empty || !accounts.TryGetValue(id, out var account))
                    {
                        throw new FaV2Exception($"{label}不存在、未启用或不是本账套末级科目。", "ASSET_ACCOUNT_INVALID", 400);
                    }

                    if (expected is { } direction && account.Direction != direction)
                    {
                        throw new FaV2Exception($"{label}「{account.Name}」余额方向应为{(direction == BalanceDirection.Credit ? "贷方" : "借方")}，与制证口径不符。",
                            "ASSET_ACCOUNT_DIRECTION", 400);
                    }
                }

                DemandAccount(costAccountId, "资产原值科目", BalanceDirection.Debit);
                if (accumAccountId is { } accum)
                {
                    DemandAccount(accum, "累计折旧（摊销）科目", BalanceDirection.Credit);
                }

                DemandAccount(request.CounterAccountId, "对方科目", null);
                if (request.DisposalAccountId is { } disposalId)
                {
                    DemandAccount(disposalId, "资产清理科目", BalanceDirection.Debit);
                    if (disposalId == costAccountId || accounts[disposalId].AssistTypes.Any(d => d.IsRequired))
                        throw new FaV2Exception("资产清理科目须与原值科目不同，且不能要求辅助核算。",
                            "ASSET_DISPOSAL_ACCOUNT_INVALID", 400);
                }
                if (request.CounterAccountId == costAccountId ||
                    accounts[costAccountId].AssistTypes.Any(d => d.IsRequired) ||
                    accounts[request.CounterAccountId].AssistTypes.Any(d => d.IsRequired))
                    throw new FaV2Exception("取得分录须选用不同的科目，所选原值或对方科目不能要求辅助核算。",
                        "ASSET_ACQUISITION_ACCOUNTS", 400);
                foreach (var allocation in allocations)
                {
                    DemandAccount(allocation.DebitAccountId, "折旧费用科目", BalanceDirection.Debit);
                }

                // 辅助档案校验：拒绝跨账套 / 已停用档案；供应商维度限定 Vendor 类型。
                // 必选辅助维度只针对可经由卡片 / 分摊行提供档案的部门与项目（沿用期初核对口径），
                // 费用分摊行的必选维度缺失即拒绝，避免产生无法制证的分录。
                await LoadAssistAsync(accountSetId, request, allocations, ct);
                if (accumAccountId is { } accumId)
                    EnsureRequiredAssist(accounts[accumId], request.DeptAssistItemId, request.ProjectAssistItemId, "累计折旧（摊销）科目");
                foreach (var allocation in allocations)
                {
                    EnsureRequiredAssist(accounts[allocation.DebitAccountId], allocation.DeptId, allocation.ProjectId,
                        $"折旧费用科目「{accounts[allocation.DebitAccountId].Name}」");
                }

                // 建卡：初始原值、历史累计 0（不接收历史折旧字段）。
                var asset = FixedAsset.Create(accountSetId, code, category.Id, request.Name, request.Model,
                    request.Dept, request.StartDate, request.OriginValue);
                asset.Update(code, category.Id, request.Name, request.Model, request.Dept, request.StartDate,
                    request.OriginValue, request.Location, request.Manager, request.Occupant,
                    method, months, rate, request.TotalWorkload, request.DeptAssistItemId, request.ProjectAssistItemId);
                asset.SetAcquisitionDetails(request.AcquisitionMethod, request.VendorAssistItemId, request.Remark);
                await _store.AddAsync(asset, ct);

                var residual = decimal.Round(request.OriginValue * rate / 100m, 2, MidpointRounding.AwayFromZero);
                // 录入当期是否折旧：首个计提期间取录入当期或次月；未显式指定时固定资产次月、其余当期。
                var chargeInCurrentPeriod = request.ChargeInCurrentPeriod ?? category.Attr != FixedAssetAttr.Fixed;
                var firstPeriod = chargeInCurrentPeriod ? period : NextPeriod(period);
                var version = FaVersion.Create(accountSetId, asset.Id, 1, null, request.StartDate, period,
                    category.Id, category.Attr, request.Name.Trim(), costAccountId, Guid.NewGuid(), actor);
                version.FillPolicy(method, firstPeriod, months, rate, residual,
                    Math.Max(0m, request.OriginValue - residual),
                    method == DepreciationMethod.Workload ? request.TotalWorkload : null, false);
                version.FillPhysical(request.DeptAssistItemId, request.ProjectAssistItemId,
                    request.Location, request.Manager, request.Occupant, FaPhysicalState.InUse,
                    accumAccountId, null,
                    JsonSerializer.Serialize(new { source = "purchase-acquisition", categoryAttr = (int)category.Attr, disposalAccountId = request.DisposalAccountId }),
                    JsonSerializer.Serialize(new { categoryCode = category.Code, categoryName = category.Name }));
                await _store.AddAsync(version, ct);

                var lineNo = 0;
                foreach (var allocation in allocations)
                {
                    await _store.AddAsync(FaAllocation.Create(accountSetId, version.Id, ++lineNo,
                        allocation.DebitAccountId, allocation.Percent, FaAllocationSource.Manual,
                        allocation.DeptId, allocation.ProjectId, createdBy: actor), ct);
                }

                // 已生效购入单据 + 行 + 需制证流水：保留对方科目，由既有制证流程据未制证流水取凭证。
                var docNo = await NextDocNoAsync(accountSetId, period, ct);
                var way = FixedAssetDto.AcquisitionMethodTextOf(asset.AcquisitionMethod) ?? "购入";
                var doc = FaDocument.Create(accountSetId, docNo, FaDocumentKind.Purchase, way,
                    request.StartDate, period, "日常新增资产", null, null, actor);
                doc.Submit(actor);
                doc.Apply(actor);
                await _store.AddAsync(doc, ct);

                var docLine = FaDocumentLine.Create(accountSetId, doc.Id, 1, period, asset.Id, actor);
                docLine.FillAmounts(request.OriginValue, 0m);
                docLine.FillTargets(request.CounterAccountId, null, request.DeptAssistItemId,
                    request.ProjectAssistItemId, null);
                docLine.FillData("{}", JsonSerializer.Serialize(new { code, name = request.Name, originValue = request.OriginValue }));
                await _store.AddAsync(docLine, ct);

                await _store.AddAsync(FaMovement.Create(accountSetId, asset.Id, period, 1, FaMovementKind.Purchase,
                    docLine.Id, null, version.Id, version.Id, request.OriginValue, 0m, 0m, true,
                    createdBy: actor, details: JsonSerializer.Serialize(new { docNo })), ct);

                faPeriod.BumpInput(actor);
                await _store.SaveChangesAsync(ct);

                var dto = new FaV2AcquiredAssetDto(asset.Id, doc.Id, asset.Code);
                await SaveCommandAsync(accountSetId, idempotencyKey, actor, request, asset.Id, dto, ct);
                return dto;
            }, ct);
        }

        // —— 内部工具 ——

        /// <summary>下一会计期间（yyyyMM，12 月跨年到次年 1 月）。</summary>
        private static int NextPeriod(int period)
            => period % 100 == 12 ? (period / 100 + 1) * 100 + 1 : period + 1;

        /// <summary>编号自动生成：留空时按类别序号顺延，沿用事务内账套锁保证唯一与不重号；显式编号须账套内唯一。</summary>
        private async Task<string> ResolveCodeAsync(Guid accountSetId, FixedAssetCategory category, string? code, CancellationToken ct)
        {
            if (!string.IsNullOrWhiteSpace(code))
            {
                var explicitCode = code.Trim();
                if (await _store.Query<FixedAsset>().AsNoTracking()
                        .AnyAsync(a => a.AccountSetId == accountSetId && a.Code == explicitCode, ct))
                {
                    throw new FaV2Exception("资产编号已存在。", "ASSET_CODE_DUPLICATE", 400,
                        rowErrors: [new FaV2RowError(0, "编号", "编码已存在。", explicitCode)]);
                }

                return explicitCode;
            }

            // 已有按类别序号逻辑：类别编码 + 该类别卡片数顺延，循环避让历史删除造成的重号。
            var seq = await _store.Query<FixedAsset>().AsNoTracking()
                .CountAsync(a => a.AccountSetId == accountSetId && a.CategoryId == category.Id, ct) + 1;
            string candidate;
            do
            {
                candidate = $"{category.Code}{seq++:D4}";
            }
            while (await _store.Query<FixedAsset>().AsNoTracking()
                       .AnyAsync(a => a.AccountSetId == accountSetId && a.Code == candidate, ct));

            return candidate;
        }

        /// <summary>分摊行：提供时按行（合计须为 100），否则由必选费用科目生成单一 100% 行。</summary>
        private static IReadOnlyList<FaV2OpeningAllocationInput> ResolveAllocations(FaV2AcquireAssetRequest request)
        {
            if (request.Allocations is { Count: > 0 } rows)
            {
                if (rows.Any(r => r.Percent <= 0m || r.Percent > 100m) || rows.Sum(r => r.Percent) != 100m)
                {
                    throw new FaV2Exception("折旧分摊比例须介于 0-100 之间且合计为 100。", "ASSET_ALLOCATION_INVALID", 400,
                        rowErrors: rows.Select((r, i) => new FaV2RowError(i + 1, "分摊", "分摊比例无效。")).ToList());
                }

                return rows;
            }

            if (request.ExpenseAccountId is not { } expense || expense == Guid.Empty)
            {
                throw new FaV2Exception("未提供折旧分摊时必须选择费用科目。", "ASSET_EXPENSE_ACCOUNT_REQUIRED", 400);
            }

            return [new FaV2OpeningAllocationInput(expense, 100m, request.DeptAssistItemId, request.ProjectAssistItemId)];
        }

        /// <summary>累计科目默认取最近确认期初映射（按资产属性区分固定 / 无形），无则留空由后续制证兜底。</summary>
        private async Task<Guid?> ResolveOpeningAccumAsync(Guid accountSetId, FixedAssetCategory category, CancellationToken ct)
        {
            var accumRole = category.Attr == FixedAssetAttr.Intangible
                ? FaOpeningAccountRole.IntangibleAccum
                : FaOpeningAccountRole.FixedAccum;
            var batchId = await _store.Query<FaOpeningBatch>().AsNoTracking()
                .Where(b => b.AccountSetId == accountSetId && b.State == FaOpeningBatchState.Confirmed)
                .OrderByDescending(b => b.BatchNo)
                .Select(b => (Guid?)b.Id).FirstOrDefaultAsync(ct);
            if (batchId is null)
            {
                return null;
            }

            return await _store.Query<FaOpeningBalance>().AsNoTracking()
                .Where(b => b.AccountSetId == accountSetId && b.BatchId == batchId.Value
                            && b.Scope == FaOpeningScope.Account && b.Role == accumRole)
                .Select(b => (Guid?)b.AccountId).FirstOrDefaultAsync(ct);
        }

        /// <summary>加载并核验辅助档案：部门 / 项目 / 供应商须为本账套启用档案，供应商维度限定 Vendor 类型。</summary>
        private async Task LoadAssistAsync(Guid accountSetId,
            FaV2AcquireAssetRequest request, IReadOnlyList<FaV2OpeningAllocationInput> allocations, CancellationToken ct)
        {
            var ids = new List<Guid?> { request.DeptAssistItemId, request.ProjectAssistItemId, request.VendorAssistItemId };
            ids.AddRange(allocations.SelectMany(a => new[] { a.DeptId, a.ProjectId }));
            var distinct = ids.OfType<Guid>().Where(id => id != Guid.Empty).Distinct().ToArray();
            var items = distinct.Length == 0
                ? new Dictionary<Guid, AssistItem>()
                : await _store.Query<AssistItem>().AsNoTracking()
                    .Where(i => i.AccountSetId == accountSetId && i.IsEnabled && i.IsLeaf && distinct.Contains(i.Id))
                    .ToDictionaryAsync(i => i.Id, ct);

            void Demand(Guid? id, AssistType type, string label)
            {
                if (id is null || id == Guid.Empty)
                {
                    return;
                }

                if (!items.TryGetValue(id.Value, out var item) || item.Type != type)
                {
                    throw new FaV2Exception($"{label}无效：档案不存在、已停用、跨账套或维度不符。", "ASSET_ASSIST_INVALID", 400);
                }
            }

            Demand(request.DeptAssistItemId, AssistType.Department, "使用部门档案");
            Demand(request.ProjectAssistItemId, AssistType.Project, "核算项目档案");
            Demand(request.VendorAssistItemId, AssistType.Vendor, "供应商档案");
            foreach (var allocation in allocations)
            {
                Demand(allocation.DeptId, AssistType.Department, "分摊部门档案");
                Demand(allocation.ProjectId, AssistType.Project, "分摊项目档案");
            }

        }

        /// <summary>若科目启用某必选辅助维度，但对应分摊未提供该维度档案（无补充配置途径），则拒绝登记。</summary>
        private static void EnsureRequiredAssist(Account account, Guid? deptId, Guid? projectId, string label)
        {
            foreach (var dim in account.AssistTypes.Where(d => d.IsRequired))
            {
                var provided = dim.Type switch
                {
                    AssistType.Department => deptId.HasValue && deptId != Guid.Empty,
                    AssistType.Project => projectId.HasValue && projectId != Guid.Empty,
                    _ => false,
                };

                if (!provided)
                {
                    throw new FaV2Exception(
                        $"{label}启用了「{AssistTypeText.Of(dim.Type)}」必选辅助核算，但未提供对应档案，不能登记。",
                        "ASSET_ASSIST_REQUIRED", 400);
                }
            }
        }

        private async Task<string> NextDocNoAsync(Guid accountSetId, int period, CancellationToken ct)
        {
            var count = await _store.Query<FaDocument>().AsNoTracking()
                .CountAsync(d => d.AccountSetId == accountSetId && d.Period == period, ct);
            return $"FACQ-{period}-{count + 1:D5}";
        }

        private async Task<FaV2CommandReceipt?> CheckIdempotencyAsync<T>(
            Guid accountSetId, string? key, Guid actor, T payload, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                return null;
            }

            var digest = AssetV2OpeningService.ComputeDigest(payload, Operation);
            var existing = await _store.Query<FaCommand>().AsNoTracking()
                .FirstOrDefaultAsync(c => c.AccountSetId == accountSetId && c.Operation == Operation && c.RequestKey == key, ct);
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
            Guid accountSetId, string? key, Guid actor, T payload, Guid resourceId, object result, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                return;
            }

            await _store.AddAsync(FaCommand.Create(accountSetId, Operation, key, actor,
                AssetV2OpeningService.ComputeDigest(payload, Operation), resourceId,
                JsonSerializer.Serialize(result), actor), ct);
        }
    }
}
