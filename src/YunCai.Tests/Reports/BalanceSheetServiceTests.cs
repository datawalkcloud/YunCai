using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Reports.Application;
using YunCai.Modules.Reports.Domain;
using YunCai.Modules.Vouchers.Domain;
using YunCai.Modules.Vouchers.Infrastructure;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Reports;

/// <summary>
/// 资产负债表（会企01表）的口径测试：
/// ① 行次归集要同时吃下新旧两套准则编码（AGENTS.md 点名的陷阱：旧 3=权益、新 4=权益，弄错会把权益当成本漏掉）；
/// ② 备抵科目与对应科目同行，靠借-贷净额自动抵减；
/// ③ 未做期末结转时，损益类余额并入「未分配利润」行，保证 资产总计 == 负债 + 所有者权益 恒成立；
/// ④ 只统计已过账凭证，期末取当月月末、年初取本年 1 月 1 日之前。
/// </summary>
public sealed class BalanceSheetServiceTests : IDisposable
{
    private readonly LedgerHarness _h = new();
    private readonly BalanceSheetService _service;

    public BalanceSheetServiceTests()
    {
        _service = new BalanceSheetService(
            new AccountSetRepository(_h.Context),
            new AccountRepository(_h.Context),
            new VoucherRepository(_h.Context));
    }

    public void Dispose() => _h.Dispose();

    private static decimal LineTotal(BalanceSheetDto sheet, Func<int, bool> isOnSide)
        => sheet.Lines.Where(l => isOnSide(l.Line)).Sum(l => l.Ending);

    // —— ① 行次归集 ——

    [Theory]
    [InlineData("3001", 55)] // 旧准则 实收资本
    [InlineData("4001", 55)] // 新准则 实收资本
    [InlineData("3002", 56)] // 旧准则 资本公积
    [InlineData("4002", 56)]
    [InlineData("3101", 59)] // 旧准则 盈余公积
    [InlineData("4101", 59)]
    [InlineData("3103", 60)] // 旧准则 本年利润
    [InlineData("3104", 60)] // 旧准则 利润分配
    [InlineData("4103", 60)]
    [InlineData("4104", 60)]
    [InlineData("3999", 60)] // 未识别权益（如库存股）并入未分配利润，保证总计能配平
    public void MapLine_EquityCodes_OldAndNewStandard_LandOnSameRows(string code, int expectedLine)
    {
        Assert.Equal(expectedLine, BalanceSheetService.MapLine(code, AccountCategory.Equity));
    }

    [Theory]
    [InlineData("1001", 1)]  // 货币资金
    [InlineData("1002", 1)]
    [InlineData("1012", 1)]
    [InlineData("1122", 4)]  // 应收账款
    [InlineData("1231", 4)]  // 坏账准备：与应收同行，靠净额抵减
    [InlineData("112201", 4)] // 明细科目按前四位归集
    [InlineData("1405", 9)]  // 库存商品 → 存货
    [InlineData("1601", 18)] // 固定资产
    [InlineData("1602", 18)] // 累计折旧同行为减项
    [InlineData("1701", 24)] // 无形资产
    [InlineData("1901", 11)]  // 未识别资产 → 其他流动资产
    public void MapLine_AssetCodes_GroupByStandardRows(string code, int expectedLine)
    {
        Assert.Equal(expectedLine, BalanceSheetService.MapLine(code, AccountCategory.Asset));
    }

    [Fact]
    public void MapLine_CostCategory_IsInventoryNotExpense()
    {
        // 旧准则 4=成本：生产成本余额是在产品，必须进资产负债表的存货行，不能被当成损益
        Assert.Equal(9, BalanceSheetService.MapLine("4101", AccountCategory.Cost));
        Assert.Equal(9, BalanceSheetService.MapLine("410101", AccountCategory.Cost));
    }

    [Fact]
    public void MapLine_ResearchExpenditure_IsDevelopmentExpenditureRow()
    {
        // 研发支出不是在产品：单列「开发支出」，不并入存货
        Assert.Equal(25, BalanceSheetService.MapLine("5301", AccountCategory.Cost));
        Assert.Equal(25, BalanceSheetService.MapLine("5301001", AccountCategory.Cost));
    }

