using YunCai.Modules.Accounting.Application;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Assist.Domain;
using YunCai.Modules.Assist.Infrastructure;
using YunCai.Modules.FixedAssets.Application;
using YunCai.Modules.FixedAssets.Domain;
using YunCai.Modules.FixedAssets.Infrastructure;
using YunCai.Modules.Vouchers.Application;
using YunCai.Modules.Vouchers.Domain;
using YunCai.Modules.Vouchers.Infrastructure;
using YunCai.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace YunCai.Tests.FixedAssets;

/// <summary>
/// 资产域 P0 新增行为测试（设计-资产域P0任务拆解）：
/// #8 结账期间保护与期间校验、#11 变动单闭环（调拨 / 停用 / 启用 / 方法 / 年限）、
/// #12 双倍余额递减 / 年数总和 / 工作量法、#13 折旧凭证按部门辅助归集、
/// #15 盘点闭环（生成 → 录入 → 完成 → 盘盈建卡 / 盘亏清理）、#16 折旧汇总表与资产变动表口径。
/// </summary>
public sealed class FixedAssetP0Tests : IDisposable
{
    private readonly SqliteTestContext _db = new();
    private readonly AccountSet _accountSet;
    private readonly Account _assetAccount;
    private readonly Account _accumulatedAccount;
    private readonly Account _expenseAccount;
    private readonly FixedAssetService _service;

    public FixedAssetP0Tests()
    {
        _accountSet = _db.AddAccountSet("资产P0测试账套");
        _assetAccount = _db.AddAccount(_accountSet, "160101", "固定资产");
        _accumulatedAccount = _db.AddAccount(_accountSet, "160201", "累计折旧");
        _expenseAccount = _db.AddAccount(_accountSet, "660201", "折旧费");

        var accountRepository = new AccountRepository(_db.Context);
        var voucherRepository = new VoucherRepository(_db.Context);
        var voucherService = new VoucherService(
            new AccountSetRepository(_db.Context),
            accountRepository,
            new AssistItemRepository(_db.Context),
            voucherRepository,
            new AccountAssistGuard());
        _service = new FixedAssetService(
            new AccountSetRepository(_db.Context),
            new FixedAssetRepository(_db.Context),
            accountRepository,
            voucherRepository,
            voucherService,
            new FixedAssetExportBuilder());
    }

    public void Dispose() => _db.Dispose();

    // —— 种子助手 ——

    private async Task<FixedAssetCategoryDto> SeedCategoryAsync(
        string code = "01",
        int months = 60,
        decimal residualRate = 0m,
        DepreciationMethod method = DepreciationMethod.StraightLine)
    {
        var dto = await _service.CreateCategoryAsync(_accountSet.Id, new SaveFixedAssetCategoryRequest
        {
            Code = code,
            Name = "电子设备",
            Method = (int)method,
            Attr = (int)FixedAssetAttr.Fixed,
            SubjectAccountId = _assetAccount.Id,
            Months = months,
            ResidualRate = residualRate,
        });
        _db.DetachAll();
        return dto;
    }

    private async Task<FixedAssetDto> SeedAssetAsync(
        Guid categoryId,
        string code,
        decimal originValue,
        DateOnly startDate,
        string? dept = "行政部",
        decimal? totalWorkload = null,
        DepreciationMethod? methodOverride = null,
        int? monthsOverride = null,
        Guid? deptAssistItemId = null)
    {
        var dto = await _service.CreateAssetAsync(_accountSet.Id, new SaveFixedAssetRequest
        {
            Code = code,
            CategoryId = categoryId,
            Name = "联想笔记本",
            Dept = dept,
            StartDate = startDate,
            OriginValue = originValue,
            TotalWorkload = totalWorkload,
            MethodOverride = methodOverride,
            MonthsOverride = monthsOverride,
            DeptAssistItemId = deptAssistItemId,
        });
        _db.DetachAll();
        return dto;
    }

    private Task<FixedAsset> LoadAssetAsync(Guid id)
        => _db.Context.FixedAssets.AsNoTracking().SingleAsync(a => a.Id == id);

