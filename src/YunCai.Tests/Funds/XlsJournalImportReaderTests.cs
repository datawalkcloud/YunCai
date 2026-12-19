using NPOI.HSSF.UserModel;
using NPOI.SS.UserModel;
using YunCai.Modules.Funds.Application;
using YunCai.Modules.Funds.Infrastructure;
using Xunit;

namespace YunCai.Tests.Funds;

/// <summary>
/// 日记账导入的表头识别回归：既要认单行表头的导入模板，
/// 也要认系统导出账页前面带标题/账户期间说明的三行表头，并跳过初始化余额与合计行。
/// </summary>
public sealed class XlsJournalImportReaderTests
{
    [Fact]
    public void Read_TemplateHeader_ParsesRows()
    {
        using var workbook = new HSSFWorkbook();
        var sheet = workbook.CreateSheet("日记账");
        WriteRow(sheet, 0, "日期", "摘要", "类别", "往来", "收入", "支出", "备注", "导入说明");
        WriteRow(sheet, 1, "2025-11-04", "收到投资款", "收-短期借款", "韩帮贵", "100", "0", "", "");
        WriteRow(sheet, 2, "2025-11-04", "注册支付宝账号", "支-购买材料", "支付宝", "0", "3.83", "", "");

        var rows = Read(workbook);

        Assert.Equal(2, rows.Count);
        Assert.Equal("2025-11-04", rows[0].Date.ToString("yyyy-MM-dd"));
        Assert.Equal("收-短期借款", rows[0].Category);
        Assert.Equal("韩帮贵", rows[0].Counterparty);
        Assert.Equal(100m, rows[0].Income);
        Assert.Equal(3.83m, rows[1].Expense);
    }

    /// <summary>流水号列可被识别并带入 ImportedJournalRow；支付宝/电商导出的多种列名（交易号、商户订单号）都归一到流水号。</summary>
    [Fact]
    public void Read_TransactionNoColumn_ParsedAndAliased()
    {
        using var workbook = new HSSFWorkbook();
        var sheet = workbook.CreateSheet("日记账");
        WriteRow(sheet, 0, "日期", "摘要", "收入", "支出", "商户订单号");
        WriteRow(sheet, 1, "2025-11-04", "收到货款", "100", "0", "2025110422001234567890");
        WriteRow(sheet, 2, "2025-11-05", "支付费用", "0", "3.83", "");

        var rows = Read(workbook);

        Assert.Equal(2, rows.Count);
        Assert.Equal("2025110422001234567890", rows[0].TransactionNo);
        Assert.Null(rows[1].TransactionNo);
    }

    [Fact]
    public void Read_ExportedAccountSheetHeader_ParsesRowsAndSkipsTotals()
    {
        using var workbook = new HSSFWorkbook();
        var sheet = workbook.CreateSheet("002 杭州银行蒋村支行");
        WriteRow(sheet, 0, "杭州银行蒋村支行 日记账", "", "", "", "", "", "", "", "", "");
        WriteRow(sheet, 1, "账户: 002 杭州银行蒋村支行", "", "", "", "2025年10月01日至2026年09月30日", "", "", "", "单位：元", "");
        WriteRow(sheet, 2, "单据编号", "日期", "币别", "摘要", "收支类别", "往来单位", "收入(借方)", "支出(贷方)", "余额", "关联凭证");
        WriteRow(sheet, 3, "", "", "", "初始化余额", "", "", "0", "0", "0", "");
        WriteRow(sheet, 4, "2-002-20251104-1", "2025-11-04", "人民币", "汇兑，投资款", "收-短期借款", "韩帮贵", "100", "0", "100", "2025年11月 记-8");
        WriteRow(sheet, 5, "", "", "", "合计", "", "", "20114.88", "104.7", "20010.18", "");

        var rows = Read(workbook);

        Assert.Single(rows);
        Assert.Equal("2025-11-04", rows[0].Date.ToString("yyyy-MM-dd"));
        Assert.Equal("汇兑，投资款", rows[0].Summary);
        Assert.Equal("收-短期借款", rows[0].Category);
        Assert.Equal("韩帮贵", rows[0].Counterparty);
        Assert.Equal(100m, rows[0].Income);
        Assert.Equal(0m, rows[0].Expense);
    }

    [Fact]
    public void Read_RemarkColumn_Parsed()
    {
        // 备注列应被解析带入 ImportedJournalRow（电商流水的费用明细/订单号常记在此），空白列归一为 null。
        using var workbook = new HSSFWorkbook();
        var sheet = workbook.CreateSheet("日记账");
        WriteRow(sheet, 0, "日期", "摘要", "收入", "支出", "备注");
        WriteRow(sheet, 1, "2025-11-01", "0030130|软件服务费-基础软件服务费", "0", "0.03", "基础软件服务费(5125796642600014624)扣款");
        WriteRow(sheet, 2, "2025-11-02", "交易收款", "4.85", "0", "");

        var rows = Read(workbook);

        Assert.Equal(2, rows.Count);
        Assert.Equal("基础软件服务费(5125796642600014624)扣款", rows[0].Remark);
        Assert.Null(rows[1].Remark);
    }

    private static IReadOnlyList<ImportedJournalRow> Read(IWorkbook workbook)
    {
        var stream = new MemoryStream();
        workbook.Write(stream);
        stream.Position = 0;
        return new XlsJournalImportReader().Read(stream);
    }

    private static void WriteRow(ISheet sheet, int index, params string[] values)
    {
        var row = sheet.CreateRow(index);
        for (var i = 0; i < values.Length; i++)
        {
            row.CreateCell(i).SetCellValue(values[i]);
        }
    }
}