    [Theory]
    [InlineData("2001", 32)] // 短期借款
    [InlineData("2202", 35)] // 应付账款
    [InlineData("2211", 37)] // 应付职工薪酬
    [InlineData("2221", 38)] // 应交税费
    [InlineData("2701", 47)] // 长期应付款
    [InlineData("2999", 43)] // 未识别负债 → 其他流动负债
    public void MapLine_LiabilityCodes_GroupByStandardRows(string code, int expectedLine)
    {
        Assert.Equal(expectedLine, BalanceSheetService.MapLine(code, AccountCategory.Liability));
    }

    [Theory]
    [InlineData("6001")]
    [InlineData("5001")] // 旧准则收入编码
    public void MapLine_ProfitAndLossGoesToUndistributedProfit(string code)
    {
        // 未结转的当期损益并入「未分配利润」(60)，结转前后报表口径一致
        Assert.Equal(60, BalanceSheetService.MapLine(code, AccountCategory.ProfitAndLoss));
    }

    [Theory]
    [InlineData(1, "货币资金")]
    [InlineData(9, "存货")]
    [InlineData(38, "应交税费")]
    [InlineData(60, "未分配利润")]
    [InlineData(120, "行次120")] // 未识别行次也要有可读名称，不能是空串
    public void LineName_ReturnsStandardItemNames(int line, string expected)
    {
        Assert.Equal(expected, BalanceSheetService.LineName(line));
    }

    // —— 小企业准则（会小企01表）：行次体系与版式都不同，映射需单独验证 ——

    [Theory]
    [InlineData("1001", AccountCategory.Asset, 1, 1)]      // 货币资金（借方为正）
    [InlineData("1601", AccountCategory.Asset, 18, 1)]     // 固定资产原价
    [InlineData("1602", AccountCategory.Asset, 19, -1)]    // 累计折旧：贷方余额在「减」行以正数展示
    [InlineData("2202", AccountCategory.Liability, 33, -1)]
    [InlineData("4001", AccountCategory.Equity, 48, -1)]   // 实收资本
    [InlineData("4103", AccountCategory.Equity, 51, -1)]   // 本年利润 → 未分配利润
    [InlineData("6301", AccountCategory.ProfitAndLoss, 51, -1)]
    [InlineData("5301", AccountCategory.Cost, 26, 1)]      // 研发支出 → 开发支出
    public void MapSmallBusinessLines_MapsToSmallBusinessRows(
        string code, AccountCategory category, int expectedLine, int expectedSign)
    {
        var mapped = BalanceSheetService.MapSmallBusinessLines(code, category);

        Assert.Contains((expectedLine, (decimal)expectedSign), mapped);
    }

    [Fact]
    public void MapSmallBusinessLines_InventoryAlsoFeedsDetailRow()
    {
        // 存货既进主行 9，也进「其中：原材料」明细行 10
        var mapped = BalanceSheetService.MapSmallBusinessLines("1403", AccountCategory.Asset);

        Assert.Contains((9, 1m), mapped);
        Assert.Contains((10, 1m), mapped);
    }

    [Fact]
    public void MapSmallBusinessLines_DevelopmentExpenditureNotCountedAsInventory()
    {
        // 研发支出属开发支出，只落行 26，不并入存货 9 / 在产品 11
        var mapped = BalanceSheetService.MapSmallBusinessLines("5301", AccountCategory.Cost);

        Assert.Equal([(26, 1m)], mapped);
    }