    /// <summary>逐月结转 + 结账到目标期间（复刻生产推进路径，参考 VoucherLifecycleTests）。
    /// 注意须从库里取跟踪实例：种子助手 DetachAll 后字段引用已脱离跟踪，直接改不会落库。</summary>
    private void CloseThrough(int year, int month)
    {
        var target = year * 100 + month;
        var tracked = _db.Context.AccountSets.Single(s => s.Id == _accountSet.Id);
        for (var (y, m) = (tracked.StartYear, tracked.StartMonth); y * 100 + m <= target; (y, m) = m == 12 ? (y + 1, 1) : (y, m + 1))
        {
            tracked.MarkCarried(y, m);
        }

        for (var (y, m) = (tracked.StartYear, tracked.StartMonth); y * 100 + m <= target; (y, m) = m == 12 ? (y + 1, 1) : (y, m + 1))
        {
            tracked.ClosePeriod(y, m);
        }

        _db.Context.SaveChanges();
        _db.DetachAll();
    }

    // —— #12 折旧方法（领域计算） ——

    [Fact]
    public void ComputePeriodDepreciation_DoubleDecliningBalance_FrontAverageAndSwitchBranch()
    {
        // 原值 120000、60 期、无残值：前段 bookNet×2/60；剩余 ≤24 期改平均。
        var asset = FixedAsset.Create(_accountSet.Id, "01-001", Guid.Empty, "设备", null, null,
            new DateOnly(2025, 12, 5), 120000m);
        var profile = new FixedAsset.DepreciationProfile(DepreciationMethod.DoubleDecliningBalance, 60, 0m, null);

        var first = asset.ComputePeriodDepreciation(profile, 120000m, 0);
        Assert.Equal(4000.00m, first);

        asset.AdjustAccumulatedDepreciation(84000m, 120000m);
        var at35 = asset.ComputePeriodDepreciation(profile, 120000m, 35);
        Assert.Equal(1200.00m, at35); // 剩余 25 期仍在前段：36000×2/60

        var at36 = asset.ComputePeriodDepreciation(profile, 120000m, 36);
        Assert.Equal(1500.00m, at36); // 剩余 24 期入后段：36000/24

        var at40 = asset.ComputePeriodDepreciation(profile, 120000m, 40);
        Assert.Equal(1800.00m, at40); // 后段：剩余 20 期平均 36000/20
    }

    [Fact]
    public void ComputePeriodDepreciation_SumOfYearsDigits_YearRates()
    {
        // 原值 120000、残值率 10%、5 年：年折旧率 5/15、4/15、1/15。
        var asset = FixedAsset.Create(_accountSet.Id, "01-002", Guid.Empty, "设备", null, null,
            new DateOnly(2025, 12, 5), 120000m);
        var profile = new FixedAsset.DepreciationProfile(DepreciationMethod.SumOfYearsDigits, 60, 10m, null);
        var baseAmount = asset.DepreciableBase(10m); // 108000

        Assert.Equal(3000.00m, asset.ComputePeriodDepreciation(profile, baseAmount, 0));   // 第 1 年
        Assert.Equal(2400.00m, asset.ComputePeriodDepreciation(profile, baseAmount, 12));  // 第 2 年
        Assert.Equal(600.00m, asset.ComputePeriodDepreciation(profile, baseAmount, 48));   // 第 5 年
        Assert.Equal(0m, asset.ComputePeriodDepreciation(profile, baseAmount, 60));        // 提足后
    }

    [Fact]
    public void ComputePeriodDepreciation_Workload_UnitRateAndMissingGuards()
    {
        var asset = FixedAsset.Create(_accountSet.Id, "01-003", Guid.Empty, "设备", null, null,
            new DateOnly(2025, 12, 5), 120000m);
        var profile = new FixedAsset.DepreciationProfile(DepreciationMethod.Workload, 60, 10m, 10800m);
        var baseAmount = asset.DepreciableBase(10m); // 108000，单价 = 10 元/小时

        Assert.Equal(1000.00m, asset.ComputePeriodDepreciation(profile, baseAmount, 0, 100m));

        var ex = Assert.Throws<InvalidOperationException>(
            () => asset.ComputePeriodDepreciation(profile, baseAmount, 0, 0m));
        Assert.Contains("请先录入本期工作量", ex.Message);

        var noTotal = new FixedAsset.DepreciationProfile(DepreciationMethod.Workload, 60, 10m, null);
        Assert.Contains("预计总工作量", Assert
            .Throws<InvalidOperationException>(() => asset.ComputePeriodDepreciation(noTotal, baseAmount, 0, 100m)).Message);
    }

    // —— #8 结账保护与期间校验 ——

