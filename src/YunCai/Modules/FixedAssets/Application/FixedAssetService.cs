using Microsoft.EntityFrameworkCore;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Assist.Domain;
using YunCai.Modules.FixedAssets.Domain;
using YunCai.Modules.Vouchers.Application;
using YunCai.Modules.Vouchers.Domain;
using System.Globalization;

namespace YunCai.Modules.FixedAssets.Application
{
    /// <summary>资产相关业务错误。</summary>
    public sealed class FixedAssetException : Exception
    {
        public FixedAssetException(string message) : base(message)
        {
        }
    }

    /// <summary>
    /// 固定资产应用服务：类别 / 卡片 / 变动单与变更记录 / 期间计提 / 折旧摊销明细 / 汇总表 / 核对总账，
    /// 以及折旧、变更凭证生成、折旧汇总 / 资产变动表、资产盘点与导入导出。
    /// 折旧口径：卡片级参数（方法 / 月数 / 残值率 / 工作量）覆盖类别默认；
    /// 平均年限法月折旧额 = 应折旧总额 ÷ 月数；工作量法按本期工作量计提（须先录入本期工作量）；
    /// 双倍余额递减 / 年数总和按服务年度口径（见 <see cref="DepreciationMethod"/> 注释）；
    /// 默认为当月起用次月计提（起用日无例外），录入时选择「录入当期是否折旧」为是则起用当月即计提；累计折旧以应折旧总额封顶；停用 / 清理停止计提。
    /// 所有写入口先校验会计期间格式（yyyyMM 且月份 1-12）与结账状态。
    /// </summary>
    public sealed class FixedAssetService
    {
        private readonly IAccountSetRepository _accountSetRepository;
        private readonly IFixedAssetRepository _assetRepository;
        private readonly IAccountRepository _accountRepository;
        private readonly IVoucherRepository _voucherRepository;
        private readonly VoucherService _voucherService;
        private readonly IAssetExcelExporter _excel;

        public FixedAssetService(
            IAccountSetRepository accountSetRepository,
            IFixedAssetRepository assetRepository,
            IAccountRepository accountRepository,
            IVoucherRepository voucherRepository,
            VoucherService voucherService,
            IAssetExcelExporter excelExporter)
        {
            _accountSetRepository = accountSetRepository;
            _assetRepository = assetRepository;
            _accountRepository = accountRepository;
            _voucherRepository = voucherRepository;
            _voucherService = voucherService;
            _excel = excelExporter;
        }

        /// <summary>会计期间格式校验：yyyyMM 六位且月份 1-12；不合法抛业务异常（HTTP 400 中文文案）。</summary>
        internal static void ValidatePeriod(int period, string label = "会计期间")
        {
            var month = period % 100;
            if (period is < 100000 or > 999999 || month is < 1 or > 12)
            {
                throw new FixedAssetException($"{label}「{period}」无效，应为 yyyyMM 且月份在 1-12 之间。");
            }
        }

        /// <summary>取账套并校验指定期间未结账：结账后卡片折旧 / 状态不得再变化，须先反结账。</summary>
        private async Task<AccountSet> EnsurePeriodOpenAsync(Guid accountSetId, int period, string action, CancellationToken cancellationToken)
        {
            var accountSet = await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken)
                             ?? throw new FixedAssetException("指定的账套不存在。");
            if (accountSet.ClosedPeriod != 0 && period <= accountSet.ClosedPeriod)
            {
                throw new FixedAssetException($"{FormatPeriod(accountSet.ClosedPeriod)} 及以前期间已结账，不能{action}。请先反结账。");
            }

            return accountSet;
        }

        // —— 类别 ——

        /// <summary>获取全部资产类别（附资产科目解析）；账套尚无类别时补种八类预置类别。</summary>
        public async Task<IReadOnlyList<FixedAssetCategoryDto>> GetCategoriesAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            await EnsureAccountSetExistsAsync(accountSetId, cancellationToken);
            var categories = await _assetRepository.GetCategoriesAsync(accountSetId, cancellationToken);
            if (categories.Count == 0 && await SeedDefaultCategoriesAsync(accountSetId, cancellationToken))
            {
                categories = await _assetRepository.GetCategoriesAsync(accountSetId, cancellationToken);
            }

