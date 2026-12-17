using System.Text;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Reports.Application;
using YunCai.Modules.Reports.Infrastructure;
using NPOI.HSSF.UserModel;
using Xunit;

namespace YunCai.Tests.Reports;

/// <summary>
/// 资产负债表导出：版式选择、两栏行数与合计、以及 NPOI 生成的 .xls（BIFF8/OLE2）字节。
/// </summary>
public sealed class BalanceSheetExportTests
{
    private static BalanceSheetLineDto Line(int line, decimal ending, decimal opening = 0m)
        => new() { Line = line, Ending = ending, Opening = opening };

    [Fact]
    public void Templates_ResolveByAccountingStandard()
    {
        Assert.Equal(BalanceSheetTemplate.Enterprise, BalanceSheetTemplates.Resolve(AccountingStandard.Enterprise));
        Assert.Equal(BalanceSheetTemplate.SmallBusiness, BalanceSheetTemplates.Resolve(AccountingStandard.SmallBusiness));
        Assert.Equal("会企01表", BalanceSheetTemplates.Title(BalanceSheetTemplate.Enterprise));
        Assert.Equal("会小企01表", BalanceSheetTemplates.Title(BalanceSheetTemplate.SmallBusiness));
    }

    [Fact]
    public void SmallBusinessLayout_MatchesTwoColumnShapeAndTotals()
    {
        var lines = new[]
        {
            Line(1, 20_010.18m, 20_101.82m),
            Line(33, 0m, 100m),          // 应付账款
            Line(48, 20_001m, 20_001m),  // 实收资本
            Line(51, 9.18m, 0.82m),      // 未分配利润
        };

        var (left, right) = BalanceSheetExportLayout.Build(BalanceSheetTemplate.SmallBusiness, lines);

        Assert.Equal(32, left.Count);
        Assert.Equal(32, right.Count);
        Assert.Equal(20_010.18m, left.Single(r => r.Line == 15).Ending); // 流动资产合计
        Assert.Equal(20_010.18m, left.Single(r => r.Line == 30).Ending); // 资产合计
        Assert.Equal(100m, right.Single(r => r.Line == 41).Opening);     // 流动负债合计
        Assert.Equal(20_010.18m, right.Single(r => r.Line == 52).Ending); // 所有者权益合计（实收资本 + 未分配利润）
        Assert.Equal(20_010.18m, right.Single(r => r.Line == 53).Ending);// 负债和所有者权益
    }

    [Fact]
    public void EnterpriseLayout_HasBalancedTotals()
    {
        var lines = new[]
        {
            Line(1, 100m),
            Line(35, 50m),  // 应付账款
            Line(55, 50m),  // 实收资本
        };

        var (left, right) = BalanceSheetExportLayout.Build(BalanceSheetTemplate.Enterprise, lines);

        Assert.Equal(34, left.Count);
        Assert.Equal(34, right.Count);
        Assert.Equal(100m, left.Single(r => r.Line == 31).Ending);  // 资产总计
        Assert.Equal(100m, right.Single(r => r.Line == 62).Ending); // 负债和所有者权益总计
    }

    [Fact]
    public void Templates_ResolveCurrentStandardToCurrentTemplate()
    {
        Assert.Equal(BalanceSheetTemplate.Current, BalanceSheetTemplates.Resolve(AccountingStandard.EnterpriseCurrent));
        Assert.Equal("会企01表", BalanceSheetTemplates.Title(BalanceSheetTemplate.Current));
    }

    [Fact]
    public void CurrentLayout_Matches68RowShapeAndBalancedTotals()
    {
        var lines = new[]
        {
            Line(1, 120m),    // 货币资金
            Line(10, 80m),    // 合同资产
            Line(14, 0m),     // 合计行数据忽略（由布局按明细现算）
            Line(15, 300m),   // 债权投资
            Line(26, 400m),   // 使用权资产
            Line(41, 50m),    // 合同负债
            Line(51, 150m),   // 租赁负债
            Line(59, 400m),   // 实收资本
            Line(62, -20m),   // 库存股（借方余额，贷方为正方向下为负，抵减权益）
            Line(66, 320m),   // 未分配利润
        };

        var (left, right) = BalanceSheetExportLayout.Build(BalanceSheetTemplate.Current, lines);

        // 左右各 37 行：分节标题 + 13 流动 + 合计 + 空行 + 分节 + 18 非流动 + 两个合计
        Assert.Equal(37, left.Count);
        Assert.Equal(37, right.Count);
        Assert.All(left, r => Assert.NotNull(r.Label));
        Assert.Equal("流动资产合计", left.Single(r => r.Line == 14).Label);
        Assert.Equal(200m, left.Single(r => r.Line == 14).Ending);    // 1 + 10
        Assert.Equal("非流动资产合计", left.Single(r => r.Line == 33).Label);
        Assert.Equal(700m, left.Single(r => r.Line == 33).Ending);    // 15 + 26
        Assert.Equal("资产总计", left.Single(r => r.Line == 34).Label);
        Assert.Equal(900m, left.Single(r => r.Line == 34).Ending);    // 200 + 700

        Assert.Equal(50m, right.Single(r => r.Line == 48).Ending);    // 流动负债合计
        Assert.Equal(150m, right.Single(r => r.Line == 57).Ending);   // 非流动负债合计
        Assert.Equal(200m, right.Single(r => r.Line == 58).Ending);   // 负债合计
        Assert.Equal(700m, right.Single(r => r.Line == 67).Ending);   // 所有者权益合计 = 400 - 20 + 320
        Assert.Equal("负债和所有者权益（或股东权益）总计", right.Single(r => r.Line == 68).Label);
        Assert.Equal(900m, right.Single(r => r.Line == 68).Ending);   // 负债 200 + 权益 700

        var balance = BalanceSheetExportLayout.Balance(left, right);
        Assert.Equal(900m, balance.AssetEnding);
        Assert.Equal(900m, balance.LiabilityEquityEnding);
    }