    [Fact]
    public async Task DepreciatePeriod_ClosedPeriod_RejectedAndCardsUnchanged()
    {
        var category = await SeedCategoryAsync(months: 60);
        var asset = await SeedAssetAsync(category.Id, "01-001", 120000m, new DateOnly(2025, 12, 5));
        CloseThrough(2026, 1);

        var ex = await Assert.ThrowsAsync<FixedAssetException>(
            () => _service.DepreciatePeriodAsync(_accountSet.Id, 202601));

        Assert.Contains("已结账", ex.Message);
        Assert.Contains("反结账", ex.Message);
        var reloaded = await LoadAssetAsync(asset.Id);
        Assert.Equal(0m, reloaded.AccumulatedDepreciation);
        Assert.Equal(0, reloaded.LastDepreciatedPeriod);
    }

    [Fact]
    public async Task UpdateAsset_ClosedPeriod_RejectedAndCardUnchanged()
    {
        var category = await SeedCategoryAsync();
        var asset = await SeedAssetAsync(category.Id, "01-002", 120000m, new DateOnly(2025, 12, 5));
        CloseThrough(2026, 1);

        var ex = await Assert.ThrowsAsync<FixedAssetException>(
            () => _service.UpdateAssetAsync(_accountSet.Id, asset.Id, new SaveFixedAssetRequest
            {
                Code = "01-002",
                CategoryId = category.Id,
                Name = "联想笔记本",
                Dept = "行政部",
                StartDate = new DateOnly(2025, 12, 5),
                OriginValue = 99999m,
                Period = 202601,
            }));

        Assert.Contains("已结账", ex.Message);
        Assert.Equal(120000m, (await LoadAssetAsync(asset.Id)).OriginValue);
    }

    [Fact]
    public async Task ImportAssets_ClosedPeriod_Rejected()
    {
        var category = await SeedCategoryAsync();
        await SeedAssetAsync(category.Id, "01-003", 120000m, new DateOnly(2025, 12, 5));
        CloseThrough(2026, 1);

        var ex = await Assert.ThrowsAsync<FixedAssetException>(
            () => _service.ImportAssetsAsync(
                _accountSet.Id,
                [new FixedAssetImportRow
                {
                    Code = "01-003",
                    CategoryCode = category.Code,
                    Name = "联想笔记本",
                    StartDate = "2025-12-05",
                    OriginValue = "150000",
                }],
                202601));

        Assert.Contains("已结账", ex.Message);
        Assert.Equal(120000m, _db.Context.FixedAssets.AsNoTracking().Single(a => a.Code == "01-003").OriginValue);
    }

    [Fact]
    public async Task RecordWorkload_InvalidMonth_RejectedWithChineseMessage()
    {
        var category = await SeedCategoryAsync(method: DepreciationMethod.Workload);
        var asset = await SeedAssetAsync(category.Id, "01-004", 120000m, new DateOnly(2025, 12, 5), totalWorkload: 10800m);

        var ex = await Assert.ThrowsAsync<FixedAssetException>(
            () => _service.RecordWorkloadAsync(_accountSet.Id, asset.Id, new RecordAssetWorkloadRequest
            {
                Period = 202613,
                Workload = 100m,
            }));

        Assert.Contains("无效", ex.Message);
    }

    // —— #11 变动单闭环 ——

    [Fact]
    public async Task ChangeOrder_DeptTransferThenDisableThenEnable()
    {
        var category = await SeedCategoryAsync(months: 60);
        var asset = await SeedAssetAsync(category.Id, "01-005", 120000m, new DateOnly(2025, 12, 5));

        // 部门调拨：卡片部门切换并留痕。
        await _service.CreateChangeAsync(_accountSet.Id, new CreateAssetChangeRequest
        {
            AssetId = asset.Id,
            Kind = FixedAssetChangeKind.DeptTransfer,
            Period = 202602,
            NewDept = "研发部",
        });
        _db.DetachAll();
        Assert.Equal("研发部", (await LoadAssetAsync(asset.Id)).Dept);

        // 停用：本期不计提。
        await _service.CreateChangeAsync(_accountSet.Id, new CreateAssetChangeRequest
        {
            AssetId = asset.Id,
            Kind = FixedAssetChangeKind.Disable,
            Period = 202602,
        });
        _db.DetachAll();
        var disabled = await _service.DepreciatePeriodAsync(_accountSet.Id, 202602);
        Assert.Equal(0, disabled.DepreciatedCount);
        Assert.Equal(0m, (await LoadAssetAsync(asset.Id)).AccumulatedDepreciation);

        // 启用：恢复计提，双倍前 60 期口径下 SL 月额 = 120000/60 = 2000。
        await _service.CreateChangeAsync(_accountSet.Id, new CreateAssetChangeRequest
        {
            AssetId = asset.Id,
            Kind = FixedAssetChangeKind.Enable,
            Period = 202603,
        });
        _db.DetachAll();
        var enabled = await _service.DepreciatePeriodAsync(_accountSet.Id, 202603);
        Assert.Equal(1, enabled.DepreciatedCount);
        Assert.Equal(2000m, (await LoadAssetAsync(asset.Id)).AccumulatedDepreciation);

        // 变动单列表：三条，按时间倒序，快照与类型文本齐全。
        var orders = await _service.GetChangeOrdersAsync(_accountSet.Id, asset.Id);
        Assert.Equal(3, orders.Count);
        Assert.Equal("启用", orders[0].KindText);
        Assert.Equal("停用", orders[1].KindText);
        Assert.Contains("研发部", orders[2].Snapshot);
    }