    [Fact]
    public async Task GetAsync_SmallBusinessStandard_UsesSmallBusinessRowsAndTemplate()
    {
        using var harness = new LedgerHarness("小企业账套", AccountingStandard.SmallBusiness);
        var service = new BalanceSheetService(
            new AccountSetRepository(harness.Context),
            new AccountRepository(harness.Context),
            new VoucherRepository(harness.Context));

        harness.AddAccount("1001", "库存现金", AccountCategory.Asset, BalanceDirection.Debit, opening: 20_010.18m);
        harness.AddAccount("4001", "实收资本", AccountCategory.Equity, BalanceDirection.Credit, opening: 20_001m);
        harness.AddAccount("4103", "本年利润", AccountCategory.Equity, BalanceDirection.Credit, opening: 9.18m);

        var sheet = await service.GetAsync(harness.AccountSet.Id, 2026, 1);

        Assert.Equal(2, sheet.Standard);
        Assert.Equal("会小企01表", sheet.TemplateTitle);
        Assert.Equal(20_010.18m, sheet.Lines.Single(l => l.Line == 1).Ending);
        Assert.Equal(20_001m, sheet.Lines.Single(l => l.Line == 48).Ending);
        Assert.Equal(9.18m, sheet.Lines.Single(l => l.Line == 51).Ending);
    }

    // —— ③④ 报表主体 ——

    [Fact]
    public async Task GetAsync_WithoutClosingEntry_BalanceSheetStillBalances()
    {
        var cash = _h.AddAccount("1001", "库存现金", AccountCategory.Asset, BalanceDirection.Debit, opening: 1_000m);
        _h.AddAccount("3001", "实收资本", AccountCategory.Equity, BalanceDirection.Credit, opening: 1_000m);
        var revenue = _h.AddAccount("6001", "主营业务收入", AccountCategory.ProfitAndLoss, BalanceDirection.Credit);

        // 未做期末结转：账上留着 200 的损益贷方净额
        _h.AddVoucher(new DateOnly(2026, 3, 10), VoucherStatus.Posted,
            _h.Entry("销售收现", cash.Id, 200m, 0m), _h.Entry("销售收现", revenue.Id, 0m, 200m));

        var sheet = await _service.GetAsync(_h.AccountSet.Id, 2026, 3);

        Assert.Equal(1_200m, LineTotal(sheet, l => l <= 31));          // 资产总计（1-31 行）
        Assert.Equal(1_200m, LineTotal(sheet, l => l >= 32));          // 负债和所有者权益总计（32-62 行）
        Assert.Equal(1_000m, sheet.Lines.Single(l => l.Line == 55).Ending); // 实收资本
        Assert.Equal(200m, sheet.Lines.Single(l => l.Line == 60).Ending);   // 未分配利润含本期损益
    }

    [Fact]
    public async Task GetAsync_DraftVoucher_DoesNotMoveBalances()
    {
        var cash = _h.AddAccount("1001", "库存现金", AccountCategory.Asset, BalanceDirection.Debit, opening: 1_000m);
        _h.AddAccount("3001", "实收资本", AccountCategory.Equity, BalanceDirection.Credit, opening: 1_000m);
        var revenue = _h.AddAccount("6001", "主营业务收入", AccountCategory.ProfitAndLoss, BalanceDirection.Credit);

        _h.AddVoucher(new DateOnly(2026, 3, 10), VoucherStatus.Draft,
            _h.Entry("草稿大额", cash.Id, 9_000m, 0m), _h.Entry("草稿大额", revenue.Id, 0m, 9_000m));

        var sheet = await _service.GetAsync(_h.AccountSet.Id, 2026, 3);

        // 账簿与报表只统计已过账凭证（AGENTS.md）：草稿再大也不入表
        Assert.Equal(1_000m, sheet.Lines.Single(l => l.Line == 1).Ending);
        Assert.Equal(1_000m, LineTotal(sheet, l => l >= 32));
    }

