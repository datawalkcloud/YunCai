using NPOI.SS.UserModel;
using NPOI.XSSF.UserModel;
using YunCai.Modules.Vouchers.Application;
using YunCai.Modules.Vouchers.Infrastructure;
using Xunit;

namespace YunCai.Tests.Vouchers;

/// <summary>
/// 凭证导入读取器测试：本系统/平台口径的规范表头、外部简写表头（凭证字号/科目代码/借方/贷方）、
/// 带标题行的账页导出、以及合计行跳过，全部用 NPOI 现造工簿验证，不依赖磁盘文件。
/// </summary>
public sealed class XlsVoucherImportReaderTests
{
    private static List<ImportedVoucherRow> Read(byte[] xlsx)
    {
        using var stream = new MemoryStream(xlsx);
        return [.. new XlsVoucherImportReader().Read(stream)];
    }

    /// <summary>造一张 xlsx：可指定标题行、表头行与数据行，行内按顺序填单元格文本。</summary>
    private static byte[] Workbook(string[]? titleRows, string[] header, params string[][] dataRows)
    {
        using var workbook = new XSSFWorkbook();
        var sheet = workbook.CreateSheet("凭证列表");

        foreach (var title in titleRows ?? [])
        {
            sheet.CreateRow(sheet.LastRowNum + (sheet.PhysicalNumberOfRows == 0 ? 0 : 1))
                 .CreateCell(0).SetCellValue(title);
        }

        var headerRow = sheet.CreateRow(sheet.LastRowNum + (sheet.PhysicalNumberOfRows == 0 ? 0 : 1));
        for (var c = 0; c < header.Length; c++)
        {
            headerRow.CreateCell(c).SetCellValue(header[c]);
        }

        foreach (var data in dataRows)
        {
            var row = sheet.CreateRow(sheet.LastRowNum + 1);
            for (var c = 0; c < data.Length; c++)
            {
                row.CreateCell(c).SetCellValue(data[c]);
            }
        }

        using var stream = new MemoryStream();
        workbook.Write(stream, leaveOpen: true);
        return stream.ToArray();
    }

    [Fact]
    public void Read_PlatformExport_ResolvesCanonicalHeaders()
    {
        var rows = Read(Workbook(
            null,
            ["日期", "凭证号", "行号", "摘要", "科目编码", "科目名称", "借方本币", "贷方本币", "制单人", "审核人", "附件数"],
            ["2026-11-01", "记-1", "1", "收到投资款", "1002", "银行存款", "500000", "0", "admin", "", "1"],
            ["2026-11-01", "记-1", "2", "收到投资款", "4001", "实收资本", "0", "500000", "admin", "", "1"]));

        Assert.Equal(2, rows.Count);
        Assert.Equal(1, rows[0].RowNumber);
        Assert.Equal(new DateOnly(2026, 11, 1), rows[0].Date);
        Assert.Equal("记-1", rows[0].VoucherNo);
        Assert.Equal("收到投资款", rows[0].Summary);
        Assert.Equal("1002", rows[0].AccountCode);
        Assert.Equal("银行存款", rows[0].AccountName);
        Assert.Equal(500000m, rows[0].Debit);
        Assert.Equal(0m, rows[1].Debit);
        Assert.Equal(500000m, rows[1].Credit);
        Assert.Equal("admin", rows[0].Preparer);
        Assert.Equal(1, rows[0].AttachmentCount);
    }

    [Fact]
    public void Read_ExternalAliasedHeaders_ResolvesCanonicalColumns()
    {
        // 外部平台导出的列名更简：凭证字号/科目代码/借方/贷方/附件
        var rows = Read(Workbook(
            null,
            ["日期", "凭证字号", "摘要", "科目代码", "借方", "贷方", "附件"],
            ["2026-11-02", "转-3", "计提折旧", "1602", "1200", "0", "0"],
            ["2026-11-02", "转-3", "计提折旧", "6602", "0", "1200", "0"]));

        Assert.Equal(2, rows.Count);
        Assert.Equal("转-3", rows[0].VoucherNo);
        Assert.Equal("1602", rows[0].AccountCode);
        Assert.Equal(1200m, rows[0].Debit);
        Assert.Equal(1200m, rows[1].Credit);
        Assert.Equal(0, rows[0].AttachmentCount);
    }