    [Fact]
    public async Task ChangeOrder_LocationAndOccupantTransfer_KeepsOtherCardFields()
    {
        var category = await SeedCategoryAsync(months: 60);
        var asset = await SeedAssetAsync(category.Id, "01-006", 120000m, new DateOnly(2025, 12, 5));

        // 先补齐实物字段：存放地点 / 责任人 / 使用人。
        await _service.UpdateAssetAsync(_accountSet.Id, asset.Id, new SaveFixedAssetRequest
        {
            Code = "01-006",
            CategoryId = category.Id,
            Name = "联想笔记本",
            Dept = "行政部",
            Location = "3楼财务室",
            Manager = "张三",
            Occupant = "李四",
            StartDate = new DateOnly(2025, 12, 5),
            OriginValue = 120000m,
        });
        _db.DetachAll();

        // 存放地点调拨：只换地点，部门 / 责任人 / 使用人原样保留。
        await _service.CreateChangeAsync(_accountSet.Id, new CreateAssetChangeRequest
        {
            AssetId = asset.Id,
            Kind = FixedAssetChangeKind.LocationTransfer,
            Period = 202602,
            NewLocation = "5楼档案室",
        });
        _db.DetachAll();
        var moved = await LoadAssetAsync(asset.Id);
        Assert.Equal("5楼档案室", moved.Location);
        Assert.Equal("行政部", moved.Dept);
        Assert.Equal("张三", moved.Manager);
        Assert.Equal("李四", moved.Occupant);

        // 使用人变更：只换使用人，存放地点与责任人不受影响。
        await _service.CreateChangeAsync(_accountSet.Id, new CreateAssetChangeRequest
        {
            AssetId = asset.Id,
            Kind = FixedAssetChangeKind.OccupantChange,
            Period = 202603,
            NewOccupant = "王五",
        });
        _db.DetachAll();
        var reassigned = await LoadAssetAsync(asset.Id);
        Assert.Equal("王五", reassigned.Occupant);
        Assert.Equal("5楼档案室", reassigned.Location);
        Assert.Equal("张三", reassigned.Manager);

        // 实物口径变动不参与折旧：未计提过则累计折旧仍为 0。
        Assert.Equal(0m, reassigned.AccumulatedDepreciation);

        // 变动单留痕：类型文本与快照齐全（按创建时间倒序）。
        var orders = await _service.GetChangeOrdersAsync(_accountSet.Id, asset.Id);
        Assert.Equal(2, orders.Count);
        Assert.Equal("使用人变更", orders[0].KindText);
        Assert.Contains("王五", orders[0].Snapshot);
        Assert.Equal("存放地点调拨", orders[1].KindText);
        Assert.Contains("5楼档案室", orders[1].Snapshot);

        // 这两类变动只调整卡片口径，不产生账务凭证。
        foreach (var order in orders)
        {
            await Assert.ThrowsAsync<FixedAssetException>(() => _service.GenerateChangeVoucherAsync(
                _accountSet.Id, order.ChangeId, new GenerateChangeVoucherRequest()));
        }
    }

