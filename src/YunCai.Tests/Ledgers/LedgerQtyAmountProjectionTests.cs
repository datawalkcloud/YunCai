using YunCai.Modules.Ledgers.Application;
using Xunit;

namespace YunCai.Tests.Ledgers;

/// <summary>
/// 数量金额式导出 / 打印投影测试：ShowQtyAmount=true 时，明细账的 Excel 导出与 PDF 打印都要带出
/// 数量、单价列（法定数量金额式账页不能只在屏幕上成立）。
/// </summary>
public static class LedgerQtyAmountProjectionTests
{
    private static SubsidiaryLedgerDto SampleDto() => new()
    {
        Meta = new LedgerMetaDto
        {
            AccountSetName = "测试账套",
            CompanyName = "测试公司",
            StartDate = "2026-10-01",
            EndDate = "2026-10-31",
            PeriodText = "2026-10-01 至 2026-10-31",
        },
        Accounts =
        [
            new SubsidiaryLedgerAccountDto
            {
                Code = "1403",
                Name = "原材料",
                Rows =
                [
                    new SubsidiaryLedgerRowDto { Kind = SubsidiaryRowKind.Opening, Summary = "期初余额", Balance = 2000m, BalanceQty = 100m, BalancePrice = 20m },
                    new SubsidiaryLedgerRowDto
                    {
                        Kind = SubsidiaryRowKind.Entry,
                        Date = "2026-10-10",
                        VoucherNo = "记-1",
                        Summary = "采购入库",
                        Debit = 3000m,
                        DebitQty = 100m,
                        DebitPrice = 30m,
                        Direction = "借",
                        Balance = 5000m,
                        BalanceQty = 200m,
                        BalancePrice = 25m,
                    },
                ],
            },
        ],
    };

    private static LedgerQueryOptions QtyOptions() => new() { ShowQtyAmount = true, ShowCounterAccount = false };

    [Fact]
    public static void ExportProjector_QtyMode_EmitsQuantityUnitPriceColumnsAndValues()
    {
        var sheet = LedgerExportProjector.Project(LedgerExportKind.Subsidiary, SampleDto(), QtyOptions());

        Assert.Contains("借方数量", sheet.Columns);
        Assert.Contains("借方单价", sheet.Columns);
        Assert.Contains("余额数量", sheet.Columns);
        Assert.Contains("余额单价", sheet.Columns);

        // 期初行 + 发生额行，合计行不在投影器里（明细账合计在页面上算）。
        var cols = sheet.Columns.ToList();
        var entryRow = sheet.Rows[1];
        var idxQty = cols.IndexOf("借方数量");
        var idxPrice = cols.IndexOf("借方单价");
        Assert.Equal(100m, entryRow[idxQty]);
        Assert.Equal(30m, entryRow[idxPrice]);
    }

    [Fact]
    public static void ExportProjector_WithoutQty_KeepsPlainColumns()
    {
        var sheet = LedgerExportProjector.Project(
            LedgerExportKind.Subsidiary, SampleDto(), new LedgerQueryOptions { ShowCounterAccount = false });

        Assert.DoesNotContain("借方数量", sheet.Columns);
        Assert.Contains("借方", sheet.Columns);
    }

    [Fact]
    public static void PdfProjector_QtyMode_EmitsGroupedQuantityColumns()
    {
        var sheet = LedgerPdfProjector.Project(LedgerExportKind.Subsidiary, SampleDto(), QtyOptions());

        Assert.Contains(sheet.Columns, c => c.Group == "借方" && c.Text == "数量");
        Assert.Contains(sheet.Columns, c => c.Group == "借方" && c.Text == "单价");
        Assert.Contains(sheet.Columns, c => c.Group == "余额" && c.Text == "数量");
        // 合计行（最后一行）单元格数与列数一致：合计(1) + 借3 + 贷3 + 方向1 + 余额3 = 11，span 覆盖前 4 列后仍按叶列铺开。
        var leafCount = sheet.Columns.Count;
        var totalRow = sheet.Rows[^1];
        // 合计首格跨 4 列，其余逐个叶列，总占位应等于叶列数。
        var spans = totalRow.Cells.Sum(c => c.ColSpan);
        Assert.Equal(leafCount, spans);
    }
}