    [Fact]
    public void Read_TitledExport_LocatesHeaderBelowTitles()
    {
        var rows = Read(Workbook(
            ["凭证列表", "账套：示例科技有限公司　期间：20251001-20260930"],
            ["日期", "凭证号", "摘要", "科目编码", "借方本币", "贷方本币"],
            ["2026-11-03", "记-2", "支付办公费", "660201", "350", "0"],
            ["2026-11-03", "记-2", "支付办公费", "1002", "0", "350"]));

        Assert.Equal(2, rows.Count);
        Assert.Equal("记-2", rows[0].VoucherNo);
        Assert.Equal("660201", rows[0].AccountCode);
    }

    [Fact]
    public void Read_SummaryAndBlankRows_Skipped()
    {
        var rows = Read(Workbook(
            null,
            ["日期", "凭证号", "摘要", "科目编码", "借方本币", "贷方本币"],
            ["2026-11-04", "记-3", "报销差旅费", "660202", "800", "0"],
            ["", "", "合计", "", "800", "0"],
            ["", "", "", "", "", ""]));

        Assert.Single(rows);
        Assert.Equal("记-3", rows[0].VoucherNo);
    }

    [Fact]
    public void Read_QuantityAndAssistColumns_Parsed()
    {
        // 往返新增列：数量、单价、辅助核算（类别编号:档案编码，分号连接多项）。
        var rows = Read(Workbook(
            null,
            ["日期", "凭证号", "行号", "摘要", "科目编码", "科目名称", "借方本币", "贷方本币", "数量", "单价", "辅助核算", "制单人", "审核人", "附件数"],
            ["2026-11-06", "记-5", "1", "采购材料", "1403", "原材料", "500", "0", "10", "50.00", "4:WL001;5:BM-05", "admin", "", "1"],
            ["2026-11-06", "记-5", "2", "采购材料", "1002", "银行存款", "0", "500", "0", "0", "", "admin", "", "1"]));

        Assert.Equal(2, rows.Count);
        Assert.Equal(10m, rows[0].Quantity);
        Assert.Equal(50.00m, rows[0].UnitPrice);
        Assert.Equal("4:WL001;5:BM-05", rows[0].AssistText);
        // 无数量/辅助的分录按 0 与空回读。
        Assert.Equal(0m, rows[1].Quantity);
        Assert.Equal(0m, rows[1].UnitPrice);
        Assert.Equal(string.Empty, rows[1].AssistText);
    }

    [Fact]
    public void Read_LegacyTemplateWithoutNewColumns_DefaultsToZeroAndEmpty()
    {
        // 旧模板不含数量/单价/辅助核算列，应保持兼容：新字段回读为 0/空，其余列照常解析。
        var rows = Read(Workbook(
            null,
            ["日期", "凭证号", "行号", "摘要", "科目编码", "科目名称", "借方本币", "贷方本币", "制单人", "审核人", "附件数"],
            ["2026-11-07", "记-6", "1", "支付办公费", "660201", "办公费", "350", "0", "admin", "", "1"],
            ["2026-11-07", "记-6", "2", "支付办公费", "1002", "银行存款", "0", "350", "admin", "", "1"]));

        Assert.Equal(2, rows.Count);
        Assert.Equal(350m, rows[0].Debit);
        Assert.Equal(0m, rows[0].Quantity);
        Assert.Equal(0m, rows[0].UnitPrice);
        Assert.Equal(string.Empty, rows[0].AssistText);
    }

    [Fact]
    public void Read_MissingRequiredColumns_ThrowsWithColumnHint()    {
        var ex = Assert.Throws<VoucherImportException>(
            () => Read(Workbook(
                null,
                ["日期", "摘要", "科目名称", "借方本币", "贷方本币"],
                ["2026-11-05", "无凭证号", "库存现金", "100", "0"])));

        Assert.Contains("凭证号", ex.Message);
    }

    [Fact]
    public void Read_GibberishHeaders_ThrowsWithColumnHint()
    {
        // 定位失败退回首行，由缺列校验给出精确的「缺日期」提示，而不是笼统的缺表头。
        var ex = Assert.Throws<VoucherImportException>(
            () => Read(Workbook(
                null,
                ["随便", "写写"],
                ["a", "b"])));

        Assert.Contains("缺少必要列「日期」", ex.Message);
    }
}