    [Fact]
    public async Task ChangeOrder_MethodAndLifeChange_AffectNextDepreciation()
    {
        var category = await SeedCategoryAsync(months: 60);
        // 把类别净残值率调到 5%：SL 月额 = 120000×0.95/60 = 1900。
        await _service.UpdateCategoryAsync(_accountSet.Id, category.Id, new SaveFixedAssetCategoryRequest
        {
            Code = category.Code,
            Name = category.Name,
            Method = (int)category.Method,
            Attr = (int)FixedAssetAttr.Fixed,
            SubjectAccountId = _assetAccount.Id,
            Months = 60,
            ResidualRate = 5m,
        });
        _db.DetachAll();
        var asset = await SeedAssetAsync(category.Id, "01-006", 120000m, new DateOnly(2025, 12, 10));

        await _service.DepreciatePeriodAsync(_accountSet.Id, 202601);
        _db.DetachAll();

        // 年限变更：60 → 57 期（覆盖卡片口径），下期按新剩余重摊。
        await _service.CreateChangeAsync(_accountSet.Id, new CreateAssetChangeRequest
        {
            AssetId = asset.Id,
            Kind = FixedAssetChangeKind.ServiceLifeChange,
            Period = 202602,
            NewMonths = 57,
        });
        _db.DetachAll();

        // 方法变更：切到双倍余额递减，下期 bookNet×2/57。
        await _service.CreateChangeAsync(_accountSet.Id, new CreateAssetChangeRequest
        {
            AssetId = asset.Id,
            Kind = FixedAssetChangeKind.MethodChange,
            Period = 202602,
            NewMethod = DepreciationMethod.DoubleDecliningBalance,
        });
        _db.DetachAll();

        var result = await _service.DepreciatePeriodAsync(_accountSet.Id, 202602);
        Assert.Equal(1, result.DepreciatedCount);
        var after = await LoadAssetAsync(asset.Id);
        var bookNet = after.OriginValue - 1900m;
        Assert.Equal(1900m + decimal.Round(bookNet * 2m / 57m, 2), after.AccumulatedDepreciation);
    }

    [Fact]
    public async Task CreateChangeAsync_PeriodMissing_UsesRequestMonthAndRejectsClosed()
    {
        var category = await SeedCategoryAsync();
        var asset = await SeedAssetAsync(category.Id, "01-007", 120000m, new DateOnly(2025, 12, 5));
        CloseThrough(2026, 1);

        var ex = await Assert.ThrowsAsync<FixedAssetException>(
            () => _service.CreateChangeAsync(_accountSet.Id, new CreateAssetChangeRequest
            {
                AssetId = asset.Id,
                Kind = FixedAssetChangeKind.OriginValueAdjust,
                Period = 202601,
                NewOriginValue = 150000m,
            }));
        Assert.Contains("已结账", ex.Message);
        Assert.Equal(120000m, (await LoadAssetAsync(asset.Id)).OriginValue);
    }

    // —— #10 导入回导一致性 ——

    [Fact]
    public async Task ImportAssets_SameValuesTwice_WritesNoRedundantChanges()
    {
        var category = await SeedCategoryAsync();
        await SeedAssetAsync(category.Id, "01-008", 120000m, new DateOnly(2025, 12, 5));
        var before = _db.Context.FixedAssetChanges.AsNoTracking().Count();

        // 模拟导出回导：值全部不变的整表导入。
        var result = await _service.ImportAssetsAsync(_accountSet.Id,
            [
                new FixedAssetImportRow
                {
                    Code = "01-008",
                    CategoryCode = category.Code,
                    Name = "联想笔记本",
                    Dept = "行政部",
                    StartDate = "2025-12-05",
                    OriginValue = "120000",
                },
            ]);

        Assert.Equal(1, result.Updated);
        Assert.Empty(result.Failures);
        var after = _db.Context.FixedAssetChanges.AsNoTracking().Count();
        Assert.Equal(before, after); // 无差异不写变更记录（原「原值调 0」问题已修复）
    }

