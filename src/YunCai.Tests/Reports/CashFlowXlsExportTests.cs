using NPOI.HSSF.UserModel;
using NPOI.SS.UserModel;
using YunCai.Modules.Reports.Application;
using Xunit;

namespace YunCai.Tests.Reports;

/// <summary>
/// 现金流量表专用 .xls 导出（主流代账软件样式）：抬头合并、表头列序、
/// 段标题行行次与金额留白、行次/金额的零值空白与负数红字格式。
/// </summary>
public sealed class CashFlowXlsExportTests
{
    private static CashFlowXlsRow Row(int line, string label, decimal ytd, decimal current)
        => new(label, line, ytd, current);

    [Fact]
    public void Build_SmallBusinessLayout_WritesLegacySoftwareStyleHeaderAndBlankSectionRows()
    {
        var model = new CashFlowXlsModel(
            "杭州数从科技有限公司",
            "2026年10月",
            "会小企03表",
            "本期金额",
            [
                new CashFlowXlsRow("一、经营活动产生的现金流量：", null, null, null, IsSection: true),
                Row(1, "销售产成品、商品、提供劳务收到的现金", 0.01m, 0m),
                Row(7, "经营活动产生的现金流量净额", -91.64m, 0m),
            ],
            []);

        var bytes = CashFlowXlsBuilder.Build(model);

        // .xls 是 OLE2 复合文档，文件头固定为 D0 CF 11 E0
        Assert.Equal(new byte[] { 0xD0, 0xCF, 0x11, 0xE0 }, bytes[..4]);

        using var workbook = new HSSFWorkbook(new MemoryStream(bytes));
        var sheet = workbook.GetSheet("标准现金流量表");
        Assert.NotNull(sheet);

        // 抬头：标题合并整行、表格编号、编制单位/期间/单位。
        Assert.Equal("现金流量表", sheet.GetRow(0).GetCell(0).StringCellValue);
        Assert.Equal("会小企03表", sheet.GetRow(1).GetCell(0).StringCellValue);
        Assert.Equal("编制单位：杭州数从科技有限公司", sheet.GetRow(2).GetCell(0).StringCellValue);
        Assert.Equal("2026年10月", sheet.GetRow(2).GetCell(1).StringCellValue);
        Assert.Equal("单位：元", sheet.GetRow(2).GetCell(3).StringCellValue);

        // 表头列序与主流代账软件一致。
        var header = sheet.GetRow(3);
        Assert.Equal("项目", header.GetCell(0).StringCellValue);
        Assert.Equal("行次", header.GetCell(1).StringCellValue);
        Assert.Equal("本年累计金额", header.GetCell(2).StringCellValue);
        Assert.Equal("本期金额", header.GetCell(3).StringCellValue);

        // 段标题行行次与金额留白；明细行写入行次与金额。
        var section = sheet.GetRow(4);
        Assert.Equal("一、经营活动产生的现金流量：", section.GetCell(0).StringCellValue);
        Assert.Equal(CellType.Blank, section.GetCell(1).CellType);
        Assert.Equal(CellType.Blank, section.GetCell(2).CellType);
        var detail = sheet.GetRow(5);
        Assert.Equal(1.0, detail.GetCell(1).NumericCellValue);
        Assert.Equal(0.01, detail.GetCell(2).NumericCellValue, 3);

        // 金额列负数红字、零值空白格式（#,##0.00;[Red]-#,##0.00;）。
        var amountStyle = detail.GetCell(2).CellStyle;
        Assert.Contains("[Red]", amountStyle.GetDataFormatString());
        var lineStyle = detail.GetCell(1).CellStyle;
        Assert.Equal("0;-0;", lineStyle.GetDataFormatString());
    }

    [Fact]
    public void Build_EnterpriseLayout_IncludesSupplementRows()
    {
        var model = new CashFlowXlsModel(
            "测试1有限公司",
            "2026年10月",
            "会企03表",
            "本期金额",
            [Row(1, "销售商品、提供劳务收到的现金", 100m, 10m)],
            [
                new CashFlowXlsRow("补充资料（将净利润调节为经营活动现金流量）", null, null, null, IsSection: true),
                new CashFlowXlsRow("净利润", null, 50m, 5m, Strong: true),
            ]);

        var bytes = CashFlowXlsBuilder.Build(model);
        using var workbook = new HSSFWorkbook(new MemoryStream(bytes));
        var sheet = workbook.GetSheet("标准现金流量表");

        var supplementTitle = sheet.GetRow(5).GetCell(0).StringCellValue;
        Assert.Contains("补充资料", supplementTitle);
        Assert.Equal("    净利润", sheet.GetRow(6).GetCell(0).StringCellValue);
        Assert.Equal(50.0, sheet.GetRow(6).GetCell(2).NumericCellValue, 3);
    }
}