    [Fact]
    public async Task GetAsync_OpeningColumn_CoversOnlyBeforeYearStart()
    {
        var cash = _h.AddAccount("1001", "库存现金", AccountCategory.Asset, BalanceDirection.Debit, opening: 1_000m);
        _h.AddAccount("3001", "实收资本", AccountCategory.Equity, BalanceDirection.Credit, opening: 1_000m);
        var revenue = _h.AddAccount("6001", "主营业务收入", AccountCategory.ProfitAndLoss, BalanceDirection.Credit);

        // 本年 2 月的凭证进期末、不进年初
        _h.AddVoucher(new DateOnly(2026, 2, 10), VoucherStatus.Posted,
            _h.Entry("本年二月", cash.Id, 300m, 0m), _h.Entry("本年二月", revenue.Id, 0m, 300m));

        var sheet = await _service.GetAsync(_h.AccountSet.Id, 2026, 3);

        var cashLine = sheet.Lines.Single(l => l.Line == 1);
        Assert.Equal(1_000m, cashLine.Opening); // 年初＝启用期初（本年 1 月 1 日之前）
        Assert.Equal(1_300m, cashLine.Ending);  // 期末＝截至 3 月末
        Assert.Equal("2026年01月01日", sheet.OpeningDate);
        Assert.Equal("2026年03月31日", sheet.EndingDate);
    }

    [Fact]
    public async Task GetAsync_AccumulatedDepreciation_NetsAgainstFixedAssets()
    {
        var cost = _h.AddAccount("1601", "固定资产", AccountCategory.Asset, BalanceDirection.Debit, opening: 5_000m);
        var accumulated = _h.AddAccount("1602", "累计折旧", AccountCategory.Asset, BalanceDirection.Credit, opening: 1_200m);
        _h.AddAccount("3001", "实收资本", AccountCategory.Equity, BalanceDirection.Credit, opening: 3_800m);

        var sheet = await _service.GetAsync(_h.AccountSet.Id, 2026, 1);

        // 备抵科目与对应科目同一行，报表上直接是账面净值
        Assert.Equal(3_800m, sheet.Lines.Single(l => l.Line == 18).Ending);
    }

    [Fact]
    public async Task GetAsync_NoPeriodGiven_UsesLatestVoucherMonth()
    {
        var cash = _h.AddAccount("1001", "库存现金", AccountCategory.Asset, BalanceDirection.Debit);
        var revenue = _h.AddAccount("6001", "主营业务收入", AccountCategory.ProfitAndLoss, BalanceDirection.Credit);
        _h.AddVoucher(new DateOnly(2026, 2, 5), VoucherStatus.Posted,
            _h.Entry("二月", cash.Id, 10m, 0m), _h.Entry("二月", revenue.Id, 0m, 10m));
        _h.AddVoucher(new DateOnly(2026, 5, 20), VoucherStatus.Posted,
            _h.Entry("五月", cash.Id, 20m, 0m), _h.Entry("五月", revenue.Id, 0m, 20m));

        var sheet = await _service.GetAsync(_h.AccountSet.Id, null, null);

        // 与利润表/现金流量表共用 ReportPeriodResolver：三张表表头期间必须一致
        Assert.Equal(2026, sheet.Year);
        Assert.Equal(5, sheet.Month);
    }

    // —— 现行企业会计准则（2019 版会企01表，财会〔2019〕6 号）：行次 1-68 ——