    [Fact]
    public async Task ImportAssets_OriginChanged_WritesAdjustmentAndRecalcMonth()
    {
        var category = await SeedCategoryAsync(months: 60);
        var asset = await SeedAssetAsync(category.Id, "01-009", 120000m, new DateOnly(2025, 12, 5));
        await _service.DepreciatePeriodAsync(_accountSet.Id, 202601); // SL 月额 = 120000/60 = 2000
        _db.DetachAll();

        var result = await _service.ImportAssetsAsync(_accountSet.Id,
            [
                new FixedAssetImportRow
                {
                    Code = "01-009",
                    CategoryCode = category.Code,
                    Name = "联想笔记本",
                    Dept = "行政部",
                    StartDate = "2025-12-05",
                    OriginValue = "150000",
                    AccumulatedDepreciation = "2000",
                },
            ]);
        _db.DetachAll();

        Assert.Equal(1, result.Updated);
        var adjusted = await LoadAssetAsync(asset.Id);
        Assert.Equal(150000m, adjusted.OriginValue);
        var originChange = _db.Context.FixedAssetChanges.AsNoTracking()
            .Single(c => c.AssetId == asset.Id && c.Kind == FixedAssetChangeKind.OriginValueAdjust);
        Assert.Equal(30000m, originChange.Amount);

        // 下期按新口径重摊：剩余 = 150000 − 2000，剩余期数 59。
        await _service.DepreciatePeriodAsync(_accountSet.Id, 202602);
        var after = await LoadAssetAsync(asset.Id);
        Assert.Equal(2000m + decimal.Round(148000m / 59m, 2), after.AccumulatedDepreciation);
    }

    // —— #13 部门辅助归集 + 防重复生成 ——

    [Fact]
    public async Task GenerateDepreciationVoucher_ByDepartment_SplitsDebitsWithAssist()
    {
        var category = await SeedCategoryAsync(months: 60);
        // 费用科目挂「部门」辅助核算（非必填），账套同步启用部门类别。
        var trackedAccount = await _db.Context.Accounts.SingleAsync(a => a.Id == _expenseAccount.Id);
        trackedAccount.SetAssistTypes([(AssistType.Department, false)]);
        var trackedSet = await _db.Context.AccountSets.SingleAsync(s => s.Id == _accountSet.Id);
        trackedSet.SetEnabledAssistTypes(trackedSet.EnabledAssistTypeList().Append(AssistType.Department));
        var rdItem = AssistItem.Create(_accountSet.Id, AssistType.Department, "01", "研发部");
        _db.Context.AssistItems.Add(rdItem);
        await _db.Context.SaveChangesAsync();
        _db.DetachAll();

        await _service.SaveVoucherSettingAsync(_accountSet.Id, new SaveFixedAssetVoucherSettingRequest
        {
            DepreciationExpenseAccountId = _expenseAccount.Id,
            DepreciationAccountId = _accumulatedAccount.Id,
            DepreciationAssistDimension = (int)AssistType.Department,
        });
        _db.DetachAll();

        // 两张卡：行政部（无档案，月额 2000）、研发部（挂档案，月额 1000）。
        await SeedAssetAsync(category.Id, "01-010", 120000m, new DateOnly(2025, 12, 5), dept: "行政部");
        await SeedAssetAsync(category.Id, "01-011", 60000m, new DateOnly(2025, 12, 5), dept: "研发部", deptAssistItemId: rdItem.Id);
        await _service.DepreciatePeriodAsync(_accountSet.Id, 202601);
        _db.DetachAll();

        var info = await _service.GenerateDepreciationVoucherAsync(_accountSet.Id,
            new GenerateDepreciationVoucherRequest { Period = 202601, Preparer = "张三" });
        Assert.True(info.Generated);

        var entries = await _db.Context.VoucherEntries.AsNoTracking()
            .Where(e => e.VoucherId == info.VoucherId).ToListAsync();
        var debits = entries.Where(e => e.Debit > 0m).ToList();
        Assert.Equal(2, debits.Count); // 按部门拆两行借方
        var rdDebit = debits.Single(e => e.Summary.Contains("研发部"));
        Assert.Equal(1000m, rdDebit.Debit);
        Assert.Equal(2000m, debits.Single(e => !e.Summary.Contains("研发部")).Debit);
        var entryIds = debits.Select(e => e.Id).ToList();
        var assists = await _db.Context.VoucherEntryAssists.AsNoTracking()
            .Where(a => entryIds.Contains(a.VoucherEntryId)).ToListAsync();
        Assert.Single(assists); // 仅研发部行挂辅助档案
        Assert.Equal(rdItem.Id, assists[0].AssistItemId);
        Assert.Contains(entries, e => e.Credit == 3000m); // 贷方仍合并一行

        // 再次生成 → 拒绝（防重复提交）。
        _db.DetachAll();
        var ex = await Assert.ThrowsAsync<FixedAssetException>(
            () => _service.GenerateDepreciationVoucherAsync(_accountSet.Id,
                new GenerateDepreciationVoucherRequest { Period = 202601, Preparer = "张三" }));
        Assert.Contains("已生成", ex.Message);
    }