            var accountsById = await LoadAccountsByIdAsync(accountSetId, cancellationToken);
            return categories
                .OrderBy(c => c.Code)
                .Select(c =>
                {
                    var subject = accountsById.GetValueOrDefault(c.SubjectAccountId);
                    return new FixedAssetCategoryDto
                    {
                        Id = c.Id,
                        Code = c.Code,
                        Name = c.Name,
                        Method = c.Method,
                        AttrText = FixedAssetCategoryDto.AttrTextOf(c.Attr),
                        SubjectAccountId = c.SubjectAccountId,
                        SubjectCode = subject?.Code ?? string.Empty,
                        SubjectName = subject?.Name ?? string.Empty,
                        Months = c.Months,
                        ResidualRate = c.ResidualRate,
                    };
                })
                .ToList();
        }

        /// <summary>预置八类资产类别；账套无科目时科目留空待用户指定。</summary>
        private async Task<bool> SeedDefaultCategoriesAsync(Guid accountSetId, CancellationToken cancellationToken)
        {
            var accountsById = await LoadAccountsByIdAsync(accountSetId, cancellationToken);
            if (accountsById.Count == 0)
            {
                // 科目表还没建，按空科目预置会让后续折旧凭证全部失败，等科目就绪后再补种。
                return false;
            }

            var fixedAssetAccount = AutoByPrefix(accountsById, "1601", "固定资产");
            var intangibleAccount = AutoByPrefix(accountsById, "1701", "无形资产");
            var longTermAccount = AutoByPrefix(accountsById, "1801", "长期待摊费用");
            var defs = new (string Code, string Name, FixedAssetAttr Attr, int Months, decimal Residual, Guid SubjectId)[]
            {
                ("01", "房屋及建筑物", FixedAssetAttr.Fixed, 240, 5m, fixedAssetAccount?.Id ?? Guid.Empty),
                ("02", "机器设备", FixedAssetAttr.Fixed, 120, 5m, fixedAssetAccount?.Id ?? Guid.Empty),
                ("03", "运输设备", FixedAssetAttr.Fixed, 60, 5m, fixedAssetAccount?.Id ?? Guid.Empty),
                ("04", "电子设备", FixedAssetAttr.Fixed, 36, 5m, fixedAssetAccount?.Id ?? Guid.Empty),
                ("05", "办公家具", FixedAssetAttr.Fixed, 60, 5m, fixedAssetAccount?.Id ?? Guid.Empty),
                ("06", "其他设备", FixedAssetAttr.Fixed, 60, 5m, fixedAssetAccount?.Id ?? Guid.Empty),
                ("07", "无形资产", FixedAssetAttr.Intangible, 120, 0m, intangibleAccount?.Id ?? Guid.Empty),
                ("08", "长期待摊费用", FixedAssetAttr.LongTermExpense, 36, 0m, longTermAccount?.Id ?? Guid.Empty),
            };

            foreach (var def in defs.Where(d => d.SubjectId != Guid.Empty))
            {
                await _assetRepository.AddCategoryAsync(FixedAssetCategory.Create(
                    accountSetId,
                    def.Code,
                    def.Name,
                    DepreciationMethod.StraightLine,
                    def.Attr,
                    def.SubjectId,
                    def.Months,
                    def.Residual));
            }

            await _assetRepository.SaveChangesAsync(cancellationToken);
            return true;
        }

        /// <summary>新建资产类别。预置八类在账套启用时由初始化逻辑创建，这里支持补充。</summary>
        public async Task<FixedAssetCategoryDto> CreateCategoryAsync(Guid accountSetId, SaveFixedAssetCategoryRequest request, CancellationToken cancellationToken = default)
        {
            await EnsureAccountSetExistsAsync(accountSetId, cancellationToken);
            var code = request.Code?.Trim() ?? string.Empty;
            if (await _assetRepository.CategoryCodeExistsAsync(accountSetId, code, cancellationToken: cancellationToken))
            {
                throw new FixedAssetException($"资产类别编码「{code}」已存在。");
            }

            var category = BuildCategory(accountSetId, request);
            await _assetRepository.AddCategoryAsync(category, cancellationToken);
            await _assetRepository.SaveChangesAsync(cancellationToken);
            return (await GetCategoriesAsync(accountSetId, cancellationToken)).First(c => c.Id == category.Id);
        }

        /// <summary>修改资产类别；不存在时返回 null。</summary>
        public async Task<FixedAssetCategoryDto?> UpdateCategoryAsync(Guid accountSetId, Guid id, SaveFixedAssetCategoryRequest request, CancellationToken cancellationToken = default)
        {
            var category = await _assetRepository.GetCategoryForUpdateAsync(accountSetId, id, cancellationToken);
            if (category is null)
            {
                return null;
            }

            var code = request.Code?.Trim() ?? string.Empty;
            if (await _assetRepository.CategoryCodeExistsAsync(accountSetId, code, category.Id, cancellationToken))
            {
                throw new FixedAssetException($"资产类别编码「{code}」已存在。");
            }

            try
            {
                category.Update(
                    code,
                    request.Name,
                    (DepreciationMethod)request.Method,
                    (FixedAssetAttr)request.Attr,
                    request.SubjectAccountId,
                    request.Months,
                    request.ResidualRate);
            }
            catch (ArgumentException ex)
            {
                throw new FixedAssetException(ex.Message);
            }

            await _assetRepository.SaveChangesAsync(cancellationToken);
            return (await GetCategoriesAsync(accountSetId, cancellationToken)).First(c => c.Id == category.Id);
        }

        /// <summary>删除资产类别；类别下仍有资产卡片时不可删除。</summary>
        public async Task<bool> DeleteCategoryAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            var category = await _assetRepository.GetCategoryByIdAsync(accountSetId, id, cancellationToken);
            if (category is null)
            {
                return false;
            }

            if (await _assetRepository.CategoryHasAssetsAsync(accountSetId, id, cancellationToken))
            {
                throw new FixedAssetException("该类别下仍有资产卡片，不可删除。");
            }

            _assetRepository.RemoveCategory(category);
            await _assetRepository.SaveChangesAsync(cancellationToken);
            return true;
        }

        // —— 卡片 ——

        /// <summary>获取全部资产卡片（未指定期间时取当前口径）。</summary>
        public Task<IReadOnlyList<FixedAssetDto>> GetAssetsAsync(Guid accountSetId, CancellationToken cancellationToken = default)
            => GetAssetsAsync(accountSetId, null, cancellationToken);

        /// <summary>获取资产卡片；指定期间时按该期间回算累计折旧、本期折旧、净值与状态，
        /// 期间早于卡片起用期间的不返回，与资产页跟随期间的口径一致。</summary>
        public async Task<IReadOnlyList<FixedAssetDto>> GetAssetsAsync(Guid accountSetId, int? period, CancellationToken cancellationToken = default)
        {
            if (period is { } checkedPeriod)
            {
                ValidatePeriod(checkedPeriod, "查询期间");
            }

            var assets = await _assetRepository.GetAssetsAsync(accountSetId, cancellationToken);
            var categories = (await _assetRepository.GetCategoriesAsync(accountSetId, cancellationToken))
                .ToDictionary(c => c.Id, c => c);
            // 累计折旧在卡片上只存当前值，历史期间用「当前值 − 该期间之后的折旧」回算。
            var changes = await _assetRepository.GetChangesAsync(accountSetId, cancellationToken: cancellationToken);
            var depreciationChanges = changes
                .Where(c => c.Kind == FixedAssetChangeKind.Depreciation)
                .ToList();
            var originAdjustments = changes
                .Where(c => c.Kind == FixedAssetChangeKind.OriginValueAdjust)
                .ToList();
            var latestPeriod = depreciationChanges.Count == 0 ? 0 : depreciationChanges.Max(c => c.Period);
            var expenseAllocations = (await _assetRepository.GetExpenseAllocationsAsync(accountSetId, cancellationToken: cancellationToken))
                .GroupBy(x => x.AssetId)
                .ToDictionary(g => g.Key, g => g.ToList());
            return assets
                .Where(a => period is not { } asOf || PeriodOf(a.StartDate) <= asOf)
                .OrderBy(a => a.Code)
                .Select(a =>
                {
                    var category = categories.GetValueOrDefault(a.CategoryId);
                    var assetDepreciation = depreciationChanges.Where(c => c.AssetId == a.Id).ToList();
                    decimal originValue;
                    decimal accumulated;
                    decimal currentPeriod;
                    if (period is { } asOf)
                    {
                        originValue = a.OriginValue - originAdjustments
                            .Where(c => c.AssetId == a.Id && c.Period > asOf)
                            .Sum(c => c.Amount);
                        accumulated = a.AccumulatedDepreciation - assetDepreciation
                            .Where(c => c.Period > asOf)
                            .Sum(c => c.Amount);
                        currentPeriod = assetDepreciation
                            .Where(c => c.Period == asOf)
                            .Sum(c => c.Amount);
                    }
                    else
                    {
                        originValue = a.OriginValue;
                        accumulated = a.AccumulatedDepreciation;
                        currentPeriod = latestPeriod == 0
                            ? 0m
                            : assetDepreciation.Where(c => c.Period == latestPeriod).Sum(c => c.Amount);
                    }

                    var clearedAsOf = a.ClearedDate is { } cleared
                                      && (period is not { } clearedBy || PeriodOf(cleared) <= clearedBy);
                    // 卡片级覆盖优先，未覆盖取类别默认；类别缺失（脏数据）给保守默认避免崩溃。
                    var profile = category is not null
                        ? a.ProfileFor(category)
                        : new FixedAsset.DepreciationProfile(
                            a.MethodOverride ?? DepreciationMethod.StraightLine,
                            a.MonthsOverride ?? 0,
                            a.ResidualRateOverride ?? 0m,
                            a.TotalWorkload);
                    string statusText;
                    if (clearedAsOf)
                    {
                        statusText = "已清理";
                    }
                    else
                    {
                        var lastToggle = period is { } toggleBy
                            ? changes
                                .Where(x => x.AssetId == a.Id && x.Period > toggleBy
                                            && (x.Kind == FixedAssetChangeKind.Disable || x.Kind == FixedAssetChangeKind.Enable))
                                .OrderByDescending(x => x.Period).ThenByDescending(x => x.CreatedAt)
                                .FirstOrDefault()
                            : null;
                        statusText = lastToggle switch
                        {
                            { Kind: FixedAssetChangeKind.Disable } => "使用中",
                            { Kind: FixedAssetChangeKind.Enable } => "已停用",
                            _ => a.Status == FixedAssetStatus.Disabled ? "已停用" : "使用中",
                        };
                    }

                    return new FixedAssetDto
                    {
                        Id = a.Id,
                        Code = a.Code,
                        CategoryId = a.CategoryId,
                        CategoryCode = category?.Code ?? string.Empty,
                        CategoryName = category?.Name ?? string.Empty,
                        AttrText = FixedAssetCategoryDto.AttrTextOf(category?.Attr ?? FixedAssetAttr.Fixed),
                        Name = a.Name,
                        Model = a.Model,
                        Dept = a.Dept,
                        Location = a.Location,
                        Manager = a.Manager,
                        Occupant = a.Occupant,
                        DeptAssistItemId = a.DeptAssistItemId,
                        ProjectAssistItemId = a.ProjectAssistItemId,
                        StartDate = a.StartDate,
                        OriginValue = originValue,
                        AccumulatedDepreciation = accumulated,
                        CurrentPeriodDepreciation = currentPeriod,
                        StatusText = statusText,
                        ClearedDate = a.ClearedDate,
                        IsInitial = a.IsInitial,
                        Method = profile.Method,
                        Months = profile.Months,
                        ResidualRate = profile.ResidualRate,
                        TotalWorkload = profile.TotalWorkload,
                        Workload = a.Workload,
                        AcquisitionMethod = a.AcquisitionMethod,
                        VendorAssistItemId = a.VendorAssistItemId,
                        Remark = a.Remark,
                        RecordedAt = a.RecordedAt,
                        ChargeInCurrentPeriod = a.ChargeInCurrentPeriod,
                        ExpenseAllocations = expenseAllocations.TryGetValue(a.Id, out var rows)
                            ? rows.Select(row => new FixedAssetExpenseAllocationDto
                            {
                                Id = row.Id,
                                LineNo = row.LineNo,
                                DeptAssistItemId = row.DeptAssistItemId,
                                Percent = row.Percent,
                                ExpenseAccountId = row.ExpenseAccountId,
                            }).ToList()
                            : [],
                    };
                })
                .ToList();
        }

        /// <summary>期初（资产初始化）卡片：只返回标记为初始化的卡片，口径同资产列表。</summary>
        public async Task<IReadOnlyList<FixedAssetDto>> GetInitialAssetsAsync(Guid accountSetId, int? period, CancellationToken cancellationToken = default)
        {
            var initialIds = (await _assetRepository.GetAssetsAsync(accountSetId, cancellationToken))
                .Where(a => a.IsInitial)
                .Select(a => a.Id)
                .ToHashSet();
            var assets = await GetAssetsAsync(accountSetId, period, cancellationToken);
            return assets.Where(a => initialIds.Contains(a.Id)).ToList();
        }

        /// <summary>新建资产卡片（编号唯一，留空按「类别编码-序号」自动生成；可录入初始化累计折旧）。</summary>
        public Task<FixedAssetDto> CreateAssetAsync(Guid accountSetId, SaveFixedAssetRequest request, CancellationToken cancellationToken = default)
            => CreateAssetCoreAsync(accountSetId, request, isInitial: false, cancellationToken);

        /// <summary>新建期初（资产初始化）卡片。</summary>
        public Task<FixedAssetDto> CreateInitialAssetAsync(Guid accountSetId, SaveFixedAssetRequest request, CancellationToken cancellationToken = default)
            => CreateAssetCoreAsync(accountSetId, request, isInitial: true, cancellationToken);

        private async Task<FixedAssetDto> CreateAssetCoreAsync(Guid accountSetId, SaveFixedAssetRequest request, bool isInitial, CancellationToken cancellationToken)
        {
            await EnsureAccountSetExistsAsync(accountSetId, cancellationToken);
            var category = await _assetRepository.GetCategoryByIdAsync(accountSetId, request.CategoryId, cancellationToken)
                           ?? throw new FixedAssetException("资产类别不存在。");

            var code = request.Code?.Trim() ?? string.Empty;
            if (code.Length == 0)
            {
                code = await GenerateAssetCodeAsync(accountSetId, category, cancellationToken);
            }

            if (await _assetRepository.AssetCodeExistsAsync(accountSetId, code, cancellationToken: cancellationToken))
            {
                throw new FixedAssetException($"资产编号「{code}」已存在。");
            }

            FixedAsset asset;
            try
            {
                asset = FixedAsset.Create(
                    accountSetId,
                    code,
                    request.CategoryId,
                    request.Name,
                    request.Model,
                    request.Dept,
                    request.StartDate,
                    request.OriginValue,
                    isInitial);
                // 使用部门：多选部门档案时按档案名称拼接 Dept；未传 DeptAssistItemIds 时沿用旧字段。
                var (resolvedDept, resolvedDeptAssistId) = await ResolveDepartmentsAsync(accountSetId, request, cancellationToken);
                // 实物字段与折旧覆盖统一走 Update 落卡（Create 只承载基础要素）。
                asset.Update(
                    code,
                    request.CategoryId,
                    request.Name,
                    request.Model,
                    resolvedDept,
                    request.StartDate,
                    request.OriginValue,
                    request.Location,
                    request.Manager,
                    request.Occupant,
                    request.MethodOverride,
                    request.MonthsOverride,
                    request.ResidualRateOverride,
                    request.TotalWorkload,
                    resolvedDeptAssistId,
                    request.ProjectAssistItemId);
                // 录入当期是否折旧：未传按否（沿用起用当月不计提、次月起提的默认口径）。
                asset.SetChargeInCurrentPeriod(request.ChargeInCurrentPeriod ?? false);
                var effectiveMethod = request.MethodOverride ?? category.Method;
                if (effectiveMethod == DepreciationMethod.Workload && request.TotalWorkload is not > 0m)
                {
                    throw new ArgumentException("工作量法必须填写预计总工作量。");
                }

                if (request.InitialAccumulatedDepreciation is { } initial)
                {
                    asset.AdjustAccumulatedDepreciation(initial, asset.DepreciableBase(asset.ProfileFor(category).ResidualRate));
                }

                // 新建直接写入取得方式明细（无保留 / 清空开关）。
                await ApplyAcquisitionDetailsAsync(asset, request, cancellationToken);
            }
            catch (ArgumentException ex)
            {
                throw new FixedAssetException(ex.Message);
            }

            await _assetRepository.AddAssetAsync(asset, cancellationToken);
            if (request.ExpenseAllocations is { } allocations)
            {
                await ReplaceExpenseAllocationsAsync(accountSetId, asset.Id, allocations, cancellationToken);
            }

            await _assetRepository.AddChangeAsync(
                new FixedAssetChange(
                    Guid.NewGuid(),
                    accountSetId,
                    asset.Id,
                    FixedAssetChangeKind.Add,
                    request.OriginValue.ToString("0.00", CultureInfo.InvariantCulture),
                    request.OriginValue.ToString("0.00", CultureInfo.InvariantCulture),
                    PeriodOf(asset.StartDate),
                    request.OriginValue),
                cancellationToken);
            await _assetRepository.SaveChangesAsync(cancellationToken);
            return (await GetAssetsAsync(accountSetId, cancellationToken)).First(a => a.Id == asset.Id);
        }

        /// <summary>修改资产卡片；原值变动写「原值调整」、类别 / 起用日变动写「卡片要素调整」留痕，
        /// 变更期间取请求指定的会计期间（缺省系统当前月），已结账期间拒绝。不存在时返回 null。</summary>
        public async Task<FixedAssetDto?> UpdateAssetAsync(Guid accountSetId, Guid id, SaveFixedAssetRequest request, CancellationToken cancellationToken = default)
        {
            var asset = await _assetRepository.GetAssetForUpdateAsync(accountSetId, id, cancellationToken);
            if (asset is null)
            {
                return null;
            }

            if (asset.Status == FixedAssetStatus.Cleared)
            {
                throw new FixedAssetException("资产已清理，不可修改。");
            }

            var period = request.Period ?? (DateTime.UtcNow.Year * 100 + DateTime.UtcNow.Month);
            ValidatePeriod(period);
            await EnsurePeriodOpenAsync(accountSetId, period, "修改资产卡片", cancellationToken);

            var code = request.Code?.Trim() ?? string.Empty;
            if (await _assetRepository.AssetCodeExistsAsync(accountSetId, code, asset.Id, cancellationToken))
            {
                throw new FixedAssetException($"资产编号「{code}」已存在。");
            }

            var beforeOrigin = asset.OriginValue;
            var beforeCategoryId = asset.CategoryId;
            var beforeStartDate = asset.StartDate;
            var (resolvedDept, resolvedDeptAssistId) = await ResolveDepartmentsAsync(accountSetId, request, cancellationToken);
            try
            {
                asset.Update(
                    code,
                    request.CategoryId,
                    request.Name,
                    request.Model,
                    resolvedDept,
                    request.StartDate,
                    request.OriginValue,
                    request.Location,
                    request.Manager,
                    request.Occupant,
                    request.MethodOverride,
                    request.MonthsOverride,
                    request.ResidualRateOverride,
                    request.TotalWorkload,
                    resolvedDeptAssistId,
                    request.ProjectAssistItemId);
                // 编辑省略该字段时保留原值，避免旧请求把「录入当期是否折旧」重置为否。
                if (request.ChargeInCurrentPeriod is { } chargeInCurrent)
                {
                    asset.SetChargeInCurrentPeriod(chargeInCurrent);
                }
            }
            catch (ArgumentException ex)
            {
                throw new FixedAssetException(ex.Message);
            }

            // 编辑兼容旧请求：未显式提交取得方式明细（UpdateAcquisitionDetails=false）时保留已有值。
            if (request.UpdateAcquisitionDetails)
            {
                await ApplyAcquisitionDetailsAsync(asset, request, cancellationToken);
            }

            // 未提交分摊（null）时保留原值；空列表表示清空分摊。
            if (request.ExpenseAllocations is { } allocations)
            {
                await ReplaceExpenseAllocationsAsync(accountSetId, asset.Id, allocations, cancellationToken);
            }

            // 期初卡片在初始化阶段允许直接修正期初累计折旧；一旦已计提折旧，必须走变动单留痕。
            if (asset.IsInitial && request.InitialAccumulatedDepreciation is { } initialAccum
                && initialAccum != asset.AccumulatedDepreciation)
            {
                var assetChanges = await _assetRepository.GetChangesAsync(accountSetId, asset.Id, cancellationToken);
                if (assetChanges.Any(c => c.Kind == FixedAssetChangeKind.Depreciation))
                {
                    throw new FixedAssetException("该期初资产已计提折旧，累计折旧请通过「变动」登记调整。");
                }

                var categoryForBase = await _assetRepository.GetCategoryByIdAsync(accountSetId, asset.CategoryId, cancellationToken);
                if (categoryForBase is not null)
                {
                    try
                    {
                        asset.AdjustAccumulatedDepreciation(
                            initialAccum,
                            asset.DepreciableBase(asset.ProfileFor(categoryForBase).ResidualRate));
                    }
                    catch (ArgumentException ex)
                    {
                        throw new FixedAssetException(ex.Message);
                    }
                }
            }

            if (beforeOrigin != asset.OriginValue)
            {
                await _assetRepository.AddChangeAsync(new FixedAssetChange(
                    Guid.NewGuid(),
                    accountSetId,
                    asset.Id,
                    FixedAssetChangeKind.OriginValueAdjust,
                    beforeOrigin.ToString("0.00"),
                    asset.OriginValue.ToString("0.00"),
                    period,
                    asset.OriginValue - beforeOrigin));
            }

            // 类别 / 起用日影响折旧口径与历史期间回算，必须留痕（历史查询按变更记录回算）。
            if (beforeCategoryId != asset.CategoryId || beforeStartDate != asset.StartDate)
            {
                var categories = await _assetRepository.GetCategoriesAsync(accountSetId, cancellationToken);
                string Label(Guid categoryId, DateOnly startDate)
                    => $"{categories.FirstOrDefault(c => c.Id == categoryId)?.Name ?? "未知类别"}｜起用 {startDate:yyyy-MM-dd}";
                await _assetRepository.AddChangeAsync(new FixedAssetChange(
                    Guid.NewGuid(),
                    accountSetId,
                    asset.Id,
                    FixedAssetChangeKind.CardEdit,
                    Label(beforeCategoryId, beforeStartDate),
                    Label(asset.CategoryId, asset.StartDate),
                    period));
            }

            await _assetRepository.SaveChangesAsync(cancellationToken);
            return (await GetAssetsAsync(accountSetId, cancellationToken)).First(a => a.Id == asset.Id);
        }

        /// <summary>删除资产卡片：连同其变更记录一并删除；已生成凭证的卡片不可删除。</summary>
        public async Task<bool> DeleteAssetAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            var asset = await _assetRepository.GetAssetByIdAsync(accountSetId, id, cancellationToken);
            if (asset is null)
            {
                return false;
            }

            var changes = await _assetRepository.GetChangesForUpdateAsync(accountSetId, assetId: id, cancellationToken: cancellationToken);
            // 凭证可能已被删除，先自愈清理失效关联，否则卡片会被永久锁死。
            await ClearStaleVouchersAsync(changes, await LoadVouchersByIdAsync(accountSetId, cancellationToken), cancellationToken);
            if (changes.Any(c => c.VoucherId is not null))
            {
                throw new FixedAssetException($"资产「{asset.Code} {asset.Name}」已生成凭证，请先删除相关凭证再删除资产。");
            }

            if (changes.Count > 0)
            {
                _assetRepository.RemoveChanges(changes);
            }

            var allocations = await _assetRepository.GetExpenseAllocationsForUpdateAsync(accountSetId, id, cancellationToken);
            if (allocations.Count > 0)
            {
                _assetRepository.RemoveExpenseAllocations(allocations);
            }

            _assetRepository.RemoveAsset(asset);
            await _assetRepository.SaveChangesAsync(cancellationToken);
            return true;
        }

        /// <summary>批量删除资产：逐条尝试，已生成凭证的计入跳过。</summary>
        public async Task<FixedAssetBulkResultDto> DeleteAssetsAsync(Guid accountSetId, IReadOnlyList<Guid> ids, CancellationToken cancellationToken = default)
        {
            var affected = 0;
            var skipped = 0;
            var messages = new List<string>();
            foreach (var id in ids.Distinct())
            {
                try
                {
                    if (await DeleteAssetAsync(accountSetId, id, cancellationToken))
                    {
                        affected++;
                    }
                    else
                    {
                        skipped++;
                    }
                }
                catch (FixedAssetException ex)
                {
                    skipped++;
                    messages.Add(ex.Message);
                }
            }

            return new FixedAssetBulkResultDto { Affected = affected, Skipped = skipped, Messages = messages };
        }

        /// <summary>批量清理资产：统一按指定日期清理，已清理 / 已生成清理凭证的计入跳过。</summary>
        public async Task<FixedAssetBulkResultDto> ClearAssetsAsync(Guid accountSetId, IReadOnlyList<Guid> ids, DateOnly clearedDate, CancellationToken cancellationToken = default)
        {
            await EnsurePeriodOpenAsync(accountSetId, PeriodOf(clearedDate), "清理资产", cancellationToken);
            var affected = 0;
            var skipped = 0;
            var messages = new List<string>();
            foreach (var id in ids.Distinct())
            {
                var asset = await _assetRepository.GetAssetForUpdateAsync(accountSetId, id, cancellationToken);
                if (asset is null || asset.Status == FixedAssetStatus.Cleared)
                {
                    skipped++;
                    continue;
                }

                try
                {
                    asset.Clear(clearedDate);
                    await _assetRepository.AddChangeAsync(new FixedAssetChange(
                        Guid.NewGuid(),
                        accountSetId,
                        asset.Id,
                        FixedAssetChangeKind.Clearing,
                        "使用中",
                        "已清理",
                        clearedDate.Year * 100 + clearedDate.Month,
                        0m));
                    affected++;
                }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
                {
                    skipped++;
                    messages.Add($"{asset.Code} {asset.Name}：{ex.Message}");
                }
            }

            if (affected > 0)
            {
                await _assetRepository.SaveChangesAsync(cancellationToken);
            }

            return new FixedAssetBulkResultDto { Affected = affected, Skipped = skipped, Messages = messages };
        }

        /// <summary>复制资产：以同一卡片要素新建一张卡片，编号不填时自动追加序号。</summary>
        public async Task<FixedAssetDto> CopyAssetAsync(Guid accountSetId, Guid id, CopyFixedAssetRequest request, CancellationToken cancellationToken = default)
        {
            var source = await _assetRepository.GetAssetByIdAsync(accountSetId, id, cancellationToken)
                         ?? throw new FixedAssetException("要复制的资产不存在。");

            var code = string.IsNullOrWhiteSpace(request.Code) ? null : request.Code.Trim();
            if (code is null)
            {
                for (var i = 1; i < 1000; i++)
                {
                    var candidate = $"{source.Code}-{i}";
                    if (!await _assetRepository.AssetCodeExistsAsync(accountSetId, candidate, cancellationToken: cancellationToken))
                    {
                        code = candidate;
                        break;
                    }
                }
            }

            if (code is null)
            {
                throw new FixedAssetException("自动生成资产编号失败，请手工填写新编号。");
            }

            if (await _assetRepository.AssetCodeExistsAsync(accountSetId, code, cancellationToken: cancellationToken))
            {
                throw new FixedAssetException($"资产编号「{code}」已存在。");
            }

            var name = string.IsNullOrWhiteSpace(request.Name) ? source.Name : request.Name.Trim();
            var copy = FixedAsset.Create(
                accountSetId,
                code,
                source.CategoryId,
                name,
                source.Model,
                source.Dept,
                source.StartDate,
                source.OriginValue);

            var category = await _assetRepository.GetCategoryByIdAsync(accountSetId, source.CategoryId, cancellationToken);
            if (source.AccumulatedDepreciation > 0m && category is not null)
            {
                copy.AdjustAccumulatedDepreciation(source.AccumulatedDepreciation, copy.DepreciableBase(category.ResidualRate));
            }

            await _assetRepository.AddAssetAsync(copy, cancellationToken);
            // 复制卡片时一并承接折旧费用分摊行（使用部门 / 比例 / 费用科目）。
            var sourceAllocations = await _assetRepository.GetExpenseAllocationsAsync(accountSetId, id, cancellationToken);
            if (sourceAllocations.Count > 0)
            {
                await _assetRepository.AddExpenseAllocationsAsync(
                    sourceAllocations.Select(row => new FixedAssetExpenseAllocation(
                        Guid.NewGuid(), accountSetId, copy.Id, row.LineNo, row.DeptAssistItemId, row.Percent, row.ExpenseAccountId)),
                    cancellationToken);
            }

            await _assetRepository.SaveChangesAsync(cancellationToken);
            return (await GetAssetsAsync(accountSetId, cancellationToken)).First(a => a.Id == copy.Id);
        }

        /// <summary>清理资产：记录清理变更并终止计提；已结账期间拒绝。不存在时返回 null。</summary>
        public async Task<FixedAssetDto?> ClearAssetAsync(Guid accountSetId, Guid id, DateOnly clearedDate, CancellationToken cancellationToken = default)
        {
            await EnsurePeriodOpenAsync(accountSetId, PeriodOf(clearedDate), "清理资产", cancellationToken);
            var asset = await _assetRepository.GetAssetForUpdateAsync(accountSetId, id, cancellationToken);
            if (asset is null)
            {
                return null;
            }

            try
            {
                asset.Clear(clearedDate);
            }
            catch (ArgumentException ex)
            {
                throw new FixedAssetException(ex.Message);
            }

            var period = clearedDate.Year * 100 + clearedDate.Month;
            await _assetRepository.AddChangeAsync(new FixedAssetChange(
                Guid.NewGuid(),
                accountSetId,
                asset.Id,
                FixedAssetChangeKind.Clearing,
                "使用中",
                "已清理",
                period,
                0m));
            await _assetRepository.SaveChangesAsync(cancellationToken);
            return (await GetAssetsAsync(accountSetId, cancellationToken)).First(a => a.Id == asset.Id);
        }

        // —— 变更记录 ——

        /// <summary>
        /// 获取变更记录（可按资产 / 期间过滤），附关联凭证字号；凭证被删除时自愈清空关联。
        /// 变更记录只展示新增 / 调整 / 清理，每月计提放在折旧摊销明细表，不重复列出。
        /// </summary>
        public async Task<IReadOnlyList<FixedAssetChangeDto>> GetChangesAsync(
            Guid accountSetId,
            Guid? assetId = null,
            int? startPeriod = null,
            int? endPeriod = null,
            CancellationToken cancellationToken = default)
        {
            var changes = await _assetRepository.GetChangesAsync(accountSetId, assetId, cancellationToken);
            var assets = (await _assetRepository.GetAssetsAsync(accountSetId, cancellationToken))
                .ToDictionary(a => a.Id, a => a);
            var vouchersById = await LoadVouchersByIdAsync(accountSetId, cancellationToken);
            await ClearStaleVouchersAsync(changes, vouchersById, cancellationToken);

            // 同一期间内按资产编号升序，批量回填的同一时间戳不再出现随机顺序。
            return changes
                .Where(c => c.Kind != FixedAssetChangeKind.Depreciation)
                .Where(c => startPeriod is not { } start || c.Period >= start)
                .Where(c => endPeriod is not { } end || c.Period <= end)
                .OrderByDescending(c => c.Period)
                .ThenBy(c => assets.GetValueOrDefault(c.AssetId)?.Code ?? string.Empty)
                .ThenByDescending(c => c.CreatedAt)
                .Select(c =>
                {
                    var asset = assets.GetValueOrDefault(c.AssetId);
                    return new FixedAssetChangeDto
                    {
                        Id = c.Id,
                        AssetId = c.AssetId,
                        AssetCode = asset?.Code ?? string.Empty,
                        AssetName = asset?.Name ?? string.Empty,
                        KindText = FixedAssetChangeDto.KindTextOf(c.Kind),
                        Before = c.Before,
                        After = c.After,
                        Period = FormatPeriod(c.Period),
                        Amount = c.Amount,
                        VoucherId = c.VoucherId,
                        VoucherText = VoucherTextOf(c.VoucherId, vouchersById),
                    };
                })
                .ToList();
        }

        // —— 期间计提 ——

        /// <summary>按期间批量计提折旧：对使用中的资产按卡片生效折旧方法逐张计算并计提，逐条留痕；
        /// 工作量法资产须先录入本期工作量（否则跳过并提示）；已结账期间整批拒绝；
        /// 计提与留痕同一事务，任一失败整体回滚。未到起提期间（默认起用次月，录入当期选择折旧的为起用当月）/ 已提足的资产跳过并给出原因。</summary>
        public async Task<DepreciatePeriodResultDto> DepreciatePeriodAsync(Guid accountSetId, int period, CancellationToken cancellationToken = default)
        {
            ValidatePeriod(period, "计提期间");
            await EnsurePeriodOpenAsync(accountSetId, period, "计提折旧", cancellationToken);

            // 计提要回写累计折旧与最后计提期间，必须用跟踪查询（AsNoTracking 改完不落库）。
            var assets = await _assetRepository.GetAssetsForUpdateAsync(accountSetId, cancellationToken);
            var categories = (await _assetRepository.GetCategoriesAsync(accountSetId, cancellationToken))
                .ToDictionary(c => c.Id, c => c);
            var changes = await _assetRepository.GetChangesAsync(accountSetId, cancellationToken: cancellationToken);
            var depreciationChanges = changes
                .Where(c => c.Kind == FixedAssetChangeKind.Depreciation)
                .ToList();
            var workloadInputs = changes
                .Where(c => c.Kind == FixedAssetChangeKind.WorkloadAdjust && c.Period == period)
                .ToDictionary(c => c.AssetId, c => c.Amount);
            var skipped = new List<string>();
            var count = 0;
            await _assetRepository.ExecuteInTransactionAsync(async () =>
            {
                foreach (var asset in assets.Where(a => a.Status == FixedAssetStatus.InUse))
                {
                    var category = categories.GetValueOrDefault(asset.CategoryId);
                    if (category is null)
                    {
                        skipped.Add($"{asset.Code} {asset.Name}：所属类别缺失，跳过");
                        continue;
                    }

                    var profile = asset.ProfileFor(category);
                    var assetDepChanges = depreciationChanges
                        .Where(c => c.AssetId == asset.Id && c.Period < period)
                        .ToList();
                    decimal expected;
                    try
                    {
                        // 年界类方法（双倍余额递减 / 年数总和）按已计提期间数定位服务年度。
                        expected = asset.ComputePeriodDepreciation(
                            profile,
                            asset.DepreciableBase(profile.ResidualRate),
                            assetDepChanges.Count,
                            workloadInputs.GetValueOrDefault(asset.Id, 0m));
                    }
                    catch (InvalidOperationException ex)
                    {
                        skipped.Add($"{asset.Code} {asset.Name}：{ex.Message}");
                        continue;
                    }
                    catch (ArgumentException ex)
                    {
                        skipped.Add($"{asset.Code} {asset.Name}：{ex.Message}");
                        continue;
                    }

                    var periodEnd = new DateOnly(period / 100, period % 100, DateTime.DaysInMonth(period / 100, period % 100));
                    try
                    {
                        var periodWorkload = profile.Method == DepreciationMethod.Workload
                            ? workloadInputs.GetValueOrDefault(asset.Id, 0m)
                            : 0m;
                        var amount = asset.Depreciate(period, expected, asset.DepreciableBase(profile.ResidualRate), periodEnd, periodWorkload);
                        await _assetRepository.AddChangeAsync(new FixedAssetChange(
                            Guid.NewGuid(),
                            accountSetId,
                            asset.Id,
                            FixedAssetChangeKind.Depreciation,
                            (asset.AccumulatedDepreciation - amount).ToString("0.00"),
                            asset.AccumulatedDepreciation.ToString("0.00"),
                            period,
                            amount));
                        count++;
                    }
                    catch (InvalidOperationException ex)
                    {
                        skipped.Add($"{asset.Code} {asset.Name}：{ex.Message}");
                    }
                }

                await _assetRepository.SaveChangesAsync(cancellationToken);
            }, cancellationToken);

            return new DepreciatePeriodResultDto { Period = period, DepreciatedCount = count, Skipped = skipped };
        }

        /// <summary>折旧摊销明细表：指定期间全部资产的折旧取数（累计折旧按该期间回算）。
        /// 当期间尚未计提折旧时明细为空，不展示零额行。</summary>
        public async Task<IReadOnlyList<DepreciationLedgerRowDto>> GetDepreciationLedgerAsync(Guid accountSetId, int period, CancellationToken cancellationToken = default)
        {
            ValidatePeriod(period, "查询期间");
            var assets = await _assetRepository.GetAssetsAsync(accountSetId, cancellationToken);
            var categories = (await _assetRepository.GetCategoriesAsync(accountSetId, cancellationToken))
                .ToDictionary(c => c.Id, c => c);
            var changes = await _assetRepository.GetChangesAsync(accountSetId, cancellationToken: cancellationToken);
            var yearPrefix = (period / 100).ToString("D4");
            if (!changes.Any(c => c.Kind == FixedAssetChangeKind.Depreciation && c.Period == period))
            {
                return [];
            }

            return assets
                .Where(a => PeriodOf(a.StartDate) <= period)
                .OrderBy(a => a.Code)
                .Select(a =>
                {
                    var category = categories.GetValueOrDefault(a.CategoryId);
                    var assetChanges = changes
                        .Where(c => c.AssetId == a.Id && c.Kind == FixedAssetChangeKind.Depreciation)
                        .ToList();
                    var periodDep = assetChanges
                        .Where(c => c.Period == period)
                        .Sum(c => c.Amount);
                    var yearAccumulated = assetChanges
                        .Where(c => (c.Period / 100).ToString("D4") == yearPrefix && c.Period <= period)
                        .Sum(c => c.Amount);
                    var totalAccumulated = a.AccumulatedDepreciation - assetChanges
                        .Where(c => c.Period > period)
                        .Sum(c => c.Amount);
                    return new DepreciationLedgerRowDto
                    {
                        AssetId = a.Id,
                        AssetCode = a.Code,
                        CategoryName = category?.Name ?? string.Empty,
                        AttrText = FixedAssetCategoryDto.AttrTextOf(category?.Attr ?? FixedAssetAttr.Fixed),
                        AssetName = a.Name,
                        Model = a.Model,
                        Dept = a.Dept,
                        OriginValue = a.OriginValue,
                        PeriodDepreciation = periodDep,
                        YearAccumulated = yearAccumulated,
                        TotalAccumulated = totalAccumulated,
                    };
                })
                .ToList();
        }

        /// <summary>资产汇总表：按部门或类别分组，原值 / 累计折旧 / 净值四列口径。
        /// 期末数按截止期间回算（不取卡片当前值），期初数取起始期间前一期；本期减少为期间内清理。</summary>
        public async Task<IReadOnlyList<FixedAssetSummaryRowDto>> GetSummaryAsync(Guid accountSetId, int startPeriod, int endPeriod, bool byCategory, CancellationToken cancellationToken = default)
        {
            ValidatePeriod(startPeriod, "起始期间");
            ValidatePeriod(endPeriod, "截止期间");
            var assets = await _assetRepository.GetAssetsAsync(accountSetId, cancellationToken);
            var categories = (await _assetRepository.GetCategoriesAsync(accountSetId, cancellationToken))
                .ToDictionary(c => c.Id, c => c);
            var changes = await _assetRepository.GetChangesAsync(accountSetId, cancellationToken: cancellationToken);
            var depreciationChanges = changes
                .Where(c => c.Kind == FixedAssetChangeKind.Depreciation)
                .ToList();
            var originAdjustments = changes
                .Where(c => c.Kind == FixedAssetChangeKind.OriginValueAdjust)
                .ToList();

            decimal OriginAsOf(FixedAsset asset, int period)
                => asset.OriginValue - originAdjustments
                    .Where(c => c.AssetId == asset.Id && c.Period > period)
                    .Sum(c => c.Amount);

            decimal AccumulatedAsOf(FixedAsset asset, int period)
                => asset.AccumulatedDepreciation - depreciationChanges
                    .Where(c => c.AssetId == asset.Id && c.Period > period)
                    .Sum(c => c.Amount);

            var groups = byCategory
                ? assets.GroupBy(a => categories.GetValueOrDefault(a.CategoryId)?.Name ?? string.Empty)
                : assets.GroupBy(a => a.Dept ?? "未分配");

            return groups
                .OrderBy(g => g.Key)
                .Select(g =>
                {
                    decimal originOpening = 0, originIncrease = 0, originDecrease = 0;
                    decimal depOpening = 0, depIncrease = 0, depDecrease = 0;
                    foreach (var asset in g)
                    {
                        var startPeriodOfAsset = PeriodOf(asset.StartDate);
                        var clearedPeriod = asset.ClearedDate is { } cleared ? PeriodOf(cleared) : (int?)null;
                        if (startPeriodOfAsset < startPeriod
                            && (clearedPeriod is null || clearedPeriod >= startPeriod))
                        {
                            originOpening += OriginAsOf(asset, startPeriod - 1);
                            depOpening += AccumulatedAsOf(asset, startPeriod - 1);
                        }
                        else if (startPeriodOfAsset >= startPeriod && startPeriodOfAsset <= endPeriod)
                        {
                            originIncrease += OriginAsOf(asset, startPeriodOfAsset);
                        }

                        if (clearedPeriod is { } cp && cp >= startPeriod && cp <= endPeriod)
                        {
                            originDecrease += OriginAsOf(asset, cp - 1);
                            depDecrease += AccumulatedAsOf(asset, cp - 1);
                        }

                        depIncrease += depreciationChanges
                            .Where(c => c.AssetId == asset.Id && c.Period >= startPeriod && c.Period <= endPeriod)
                            .Sum(c => c.Amount);
                    }

                    return new FixedAssetSummaryRowDto
                    {
                        GroupName = g.Key,
                        OriginOpening = originOpening,
                        OriginIncrease = originIncrease,
                        OriginDecrease = originDecrease,
                        OriginClosing = originOpening + originIncrease - originDecrease,
                        DepOpening = depOpening,
                        DepIncrease = depIncrease,
                        DepDecrease = depDecrease,
                        DepClosing = depOpening + depIncrease - depDecrease,
                    };
                })
                .ToList();
        }

        /// <summary>
        /// 资产核对总账：与同构，按资产属性分五组（固定资产 / 累计折旧 / 无形资产 / 累计摊销 / 长期待摊费用），
        /// 每组三行（会计科目 / 资产卡片 / 差异），列口径为期初、本期借方、本期贷方、余额。
        /// 会计科目侧取科目期初 + 期间内已过账凭证发生额；资产卡片侧按截止期间回算原值与累计折旧，
        /// 期间内新增 / 清理 / 计提计入借贷方。长期待摊费用按净值单行比对。
        /// </summary>
        public async Task<IReadOnlyList<FixedAssetCheckRowDto>> GetCheckAsync(
            Guid accountSetId,
            int? startPeriod = null,
            int? endPeriod = null,
            CancellationToken cancellationToken = default)
        {
            var accountSet = await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken)
                             ?? throw new FixedAssetException("指定的账套不存在。");
            var assets = await _assetRepository.GetAssetsAsync(accountSetId, cancellationToken);
            var categories = await _assetRepository.GetCategoriesAsync(accountSetId, cancellationToken);
            var changes = await _assetRepository.GetChangesAsync(accountSetId, cancellationToken: cancellationToken);
            var accountsById = await LoadAccountsByIdAsync(accountSetId, cancellationToken);
            var setting = await _assetRepository.GetVoucherSettingAsync(accountSetId, cancellationToken);
            var resolved = ResolveVoucherAccounts(setting, accountsById);
            var categoryById = categories.ToDictionary(c => c.Id, c => c);

            var fallback = new[] { accountSet.StartYear * 100 + accountSet.StartMonth }
                .Concat(assets.Select(a => PeriodOf(a.StartDate)))
                .Concat(changes.Select(c => c.Period))
                .DefaultIfEmpty(accountSet.StartYear * 100 + accountSet.StartMonth)
                .Max();
            var start = startPeriod ?? fallback;
            var end = endPeriod ?? start;
            if (end < start)
            {
                (start, end) = (end, start);
            }

            var postedVouchers = (await _voucherRepository.GetAllAsync(accountSetId, cancellationToken))
                .Where(v => v.Status == VoucherStatus.Posted && v.DeletedAt is null)
                .ToList();

            (decimal Opening, decimal Debit, decimal Credit, decimal Balance) SubjectMovement(Guid accountId, bool isCreditDirection)
            {
                var account = accountsById.GetValueOrDefault(accountId);
                var opening = account?.OpeningBalance ?? 0m;
                decimal Signed(decimal debit, decimal credit) => isCreditDirection ? credit - debit : debit - credit;
                decimal debitInRange = 0m, creditInRange = 0m;
                foreach (var voucher in postedVouchers)
                {
                    var period = PeriodOf(voucher.Date);
                    foreach (var entry in voucher.Entries.Where(e => e.AccountId == accountId))
                    {
                        if (period < start)
                        {
                            opening += Signed(entry.Debit, entry.Credit);
                        }
                        else if (period <= end)
                        {
                            debitInRange += entry.Debit;
                            creditInRange += entry.Credit;
                        }
                    }
                }

                return (opening, debitInRange, creditInRange, opening + Signed(debitInRange, creditInRange));
            }

            static FixedAssetAttr AttrOf(FixedAsset asset, IReadOnlyDictionary<Guid, FixedAssetCategory> map)
                => map.GetValueOrDefault(asset.CategoryId)?.Attr ?? FixedAssetAttr.Fixed;

            decimal OriginAt(FixedAsset asset, int period)
                => asset.OriginValue - changes
                    .Where(c => c.AssetId == asset.Id && c.Kind == FixedAssetChangeKind.OriginValueAdjust && c.Period > period)
                    .Sum(c => c.Amount);

            decimal AccumulatedAt(FixedAsset asset, int period)
                => asset.AccumulatedDepreciation - changes
                    .Where(c => c.AssetId == asset.Id && c.Kind == FixedAssetChangeKind.Depreciation && c.Period > period)
                    .Sum(c => c.Amount);

            bool ClearedBy(FixedAsset asset, int period)
                => asset.ClearedDate is { } cleared && PeriodOf(cleared) <= period;

            int ClearedPeriod(FixedAsset asset)
                => asset.ClearedDate is { } cleared ? PeriodOf(cleared) : 0;

            static int PrevPeriod(int period)
                => period % 100 == 1 ? (period / 100 - 1) * 100 + 12 : period - 1;

            // 卡片侧原值四列：期初 = 期间前已存在且未清理卡片；本期借方 = 期末 − 期初 + 贷方；
            // 贷方 = 期间内清理卡片原值 + 原值下调净额。
            (decimal Opening, decimal Debit, decimal Credit, decimal Balance) OriginMovement(FixedAssetAttr attr, int period)
            {
                var group = assets.Where(a => AttrOf(a, categoryById) == attr).ToList();
                var opening = group
                    .Where(a => PeriodOf(a.StartDate) < start && !ClearedBy(a, PrevPeriod(start)))
                    .Sum(a => OriginAt(a, PrevPeriod(start)));
                var closing = group
                    .Where(a => PeriodOf(a.StartDate) <= end && !ClearedBy(a, end))
                    .Sum(a => OriginAt(a, end));
                var credit = group
                    .Where(a => ClearedPeriod(a) is var cp && cp >= start && cp <= end)
                    .Sum(a => OriginAt(a, PrevPeriod(ClearedPeriod(a))));
                credit += group
                    .SelectMany(a => changes.Where(c => c.AssetId == a.Id && c.Kind == FixedAssetChangeKind.OriginValueAdjust
                                                        && c.Period >= start && c.Period <= end && c.Amount < 0))
                    .Sum(c => -c.Amount);
                return (opening, closing - opening + credit, credit, closing);
            }

            // 卡片侧累计折旧四列：贷方 = 期间内计提 + 清理转出 + 上调；借方 = 期初 + 贷方 − 期末。
            (decimal Opening, decimal Debit, decimal Credit, decimal Balance) AccumulatedMovement(FixedAssetAttr attr, int period)
            {
                var group = assets.Where(a => AttrOf(a, categoryById) == attr).ToList();
                var opening = group
                    .Where(a => PeriodOf(a.StartDate) < start && !ClearedBy(a, PrevPeriod(start)))
                    .Sum(a => AccumulatedAt(a, PrevPeriod(start)));
                var closing = group
                    .Where(a => PeriodOf(a.StartDate) <= end && !ClearedBy(a, end))
                    .Sum(a => AccumulatedAt(a, end));
                var credit = changes
                    .Where(c => c.Kind == FixedAssetChangeKind.Depreciation && c.Period >= start && c.Period <= end)
                    .Where(c => group.Any(a => a.Id == c.AssetId))
                    .Sum(c => c.Amount);
                credit += group
                    .SelectMany(a => changes.Where(c => c.AssetId == a.Id && c.Kind == FixedAssetChangeKind.AccumulatedDepreciationAdjust
                                                        && c.Period >= start && c.Period <= end && c.Amount > 0))
                    .Sum(c => c.Amount);
                credit += group
                    .Where(a => ClearedPeriod(a) is var cp && cp >= start && cp <= end)
                    .Sum(a => AccumulatedAt(a, PrevPeriod(ClearedPeriod(a))));
                return (opening, opening + credit - closing, credit, closing);
            }

            var result = new List<FixedAssetCheckRowDto>();
            void AddRows(string groupName, string subjectName, Guid[] subjectIds, bool subjectCreditDirection,
                string cardName, (decimal Opening, decimal Debit, decimal Credit, decimal Balance) card)
            {
                result.Add(new FixedAssetCheckRowDto { Item = "▼ " + groupName, Name = string.Empty });
                var subject = (Opening: 0m, Debit: 0m, Credit: 0m, Balance: 0m);
                foreach (var id in subjectIds.Distinct())
                {
                    var movement = SubjectMovement(id, subjectCreditDirection);
                    subject = (subject.Opening + movement.Opening, subject.Debit + movement.Debit,
                        subject.Credit + movement.Credit, subject.Balance + movement.Balance);
                }

                var subjectText = subjectIds
                    .Select(id => accountsById.GetValueOrDefault(id))
                    .FirstOrDefault(a => a is not null) is { } firstAccount
                    ? firstAccount.Name
                    : subjectName;
                result.Add(new FixedAssetCheckRowDto
                {
                    Item = "会计科目",
                    Name = subjectText,
                    Opening = subject.Opening,
                    Debit = subject.Debit,
                    Credit = subject.Credit,
                    Balance = subject.Balance,
                });
                result.Add(new FixedAssetCheckRowDto
                {
                    Item = "资产卡片",
                    Name = cardName,
                    Opening = card.Opening,
                    Debit = card.Debit,
                    Credit = card.Credit,
                    Balance = card.Balance,
                });
                result.Add(new FixedAssetCheckRowDto
                {
                    Item = "差异",
                    Name = string.Empty,
                    Opening = subject.Opening - card.Opening,
                    Debit = subject.Debit - card.Debit,
                    Credit = subject.Credit - card.Credit,
                    Balance = subject.Balance - card.Balance,
                    IsDiff = true,
                });
            }

            var fixedSubjectIds = categories.Where(c => c.Attr == FixedAssetAttr.Fixed).Select(c => c.SubjectAccountId).ToArray();
            var intangibleSubjectIds = categories.Where(c => c.Attr == FixedAssetAttr.Intangible).Select(c => c.SubjectAccountId).ToArray();
            var longTermSubjectIds = categories.Where(c => c.Attr == FixedAssetAttr.LongTermExpense).Select(c => c.SubjectAccountId).ToArray();

            AddRows("固定资产", "固定资产", fixedSubjectIds, false, "固定资产原值", OriginMovement(FixedAssetAttr.Fixed, end));
            AddRows("累计折旧", "累计折旧", resolved.Depreciation is { } dep ? [dep.Id] : [], true, "固定资产累计折旧", AccumulatedMovement(FixedAssetAttr.Fixed, end));
            AddRows("无形资产", "无形资产", intangibleSubjectIds, false, "无形资产原值", OriginMovement(FixedAssetAttr.Intangible, end));
            AddRows("无形资产累计摊销", "累计摊销", resolved.Amortization is { } amort ? [amort.Id] : [], true, "无形资产累计摊销", AccumulatedMovement(FixedAssetAttr.Intangible, end));

            var longTermOrigin = OriginMovement(FixedAssetAttr.LongTermExpense, end);
            var longTermAccum = AccumulatedMovement(FixedAssetAttr.LongTermExpense, end);
            AddRows("长期待摊费用", "长期待摊费用", longTermSubjectIds, false, "长期待摊费用净值",
                (longTermOrigin.Opening - longTermAccum.Opening,
                 longTermOrigin.Debit + longTermAccum.Debit,
                 longTermOrigin.Credit + longTermAccum.Credit,
                 longTermOrigin.Balance - longTermAccum.Balance));

            return result;
        }

        // —— 凭证科目设置 ——

        /// <summary>读取资产凭证科目映射；未配置项回落到自动推断并标出是否解析到。</summary>
        public async Task<FixedAssetVoucherSettingDto> GetVoucherSettingAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            await EnsureAccountSetExistsAsync(accountSetId, cancellationToken);
            var accountsById = await LoadAccountsByIdAsync(accountSetId, cancellationToken);
            var setting = await _assetRepository.GetVoucherSettingAsync(accountSetId, cancellationToken);
            var resolved = ResolveVoucherAccounts(setting, accountsById);

            return new FixedAssetVoucherSettingDto
            {
                DepreciationExpenseAccountId = setting?.DepreciationExpenseAccountId,
                DepreciationAccountId = setting?.DepreciationAccountId,
                AmortizationExpenseAccountId = setting?.AmortizationExpenseAccountId,
                AmortizationAccountId = setting?.AmortizationAccountId,
                DisposalAccountId = setting?.DisposalAccountId,
                DepreciationAssistDimension = setting?.DepreciationAssistDimension ?? 0,
                DepreciationExpenseAccountText = Text(accountsById, resolved.DepreciationExpense?.Id),
                DepreciationAccountText = Text(accountsById, resolved.Depreciation?.Id),
                AmortizationExpenseAccountText = Text(accountsById, resolved.AmortizationExpense?.Id),
                AmortizationAccountText = Text(accountsById, resolved.Amortization?.Id),
                DisposalAccountText = Text(accountsById, resolved.Disposal?.Id),
                DepreciationResolved = resolved.Depreciation is not null && resolved.DepreciationExpense is not null,
                AmortizationResolved = resolved.Amortization is not null && resolved.AmortizationExpense is not null,
                DisposalResolved = resolved.Disposal is not null,
            };
        }

        /// <summary>保存资产凭证科目映射；留空的项回落到自动推断。</summary>
        public async Task<FixedAssetVoucherSettingDto> SaveVoucherSettingAsync(
            Guid accountSetId,
            SaveFixedAssetVoucherSettingRequest request,
            CancellationToken cancellationToken = default)
        {
            await EnsureAccountSetExistsAsync(accountSetId, cancellationToken);
            var accountsById = await LoadAccountsByIdAsync(accountSetId, cancellationToken);
            ValidateAccount(accountsById, request.DepreciationExpenseAccountId, "折旧费用科目");
            ValidateAccount(accountsById, request.DepreciationAccountId, "累计折旧科目");
            ValidateAccount(accountsById, request.AmortizationExpenseAccountId, "摊销费用科目");
            ValidateAccount(accountsById, request.AmortizationAccountId, "累计摊销科目");
            ValidateAccount(accountsById, request.DisposalAccountId, "固定资产清理科目");
            if (request.DepreciationExpenseAccountId is { } de && de != Guid.Empty
                && request.DepreciationAccountId is { } da && da == de)
            {
                throw new FixedAssetException("折旧费用科目与累计折旧科目不能相同。");
            }

            if (request.AmortizationExpenseAccountId is { } ae && ae != Guid.Empty
                && request.AmortizationAccountId is { } aa && aa == ae)
            {
                throw new FixedAssetException("摊销费用科目与累计摊销科目不能相同。");
            }

            var setting = await _assetRepository.GetVoucherSettingAsync(accountSetId, cancellationToken);
            if (setting is null)
            {
                setting = FixedAssetVoucherSetting.Create(accountSetId);
                await _assetRepository.AddVoucherSettingAsync(setting, cancellationToken);
            }

            setting.Update(
                request.DepreciationExpenseAccountId,
                request.DepreciationAccountId,
                request.AmortizationExpenseAccountId,
                request.AmortizationAccountId,
                request.DisposalAccountId,
                request.DepreciationAssistDimension);
            await _assetRepository.SaveChangesAsync(cancellationToken);
            return await GetVoucherSettingAsync(accountSetId, cancellationToken);
        }

        // —— 折旧凭证 ——

        /// <summary>查询某期间折旧凭证状态（供「计提折旧」页回显）；
        /// 关联凭证已被删除时先自愈清空，再按真实状态回显，避免界面停留在「已生成」的假状态。</summary>
        public async Task<DepreciationVoucherInfoDto> GetDepreciationVoucherInfoAsync(Guid accountSetId, int period, CancellationToken cancellationToken = default)
        {
            ValidatePeriod(period, "查询期间");
            var depChanges = await _assetRepository.GetChangesForUpdateAsync(accountSetId, period, cancellationToken: cancellationToken);
            var tracked = depChanges.Where(c => c.Kind == FixedAssetChangeKind.Depreciation).ToList();
            var voucherIds = tracked.Select(c => c.VoucherId).Where(id => id is not null).Select(id => id!.Value).Distinct().ToList();
            var vouchersById = voucherIds.Count == 0
                ? new Dictionary<Guid, Voucher>()
                : await LoadVouchersByIdAsync(accountSetId, cancellationToken);
            await ClearStaleVouchersAsync(tracked, vouchersById, cancellationToken);

            var voucherId = tracked.Select(c => c.VoucherId).FirstOrDefault(id => id is not null);
            return new DepreciationVoucherInfoDto
            {
                Period = period,
                ChangeCount = tracked.Count,
                TotalAmount = tracked.Sum(c => c.Amount),
                Generated = voucherId is not null,
                VoucherId = voucherId,
                VoucherText = VoucherTextOf(voucherId, vouchersById),
            };
        }

        /// <summary>
        /// 生成某期间的折旧 / 摊销凭证：把当期尚无关联凭证的计提记录按资产属性归集，
        /// 固定资产走「借 折旧费用 / 贷 累计折旧」，无形资产走「借 摊销费用 / 贷 累计摊销」，
        /// 长期待摊费用直接冲减其资产科目；同一科目合并成一行，最终生成一张凭证。
        /// 设置了部门 / 项目归集维度时，固定资产折旧按「使用部门 / 项目（按生效期间回溯）×费用科目」拆行，
        /// 费用科目支持对应辅助核算维度时在借方分录挂辅助档案，与部门 / 项目利润表口径一致。
        /// 建凭证与回填计提记录关联同事务提交；并发重复生成时后提交者整体回滚（变更记录的
        /// VoucherId 为并发标记，0 行命中即抛并发异常）。
        /// </summary>
        public async Task<DepreciationVoucherInfoDto> GenerateDepreciationVoucherAsync(
            Guid accountSetId,
            GenerateDepreciationVoucherRequest request,
            CancellationToken cancellationToken = default)
        {
            var period = request.Period;
            ValidatePeriod(period, "计提期间");
            await EnsurePeriodOpenAsync(accountSetId, period, "生成折旧凭证", cancellationToken);
            var accountsById = await LoadAccountsByIdAsync(accountSetId, cancellationToken);
            var setting = await _assetRepository.GetVoucherSettingAsync(accountSetId, cancellationToken);
            var resolved = ResolveVoucherAccounts(setting, accountsById);
            var dimension = setting?.DepreciationAssistDimension ?? 0;

            var periodChanges = await _assetRepository.GetChangesForUpdateAsync(accountSetId, period, cancellationToken: cancellationToken);
            var depChanges = periodChanges.Where(c => c.Kind == FixedAssetChangeKind.Depreciation).ToList();
            if (depChanges.Count == 0)
            {
                throw new FixedAssetException($"{FormatPeriod(period)} 还没有计提折旧记录，请先点击「计提折旧」。");
            }

            var pending = depChanges.Where(c => c.VoucherId is null).ToList();
            if (pending.Count == 0)
            {
                throw new FixedAssetException($"{FormatPeriod(period)} 的折旧凭证已生成，无需重复生成。");
            }

            var assets = (await _assetRepository.GetAssetsAsync(accountSetId, cancellationToken)).ToDictionary(a => a.Id, a => a);
            var categories = (await _assetRepository.GetCategoriesAsync(accountSetId, cancellationToken)).ToDictionary(c => c.Id, c => c);
            var expenseAllocations = (await _assetRepository.GetExpenseAllocationsAsync(accountSetId, cancellationToken: cancellationToken))
                .GroupBy(x => x.AssetId)
                .ToDictionary(g => g.Key, g => g.OrderBy(x => x.LineNo).ToList());
            var debits = new Dictionary<(Guid AccountId, Guid? AssistItemId), (decimal Amount, string Summary, AssistType? AssistType)>();
            var credits = new Dictionary<Guid, decimal>();
            IReadOnlyList<FixedAssetChange> allChanges = dimension is 4 or 5
                ? await _assetRepository.GetChangesAsync(accountSetId, cancellationToken: cancellationToken)
                : [];
            // 归集维度与按部门分摊用到的辅助档案（末级启用），一次取回复用。
            IReadOnlyList<(Guid Id, string Name)> deptAssistItems = dimension == 4 || expenseAllocations.Count > 0
                ? await _assetRepository.GetAssistItemsAsync(accountSetId, (int)AssistType.Department, cancellationToken)
                : [];
            IReadOnlyList<(Guid Id, string Name)> projectAssistItems = dimension == 5
                ? await _assetRepository.GetAssistItemsAsync(accountSetId, (int)AssistType.Project, cancellationToken)
                : [];

            foreach (var change in pending)
            {
                if (change.Amount <= 0m)
                {
                    continue;
                }

                var asset = assets.GetValueOrDefault(change.AssetId)
                            ?? throw new FixedAssetException("计提记录对应的资产已删除，请先删除该变更记录后再生成凭证。");
                var category = categories.GetValueOrDefault(asset.CategoryId)
                               ?? throw new FixedAssetException($"资产「{asset.Code}」所属类别已删除，无法生成凭证。");

                var (debitId, creditId) = ResolveDepreciationPair(category, resolved, accountsById);
                if (expenseAllocations.TryGetValue(asset.Id, out var assetAllocations) && assetAllocations.Count > 0)
                {
                    // 按使用部门分摊：计提额按分摊比例拆分到各费用科目；费用科目启用部门辅助核算时挂对应部门档案。
                    var shares = FaDepreciationCalculator.Allocate(change.Amount, assetAllocations.Select(row => row.Percent).ToList());
                    for (var i = 0; i < assetAllocations.Count; i++)
                    {
                        var row = assetAllocations[i];
                        if (!accountsById.TryGetValue(row.ExpenseAccountId, out var rowAccount))
                        {
                            throw new FixedAssetException($"资产「{asset.Code}」的折旧费用分摊科目已删除，请修改卡片后再生成凭证。");
                        }

                        var deptId = row.DeptAssistItemId is { } candidateId && candidateId != Guid.Empty
                            && rowAccount.AssistTypes.Any(s => s.Type == AssistType.Department)
                            && deptAssistItems.Any(item => item.Id == candidateId)
                            ? candidateId
                            : (Guid?)null;
                        var deptName = deptId is { } attachedDept ? deptAssistItems.First(item => item.Id == attachedDept).Name : null;
                        var summary = string.IsNullOrEmpty(deptName)
                            ? $"{FormatPeriod(period)} 计提折旧"
                            : $"{FormatPeriod(period)} 计提折旧（{deptName}）";
                        var key = (row.ExpenseAccountId, deptId);
                        var (amount, existingSummary, _) = debits.TryGetValue(key, out var current) ? current : (0m, summary, null);
                        debits[key] = (amount + shares[i], existingSummary, deptId is null ? null : AssistType.Department);
                    }
                }
                else if (dimension is 4 or 5 && category.Attr == FixedAssetAttr.Fixed)
                {
                    var dimAssistType = dimension == 4 ? AssistType.Department : AssistType.Project;
                    var dimAssistItems = dimension == 4 ? deptAssistItems : projectAssistItems;
                    // 按生效期间回溯费用归属：期间内最早一笔「之后的部门调拨」的变动前部门即本期归属；项目无调拨类变动取当前值。
                    var dimItemId = dimension == 4 ? asset.DeptAssistItemId : asset.ProjectAssistItemId;
                    var dimName = dimension == 4 ? DeptAtPeriod(asset, allChanges, period) : null;
                    if (string.IsNullOrEmpty(dimName))
                    {
                        dimName = dimAssistItems.FirstOrDefault(i => i.Id == dimItemId).Name;
                    }

                    var debitAccount = accountsById[debitId];
                    var attachAssist = dimItemId is { } itemId && itemId != Guid.Empty
                        && debitAccount.AssistTypes.Any(s => s.Type == dimAssistType)
                        && dimAssistItems.Any(i => i.Id == itemId);
                    var summary = string.IsNullOrEmpty(dimName)
                        ? $"{FormatPeriod(period)} 计提折旧"
                        : $"{FormatPeriod(period)} 计提折旧（{dimName}）";
                    var key = (debitId, attachAssist ? dimItemId : null);
                    var (amount, existingSummary, existingType) = debits.TryGetValue(key, out var current) ? current : (0m, summary, (AssistType?)null);
                    debits[key] = (amount + change.Amount, existingSummary, attachAssist ? dimAssistType : existingType);
                }
                else
                {
                    var summary = $"{FormatPeriod(period)} 计提折旧";
                    var (amount, existingSummary, existingType) = debits.TryGetValue((debitId, null), out var current) ? current : (0m, summary, (AssistType?)null);
                    debits[(debitId, null)] = (amount + change.Amount, existingSummary, existingType);
                }

                Accumulate(credits, creditId, change.Amount);
            }

            if (debits.Count == 0)
            {
                throw new FixedAssetException($"{FormatPeriod(period)} 的计提金额为零，无需生成凭证。");
            }

            var entries = new List<CreateVoucherEntryRequest>();
            foreach (var (key, value) in debits.Where(d => d.Value.Amount != 0m).OrderBy(d => d.Key.AccountId))
            {
                entries.Add(new CreateVoucherEntryRequest
                {
                    Summary = value.Summary,
                    AccountId = key.AccountId,
                    Debit = value.Amount,
                    Credit = 0m,
                    Assists = key.AssistItemId is { } assistItemId
                        ? [new VoucherEntryAssistRequest
                        {
                            Type = value.AssistType ?? (dimension == 5 ? AssistType.Project : AssistType.Department),
                            ItemId = assistItemId,
                        }]
                        : [],
                });
            }

            entries.AddRange(credits.Where(c => c.Value != 0m)
                .Select(c => new CreateVoucherEntryRequest { Summary = $"{FormatPeriod(period)} 计提折旧", AccountId = c.Key, Debit = 0m, Credit = c.Value }));

            DepreciationVoucherInfoDto result;
            try
            {
                result = await _assetRepository.ExecuteInTransactionAsync(async () =>
                {
                    var voucher = await _voucherService.CreateAsync(
                        accountSetId,
                        string.IsNullOrWhiteSpace(request.Preparer) ? "系统" : request.Preparer,
                        new CreateVoucherRequest
                        {
                            Word = string.IsNullOrWhiteSpace(request.Word) ? "记" : request.Word.Trim(),
                            Number = 0,
                            Date = PeriodEndDate(period),
                            AttachmentCount = 0,
                            Entries = entries,
                        },
                        cancellationToken);

                    foreach (var change in pending)
                    {
                        change.MarkVoucher(voucher.Id);
                    }

                    await _assetRepository.SaveChangesAsync(cancellationToken);
                    return new DepreciationVoucherInfoDto
                    {
                        Period = period,
                        ChangeCount = depChanges.Count,
                        TotalAmount = depChanges.Sum(c => c.Amount),
                        Generated = true,
                        VoucherId = voucher.Id,
                        VoucherText = $"{voucher.Word}-{voucher.Number}",
                    };
                }, cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                throw new FixedAssetException($"{FormatPeriod(period)} 的折旧凭证已由其他操作生成，请刷新后查看。");
            }

            return result;
        }

        /// <summary>回溯资产在指定期间的使用部门：期间之后最早一笔部门调拨的「变动前」即本期归属；
        /// 之后无调拨则取卡片当前部门。</summary>
        private static string? DeptAtPeriod(FixedAsset asset, IReadOnlyList<FixedAssetChange> changes, int period)
        {
            var next = changes
                .Where(c => c.AssetId == asset.Id && c.Kind == FixedAssetChangeKind.DeptTransfer && c.Period > period)
                .OrderBy(c => c.Period).ThenBy(c => c.CreatedAt)
                .FirstOrDefault();
            return next?.Before ?? asset.Dept;
        }

        // —— 变更记录凭证 ——

        /// <summary>变更记录生成凭证的建议分录（界面可改科目与金额后提交）。</summary>
        public async Task<ChangeVoucherPreviewDto> GetChangeVoucherPreviewAsync(Guid accountSetId, Guid changeId, CancellationToken cancellationToken = default)
        {
            var change = await _assetRepository.GetChangeByIdAsync(accountSetId, changeId, cancellationToken)
                         ?? throw new FixedAssetException("变更记录不存在。");
            var asset = await _assetRepository.GetAssetByIdAsync(accountSetId, change.AssetId, cancellationToken)
                        ?? throw new FixedAssetException("变更记录对应的资产已删除。");
            var category = await _assetRepository.GetCategoryByIdAsync(accountSetId, asset.CategoryId, cancellationToken);
            var accountsById = await LoadAccountsByIdAsync(accountSetId, cancellationToken);
            var setting = await _assetRepository.GetVoucherSettingAsync(accountSetId, cancellationToken);
            var resolved = ResolveVoucherAccounts(setting, accountsById);
            var subjectId = category?.SubjectAccountId ?? Guid.Empty;
            var entries = new List<ChangeVoucherEntryDto>();
            string? hint = null;

            switch (change.Kind)
            {
                case FixedAssetChangeKind.OriginValueAdjust:
                {
                    var delta = change.Amount;
                    if (delta >= 0m)
                    {
                        entries.Add(Entry("原值调整", subjectId, accountsById, debit: Math.Abs(delta)));
                        entries.Add(Entry("原值调整", Guid.Empty, accountsById, credit: Math.Abs(delta)));
                        hint = "原值增加：借方为资产科目，请补充贷方对方科目（如银行存款 / 应付账款）。";
                    }
                    else
                    {
                        entries.Add(Entry("原值调整", Guid.Empty, accountsById, debit: Math.Abs(delta)));
                        entries.Add(Entry("原值调整", subjectId, accountsById, credit: Math.Abs(delta)));
                        hint = "原值减少：贷方为资产科目，请补充借方对方科目。";
                    }

                    break;
                }

                case FixedAssetChangeKind.AccumulatedDepreciationAdjust:
                {
                    var delta = change.Amount;
                    var accumulatedId = category?.Attr == FixedAssetAttr.Intangible
                        ? resolved.Amortization?.Id ?? Guid.Empty
                        : resolved.Depreciation?.Id ?? Guid.Empty;
                    if (delta >= 0m)
                    {
                        entries.Add(Entry("累计折旧调整", Guid.Empty, accountsById, debit: Math.Abs(delta)));
                        entries.Add(Entry("累计折旧调整", accumulatedId, accountsById, credit: Math.Abs(delta)));
                    }
                    else
                    {
                        entries.Add(Entry("累计折旧调整", accumulatedId, accountsById, debit: Math.Abs(delta)));
                        entries.Add(Entry("累计折旧调整", Guid.Empty, accountsById, credit: Math.Abs(delta)));
                    }

                    hint = "累计折旧调整：另一方可指定为以前年度损益调整 / 管理费用等科目。";
                    break;
                }

                case FixedAssetChangeKind.Clearing:
                {
                    var accumulated = asset.AccumulatedDepreciation;
                    var net = asset.OriginValue - accumulated;
                    if (accumulated > 0m)
                    {
                        entries.Add(Entry("资产清理", resolved.Depreciation?.Id ?? resolved.Amortization?.Id ?? Guid.Empty, accountsById, debit: accumulated));
                    }

                    if (net > 0m)
                    {
                        entries.Add(Entry("资产清理", resolved.Disposal?.Id ?? Guid.Empty, accountsById, debit: net));
                    }

                    entries.Add(Entry("资产清理", subjectId, accountsById, credit: asset.OriginValue));
                    hint = "资产清理：借累计折旧与固定资产清理、贷资产原值；处置收入与清理损益请另行录入。";
                    break;
                }

                case FixedAssetChangeKind.Add:
                {
                    entries.Add(Entry("资产取得", subjectId, accountsById, debit: change.Amount));
                    entries.Add(Entry("资产取得", Guid.Empty, accountsById, credit: change.Amount));
                    hint = "资产取得：借方为资产科目，贷方请按实际取得方式选择（银行存款 / 应付账款等）；已入账请勿重复生成。";
                    break;
                }

                case FixedAssetChangeKind.DeptTransfer:
                case FixedAssetChangeKind.LocationTransfer:
                case FixedAssetChangeKind.OccupantChange:
                case FixedAssetChangeKind.ServiceLifeChange:
                case FixedAssetChangeKind.MethodChange:
                case FixedAssetChangeKind.Disable:
                case FixedAssetChangeKind.Enable:
                case FixedAssetChangeKind.WorkloadAdjust:
                case FixedAssetChangeKind.CardEdit:
                {
                    hint = "该类变动只调整卡片口径与费用归属，不直接产生账务分录；折旧差异通过各期折旧凭证体现。";
                    break;
                }

                default:
                {
                    entries.Add(Entry($"{FormatPeriod(change.Period)} 计提折旧", subjectId, accountsById, debit: change.Amount));
                    entries.Add(Entry($"{FormatPeriod(change.Period)} 计提折旧", resolved.Depreciation?.Id ?? Guid.Empty, accountsById, credit: change.Amount));
                    hint = "计提折旧：借方为资产科目，请按需改为折旧费用科目。";
                    break;
                }
            }

            return new ChangeVoucherPreviewDto
            {
                ChangeId = change.Id,
                KindText = FixedAssetChangeDto.KindTextOf(change.Kind),
                AssetCode = asset.Code,
                AssetName = asset.Name,
                Date = change.Period > 0 ? PeriodEndDate(change.Period) : DateOnly.FromDateTime(DateTime.UtcNow),
                Entries = entries,
                Hint = hint,
            };
        }

        /// <summary>按用户确认的分录生成变更凭证并回填关联。返回凭证字号（如「记-12」）。</summary>
        public async Task<string> GenerateChangeVoucherAsync(
            Guid accountSetId,
            Guid changeId,
            GenerateChangeVoucherRequest request,
            CancellationToken cancellationToken = default)
        {
            var change = await _assetRepository.GetChangeByIdAsync(accountSetId, changeId, cancellationToken)
                         ?? throw new FixedAssetException("变更记录不存在。");
            if (change.VoucherId is not null)
            {
                throw new FixedAssetException("该变更记录已生成凭证，请勿重复生成。");
            }

            if (change.Kind == FixedAssetChangeKind.Depreciation)
            {
                throw new FixedAssetException("折旧记录请在「计提折旧及生成凭证」页按期生成折旧凭证。");
            }

            if (change.Kind is FixedAssetChangeKind.DeptTransfer
                or FixedAssetChangeKind.LocationTransfer
                or FixedAssetChangeKind.OccupantChange
                or FixedAssetChangeKind.ServiceLifeChange
                or FixedAssetChangeKind.MethodChange
                or FixedAssetChangeKind.Disable
                or FixedAssetChangeKind.Enable
                or FixedAssetChangeKind.WorkloadAdjust
                or FixedAssetChangeKind.CardEdit)
            {
                throw new FixedAssetException("该类变动只调整卡片口径与费用归属，不产生账务凭证。");
            }

            var period = change.Period > 0 ? change.Period : DateTime.UtcNow.Year * 100 + DateTime.UtcNow.Month;
            await EnsurePeriodOpenAsync(accountSetId, period, "生成变更凭证", cancellationToken);

            var accountsById = await LoadAccountsByIdAsync(accountSetId, cancellationToken);
            var entries = new List<CreateVoucherEntryRequest>();
            foreach (var input in request.Entries)
            {
                if (input.Debit == 0m && input.Credit == 0m)
                {
                    continue;
                }

                if (input.AccountId == Guid.Empty || !accountsById.TryGetValue(input.AccountId, out var account))
                {
                    throw new FixedAssetException("请为每一条分录选择会计科目。");
                }

                if (!account.IsLeaf)
                {
                    throw new FixedAssetException($"科目「{account.Code} {account.Name}」不是末级科目，不能用于记账。");
                }

                if (!account.IsEnabled)
                {
                    throw new FixedAssetException($"科目「{account.Code} {account.Name}」已停用，不能用于记账。");
                }

                if (input.Debit != 0m && input.Credit != 0m)
                {
                    throw new FixedAssetException("同一条分录不能同时填写借方与贷方金额。");
                }

                entries.Add(new CreateVoucherEntryRequest
                {
                    Summary = string.IsNullOrWhiteSpace(input.Summary) ? "资产变更" : input.Summary.Trim(),
                    AccountId = input.AccountId,
                    Debit = input.Debit,
                    Credit = input.Credit,
                });
            }

            if (entries.Count < 2)
            {
                throw new FixedAssetException("凭证至少需要两条分录。");
            }

            var debitTotal = entries.Sum(e => e.Debit);
            var creditTotal = entries.Sum(e => e.Credit);
            if (debitTotal != creditTotal)
            {
                throw new FixedAssetException($"借贷不平衡：借方合计 {debitTotal:0.00}，贷方合计 {creditTotal:0.00}。");
            }

            if (debitTotal == 0m)
            {
                throw new FixedAssetException("凭证金额不能为零。");
            }

            try
            {
                // 建凭证与回填关联同事务：并发重复生成时后提交者 0 行命中 → 整体回滚，不会出现两张凭证。
                return await _assetRepository.ExecuteInTransactionAsync(async () =>
                {
                    var voucher = await _voucherService.CreateAsync(
                        accountSetId,
                        string.IsNullOrWhiteSpace(request.Preparer) ? "系统" : request.Preparer,
                        new CreateVoucherRequest
                        {
                            Word = string.IsNullOrWhiteSpace(request.Word) ? "记" : request.Word.Trim(),
                            Number = 0,
                            Date = request.Date ?? (change.Period > 0 ? PeriodEndDate(change.Period) : DateOnly.FromDateTime(DateTime.UtcNow)),
                            AttachmentCount = 0,
                            Entries = entries,
                        },
                        cancellationToken);

                    var tracked = await _assetRepository.GetChangesForUpdateAsync(accountSetId, assetId: change.AssetId, cancellationToken: cancellationToken);
                    var target = tracked.FirstOrDefault(c => c.Id == change.Id)
                                ?? throw new FixedAssetException("变更记录已被删除，凭证已回滚。");
                    if (target.VoucherId is not null)
                    {
                        throw new FixedAssetException("该变更记录已生成凭证，请勿重复生成。");
                    }

                    target.MarkVoucher(voucher.Id);
                    await _assetRepository.SaveChangesAsync(cancellationToken);
                    return $"{voucher.Word}-{voucher.Number}";
                }, cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                throw new FixedAssetException("该变更记录已并发生成凭证，请刷新后查看。");
            }
        }

        // —— 导入导出 ——

        /// <summary>导出全部资产卡片。</summary>
        public async Task<byte[]> ExportAssetsAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            var assets = await GetAssetsAsync(accountSetId, cancellationToken);
            return _excel.BuildAssets(assets);
        }

        /// <summary>资产导入模板（表头 + 空行）。</summary>
        public byte[] BuildAssetTemplate() => _excel.BuildAssetTemplate();

        /// <summary>导入资产：按资产编号匹配，存在则更新卡片要素，不存在则新建；
        /// 更新时按差异写「原值调整 / 累计折旧调整 / 卡片要素调整」变更记录，保证历史期间回算口径不失真；
        /// 会计期间（变更留痕所属期，缺省系统当前月）已结账时整批拒绝。</summary>
        public async Task<FixedAssetImportResultDto> ImportAssetsAsync(
            Guid accountSetId,
            IReadOnlyList<FixedAssetImportRow> rows,
            int? period = null,
            CancellationToken cancellationToken = default)
        {
            var changePeriod = period ?? (DateTime.UtcNow.Year * 100 + DateTime.UtcNow.Month);
            ValidatePeriod(changePeriod, "导入期间");
            await EnsurePeriodOpenAsync(accountSetId, changePeriod, "导入资产", cancellationToken);
            var categories = await _assetRepository.GetCategoriesAsync(accountSetId, cancellationToken);
            var byCode = categories.ToDictionary(c => c.Code, c => c, StringComparer.Ordinal);
            var byName = categories
                .GroupBy(c => c.Name, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

            var failures = new List<FixedAssetImportFailureDto>();
            var imported = 0;
            var updated = 0;
            var existingByCode = (await _assetRepository.GetAssetsAsync(accountSetId, cancellationToken))
                .ToDictionary(a => a.Code, a => a.Id, StringComparer.Ordinal);

            foreach (var row in rows)
            {
                var code = row.Code?.Trim();
                if (string.IsNullOrEmpty(code))
                {
                    failures.Add(new FixedAssetImportFailureDto { Row = row.Row, Reason = "资产编号不能为空。" });
                    continue;
                }

                FixedAssetCategory? category = null;
                if (!string.IsNullOrWhiteSpace(row.CategoryCode) && byCode.TryGetValue(row.CategoryCode.Trim(), out var byCodeHit))
                {
                    category = byCodeHit;
                }
                else if (!string.IsNullOrWhiteSpace(row.CategoryName) && byName.TryGetValue(row.CategoryName.Trim(), out var byNameHit))
                {
                    category = byNameHit;
                }

                if (category is null)
                {
                    failures.Add(new FixedAssetImportFailureDto
                    {
                        Row = row.Row,
                        Reason = string.IsNullOrWhiteSpace(row.CategoryCode) && string.IsNullOrWhiteSpace(row.CategoryName)
                            ? "未填写资产类别。"
                            : $"资产类别「{row.CategoryCode ?? row.CategoryName}」不存在，请先在「资产类别设置」中新增。",
                    });
                    continue;
                }

                if (!DateOnly.TryParse(row.StartDate?.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var startDate))
                {
                    failures.Add(new FixedAssetImportFailureDto { Row = row.Row, Reason = "开始使用日期格式不正确，应为 yyyy-MM-dd。" });
                    continue;
                }

                decimal origin;
                decimal accumulated;
                try
                {
                    origin = ParseAmount(row.OriginValue);
                    accumulated = ParseAmount(row.AccumulatedDepreciation);
                }
                catch (FormatException)
                {
                    failures.Add(new FixedAssetImportFailureDto { Row = row.Row, Reason = "金额格式不正确，应填写数字（如 10000.00）。" });
                    continue;
                }

                var existing = existingByCode.TryGetValue(code, out var existingId)
                    ? await _assetRepository.GetAssetForUpdateAsync(accountSetId, existingId, cancellationToken)
                    : null;

                try
                {
                    if (existing is null)
                    {
                        var asset = FixedAsset.Create(accountSetId, code, category.Id, row.Name ?? string.Empty, row.Model, row.Dept, startDate, origin);
                        asset.Update(code, category.Id, row.Name ?? string.Empty, row.Model, row.Dept, startDate, origin, row.Location, row.Manager, row.Occupant);
                        if (accumulated > 0m)
                        {
                            asset.AdjustAccumulatedDepreciation(accumulated, asset.DepreciableBase(category.ResidualRate));
                        }

                        await _assetRepository.AddAssetAsync(asset, cancellationToken);
                        await _assetRepository.AddChangeAsync(new FixedAssetChange(
                            Guid.NewGuid(),
                            accountSetId,
                            asset.Id,
                            FixedAssetChangeKind.Add,
                            origin.ToString("0.00", CultureInfo.InvariantCulture),
                            origin.ToString("0.00", CultureInfo.InvariantCulture),
                            PeriodOf(startDate),
                            origin));
                        imported++;
                    }
                    else
                    {
                        if (existing.Status == FixedAssetStatus.Cleared)
                        {
                            failures.Add(new FixedAssetImportFailureDto { Row = row.Row, Reason = $"资产「{code}」已清理，不可更新。" });
                            continue;
                        }

                        // 差异口径：原值 / 累计折旧变动写金额调整变更（历史期间回算依赖变更记录），
                        // 类别 / 起用日变动写「卡片要素调整」文本留痕；未变不落痕。
                        var beforeOrigin = existing.OriginValue;
                        var beforeAccumulated = existing.AccumulatedDepreciation;
                        var beforeCategory = existing.CategoryId;
                        var beforeStartDate = existing.StartDate;
                        existing.Update(
                            code,
                            category.Id,
                            row.Name ?? string.Empty,
                            row.Model,
                            row.Dept,
                            startDate,
                            origin,
                            row.Location,
                            row.Manager,
                            row.Occupant);
                        var newBase = existing.DepreciableBase(existing.ProfileFor(category).ResidualRate);
                        existing.AdjustAccumulatedDepreciation(accumulated, newBase);

                        if (beforeOrigin != origin)
                        {
                            await _assetRepository.AddChangeAsync(new FixedAssetChange(
                                Guid.NewGuid(), accountSetId, existing.Id,
                                FixedAssetChangeKind.OriginValueAdjust,
                                beforeOrigin.ToString("0.00"), origin.ToString("0.00"),
                                changePeriod, origin - beforeOrigin));
                        }

                        if (beforeAccumulated != accumulated)
                        {
                            await _assetRepository.AddChangeAsync(new FixedAssetChange(
                                Guid.NewGuid(), accountSetId, existing.Id,
                                FixedAssetChangeKind.AccumulatedDepreciationAdjust,
                                beforeAccumulated.ToString("0.00"), accumulated.ToString("0.00"),
                                changePeriod, accumulated - beforeAccumulated));
                        }

                        if (beforeCategory != category.Id || beforeStartDate != startDate)
                        {
                            string Label(Guid categoryId, DateOnly date)
                                => $"{categories.FirstOrDefault(c => c.Id == categoryId)?.Name ?? "未知类别"}｜起用 {date:yyyy-MM-dd}";
                            await _assetRepository.AddChangeAsync(new FixedAssetChange(
                                Guid.NewGuid(), accountSetId, existing.Id,
                                FixedAssetChangeKind.CardEdit,
                                Label(beforeCategory, beforeStartDate),
                                Label(category.Id, startDate),
                                changePeriod));
                        }

                        updated++;
                    }
                }
                catch (ArgumentException ex)
                {
                    failures.Add(new FixedAssetImportFailureDto { Row = row.Row, Reason = ex.Message });
                }
            }

            if (imported + updated > 0)
            {
                await _assetRepository.SaveChangesAsync(cancellationToken);
            }

            return new FixedAssetImportResultDto { Imported = imported, Updated = updated, Failures = failures };
        }

        /// <summary>导出折旧摊销明细表。</summary>
        public async Task<byte[]> ExportDepreciationLedgerAsync(Guid accountSetId, int period, CancellationToken cancellationToken = default)
        {
            var rows = await GetDepreciationLedgerAsync(accountSetId, period, cancellationToken);
            return _excel.BuildDepreciationLedger(rows, period);
        }

        /// <summary>导出资产汇总表。</summary>
        public async Task<byte[]> ExportSummaryAsync(Guid accountSetId, int startPeriod, int endPeriod, bool byCategory, CancellationToken cancellationToken = default)
        {
            var rows = await GetSummaryAsync(accountSetId, startPeriod, endPeriod, byCategory, cancellationToken);
            return _excel.BuildSummary(rows, byCategory);
        }

        /// <summary>导出资产类别。</summary>
        public async Task<byte[]> ExportCategoriesAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            var categories = await GetCategoriesAsync(accountSetId, cancellationToken);
            return _excel.BuildCategories(categories);
        }

        /// <summary>导出资产核对总账。</summary>
        public async Task<byte[]> ExportCheckAsync(Guid accountSetId, int? startPeriod = null, int? endPeriod = null, CancellationToken cancellationToken = default)
        {
            var rows = await GetCheckAsync(accountSetId, startPeriod, endPeriod, cancellationToken);
            return _excel.BuildCheck(rows);
        }

        /// <summary>导出折旧汇总表。</summary>
        public async Task<byte[]> ExportDepreciationSummaryAsync(Guid accountSetId, int period, bool byCategory, CancellationToken cancellationToken = default)
        {
            var rows = await GetDepreciationSummaryAsync(accountSetId, period, byCategory, cancellationToken);
            return _excel.BuildDepreciationSummary(rows, byCategory, period);
        }

        /// <summary>导出资产变动表。</summary>
        public async Task<byte[]> ExportChangeLedgerAsync(Guid accountSetId, int startPeriod, int endPeriod, CancellationToken cancellationToken = default)
        {
            var rows = await GetChangeLedgerAsync(accountSetId, startPeriod, endPeriod, cancellationToken);
            return _excel.BuildChangeLedger(rows, startPeriod, endPeriod);
        }

        /// <summary>导出盘点单明细。</summary>
        public async Task<byte[]> ExportInventoryAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            var inventory = await GetInventoryAsync(accountSetId, id, cancellationToken)
                           ?? throw new FixedAssetException("盘点单不存在。");
            return _excel.BuildInventory(inventory);
        }

        // —— 资产变动单 ——

        /// <summary>
        /// 发起资产变动单（部门调拨 / 存放地点调拨 / 使用人变更 / 原值变更 / 使用年限变更 / 折旧方法变更 / 停用 / 启用 / 累计折旧调整）：
        /// 校验生效期间未结账后，作用到卡片、写一条变更记录并登记变动单，三者同一事务提交；
        /// 停用后停止计提、启用恢复；调拨 / 方法 / 年限变动按生效期间影响未来期间口径；
        /// 存放地点与使用人属实物口径，只留痕、不参与折旧与凭证。
        /// </summary>
        public async Task<FixedAssetDto> CreateChangeAsync(Guid accountSetId, CreateAssetChangeRequest request, CancellationToken cancellationToken = default)
        {
            var period = request.Period ?? (DateTime.UtcNow.Year * 100 + DateTime.UtcNow.Month);
            ValidatePeriod(period, "生效期间");
            await EnsurePeriodOpenAsync(accountSetId, period, "发起资产变动", cancellationToken);
            var asset = await _assetRepository.GetAssetForUpdateAsync(accountSetId, request.AssetId, cancellationToken)
                        ?? throw new FixedAssetException("资产不存在。");
            if (asset.Status == FixedAssetStatus.Cleared)
            {
                throw new FixedAssetException("资产已清理，不能再发起变动。");
            }

            var category = await _assetRepository.GetCategoryByIdAsync(accountSetId, asset.CategoryId, cancellationToken);
            var profile = category is null
                ? new FixedAsset.DepreciationProfile(asset.MethodOverride ?? DepreciationMethod.StraightLine, asset.MonthsOverride ?? 0, asset.ResidualRateOverride ?? 0m, asset.TotalWorkload)
                : asset.ProfileFor(category);
            var changeId = Guid.NewGuid();
            FixedAssetChange change;
            var snapshot = new Dictionary<string, (string Before, string After)>();

            try
            {
                switch (request.Kind)
                {
                    case FixedAssetChangeKind.OriginValueAdjust:
                    {
                        if (request.NewOriginValue is not { } newOrigin || newOrigin <= 0m)
                        {
                            throw new FixedAssetException("请填写新的资产原值（须大于零）。");
                        }

                        var before = asset.OriginValue;
                        // 只改原值，实物字段与卡片级折旧覆盖须原样保留（Update 未传即清空）。
                        asset.Update(asset.Code, asset.CategoryId, asset.Name, asset.Model, asset.Dept, asset.StartDate, newOrigin,
                            asset.Location, asset.Manager, asset.Occupant, asset.MethodOverride, asset.MonthsOverride, asset.ResidualRateOverride, asset.TotalWorkload);
                        snapshot["资产原值"] = (before.ToString("0.00"), newOrigin.ToString("0.00"));
                        change = new FixedAssetChange(changeId, accountSetId, asset.Id, request.Kind,
                            before.ToString("0.00"), newOrigin.ToString("0.00"), period, newOrigin - before);
                        break;
                    }

                    case FixedAssetChangeKind.AccumulatedDepreciationAdjust:
                    {
                        if (request.NewAccumulatedDepreciation is not { } newAccumulated)
                        {
                            throw new FixedAssetException("请填写新的累计折旧。");
                        }

                        var before = asset.AccumulatedDepreciation;
                        asset.AdjustAccumulatedDepreciation(newAccumulated, asset.DepreciableBase(profile.ResidualRate));
                        snapshot["累计折旧"] = (before.ToString("0.00"), newAccumulated.ToString("0.00"));
                        change = new FixedAssetChange(changeId, accountSetId, asset.Id, request.Kind,
                            before.ToString("0.00"), newAccumulated.ToString("0.00"), period, newAccumulated - before);
                        break;
                    }

                    case FixedAssetChangeKind.DeptTransfer:
                    {
                        var newDept = string.IsNullOrWhiteSpace(request.NewDept) ? null : request.NewDept.Trim();
                        var before = asset.Dept ?? "（空）";
                        asset.Update(asset.Code, asset.CategoryId, asset.Name, asset.Model, newDept, asset.StartDate, asset.OriginValue,
                            asset.Location, asset.Manager, asset.Occupant, asset.MethodOverride, asset.MonthsOverride, asset.ResidualRateOverride, asset.TotalWorkload);
                        asset.SetAssistLinks(request.NewDeptAssistItemId, asset.ProjectAssistItemId);
                        snapshot["使用部门"] = (before, newDept ?? "（空）");
                        change = new FixedAssetChange(changeId, accountSetId, asset.Id, request.Kind,
                            before, newDept ?? "（空）", period);
                        break;
                    }

                    case FixedAssetChangeKind.LocationTransfer:
                    {
                        if (request.NewLocation is null)
                        {
                            throw new FixedAssetException("请填写新的存放地点（清空请改用编辑卡片）。");
                        }

                        var newLocation = request.NewLocation.Trim();
                        if (newLocation.Length == 0)
                        {
                            throw new FixedAssetException("请填写新的存放地点（清空请改用编辑卡片）。");
                        }

                        var before = asset.Location ?? "（空）";
                        asset.Update(asset.Code, asset.CategoryId, asset.Name, asset.Model, asset.Dept, asset.StartDate, asset.OriginValue,
                            newLocation, asset.Manager, asset.Occupant, asset.MethodOverride, asset.MonthsOverride, asset.ResidualRateOverride, asset.TotalWorkload);
                        snapshot["存放地点"] = (before, newLocation);
                        change = new FixedAssetChange(changeId, accountSetId, asset.Id, request.Kind,
                            before, newLocation, period);
                        break;
                    }

                    case FixedAssetChangeKind.OccupantChange:
                    {
                        if (request.NewOccupant is null)
                        {
                            throw new FixedAssetException("请填写新的使用人（清空请改用编辑卡片）。");
                        }

                        var newOccupant = request.NewOccupant.Trim();
                        if (newOccupant.Length == 0)
                        {
                            throw new FixedAssetException("请填写新的使用人（清空请改用编辑卡片）。");
                        }

                        var before = asset.Occupant ?? "（空）";
                        asset.Update(asset.Code, asset.CategoryId, asset.Name, asset.Model, asset.Dept, asset.StartDate, asset.OriginValue,
                            asset.Location, asset.Manager, newOccupant, asset.MethodOverride, asset.MonthsOverride, asset.ResidualRateOverride, asset.TotalWorkload);
                        snapshot["使用人"] = (before, newOccupant);
                        change = new FixedAssetChange(changeId, accountSetId, asset.Id, request.Kind,
                            before, newOccupant, period);
                        break;
                    }

                    case FixedAssetChangeKind.ServiceLifeChange:
                    {
                        if (request.NewMonths is not { } newMonths)
                        {
                            throw new FixedAssetException("请填写新的折旧月数。");
                        }

                        var before = profile.Months;
                        asset.ChangeServiceLife(newMonths);
                        snapshot["折旧月数"] = (before.ToString(), newMonths.ToString());
                        change = new FixedAssetChange(changeId, accountSetId, asset.Id, request.Kind,
                            $"{before} 个月", $"{newMonths} 个月", period);
                        break;
                    }

                    case FixedAssetChangeKind.MethodChange:
                    {
                        if (request.NewMethod is not { } newMethod)
                        {
                            throw new FixedAssetException("请选择新的折旧方法。");
                        }

                        var before = profile.Method;
                        asset.ChangeMethod(newMethod, request.NewTotalWorkload);
                        snapshot["折旧方法"] = (FixedAssetCategoryDto.MethodTextOf(before), FixedAssetCategoryDto.MethodTextOf(newMethod));
                        if (request.NewTotalWorkload is { } workload)
                        {
                            snapshot["预计总工作量"] = (profile.TotalWorkload?.ToString("0.####") ?? "（空）", workload.ToString("0.####"));
                        }

                        change = new FixedAssetChange(changeId, accountSetId, asset.Id, request.Kind,
                            FixedAssetCategoryDto.MethodTextOf(before), FixedAssetCategoryDto.MethodTextOf(newMethod), period);
                        break;
                    }

                    case FixedAssetChangeKind.Disable:
                    {
                        asset.Disable();
                        snapshot["状态"] = ("使用中", "已停用");
                        change = new FixedAssetChange(changeId, accountSetId, asset.Id, request.Kind, "使用中", "已停用", period);
                        break;
                    }

                    case FixedAssetChangeKind.Enable:
                    {
                        asset.Enable();
                        snapshot["状态"] = ("已停用", "使用中");
                        change = new FixedAssetChange(changeId, accountSetId, asset.Id, request.Kind, "已停用", "使用中", period);
                        break;
                    }

                    default:
                        throw new FixedAssetException("不支持的变动类型：清理与计提请使用各自专用入口。");
                }
            }
            catch (ArgumentException ex)
            {
                throw new FixedAssetException(ex.Message);
            }
            catch (InvalidOperationException ex)
            {
                throw new FixedAssetException(ex.Message);
            }

            var order = new FixedAssetChangeOrder(
                Guid.NewGuid(),
                accountSetId,
                asset.Id,
                request.Kind,
                period,
                FixedAssetChangeOrder.BuildSnapshot(snapshot),
                request.Initiator ?? "系统",
                changeId);

            await _assetRepository.ExecuteInTransactionAsync(async () =>
            {
                await _assetRepository.AddChangeAsync(change, cancellationToken);
                await _assetRepository.AddChangeOrderAsync(order, cancellationToken);
                await _assetRepository.SaveChangesAsync(cancellationToken);
            }, cancellationToken);

            return (await GetAssetsAsync(accountSetId, cancellationToken)).First(a => a.Id == asset.Id);
        }

        /// <summary>变动单列表（附关联变更的凭证状态；单据状态由变更记录派生）。</summary>
        public async Task<IReadOnlyList<FixedAssetChangeOrderDto>> GetChangeOrdersAsync(Guid accountSetId, Guid? assetId = null, CancellationToken cancellationToken = default)
        {
            var orders = await _assetRepository.GetChangeOrdersAsync(accountSetId, assetId, cancellationToken);
            var assets = (await _assetRepository.GetAssetsAsync(accountSetId, cancellationToken))
                .ToDictionary(a => a.Id, a => a);
            var changes = (await _assetRepository.GetChangesAsync(accountSetId, assetId, cancellationToken))
                .ToDictionary(c => c.Id, c => c);
            var vouchersById = await LoadVouchersByIdAsync(accountSetId, cancellationToken);
            return orders
                .OrderByDescending(o => o.CreatedAt)
                .Select(o => new FixedAssetChangeOrderDto
                {
                    Id = o.Id,
                    AssetId = o.AssetId,
                    AssetCode = assets.GetValueOrDefault(o.AssetId)?.Code ?? string.Empty,
                    AssetName = assets.GetValueOrDefault(o.AssetId)?.Name ?? string.Empty,
                    Kind = o.Kind,
                    KindText = FixedAssetChangeDto.KindTextOf(o.Kind),
                    Period = FormatPeriod(o.EffectivePeriod),
                    Snapshot = o.Snapshot,
                    Initiator = o.Initiator,
                    ChangeId = o.ChangeId,
                    VoucherText = VoucherTextOf(changes.GetValueOrDefault(o.ChangeId)?.VoucherId, vouchersById),
                    CreatedAt = o.CreatedAt,
                })
                .ToList();
        }

        /// <summary>录入本期工作量（工作量法计提前置）：校验未结账后累计卡片工作量并留痕。</summary>
        public async Task<FixedAssetDto> RecordWorkloadAsync(Guid accountSetId, Guid id, RecordAssetWorkloadRequest request, CancellationToken cancellationToken = default)
        {
            ValidatePeriod(request.Period, "录入期间");
            await EnsurePeriodOpenAsync(accountSetId, request.Period, "录入工作量", cancellationToken);
            var asset = await _assetRepository.GetAssetForUpdateAsync(accountSetId, id, cancellationToken)
                        ?? throw new FixedAssetException("资产不存在。");
            var category = await _assetRepository.GetCategoryByIdAsync(accountSetId, asset.CategoryId, cancellationToken);
            FixedAsset.DepreciationProfile? profile = category is null ? null : asset.ProfileFor(category);
            if (profile?.Method != DepreciationMethod.Workload)
            {
                throw new FixedAssetException("仅工作量法资产需要录入本期工作量，请先在卡片或变动单中切换折旧方法。");
            }

            var before = asset.Workload;
            try
            {
                asset.RecordWorkload(request.Workload);
            }
            catch (ArgumentException ex)
            {
                throw new FixedAssetException(ex.Message);
            }
            catch (InvalidOperationException ex)
            {
                throw new FixedAssetException(ex.Message);
            }

            await _assetRepository.AddChangeAsync(new FixedAssetChange(
                Guid.NewGuid(),
                accountSetId,
                asset.Id,
                FixedAssetChangeKind.WorkloadAdjust,
                before.ToString("0.####"),
                asset.Workload.ToString("0.####"),
                request.Period,
                request.Workload));
            await _assetRepository.SaveChangesAsync(cancellationToken);
            return (await GetAssetsAsync(accountSetId, cancellationToken)).First(a => a.Id == asset.Id);
        }

        // —— 折旧汇总表 / 资产变动表 ——

        /// <summary>折旧汇总表：按使用部门或资产类别分组的本期折旧、本年累计与累计折旧，合计口径与折旧摊销明细表一致。</summary>
        public async Task<IReadOnlyList<DepreciationSummaryRowDto>> GetDepreciationSummaryAsync(Guid accountSetId, int period, bool byCategory, CancellationToken cancellationToken = default)
        {
            ValidatePeriod(period, "查询期间");
            var rows = await GetDepreciationLedgerAsync(accountSetId, period, cancellationToken);
            return rows
                .GroupBy(r => byCategory ? r.CategoryName : r.Dept ?? "未分配")
                .OrderBy(g => g.Key)
                .Select(g => new DepreciationSummaryRowDto
                {
                    GroupName = g.Key,
                    AssetCount = g.Count(),
                    OriginValue = g.Sum(r => r.OriginValue),
                    PeriodDepreciation = g.Sum(r => r.PeriodDepreciation),
                    YearAccumulated = g.Sum(r => r.YearAccumulated),
                    TotalAccumulated = g.Sum(r => r.TotalAccumulated),
                })
                .ToList();
        }

        /// <summary>资产变动表：期间区间内全部变动类型（含每月计提）的台账式列表，附关联凭证字号。</summary>
        public async Task<IReadOnlyList<AssetChangeLedgerRowDto>> GetChangeLedgerAsync(Guid accountSetId, int startPeriod, int endPeriod, CancellationToken cancellationToken = default)
        {
            ValidatePeriod(startPeriod, "起始期间");
            ValidatePeriod(endPeriod, "截止期间");
            if (endPeriod < startPeriod)
            {
                (startPeriod, endPeriod) = (endPeriod, startPeriod);
            }

            var changes = await _assetRepository.GetChangesAsync(accountSetId, cancellationToken: cancellationToken);
            var assets = (await _assetRepository.GetAssetsAsync(accountSetId, cancellationToken))
                .ToDictionary(a => a.Id, a => a);
            var categories = (await _assetRepository.GetCategoriesAsync(accountSetId, cancellationToken))
                .ToDictionary(c => c.Id, c => c);
            var linkedVoucherIds = changes
                .Where(c => c.VoucherId is not null && c.Period >= startPeriod && c.Period <= endPeriod)
                .Select(c => c.VoucherId!.Value)
                .Distinct()
                .ToList();
            var vouchersById = linkedVoucherIds.Count == 0
                ? new Dictionary<Guid, Voucher>()
                : await LoadVouchersByIdAsync(accountSetId, cancellationToken);

            return changes
                .Where(c => c.Period >= startPeriod && c.Period <= endPeriod)
                .OrderBy(c => c.Period)
                .ThenBy(c => assets.GetValueOrDefault(c.AssetId)?.Code ?? string.Empty)
                .ThenBy(c => c.CreatedAt)
                .Select(c =>
                {
                    var asset = assets.GetValueOrDefault(c.AssetId);
                    var category = asset is null ? null : categories.GetValueOrDefault(asset.CategoryId);
                    return new AssetChangeLedgerRowDto
                    {
                        Period = FormatPeriod(c.Period),
                        AssetCode = asset?.Code ?? string.Empty,
                        CategoryName = category?.Name ?? string.Empty,
                        AssetName = asset?.Name ?? string.Empty,
                        KindText = FixedAssetChangeDto.KindTextOf(c.Kind),
                        Before = c.Before,
                        After = c.After,
                        Amount = c.Amount,
                        VoucherText = VoucherTextOf(c.VoucherId, vouchersById),
                    };
                })
                .ToList();
        }

        // —— 资产盘点 ——

        /// <summary>新建盘点单：按部门 / 存放地点筛选在册（未清理）卡片生成盘点表，卡片状态按期回算。</summary>
        public async Task<AssetInventoryDto> CreateInventoryAsync(Guid accountSetId, CreateAssetInventoryRequest request, CancellationToken cancellationToken = default)
        {
            var period = request.Period ?? (DateTime.UtcNow.Year * 100 + DateTime.UtcNow.Month);
            ValidatePeriod(period, "盘点期间");
            await EnsureAccountSetExistsAsync(accountSetId, cancellationToken);
            var assets = await GetAssetsAsync(accountSetId, period, cancellationToken);
            var deptFilter = string.IsNullOrWhiteSpace(request.DeptFilter) ? null : request.DeptFilter.Trim();
            var locationFilter = string.IsNullOrWhiteSpace(request.LocationFilter) ? null : request.LocationFilter.Trim();
            var inScope = assets
                .Where(a => a.StatusText != "已清理")
                .Where(a => deptFilter is null || string.Equals(a.Dept ?? string.Empty, deptFilter, StringComparison.Ordinal))
                .Where(a => locationFilter is null || string.Equals(a.Location ?? string.Empty, locationFilter, StringComparison.Ordinal))
                .ToList();

            var inventory = new AssetInventory(
                Guid.NewGuid(),
                accountSetId,
                request.Title,
                period,
                deptFilter,
                locationFilter,
                request.Initiator ?? "系统",
                request.Remark);
            var lines = inScope.Select(a => new AssetInventoryLine(
                Guid.NewGuid(),
                inventory.Id,
                accountSetId,
                a.Id,
                a.Code,
                a.Name,
                a.Model,
                a.Dept,
                a.Location,
                a.StatusText)).ToList();
            foreach (var line in lines)
            {
                inventory.AddLine(line);
            }

            if (inScope.Count == 0)
            {
                throw new FixedAssetException("筛选范围内没有在册资产卡片，请调整部门 / 存放地点或先在资产列表建卡。");
            }

            await _assetRepository.AddInventoryAsync(inventory, cancellationToken);
            await _assetRepository.SaveChangesAsync(cancellationToken);
            return (await GetInventoryAsync(accountSetId, inventory.Id, cancellationToken))!;
        }

        /// <summary>盘点单列表（含明细计数，不带明细行；盘点单数量级小，逐单取明细可接受）。</summary>
        public async Task<IReadOnlyList<AssetInventoryDto>> GetInventoriesAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            await EnsureAccountSetExistsAsync(accountSetId, cancellationToken);
            var inventories = await _assetRepository.GetInventoriesAsync(accountSetId, cancellationToken);
            var result = new List<AssetInventoryDto>(inventories.Count);
            foreach (var inventory in inventories)
            {
                var detail = ToInventoryDto(inventory);
                result.Add(new AssetInventoryDto
                {
                    Id = detail.Id,
                    Title = detail.Title,
                    Period = detail.Period,
                    Status = detail.Status,
                    StatusText = detail.StatusText,
                    Initiator = detail.Initiator,
                    Remark = detail.Remark,
                    DeptFilter = detail.DeptFilter,
                    LocationFilter = detail.LocationFilter,
                    CreatedAt = detail.CreatedAt,
                    FinishedAt = detail.FinishedAt,
                    LineCount = detail.LineCount,
                    DiffCount = detail.DiffCount,
                });
            }

            return result;
        }

        /// <summary>盘点单详情（含明细）。不存在时返回 null。</summary>
        public async Task<AssetInventoryDto?> GetInventoryAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            var inventory = await _assetRepository.GetInventoryForUpdateAsync(accountSetId, id, cancellationToken);
            return inventory is null ? null : ToInventoryDto(inventory);
        }

        /// <summary>录入实盘结果（正常 / 盘亏 / 未盘）；盘盈候选行请用「新增盘盈资产」。</summary>
        public async Task<AssetInventoryDto> UpdateInventoryLineAsync(Guid accountSetId, Guid inventoryId, Guid lineId, UpdateInventoryLineRequest request, CancellationToken cancellationToken = default)
        {
            var inventory = await _assetRepository.GetInventoryForUpdateAsync(accountSetId, inventoryId, cancellationToken)
                            ?? throw new FixedAssetException("盘点单不存在。");
            if (inventory.Status == InventoryStatus.Finished)
            {
                throw new FixedAssetException("盘点单已完成，不能再修改。");
            }

            var line = inventory.Lines.FirstOrDefault(l => l.Id == lineId)
                       ?? throw new FixedAssetException("盘点明细不存在。");
            try
            {
                line.Record((InventoryResult)request.Result, request.Note);
            }
            catch (ArgumentException ex)
            {
                throw new FixedAssetException(ex.Message);
            }
            catch (InvalidOperationException ex)
            {
                throw new FixedAssetException(ex.Message);
            }

            await _assetRepository.SaveChangesAsync(cancellationToken);
            return ToInventoryDto(inventory);
        }

        /// <summary>登记盘盈候选行（实物有、账上无）：先挂差异清单，处理成功后回填新卡片。</summary>
        public async Task<AssetInventoryDto> AddInventoryGainAsync(Guid accountSetId, Guid inventoryId, AddInventoryGainCandidateRequest request, CancellationToken cancellationToken = default)
        {
            var inventory = await _assetRepository.GetInventoryForUpdateAsync(accountSetId, inventoryId, cancellationToken)
                            ?? throw new FixedAssetException("盘点单不存在。");
            if (inventory.Status == InventoryStatus.Finished)
            {
                throw new FixedAssetException("盘点单已完成，不能再修改。");
            }

            var line = new AssetInventoryLine(
                Guid.NewGuid(),
                inventory.Id,
                accountSetId,
                assetId: null,
                code: null,
                name: request.Name,
                model: request.Model,
                dept: request.Dept,
                location: request.Location,
                bookStatusText: "账外");
            try
            {
                inventory.AddLine(line);
            }
            catch (ArgumentException ex)
            {
                throw new FixedAssetException(ex.Message);
            }

            await _assetRepository.SaveChangesAsync(cancellationToken);
            return ToInventoryDto(inventory);
        }

        /// <summary>删除盘点单（仅盘点中允许；明细随主单级联删除）。</summary>
        public async Task<bool> DeleteInventoryAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            var inventory = await _assetRepository.GetInventoryForUpdateAsync(accountSetId, id, cancellationToken);
            if (inventory is null)
            {
                return false;
            }

            if (inventory.Status == InventoryStatus.Finished)
            {
                throw new FixedAssetException("盘点单已完成，不可删除。");
            }

            _assetRepository.RemoveInventory(inventory);
            await _assetRepository.SaveChangesAsync(cancellationToken);
            return true;
        }

        /// <summary>完成盘点：全部差异须已处理；置为已完成并落完成时间。</summary>
        public async Task<AssetInventoryDto> FinishInventoryAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            var inventory = await _assetRepository.GetInventoryForUpdateAsync(accountSetId, id, cancellationToken)
                            ?? throw new FixedAssetException("盘点单不存在。");
            try
            {
                inventory.Finish();
            }
            catch (InvalidOperationException ex)
            {
                throw new FixedAssetException(ex.Message);
            }

            await _assetRepository.SaveChangesAsync(cancellationToken);
            return ToInventoryDto(inventory);
        }

        /// <summary>处理盘点差异：盘亏按指定日期清理卡片（写清理变更），盘盈按指定类别 / 原值建卡（写新增变更）；
        /// 逐行处理，已结账期间拒绝；单项失败不影响已成功的行，返回处理数与逐项原因。</summary>
        public async Task<InventoryProcessResultDto> ProcessInventoryDiffsAsync(Guid accountSetId, Guid inventoryId, ProcessInventoryDiffRequest request, CancellationToken cancellationToken = default)
        {
            var inventory = await _assetRepository.GetInventoryForUpdateAsync(accountSetId, inventoryId, cancellationToken)
                            ?? throw new FixedAssetException("盘点单不存在。");
            if (inventory.Status == InventoryStatus.Finished)
            {
                throw new FixedAssetException("盘点单已完成，不能再处理差异。");
            }

            var lineIds = request.LineIds?.Distinct().ToList() ?? [];
            if (lineIds.Count == 0)
            {
                throw new FixedAssetException("请先选择要处理的差异行。");
            }

            var handled = 0;
            var messages = new List<string>();
            foreach (var lineId in lineIds)
            {
                var line = inventory.Lines.FirstOrDefault(l => l.Id == lineId);
                if (line is null)
                {
                    messages.Add("盘点明细不存在，已跳过。");
                    continue;
                }

                if (line.Processed)
                {
                    messages.Add($"{line.Name}：差异已处理。");
                    continue;
                }

                try
                {
                    switch (line.Result)
                    {
                        case InventoryResult.Loss:
                        {
                            if (line.AssetId is not { } assetId)
                            {
                                messages.Add($"{line.Name}：盘亏行缺少账面卡片。");
                                continue;
                            }

                            var clearedDate = request.ClearedDate ?? PeriodEndDate(inventory.Period);
                            await EnsurePeriodOpenAsync(accountSetId, PeriodOf(clearedDate), "盘亏清理", cancellationToken);
                            var asset = await _assetRepository.GetAssetForUpdateAsync(accountSetId, assetId, cancellationToken);
                            if (asset is null || asset.Status == FixedAssetStatus.Cleared)
                            {
                                messages.Add($"{line.Name}：账面卡片已不存在或已清理。");
                                continue;
                            }

                            asset.Clear(clearedDate);
                            var change = new FixedAssetChange(
                                Guid.NewGuid(), accountSetId, asset.Id, FixedAssetChangeKind.Clearing,
                                "盘点在账", "盘亏清理", PeriodOf(clearedDate));
                            await _assetRepository.AddChangeAsync(change, cancellationToken);
                            line.MarkProcessed(newAssetId: null, change.Id);
                            handled++;
                            break;
                        }

                        case InventoryResult.Gain:
                        {
                            if (request.CategoryId is not { } categoryId || categoryId == Guid.Empty)
                            {
                                throw new FixedAssetException("盘盈建卡请先选择入账资产类别。");
                            }

                            if (request.OriginValue is not { } originValue || originValue <= 0m)
                            {
                                throw new FixedAssetException("盘盈建卡请填写入账原值（须大于零）。");
                            }

                            var category = await _assetRepository.GetCategoryByIdAsync(accountSetId, categoryId, cancellationToken)
                                           ?? throw new FixedAssetException("资产类别不存在。");
                            var startDate = new DateOnly(inventory.Period / 100, inventory.Period % 100, 1);
                            var code = await GenerateAssetCodeAsync(accountSetId, category, cancellationToken);
                            var asset = FixedAsset.Create(accountSetId, code, category.Id, line.Name, line.Model, line.Dept, startDate, originValue);
                            asset.Update(code, category.Id, line.Name, line.Model, line.Dept, startDate, originValue, line.Location);
                            await _assetRepository.AddAssetAsync(asset, cancellationToken);
                            var change = new FixedAssetChange(
                                Guid.NewGuid(), accountSetId, asset.Id, FixedAssetChangeKind.Add,
                                originValue.ToString("0.00"), originValue.ToString("0.00"),
                                PeriodOf(startDate), originValue);
                            await _assetRepository.AddChangeAsync(change, cancellationToken);
                            line.MarkProcessed(asset.Id, change.Id);
                            handled++;
                            break;
                        }

                        default:
                            messages.Add($"{line.Name}：该行不是盘盈 / 盘亏差异，无需处理。");
                            break;
                    }
                }
                catch (FixedAssetException ex)
                {
                    messages.Add(ex.Message);
                }
                catch (ArgumentException ex)
                {
                    messages.Add($"{line.Name}：{ex.Message}");
                }
                catch (InvalidOperationException ex)
                {
                    messages.Add($"{line.Name}：{ex.Message}");
                }
            }

            if (handled > 0)
            {
                await _assetRepository.SaveChangesAsync(cancellationToken);
            }

            return new InventoryProcessResultDto { Handled = handled, Messages = messages };
        }

        private static AssetInventoryDto ToInventoryDto(AssetInventory inventory) => new()
        {
            Id = inventory.Id,
            Title = inventory.Title,
            Period = inventory.Period,
            Status = (int)inventory.Status,
            StatusText = inventory.Status == InventoryStatus.Finished ? "已完成" : "盘点中",
            Initiator = inventory.Initiator,
            Remark = inventory.Remark,
            DeptFilter = inventory.DeptFilter,
            LocationFilter = inventory.LocationFilter,
            CreatedAt = inventory.CreatedAt,
            FinishedAt = inventory.FinishedAt,
            LineCount = inventory.Lines.Count,
            DiffCount = inventory.Lines.Count(l => l.Result is InventoryResult.Loss or InventoryResult.Gain && !l.Processed),
            Lines = inventory.Lines.Select(l => new AssetInventoryLineDto
            {
                Id = l.Id,
                AssetId = l.AssetId,
                Code = l.Code,
                Name = l.Name,
                Model = l.Model,
                Dept = l.Dept,
                Location = l.Location,
                BookStatusText = l.BookStatusText,
                Result = (int)l.Result,
                ResultText = l.Result switch
                {
                    InventoryResult.Found => "正常",
                    InventoryResult.Loss => "盘亏",
                    InventoryResult.Gain => "盘盈",
                    _ => "未盘",
                },
                Note = l.Note,
                Processed = l.Processed,
            }).ToList(),
        };

        /// <summary>写入取得方式明细：枚举与备注长度由实体校验，供应商须命中本账套启用的末级供应商档案
        /// （GetAssistItemsAsync 只返回末级且启用项）。校验失败抛业务异常，卡片不落库。</summary>
        private async Task ApplyAcquisitionDetailsAsync(FixedAsset asset, SaveFixedAssetRequest request, CancellationToken cancellationToken)
        {
            if (request.AcquisitionMethod is { } rawMethod && rawMethod is not (0 or 1 or 2 or 3 or 4 or 5))
            {
                throw new FixedAssetException("取得方式无效，应为 1 购入 / 2 自行建造 / 3 投资者投入 / 4 接受捐赠 / 5 其他。");
            }

            var method = request.AcquisitionMethod is 0 ? null : request.AcquisitionMethod;
            try
            {
                asset.SetAcquisitionDetails(method, request.VendorAssistItemId, request.Remark);
            }
            catch (ArgumentException ex)
            {
                throw new FixedAssetException(ex.Message);
            }

            if (asset.VendorAssistItemId is { } vendorId)
            {
                var vendors = await _assetRepository.GetAssistItemsAsync(asset.AccountSetId, (int)AssistType.Vendor, cancellationToken);
                if (!vendors.Any(v => v.Id == vendorId))
                {
                    throw new FixedAssetException("所选供应商不在本账套启用的供应商档案中，请重新选择。");
                }
            }
        }

        /// <summary>解析使用部门：提交 DeptAssistItemIds 时校验部门档案并按名称以「；」拼接 Dept，
        /// 首项作为主部门档案；未提交（null）时沿用旧字段 Dept / DeptAssistItemId。</summary>
        private async Task<(string? Dept, Guid? DeptAssistItemId)> ResolveDepartmentsAsync(
            Guid accountSetId, SaveFixedAssetRequest request, CancellationToken cancellationToken)
        {
            if (request.DeptAssistItemIds is not { } ids)
            {
                return (request.Dept, request.DeptAssistItemId);
            }

            var distinct = ids.Where(id => id != Guid.Empty).Distinct().ToList();
            if (distinct.Count == 0)
            {
                return (null, null);
            }

            var departments = (await _assetRepository.GetAssistItemsAsync(accountSetId, (int)AssistType.Department, cancellationToken))
                .ToDictionary(item => item.Id, item => item.Name);
            var names = new List<string>(distinct.Count);
            foreach (var id in distinct)
            {
                if (!departments.TryGetValue(id, out var name))
                {
                    throw new FixedAssetException("使用部门无效：须为本账套启用的末级部门档案。");
                }

                names.Add(name);
            }

            var joined = string.Join("；", names);
            if (joined.Length > FixedAsset.MaxTextLength)
            {
                throw new FixedAssetException($"所选使用部门名称合计不能超过 {FixedAsset.MaxTextLength} 个字符，请减少选择。");
            }

            return (joined, distinct[0]);
        }

        /// <summary>校验并替换资产折旧（摊销）费用分摊行：比例逐行大于 0 且合计 100，费用科目须为启用末级借方科目，
        /// 使用部门须为本账套启用末级部门档案；rows 为空表示清空分摊。</summary>
        private async Task ReplaceExpenseAllocationsAsync(
            Guid accountSetId,
            Guid assetId,
            IReadOnlyList<SaveFixedAssetExpenseAllocationRequest> rows,
            CancellationToken cancellationToken)
        {
            var existing = await _assetRepository.GetExpenseAllocationsForUpdateAsync(accountSetId, assetId, cancellationToken);
            if (rows.Count == 0)
            {
                if (existing.Count > 0)
                {
                    _assetRepository.RemoveExpenseAllocations(existing);
                }

                return;
            }

            if (rows.Any(row => row.Percent <= 0m || row.Percent > 100m) || rows.Sum(row => row.Percent) != 100m)
            {
                throw new FixedAssetException("折旧费用分摊比例须大于 0 且合计为 100。");
            }

            var accountsById = await LoadAccountsByIdAsync(accountSetId, cancellationToken);
            foreach (var row in rows)
            {
                if (!accountsById.TryGetValue(row.ExpenseAccountId, out var account) || !account.IsLeaf || !account.IsEnabled
                    || account.Direction != BalanceDirection.Debit)
                {
                    throw new FixedAssetException("折旧费用分摊科目须为本账套启用的末级借方科目。");
                }
            }

            var deptIds = (await _assetRepository.GetAssistItemsAsync(accountSetId, (int)AssistType.Department, cancellationToken))
                .Select(item => item.Id).ToHashSet();
            foreach (var row in rows)
            {
                if (row.DeptAssistItemId is { } deptId && deptId != Guid.Empty && !deptIds.Contains(deptId))
                {
                    throw new FixedAssetException("折旧费用分摊的使用部门无效：须为本账套启用的末级部门档案。");
                }
            }

            var replacements = rows.Select((row, index) => new FixedAssetExpenseAllocation(
                Guid.NewGuid(), accountSetId, assetId, index + 1, row.DeptAssistItemId, row.Percent, row.ExpenseAccountId)).ToList();
            if (existing.Count > 0)
            {
                _assetRepository.RemoveExpenseAllocations(existing);
            }

            await _assetRepository.AddExpenseAllocationsAsync(replacements, cancellationToken);
        }

        private static FixedAssetCategory BuildCategory(Guid accountSetId, SaveFixedAssetCategoryRequest request)
        {
            try
            {
                return FixedAssetCategory.Create(
                    accountSetId,
                    request.Code,
                    request.Name,
                    (DepreciationMethod)request.Method,
                    (FixedAssetAttr)request.Attr,
                    request.SubjectAccountId,
                    request.Months,
                    request.ResidualRate);
            }
            catch (ArgumentException ex)
            {
                throw new FixedAssetException(ex.Message);
            }
        }

        private static string FormatPeriod(int period) => period == 0 ? string.Empty : $"{period / 100:D4}-{period % 100:D2}";

        private static int PeriodOf(DateOnly date) => date.Year * 100 + date.Month;

        /// <summary>按「类别编码-序号」生成下一个可用资产编号（如 01-003）。</summary>
        private async Task<string> GenerateAssetCodeAsync(Guid accountSetId, FixedAssetCategory category, CancellationToken cancellationToken)
        {
            var assets = await _assetRepository.GetAssetsAsync(accountSetId, cancellationToken);
            var prefix = string.IsNullOrWhiteSpace(category.Code) ? "ZC" : category.Code.Trim();
            for (var i = 1; i < 10000; i++)
            {
                var candidate = $"{prefix}-{i:D3}";
                if (assets.All(a => !string.Equals(a.Code, candidate, StringComparison.Ordinal)))
                {
                    return candidate;
                }
            }

            throw new FixedAssetException("自动生成资产编号失败，请手工填写资产编号。");
        }

        // —— 凭证科目解析 ——

        /// <summary>解析后的凭证科目集合（null 表示账套缺少该类科目）。</summary>
        private sealed record VoucherAccounts(
            Account? DepreciationExpense,
            Account? Depreciation,
            Account? AmortizationExpense,
            Account? Amortization,
            Account? Disposal);

        /// <summary>按设置优先、自动推断兜底解析凭证科目。</summary>
        private static VoucherAccounts ResolveVoucherAccounts(FixedAssetVoucherSetting? setting, IReadOnlyDictionary<Guid, Account> accountsById)
        {
            var depreciation = Pick(setting?.DepreciationAccountId, AutoByPrefix(accountsById, "1602", "累计折旧"), accountsById);
            var amortization = Pick(setting?.AmortizationAccountId, AutoByPrefix(accountsById, "1702", "累计摊销"), accountsById);
            var depreciationExpense = Pick(setting?.DepreciationExpenseAccountId, AutoByPrefix(accountsById, "6602", "折旧"), accountsById)
                                      ?? AutoExpenseByName(accountsById, "折旧");
            var amortizationExpense = Pick(setting?.AmortizationExpenseAccountId, AutoByPrefix(accountsById, "6602", "摊销"), accountsById)
                                      ?? AutoExpenseByName(accountsById, "摊销");
            var disposal = Pick(setting?.DisposalAccountId, AutoByPrefix(accountsById, "1606", "固定资产清理"), accountsById);
            return new VoucherAccounts(depreciationExpense, depreciation, amortizationExpense, amortization, disposal);
        }

        /// <summary>按资产属性取「借 / 贷」科目对；缺科目时抛出可读错误。</summary>
        private static (Guid DebitId, Guid CreditId) ResolveDepreciationPair(
            FixedAssetCategory category,
            VoucherAccounts resolved,
            IReadOnlyDictionary<Guid, Account> accountsById)
        {
            switch (category.Attr)
            {
                case FixedAssetAttr.Intangible:
                {
                    var debit = resolved.AmortizationExpense
                                ?? throw new FixedAssetException("未找到无形资产摊销费用科目（6602 下名称含「摊销」的末级科目），请在「折旧凭证设置」中指定。");
                    var credit = resolved.Amortization
                                 ?? throw new FixedAssetException("未找到「累计摊销」科目（1702 开头的末级科目），请在「折旧凭证设置」中指定。");
                    EnsureUsable(credit, accountsById);
                    EnsureUsable(debit, accountsById);
                    if (debit.Id == credit.Id)
                    {
                        throw new FixedAssetException("摊销费用科目与累计摊销科目不能相同，请在「折旧凭证设置」中分别指定。");
                    }

                    return (debit.Id, credit.Id);
                }

                case FixedAssetAttr.LongTermExpense:
                {
                    var debit = resolved.AmortizationExpense
                                ?? throw new FixedAssetException("未找到长期待摊费用摊销科目（6602 下名称含「摊销」的末级科目），请在「折旧凭证设置」中指定。");
                    var credit = accountsById.GetValueOrDefault(category.SubjectAccountId)
                                 ?? throw new FixedAssetException("长期待摊费用类别未设置有效的资产科目，请在「资产类别设置」中补充。");
                    EnsureUsable(credit, accountsById);
                    EnsureUsable(debit, accountsById);
                    return (debit.Id, credit.Id);
                }

                default:
                {
                    var debit = resolved.DepreciationExpense
                                ?? throw new FixedAssetException("未找到折旧费用科目（6602 下名称含「折旧」的末级科目），请在「折旧凭证设置」中指定。");
                    var credit = resolved.Depreciation
                                 ?? throw new FixedAssetException("未找到「累计折旧」科目（1602 开头的末级科目），请在「折旧凭证设置」中指定。");
                    EnsureUsable(credit, accountsById);
                    EnsureUsable(debit, accountsById);
                    if (debit.Id == credit.Id)
                    {
                        throw new FixedAssetException("折旧费用科目与累计折旧科目不能相同，请在「折旧凭证设置」中分别指定。");
                    }

                    return (debit.Id, credit.Id);
                }
            }
        }

        private static void EnsureUsable(Account account, IReadOnlyDictionary<Guid, Account> accountsById)
        {
            if (!accountsById.ContainsKey(account.Id))
            {
                throw new FixedAssetException($"科目「{account.Code} {account.Name}」不存在。");
            }

            if (!account.IsLeaf)
            {
                throw new FixedAssetException($"科目「{account.Code} {account.Name}」不是末级科目，不能用于记账。");
            }

            if (!account.IsEnabled)
            {
                throw new FixedAssetException($"科目「{account.Code} {account.Name}」已停用，不能用于记账。");
            }
        }

        private static Account? Pick(Guid? configured, Account? fallback, IReadOnlyDictionary<Guid, Account> accountsById)
            => configured is { } id && accountsById.TryGetValue(id, out var account) ? account : fallback;

        private static Account? AutoByPrefix(IReadOnlyDictionary<Guid, Account> accountsById, string prefix, string keyword)
        {
            var candidates = accountsById.Values
                .Where(a => a.IsLeaf && a.IsEnabled && a.Code.StartsWith(prefix, StringComparison.Ordinal))
                .OrderBy(a => a.Code, StringComparer.Ordinal)
                .ToList();
            return candidates.FirstOrDefault(a => a.Name.Contains(keyword, StringComparison.Ordinal)) ?? candidates.FirstOrDefault();
        }

        /// <summary>按名称找损益类费用科目（排除「累计折旧 / 累计摊销」这类资产备抵科目）。</summary>
        private static Account? AutoExpenseByName(IReadOnlyDictionary<Guid, Account> accountsById, string keyword)
            => accountsById.Values
                .Where(a => a.IsLeaf
                            && a.IsEnabled
                            && a.Category == AccountCategory.ProfitAndLoss
                            && a.Name.Contains(keyword, StringComparison.Ordinal)
                            && !a.Name.Contains("累计", StringComparison.Ordinal))
                .OrderBy(a => a.Code, StringComparer.Ordinal)
                .FirstOrDefault();

        private static string? Text(IReadOnlyDictionary<Guid, Account> accountsById, Guid? id)
            => id is { } value && accountsById.TryGetValue(value, out var account)
                ? $"{account.Code} {account.Name}"
                : null;

        private static void ValidateAccount(IReadOnlyDictionary<Guid, Account> accountsById, Guid? id, string roleName)
        {
            if (id is not { } value || value == Guid.Empty)
            {
                return;
            }

            if (!accountsById.TryGetValue(value, out var account))
            {
                throw new FixedAssetException($"所选{roleName}不存在。");
            }

            if (!account.IsLeaf)
            {
                throw new FixedAssetException($"所选{roleName}「{account.Code} {account.Name}」不是末级科目，不能用于记账。");
            }
        }

        private static ChangeVoucherEntryDto Entry(string summary, Guid accountId, IReadOnlyDictionary<Guid, Account> accountsById, decimal debit = 0m, decimal credit = 0m)
            => new()
            {
                Summary = summary,
                AccountId = accountId,
                AccountText = Text(accountsById, accountId == Guid.Empty ? null : accountId) ?? string.Empty,
                Debit = debit,
                Credit = credit,
            };

        private static void Accumulate(IDictionary<Guid, decimal> target, Guid accountId, decimal amount)
            => target[accountId] = target.TryGetValue(accountId, out var current) ? current + amount : amount;

        private static decimal ParseAmount(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return 0m;
            }

            var cleaned = text.Trim().Replace(",", string.Empty).Replace("￥", string.Empty).Replace("¥", string.Empty);
            return decimal.TryParse(cleaned, NumberStyles.Number, CultureInfo.InvariantCulture, out var value)
                ? value
                : throw new FormatException();
        }

        private static DateOnly PeriodEndDate(int period)
        {
            var year = period / 100;
            var month = period % 100;
            return new DateOnly(year, month, DateTime.DaysInMonth(year, month));
        }

        /// <summary>加载账套内未删除的凭证（按 Id 索引），用于回填字号与自愈判断。</summary>
        private async Task<IReadOnlyDictionary<Guid, Voucher>> LoadVouchersByIdAsync(Guid accountSetId, CancellationToken cancellationToken)
        {
            var vouchers = await _voucherRepository.GetAllAsync(accountSetId, cancellationToken);
            return vouchers.Where(v => v.DeletedAt is null).ToDictionary(v => v.Id, v => v);
        }

        /// <summary>凭证被删除后清空变更记录上的关联，避免永久锁死。</summary>
        private async Task ClearStaleVouchersAsync(
            IReadOnlyList<FixedAssetChange> changes,
            IReadOnlyDictionary<Guid, Voucher> vouchersById,
            CancellationToken cancellationToken)
        {
            var existing = vouchersById.Keys.ToHashSet();
            var stale = changes.Where(c => c.ClearStaleVoucher(existing)).ToList();
            if (stale.Count == 0)
            {
                return;
            }

            foreach (var change in stale)
            {
                _assetRepository.Update(change);
            }

            await _assetRepository.SaveChangesAsync(cancellationToken);
        }

        private static string? VoucherTextOf(Guid? voucherId, IReadOnlyDictionary<Guid, Voucher> vouchersById)
            => voucherId is { } id && vouchersById.TryGetValue(id, out var voucher)
                ? $"{voucher.Word}-{voucher.Number}"
                : null;

        private async Task EnsureAccountSetExistsAsync(Guid accountSetId, CancellationToken cancellationToken)
        {
            if (accountSetId == Guid.Empty || await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken) is null)
            {
                throw new FixedAssetException("指定的账套不存在。");
            }
        }

        private async Task<IReadOnlyDictionary<Guid, Account>> LoadAccountsByIdAsync(Guid accountSetId, CancellationToken cancellationToken)
        {
            // 必须带科目设置加载：折旧凭证按部门 / 项目归集时要读 AssistTypes 判断能否挂辅助核算。
            var accounts = await _accountRepository.GetAllWithSettingsAsync(accountSetId, cancellationToken);
            return accounts.ToDictionary(a => a.Id, a => a);
        }
    }
}
