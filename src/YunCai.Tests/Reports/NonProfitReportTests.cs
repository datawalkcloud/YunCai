using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Vouchers.Domain;
using YunCai.Modules.Reports.Application;
using YunCai.Modules.Reports.Domain.CashFlow;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Reports;

/// <summary>
/// 民间非营利组织专用报表（会民非01/02/03表）测试：
/// - 资产负债表行次映射（2004/2024 编码冲突）与取数配平；
/// - 业务活动表（收入/费用）行次映射、行名与净利润口径；
/// - 现金流量表 61 行分类与小计勾稽；
/// - 导出布局与打印模板。
/// </summary>
public sealed class NonProfitReportTests
{
    // ── 会民非01表：资产负债表 ──

    [Fact]
    public void Templates_ResolveNonProfitToNonProfitTable()
    {
        Assert.Equal(BalanceSheetTemplate.NonProfit, BalanceSheetTemplates.Resolve(AccountingStandard.NonProfit));
        Assert.Equal(BalanceSheetTemplate.NonProfit, BalanceSheetTemplates.Resolve(AccountingStandard.NonProfit2024));
        Assert.Equal("会民非01表", BalanceSheetTemplates.Title(BalanceSheetTemplate.NonProfit));
    }

    [Theory]
    [InlineData("1001", AccountCategory.Asset, 1)]      // 现金 → 货币资金
    [InlineData("1002", AccountCategory.Asset, 1)]
    [InlineData("1009", AccountCategory.Asset, 1)]
    [InlineData("1101", AccountCategory.Asset, 2)]      // 短期投资
    [InlineData("1121", AccountCategory.Asset, 3)]      // 应收账款 → 应收款项
    [InlineData("1141", AccountCategory.Asset, 4)]      // 预付账款
    [InlineData("1201", AccountCategory.Asset, 8)]      // 存货
    [InlineData("1401", AccountCategory.Asset, 21)]     // 长期股权投资
    [InlineData("1501", AccountCategory.Asset, 31)]     // 固定资产原价
    [InlineData("1502", AccountCategory.Asset, 32)]     // 减：累计折旧（单行归集入口）
    [InlineData("1601", AccountCategory.Asset, 41)]     // 无形资产
    [InlineData("2101", AccountCategory.Liability, 61)] // 短期借款
    [InlineData("2202", AccountCategory.Liability, 62)] // 应付账款 → 应付款项
    [InlineData("2204", AccountCategory.Liability, 63)] // 应付工资 / 应付职工薪酬
    [InlineData("2501", AccountCategory.Liability, 81)] // 长期借款
    [InlineData("3101", AccountCategory.Equity, 101)]   // 非限定性净资产
    [InlineData("3102", AccountCategory.Equity, 105)]   // 限定性净资产
    public void BalanceSheet_MapLine_UsesNonProfitRows(string code, AccountCategory category, int expected)
    {
        Assert.Equal(expected, BalanceSheetService.MapLine(AccountingStandard.NonProfit, code, category));
    }

    [Fact]
    public void BalanceSheet_MapLine_Distinguishes2004And2024Codes()
    {
        // 1701：2004 受托代理资产(51)，2024 长期待摊费用(45)。
        Assert.Equal(51, BalanceSheetService.MapLine(AccountingStandard.NonProfit, "1701", AccountCategory.Asset));
        Assert.Equal(45, BalanceSheetService.MapLine(AccountingStandard.NonProfit2024, "1701", AccountCategory.Asset));
        Assert.Equal(51, BalanceSheetService.MapLine(AccountingStandard.NonProfit2024, "1801", AccountCategory.Asset));
        // 2401（2004 预计负债 72）与 2503（2024 预计负债 72）都归 72。
        Assert.Equal(72, BalanceSheetService.MapLine(AccountingStandard.NonProfit, "2401", AccountCategory.Liability));
        Assert.Equal(72, BalanceSheetService.MapLine(AccountingStandard.NonProfit2024, "2503", AccountCategory.Liability));
    }

    [Fact]
    public void BalanceSheet_MapLines_DepreciationIsNegativeSign()
    {
        var lines = BalanceSheetService.MapNonProfitLines(AccountingStandard.NonProfit, "1502", AccountCategory.Asset);
        var mapped = Assert.Single(lines);
        Assert.Equal(32, mapped.Line);
        Assert.Equal(-1m, mapped.Sign); // 累计折旧贷方余额取反后以正数展示在「减：累计折旧」行
    }

    [Theory]
    [InlineData(1, "货币资金")]
    [InlineData(32, "减：累计折旧")]
    [InlineData(33, "固定资产净值")]
    [InlineData(60, "资产总计")]
    [InlineData(101, "非限定性净资产")]
    [InlineData(120, "负债和净资产总计")]
    public void BalanceSheet_LineName_ReturnsOfficialItemNames(int line, string expected)
    {
        Assert.Equal(expected, BalanceSheetService.LineName(AccountingStandard.NonProfit, line));
    }