    [Fact]
    public async Task GenerateDepreciationVoucher_AfterVoucherDeleted_SelfHealsToNotGenerated()
    {
        var category = await SeedCategoryAsync(months: 60);
        await SeedAssetAsync(category.Id, "01-012", 120000m, new DateOnly(2025, 12, 5));
        await _service.DepreciatePeriodAsync(_accountSet.Id, 202601);
        _db.DetachAll();
        var info = await _service.GenerateDepreciationVoucherAsync(_accountSet.Id,
            new GenerateDepreciationVoucherRequest { Period = 202601, Preparer = "张三" });
        var voucherId = info.VoucherId!.Value;

        // 删除凭证后状态回显应为未生成，且变更记录关联被清空。
        var voucher = await _db.Context.Vouchers.SingleAsync(v => v.Id == voucherId);
        voucher.SoftDelete(DateTimeOffset.UtcNow);
        await _db.Context.SaveChangesAsync();
        _db.DetachAll();

        var recheck = await _service.GetDepreciationVoucherInfoAsync(_accountSet.Id, 202601);
        Assert.False(recheck.Generated);
        Assert.True(recheck.ChangeCount > 0);
        var linked = await _db.Context.FixedAssetChanges.AsNoTracking()
            .CountAsync(c => c.AccountSetId == _accountSet.Id && c.Kind == FixedAssetChangeKind.Depreciation
                             && c.Period == 202601 && c.VoucherId != null);
        Assert.Equal(0, linked);

        // 允许重新生成。
        _db.DetachAll();
        var again = await _service.GenerateDepreciationVoucherAsync(_accountSet.Id,
            new GenerateDepreciationVoucherRequest { Period = 202601, Preparer = "张三" });
        Assert.True(again.Generated);
    }

    // —— #15 盘点闭环 ——

    [Fact]
    public async Task Inventory_FullFlow_GainCreatesCard_LossClearsAsset()
    {
        var category = await SeedCategoryAsync(months: 60);
        var kept = await SeedAssetAsync(category.Id, "01-013", 120000m, new DateOnly(2025, 12, 5));
        var lost = await SeedAssetAsync(category.Id, "01-014", 60000m, new DateOnly(2025, 12, 5));

        var inventory = await _service.CreateInventoryAsync(_accountSet.Id, new CreateAssetInventoryRequest
        {
            Title = "2026-01 年度盘点",
            Period = 202601,
        });
        Assert.Equal(2, inventory.LineCount);
        Assert.All(inventory.Lines, l => Assert.Equal(1, l.Result)); // 全部未盘
        _db.DetachAll();

        var detail = (await _service.GetInventoryAsync(_accountSet.Id, inventory.Id))!;
        var keptLine = detail.Lines.Single(l => l.Code == "01-013");
        var lostLine = detail.Lines.Single(l => l.Code == "01-014");
        await _service.UpdateInventoryLineAsync(_accountSet.Id, inventory.Id, keptLine.Id,
            new UpdateInventoryLineRequest { Result = 2, Note = "完好" });
        _db.DetachAll();
        await _service.UpdateInventoryLineAsync(_accountSet.Id, inventory.Id, lostLine.Id,
            new UpdateInventoryLineRequest { Result = 3, Note = "实物缺失" });
        _db.DetachAll();
        var gain = await _service.AddInventoryGainAsync(_accountSet.Id, inventory.Id,
            new AddInventoryGainCandidateRequest { Name = "闲置显示器", Dept = "行政部" });
        _db.DetachAll();
        var gainLine = gain.Lines.Single(l => l.Name == "闲置显示器");
        Assert.Equal(4, gainLine.Result);

        // 未处理的差异会阻止完成盘点。
        var notReady = await Assert.ThrowsAsync<FixedAssetException>(
            () => _service.FinishInventoryAsync(_accountSet.Id, inventory.Id));
        Assert.Contains("差异", notReady.Message);

        // 盘亏处理：资产清理 + 清理变更记录。
        var lossResult = await _service.ProcessInventoryDiffsAsync(_accountSet.Id, inventory.Id,
            new ProcessInventoryDiffRequest { LineIds = [lostLine.Id] });
        Assert.Equal(1, lossResult.Handled);
        Assert.Equal(FixedAssetStatus.Cleared, (await LoadAssetAsync(lost.Id)).Status);
        _db.DetachAll();

        // 盘盈处理：建卡 + 新增留痕。
        var gainResult = await _service.ProcessInventoryDiffsAsync(_accountSet.Id, inventory.Id,
            new ProcessInventoryDiffRequest { LineIds = [gainLine.Id], CategoryId = category.Id, OriginValue = 3000m });
        Assert.Equal(1, gainResult.Handled);
        var cards = await _service.GetAssetsAsync(_accountSet.Id, null);
        Assert.Contains(cards, a => a.Name == "闲置显示器" && a.OriginValue == 3000m);
        Assert.Contains(_db.Context.FixedAssetChanges.AsNoTracking(),
            c => c.Kind == FixedAssetChangeKind.Add && c.AssetId != kept.Id && c.AssetId != lost.Id);
        _db.DetachAll();

        var finished = await _service.FinishInventoryAsync(_accountSet.Id, inventory.Id);
        Assert.Equal(2, finished.Status); // 已完成
        _db.DetachAll();

        // 完成后明细不可再改。
        var ex = await Assert.ThrowsAsync<FixedAssetException>(
            () => _service.UpdateInventoryLineAsync(_accountSet.Id, inventory.Id, keptLine.Id,
                new UpdateInventoryLineRequest { Result = 2 }));
        Assert.Contains("已完成", ex.Message);
    }