    [Theory]
    [InlineData("1001", AccountCategory.Asset, 1)]    // 货币资金
    [InlineData("1002", AccountCategory.Asset, 1)]
    [InlineData("1102", AccountCategory.Asset, 3)]    // 衍生金融资产
    [InlineData("1121", AccountCategory.Asset, 4)]    // 应收票据
    [InlineData("1122", AccountCategory.Asset, 5)]    // 应收账款
    [InlineData("1124", AccountCategory.Asset, 6)]    // 应收款项融资
    [InlineData("1123", AccountCategory.Asset, 7)]    // 预付款项
    [InlineData("1221", AccountCategory.Asset, 8)]    // 其他应收款
    [InlineData("1125", AccountCategory.Asset, 10)]   // 合同资产
    [InlineData("1126", AccountCategory.Asset, 10)]   // 合同资产减值准备同行抵减
    [InlineData("1481", AccountCategory.Asset, 11)]   // 持有待售资产
    [InlineData("1482", AccountCategory.Asset, 11)]
    [InlineData("1476", AccountCategory.Asset, 13)]   // 应收退货成本 → 其他流动资产
    [InlineData("1501", AccountCategory.Asset, 15)]   // 债权投资
    [InlineData("1502", AccountCategory.Asset, 15)]   // 债权投资减值准备同行抵减
    [InlineData("1503", AccountCategory.Asset, 16)]   // 其他债权投资
    [InlineData("1607", AccountCategory.Asset, 26)]   // 使用权资产
    [InlineData("1608", AccountCategory.Asset, 26)]   // 使用权资产累计折旧同行抵减
    [InlineData("1609", AccountCategory.Asset, 26)]   // 使用权资产减值准备
    [InlineData("1504", AccountCategory.Asset, 19)]   // 其他权益工具投资
    [InlineData("1505", AccountCategory.Asset, 20)]   // 其他非流动金融资产
    [InlineData("1701", AccountCategory.Asset, 27)]   // 无形资产
    [InlineData("5301", AccountCategory.Cost, 28)]    // 研发支出 → 开发支出
    [InlineData("5001", AccountCategory.Cost, 9)]     // 生产成本 → 存货
    [InlineData("4101", AccountCategory.Cost, 9)]     // 制造费用 → 存货
    [InlineData("2102", AccountCategory.Liability, 37)] // 衍生金融负债
    [InlineData("2204", AccountCategory.Liability, 41)] // 合同负债
    [InlineData("2245", AccountCategory.Liability, 45)] // 持有待售负债
    [InlineData("2703", AccountCategory.Liability, 51)] // 租赁负债
    [InlineData("2901", AccountCategory.Liability, 55)] // 递延所得税负债
    [InlineData("4001", AccountCategory.Equity, 59)]    // 实收资本
    [InlineData("4004", AccountCategory.Equity, 60)]    // 其他权益工具
    [InlineData("4002", AccountCategory.Equity, 61)]    // 资本公积
    [InlineData("4201", AccountCategory.Equity, 62)]    // 减：库存股
    [InlineData("4003", AccountCategory.Equity, 63)]    // 其他综合收益
    [InlineData("4005", AccountCategory.Equity, 64)]    // 专项储备
    [InlineData("4101", AccountCategory.Equity, 65)]    // 盈余公积
    [InlineData("4104", AccountCategory.Equity, 66)]    // 利润分配
    [InlineData("6001", AccountCategory.ProfitAndLoss, 66)] // 未结转损益并入未分配利润
    [InlineData("3999", AccountCategory.Equity, 66)]    // 未识别权益兜底
    public void MapLine_CurrentStandard_Uses201968RowBalanceSheet(string code, AccountCategory category, int expectedLine)
    {
        Assert.Equal(expectedLine, BalanceSheetService.MapLine(AccountingStandard.EnterpriseCurrent, code, category));
    }

    [Fact]
    public void MapLine_CurrentStandard_ProvisionByDetailGoesToMatchingReceivableRow()
    {
        // 坏账准备按明细归属：应收账款坏账准备抵应收账款(5)，其余抵其他应收款(8)。
        Assert.Equal(5, BalanceSheetService.MapLine(AccountingStandard.EnterpriseCurrent, "123101", AccountCategory.Asset));
        Assert.Equal(5, BalanceSheetService.MapLine(AccountingStandard.EnterpriseCurrent, "12310101", AccountCategory.Asset));
        Assert.Equal(8, BalanceSheetService.MapLine(AccountingStandard.EnterpriseCurrent, "123102", AccountCategory.Asset));
    }

    [Theory]
    [InlineData(6, "应收款项融资")]
    [InlineData(10, "合同资产")]
    [InlineData(14, "流动资产合计")]
    [InlineData(26, "使用权资产")]
    [InlineData(34, "资产总计")]
    [InlineData(41, "合同负债")]
    [InlineData(48, "流动负债合计")]
    [InlineData(51, "租赁负债")]
    [InlineData(58, "负债合计")]
    [InlineData(67, "所有者权益（或股东权益）合计")]
    [InlineData(68, "负债和所有者权益（或股东权益）总计")]
    [InlineData(99, "行次99")]
    public void LineName_CurrentStandard_Returns2019ItemNames(int line, string expected)
    {
        Assert.Equal(expected, BalanceSheetService.LineName(AccountingStandard.EnterpriseCurrent, line));
    }