    [Fact]
    public async Task BalanceSheet_GetAsync_NonProfitUsesOwnRowsAndBalances()
    {
        using var h = new LedgerHarness(standard: AccountingStandard.NonProfit);
        var service = new BalanceSheetService(
            new YunCai.Modules.AccountSets.Infrastructure.AccountSetRepository(h.Context),
            new YunCai.Modules.Accounting.Infrastructure.AccountRepository(h.Context),
            new YunCai.Modules.Vouchers.Infrastructure.VoucherRepository(h.Context));

        h.AddAccount("1002", "银行存款", AccountCategory.Asset, BalanceDirection.Debit, opening: 500m); // 货币资金1
        h.AddAccount("1501", "固定资产", AccountCategory.Asset, BalanceDirection.Debit, opening: 300m); // 原价31
        h.AddAccount("1502", "累计折旧", AccountCategory.Asset, BalanceDirection.Credit, opening: 50m);  // 减折旧32
        h.AddAccount("2101", "短期借款", AccountCategory.Liability, BalanceDirection.Credit, opening: 100m); // 61
        h.AddAccount("3101", "非限定性净资产", AccountCategory.Equity, BalanceDirection.Credit, opening: 650m); // 101

        var sheet = await service.GetAsync(h.AccountSet.Id, 2026, 1);

        Assert.Equal((int)AccountingStandard.NonProfit, sheet.Standard);
        Assert.Equal("会民非01表", sheet.TemplateTitle);
        decimal Ending(int line) => sheet.Lines.Single(l => l.Line == line).Ending;
        Assert.Equal(500m, Ending(1));   // 货币资金
        Assert.Equal(300m, Ending(31));  // 固定资产原价
        Assert.Equal(50m, Ending(32));   // 减：累计折旧（正数）
        Assert.Equal(100m, Ending(61));  // 短期借款
        Assert.Equal(650m, Ending(101)); // 非限定性净资产
        // 资产 = 500 + (300-50) = 750；负债和净资产 = 100 + 650 = 750。
        Assert.Equal(750m, 500m + Ending(31) - Ending(32));
        Assert.Equal(750m, Ending(61) + Ending(101));
    }

    // ── 会民非02表：业务活动表 ──

    [Theory]
    [InlineData("4101", 1)]   // 捐赠收入
    [InlineData("4201", 2)]   // 会费收入
    [InlineData("4301", 3)]   // 提供服务收入
    [InlineData("4501", 4)]   // 商品销售收入
    [InlineData("4401", 5)]   // 政府补助收入
    [InlineData("4601", 6)]   // 投资收益
    [InlineData("4901", 9)]   // 其他收入
    [InlineData("4701", 9)]   // 2024 总部拨款收入
    [InlineData("5101", 12)]  // 业务活动成本
    [InlineData("5201", 21)]  // 2004 管理费用
    [InlineData("5301", 24)]  // 2004 筹资费用
    [InlineData("5401", 28)]  // 2004 其他费用
    public void Income_MapLine_Uses2004ActivityRows(string code, int expected)
    {
        Assert.Equal(expected, IncomeLineMapper.MapLine(AccountingStandard.NonProfit, code, BalanceDirection.Debit));
    }

    [Theory]
    [InlineData("5201", 28)]  // 2024 税金及附加 → 其他费用
    [InlineData("5301", 21)]  // 2024 管理费用
    [InlineData("5401", 24)]  // 2024 筹资费用
    [InlineData("5901", 28)]  // 2024 其他费用
    public void Income_MapLine_Uses2024ActivityRows(string code, int expected)
    {
        Assert.Equal(expected, IncomeLineMapper.MapLine(AccountingStandard.NonProfit2024, code, BalanceDirection.Debit));
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(6, true)]
    [InlineData(9, true)]
    [InlineData(12, false)]
    [InlineData(21, false)]
    [InlineData(11, false)]  // 收入合计是派生行
    public void Income_IsRevenueLine_NonProfit(int line, bool expected)
    {
        Assert.Equal(expected, IncomeLineMapper.IsRevenueLine(AccountingStandard.NonProfit, line));
    }

    [Fact]
    public void Income_LineName_ReturnsActivityItemNames()
    {
        Assert.Equal("收入合计", IncomeLineMapper.LineName(AccountingStandard.NonProfit, 11));
        Assert.Equal("（二）管理费用", IncomeLineMapper.LineName(AccountingStandard.NonProfit, 21));
        Assert.Equal("费用合计", IncomeLineMapper.LineName(AccountingStandard.NonProfit, 35));
        Assert.Equal("四、净资产变动额（若为净资产减少额，以“-”号填列）", IncomeLineMapper.LineName(AccountingStandard.NonProfit, 45));
    }

