using NPOI.SS.UserModel;
using NPOI.XSSF.UserModel;
using Xunit;
using YunCai.Modules.Invoices.Application;
using YunCai.Modules.Invoices.Domain;
using YunCai.Modules.Invoices.Infrastructure;

namespace YunCai.Tests.Invoices;

/// <summary>
/// 校验发票导出严格对齐税局 / 代账软件的「发票明细（合并表头）」模板列序，
/// 保证导出文件能被对方系统按同模板回读，也能被本平台自身导入闭环。
/// </summary>
public sealed class InvoiceExportTemplateTests
{
    // 与桌面「销项发票_…_数从科技.xls」第一张 sheet 表头逐列一致。
    private static readonly string[] SalesHeader =
    [
        "发票种类", "录入日期", "开票日期", "发票代码", "发票号码", "发票状态", "客户名称",
        "项目", "部门", "职员", "纳税人识别号", "地址及电话", "开户行及账号", "业务类型",
        "合计金额", "税率", "合计税额", "价税合计", "记账期间", "关联凭证", "备注",
        "商品名称", "规格型号", "单位", "数量", "金额", "税率", "税额",
        "征税项目", "计税方法", "印花税税目", "印花税子目",
    ];

    // 与桌面「进项发票_…_xls」第一张 sheet 表头逐列一致：认证日期 / 税款所属期紧跟发票状态之后，
    // 往来单位是供应商名称，行级末段是「进项类型」而非「征税项目」。
    private static readonly string[] PurchaseHeader =
    [
        "发票种类", "录入日期", "开票日期", "发票代码", "发票号码", "发票状态", "认证日期", "税款所属期", "供应商名称",
        "项目", "部门", "职员", "纳税人识别号", "地址及电话", "开户行及账号", "业务类型",
        "合计金额", "税率", "合计税额", "价税合计", "记账期间", "关联凭证", "备注",
        "商品名称", "规格型号", "单位", "数量", "金额", "税率", "税额",
        "进项类型", "计税方法", "印花税税目", "印花税子目",
    ];

    [Fact]
    public void Build_Sales_HeaderMatchesTemplate()
    {
        var headers = ReadHeader(InvoiceExportBuilder.Build([], InvoiceDirection.Sales));
        Assert.Equal(SalesHeader, headers);
    }

    [Fact]
    public void Build_Purchase_HeaderMatchesTemplate()
    {
        var headers = ReadHeader(InvoiceExportBuilder.Build([], InvoiceDirection.Purchase));
        Assert.Equal(PurchaseHeader, headers);
    }

    [Fact]
    public void Build_Sales_LineRowCarriesValues()
    {
        var invoice = new InvoiceDto
        {
            Id = Guid.NewGuid(),
            InvoiceType = "数电发票（普通发票）",
            InputDate = new DateOnly(2026, 12, 18),
            IssueDate = new DateOnly(2026, 12, 16),
            InvoiceNo = "26337200000100150320",
            PartnerName = "保信数电联调",
            TotalAmount = 0.92m,
            TotalTax = 0.08m,
            TotalWithTax = 1.00m,
            Lines =
            [
                new InvoiceLineDto
                {
                    GoodsName = "*生产生活服务*车辆停放服务",
                    Amount = 0.92m,
                    TaxRate = 9m,
                    TaxAmount = 0.08m,
                    TaxItem = "应税服务",
                },
            ],
        };

        var bytes = InvoiceExportBuilder.Build([invoice], InvoiceDirection.Sales);
        using var stream = new MemoryStream(bytes);
        var workbook = new XSSFWorkbook(stream);
        var row = workbook.GetSheetAt(0).GetRow(1)!;

        Assert.Equal("数电发票（普通发票）", row.GetCell(0).StringCellValue);
        Assert.Equal("2026-12-18", row.GetCell(1).StringCellValue);
        Assert.Equal("2026-12-16", row.GetCell(2).StringCellValue);
        Assert.Equal("26337200000100150320", row.GetCell(4).StringCellValue);
        Assert.Equal("保信数电联调", row.GetCell(6).StringCellValue);
        Assert.Equal(0.92, row.GetCell(14).NumericCellValue);   // 合计金额
        Assert.Equal("9%", row.GetCell(15).StringCellValue);    // 票头税率
        Assert.Equal("*生产生活服务*车辆停放服务", row.GetCell(21).StringCellValue); // 商品名称
        Assert.Equal(0.92, row.GetCell(25).NumericCellValue);   // 行金额
        Assert.Equal("9%", row.GetCell(26).StringCellValue);    // 行税率
        Assert.Equal(0.08, row.GetCell(27).NumericCellValue);   // 行税额
        Assert.Equal("应税服务", row.GetCell(28).StringCellValue); // 征税项目
    }

    private static string[] ReadHeader(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        IWorkbook workbook = new XSSFWorkbook(stream);
        var headerRow = workbook.GetSheetAt(0).GetRow(0)!;
        var result = new string[headerRow.LastCellNum];
        for (var i = 0; i < headerRow.LastCellNum; i++)
        {
            result[i] = headerRow.GetCell(i)?.StringCellValue ?? string.Empty;
        }

        return result;
    }
}