    [Fact]
    public void XlsBuilder_WritesOle2CompoundFile()
    {
        var (left, right) = BalanceSheetExportLayout.Build(
            BalanceSheetTemplate.SmallBusiness,
            [Line(1, 20_010.18m), Line(48, 20_001m), Line(51, 9.18m)]);

        var bytes = BalanceSheetXlsBuilder.Build(new BalanceSheetXlsModel(
            "测试1有限公司", "2026年10月31日", "会小企01表", left, right,
            BalanceSheetExportLayout.Balance(left, right)));

        Assert.True(bytes.Length > 0);
        // .xls 是 OLE2 复合文档，文件头固定为 D0 CF 11 E0
        Assert.Equal(new byte[] { 0xD0, 0xCF, 0x11, 0xE0 }, bytes[..4]);
    }

    [Fact]
    public void PdfBuilder_RendersA4Pdf()
    {
        var (left, right) = BalanceSheetExportLayout.Build(
            BalanceSheetTemplate.SmallBusiness,
            [Line(1, 20_010.18m), Line(48, 20_001m), Line(51, 9.18m)]);

        var bytes = BalanceSheetPdfBuilder.Build(new BalanceSheetPdfModel(
            "测试1有限公司", "2026-10-31", "会小企01表", left, right,
            BalanceSheetExportLayout.Balance(left, right)));

        Assert.True(bytes.Length > 1_000);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(bytes, 0, 5));
    }

    [Fact]
    public void Balance_ConcludesEqualityWhenTotalsMatch()
    {
        var (left, right) = BalanceSheetExportLayout.Build(
            BalanceSheetTemplate.Enterprise,
            [Line(1, 100m, 80m), Line(35, 40m, 30m), Line(55, 60m, 50m)]);

        var balance = BalanceSheetExportLayout.Balance(left, right);

        Assert.True(balance.Balanced);
        Assert.Equal(0m, balance.EndingDifference);
        Assert.Equal(0m, balance.OpeningDifference);
        Assert.Contains("平衡结论：资产总计 = 负债和所有者权益（或股东权益）总计", balance.Conclusion);
        Assert.Contains("期末 100.00 元，年初 80.00 元", balance.Conclusion);
    }

    [Fact]
    public void Balance_ReportsDifferenceWhenTotalsDiffer()
    {
        var (left, right) = BalanceSheetExportLayout.Build(
            BalanceSheetTemplate.SmallBusiness,
            [Line(1, 20_010.18m), Line(48, 20_000m)]);

        var balance = BalanceSheetExportLayout.Balance(left, right);

        Assert.False(balance.Balanced);
        Assert.Equal(10.18m, balance.EndingDifference);
        Assert.Contains("试算不平衡，请核对数据", balance.Conclusion);
        Assert.Contains("期末差额 10.18 元", balance.Conclusion);
    }

    [Fact]
    public void XlsBuilder_WritesBalanceConclusionAfterBody()
    {
        var (left, right) = BalanceSheetExportLayout.Build(
            BalanceSheetTemplate.SmallBusiness,
            [Line(1, 20_010.18m), Line(48, 20_000m)]);

        var bytes = BalanceSheetXlsBuilder.Build(new BalanceSheetXlsModel(
            "测试1有限公司", "2026年10月31日", "会小企01表", left, right,
            BalanceSheetExportLayout.Balance(left, right)));

        using var stream = new MemoryStream(bytes);
        var sheet = new HSSFWorkbook(stream).GetSheet("资产负债表");
        var noteRow = sheet.GetRow(4 + Math.Max(left.Count, right.Count) + 1);
        Assert.NotNull(noteRow);
        Assert.Contains("平衡结论：试算不平衡", noteRow.GetCell(0).StringCellValue);
    }
}