    [Fact]
    public void Income_SubLine_NonProfitHasNoSubItems()
    {
        using var h = new LedgerHarness(standard: AccountingStandard.NonProfit);
        var account = h.AddAccount("5301", "筹资费用", AccountCategory.ProfitAndLoss, BalanceDirection.Debit);
        Assert.Null(IncomeLineMapper.SubLine(AccountingStandard.NonProfit, account));
    }

    [Fact]
    public async Task Income_GetAsync_NonProfitUsesActivityRows()
    {
        using var h = new LedgerHarness(standard: AccountingStandard.NonProfit);
        var service = new IncomeStatementService(
            new YunCai.Modules.AccountSets.Infrastructure.AccountSetRepository(h.Context),
            new YunCai.Modules.Accounting.Infrastructure.AccountRepository(h.Context),
            new YunCai.Modules.Vouchers.Infrastructure.VoucherRepository(h.Context));
        var bank = h.AddAccount("1002", "银行存款", AccountCategory.Asset, BalanceDirection.Debit);
        var donation = h.AddAccount("4101", "捐赠收入", AccountCategory.ProfitAndLoss, BalanceDirection.Credit);
        var fee = h.AddAccount("4201", "会费收入", AccountCategory.ProfitAndLoss, BalanceDirection.Credit);
        var activityCost = h.AddAccount("5101", "业务活动成本", AccountCategory.ProfitAndLoss, BalanceDirection.Debit);
        var admin = h.AddAccount("5201", "管理费用", AccountCategory.ProfitAndLoss, BalanceDirection.Debit);

        h.AddVoucher(new DateOnly(2026, 6, 10), VoucherStatus.Posted,
            h.Entry("捐赠", bank.Id, 1000m, 0m), h.Entry("捐赠", donation.Id, 0m, 1000m));
        h.AddVoucher(new DateOnly(2026, 6, 11), VoucherStatus.Posted,
            h.Entry("会费", bank.Id, 200m, 0m), h.Entry("会费", fee.Id, 0m, 200m));
        h.AddVoucher(new DateOnly(2026, 6, 12), VoucherStatus.Posted,
            h.Entry("活动成本", activityCost.Id, 400m, 0m), h.Entry("活动成本", bank.Id, 0m, 400m));
        h.AddVoucher(new DateOnly(2026, 6, 13), VoucherStatus.Posted,
            h.Entry("管理费用", admin.Id, 100m, 0m), h.Entry("管理费用", bank.Id, 0m, 100m));

        var dto = await service.GetAsync(h.AccountSet.Id, 2026, 6);
        decimal Line(int line) => dto.Lines.Single(l => l.Line == line).Current;

        Assert.Equal(1000m, Line(1));  // 捐赠收入
        Assert.Equal(200m, Line(2));   // 会费收入
        Assert.Equal(400m, Line(12));  // 业务活动成本
        Assert.Equal(100m, Line(21));  // 管理费用
        // 净资产变动额 = 收入合计 1200 − 费用合计 500 = 700（与 NetProfit 同口径）。
        Assert.DoesNotContain(dto.Lines, l => l.Line is 11 or 35 or 45); // 合计行由前端/PDF现算
    }

    // ── 会民非03表：现金流量表 ──

    [Fact]
    public void CashFlow_NonProfitRows_Have61RowShapeAndSubtotals()
    {
        Assert.Equal(33, CashFlowNonProfitRows.All.Count); // 33 个展示行，行次最大 61（不连续）
        Assert.Equal(61, CashFlowNonProfitRows.NetIncreaseLine);
        var (opIn, opOut, opNet) = CashFlowNonProfitRows.SubtotalLines(CashFlowSection.Operating);
        Assert.Equal((13, 23, 24), (opIn, opOut, opNet));
        var (invIn, invOut, invNet) = CashFlowNonProfitRows.SubtotalLines(CashFlowSection.Investing);
        Assert.Equal((34, 43, 44), (invIn, invOut, invNet));
        var (finIn, finOut, finNet) = CashFlowNonProfitRows.SubtotalLines(CashFlowSection.Financing);
        Assert.Equal((50, 58, 59), (finIn, finOut, finNet));
        Assert.Equal(61, CashFlowNonProfitRows.NetIncreaseLine);
    }