    [Fact]
    public async Task GetAsync_CurrentStandard_UsesCurrentTemplateAndLineNumbers()
    {
        using var h = new LedgerHarness(standard: AccountingStandard.EnterpriseCurrent);
        var service = new BalanceSheetService(
            new AccountSetRepository(h.Context),
            new AccountRepository(h.Context),
            new VoucherRepository(h.Context));

        h.AddAccount("1002", "银行存款", AccountCategory.Asset, BalanceDirection.Debit, opening: 500m);
        h.AddAccount("1125", "合同资产", AccountCategory.Asset, BalanceDirection.Debit, opening: 200m);
        h.AddAccount("1607", "使用权资产", AccountCategory.Asset, BalanceDirection.Debit, opening: 300m);
        h.AddAccount("2703", "租赁负债", AccountCategory.Liability, BalanceDirection.Credit, opening: 200m);
        h.AddAccount("4001", "实收资本", AccountCategory.Equity, BalanceDirection.Credit, opening: 800m);

        var sheet = await service.GetAsync(h.AccountSet.Id, 2026, 1);

        Assert.Equal((int)AccountingStandard.EnterpriseCurrent, sheet.Standard);
        Assert.Equal("会企01表", sheet.TemplateTitle);
        decimal Ending(int line) => sheet.Lines.Single(l => l.Line == line).Ending;
        Assert.Equal(500m, Ending(1));    // 货币资金
        Assert.Equal(200m, Ending(10));   // 合同资产
        Assert.Equal(300m, Ending(26));   // 使用权资产
        Assert.Equal(200m, Ending(51));   // 租赁负债
        Assert.Equal(800m, Ending(59));   // 实收资本
        // 资产总计（1+10+26）与负债及权益（51+59）恒等
        Assert.Equal(1000m, sheet.Lines.Where(l => l.Line is 1 or 10 or 26).Sum(l => l.Ending));
        Assert.Equal(1000m, sheet.Lines.Where(l => l.Line is 51 or 59).Sum(l => l.Ending));
    }

    [Fact]
    public async Task GetAsync_MidYearStart_YearOpeningDerivesFromAccumulations()
    {
        // 场景回归：账套 7 月启用，借方科目期初 700、启用前借累计 300、贷累计 100。
        // 资产负债表「年初」列必须按「期初 − 借累计 + 贷累计」反算到 1 月 1 日 = 500；
        // 「期末」列仍取查询期（9 月末）的 700（本期无发生）。
        var trackedSet = _h.Context.AccountSets.Find(_h.AccountSet.Id)
            ?? throw new InvalidOperationException("前置：账套应先入库。");
        trackedSet.ChangeStartPeriod(2026, 7);
        _h.Context.SaveChanges();
        _h.DetachAll();

        var inventory = _h.AddAccount("1405", "库存商品", AccountCategory.Asset, BalanceDirection.Debit, opening: 700m);
        var tracked = _h.Context.Accounts.Find(inventory.Id)
            ?? throw new InvalidOperationException("前置：库存商品应先入库。");
        tracked.SetOpeningAccumulations(debitAccum: 300m, creditAccum: 100m);
        _h.Context.SaveChanges();
        _h.DetachAll();

        var sheet = await _service.GetAsync(_h.AccountSet.Id, 2026, 9);

        // 1405 库存商品按旧准则归入「存货」行（Line 9，见 MapLine_AssetCodes_GroupByStandardRows）。
        var inventoryLine = sheet.Lines.Single(l => l.Line == 9);
        Assert.Equal(500m, inventoryLine.Opening); // 年初 = 700 − 300 + 100
        Assert.Equal(700m, inventoryLine.Ending);  // 期末 = 启用期初（本期无发生）
    }

    [Fact]
    public async Task GetAsync_UnknownAccountSet_ThrowsChineseHint()
    {
        var error = await Assert.ThrowsAsync<ReportException>(() => _service.GetAsync(Guid.NewGuid(), 2026, 1));

        Assert.Equal("指定的账套不存在。", error.Message);
    }
}