    // —— #16 报表口径 ——

    [Fact]
    public async Task DepreciationSummary_TotalMatchesLedger()
    {
        var category = await SeedCategoryAsync(months: 60);
        await SeedAssetAsync(category.Id, "01-015", 120000m, new DateOnly(2025, 12, 5), dept: "行政部");
        await SeedAssetAsync(category.Id, "01-016", 60000m, new DateOnly(2025, 12, 5), dept: "研发部");
        await _service.DepreciatePeriodAsync(_accountSet.Id, 202601);
        _db.DetachAll();

        var summary = await _service.GetDepreciationSummaryAsync(_accountSet.Id, 202601, byCategory: false);
        var ledger = await _service.GetDepreciationLedgerAsync(_accountSet.Id, 202601);

        Assert.Equal(2, summary.Count); // 两个部门各一行
        Assert.Equal(
            ledger.Sum(r => r.PeriodDepreciation),
            summary.Sum(r => r.PeriodDepreciation));
        Assert.Equal(
            ledger.Sum(r => r.TotalAccumulated),
            summary.Sum(r => r.TotalAccumulated));
    }

    [Fact]
    public async Task ChangeLedger_CoversAllChangeKinds()
    {
        var category = await SeedCategoryAsync(months: 60);
        var asset = await SeedAssetAsync(category.Id, "01-017", 120000m, new DateOnly(2025, 12, 5));

        await _service.DepreciatePeriodAsync(_accountSet.Id, 202601);
        _db.DetachAll();
        await _service.CreateChangeAsync(_accountSet.Id, new CreateAssetChangeRequest
        {
            AssetId = asset.Id,
            Kind = FixedAssetChangeKind.DeptTransfer,
            Period = 202602,
            NewDept = "研发部",
        });
        _db.DetachAll();

        // 「新增」变更记录的期间 = 起用期间（202512），纳入区间才能看到。
        var rows = await _service.GetChangeLedgerAsync(_accountSet.Id, 202512, 202602);
        Assert.Contains(rows, r => r.KindText == "新增");
        Assert.Contains(rows, r => r.KindText == "每月计提");
        Assert.Contains(rows, r => r.KindText == "部门调拨");
        Assert.All(rows, r => Assert.Matches(@"^\d{4}-\d{2}$", r.Period));
    }

    // —— 账套隔离（新表） ——

    [Fact]
    public async Task NewTables_QueriesAreAccountSetScoped()
    {
        var category = await SeedCategoryAsync();
        var asset = await SeedAssetAsync(category.Id, "01-018", 120000m, new DateOnly(2025, 12, 5));
        await _service.CreateChangeAsync(_accountSet.Id, new CreateAssetChangeRequest
        {
            AssetId = asset.Id,
            Kind = FixedAssetChangeKind.Disable,
            Period = 202601,
        });
        await _service.CreateInventoryAsync(_accountSet.Id, new CreateAssetInventoryRequest
        {
            Title = "盘点",
            Period = 202601,
        });
        _db.DetachAll();

        var other = _db.AddAccountSet("另一账套");
        _db.DetachAll();

        Assert.Empty(await _service.GetChangeOrdersAsync(other.Id));
        Assert.Empty(await _service.GetInventoriesAsync(other.Id));
    }
}