    [Theory]
    [InlineData("4101", true, 1)]    // 接受捐赠收现
    [InlineData("4201", true, 2)]    // 收取会费
    [InlineData("4301", true, 3)]    // 提供服务收现
    [InlineData("4501", true, 4)]    // 销售商品收现
    [InlineData("4401", true, 5)]    // 政府补助收现
    [InlineData("2101", true, 45)]   // 借款所收到
    [InlineData("2101", false, 51)]  // 偿还借款
    [InlineData("1101", true, 25)]   // 收回投资
    [InlineData("1501", false, 35)]  // 购建固定资产
    public void CashFlow_MapNonProfitLine_ClassifiesCounterAccount(string code, bool inflow, int expected)
    {
        var account = Account.CreateRoot(Guid.NewGuid(), code, code switch
        {
            "4101" => "捐赠收入", "4201" => "会费收入", "4301" => "提供服务收入",
            "4501" => "商品销售收入", "4401" => "政府补助收入", "2101" => "短期借款",
            "1101" => "短期投资", "1501" => "固定资产", _ => code,
        }, code is "4101" or "4201" or "4301" or "4501" or "4401"
            ? AccountCategory.ProfitAndLoss
            : code is "1101" or "1501" ? AccountCategory.Asset : AccountCategory.Liability,
            code is "4101" or "4201" or "4301" or "4501" or "4401" or "2101"
                ? BalanceDirection.Credit : BalanceDirection.Debit);
        Assert.Equal(expected, CashFlowClassifier.MapNonProfitLine(account, inflow, is2024: false));
    }

    [Fact]
    public void CashFlow_DefaultFormulas_BalanceThreeSections()
    {
        var formulas = CashFlowFormulaDefaults.NonProfit;
        Assert.Equal("R1+R2+R3+R4+R5+R8", formulas[13]);
        Assert.Equal("R13-R23", formulas[24]);
        Assert.Equal("R34-R43", formulas[44]);
        Assert.Equal("R50-R58", formulas[59]);
        Assert.Equal("R24+R44+R59+R60", formulas[61]);
    }

    // ── 导出与打印模板 ──

    [Fact]
    public void BalanceSheetExport_NonProfitLayoutBalances()
    {
        var lines = new[]
        {
            new BalanceSheetLineDto { Line = 1, Ending = 120m, Opening = 100m },
            new BalanceSheetLineDto { Line = 31, Ending = 300m, Opening = 300m },
            new BalanceSheetLineDto { Line = 32, Ending = 50m, Opening = 40m },
            new BalanceSheetLineDto { Line = 61, Ending = 70m, Opening = 60m },
            new BalanceSheetLineDto { Line = 101, Ending = 300m, Opening = 300m },
        };

        var (left, right) = BalanceSheetExportLayout.Build(BalanceSheetTemplate.NonProfit, lines);

        Assert.Equal(120m + 300m - 50m, left.Single(r => r.Line == 60).Ending); // 资产总计=货币资金+固定资产净值
        Assert.Equal(70m + 300m, right.Single(r => r.Line == 120).Ending);       // 负债和净资产总计
        var balance = BalanceSheetExportLayout.Balance(left, right);
        Assert.True(balance.Balanced);
        Assert.Equal(370m, balance.AssetEnding);
        Assert.Equal(370m, balance.LiabilityEquityEnding);
    }

    [Fact]
    public void PrintTemplates_NonProfitUseOwnSubtitles()
    {
        Assert.Equal("会民非02表", ReportPdfProjector.IncomeSubtitleFor(AccountingStandard.NonProfit));
        Assert.Equal("会民非02表", ReportPdfProjector.IncomeSubtitleFor(AccountingStandard.NonProfit2024));
        var income = ReportPdfProjector.IncomeTemplateFor(AccountingStandard.NonProfit);
        Assert.Contains(income, r => r.DisplayLine == 11 && r.Total == ReportPdfProjector.IncomeTotalKind.NonProfitRevenue);
        Assert.Contains(income, r => r.DisplayLine == 35 && r.Total == ReportPdfProjector.IncomeTotalKind.NonProfitExpense);
        Assert.Contains(income, r => r.DisplayLine == 45 && r.Total == ReportPdfProjector.IncomeTotalKind.NonProfitChange);
    }

    [Fact]
    public void PrintIncomeTotal_NonProfitUsesActivityFormula()
    {
        var map = new Dictionary<int, decimal>
        {
            [1] = 1000m, [2] = 200m, [3] = 50m, [12] = 400m, [21] = 100m, [24] = 20m, [28] = 30m, [40] = 10m,
        };
        decimal Of(int line) => map.GetValueOrDefault(line);
        Assert.Equal(1250m, ReportPdfProjector.IncomeTotal(Of, ReportPdfProjector.IncomeTotalKind.NonProfitRevenue, AccountingStandard.NonProfit));
        Assert.Equal(550m, ReportPdfProjector.IncomeTotal(Of, ReportPdfProjector.IncomeTotalKind.NonProfitExpense, AccountingStandard.NonProfit));
        Assert.Equal(710m, ReportPdfProjector.IncomeTotal(Of, ReportPdfProjector.IncomeTotalKind.NonProfitChange, AccountingStandard.NonProfit));
    }
}
