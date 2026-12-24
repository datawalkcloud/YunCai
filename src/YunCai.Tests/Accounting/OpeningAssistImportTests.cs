using System.IO;
using YunCai.Modules.Accounting.Application;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.Assist.Application;
using YunCai.Modules.Assist.Domain;
using YunCai.Modules.Assist.Infrastructure;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Tests.Support;
using Microsoft.EntityFrameworkCore;
using NPOI.SS.UserModel;
using NPOI.XSSF.UserModel;
using Xunit;

namespace YunCai.Tests.Accounting;

/// <summary>
/// 辅助期初 Excel 导入：模板按科目辅助维度生成；导入按「名称 / 编码 / 纯数字编码」解析组合，
/// 并对未知档案、缺必填、文件内重复、与已有组合重复分别给出失败行；服务只解析不落库。
/// </summary>
public sealed class OpeningAssistImportTests : IDisposable
{
    private readonly SqliteTestContext _db = new();
    private readonly AccountSet _accountSet;
    private readonly Account _account;
    private readonly Guid _custA;
    private readonly Guid _custB;
    private readonly Guid _custNum;
    private readonly Guid _projA;
    private readonly OpeningAssistImportService _service;

    public OpeningAssistImportTests()
    {
        _accountSet = _db.AddAccountSet("辅助导入账套");
        _account = _db.AddAccount(_accountSet, "1122", "应收账款");
        _account.SetAssistTypes([(AssistType.Customer, true), (AssistType.Project, false)]);
        _accountSet.SetEnabledAssistTypes([AssistType.Customer, AssistType.Project]);

        var a = AssistItem.Create(_accountSet.Id, AssistType.Customer, "C01", "客户甲");
        var b = AssistItem.Create(_accountSet.Id, AssistType.Customer, "C02", "客户乙");
        var num = AssistItem.Create(_accountSet.Id, AssistType.Customer, "0001", "客户丙");
        var proj = AssistItem.Create(_accountSet.Id, AssistType.Project, "P01", "项目A");
        _db.Context.AssistItems.AddRange(a, b, num, proj);
        _db.Context.SaveChanges();
        _custA = a.Id;
        _custB = b.Id;
        _custNum = num.Id;
        _projA = proj.Id;
        _db.DetachAll();

        _service = new OpeningAssistImportService(
            new AccountRepository(_db.Context),
            new AssistItemRepository(_db.Context),
            new AssistCategoryService(_db.Context));
    }

    public void Dispose() => _db.Dispose();

    private static void Set(ISheet sheet, int row, int col, string value)
        => sheet.GetRow(row).CreateCell(col).SetCellValue(value);

    private static void SetNum(ISheet sheet, int row, int col, double value)
        => sheet.GetRow(row).CreateCell(col).SetCellValue(value);

    private static Stream ToStream(XSSFWorkbook wb)
    {
        var ms = new MemoryStream();
        wb.Write(ms, true);
        ms.Position = 0;
        return ms;
    }

    /// <summary>表头：客户 / 项目 / 期初余额。数据行覆盖各解析分支。</summary>
    private static XSSFWorkbook BuildWorkbook()
    {
        var wb = new XSSFWorkbook();
        var sheet = wb.CreateSheet("辅助期初");
        var header = sheet.CreateRow(0);
        header.CreateCell(0).SetCellValue("客户");
        header.CreateCell(1).SetCellValue("项目");
        header.CreateCell(2).SetCellValue("期初余额");

        sheet.CreateRow(1); Set(sheet, 1, 0, "客户甲"); Set(sheet, 1, 1, "项目A"); SetNum(sheet, 1, 2, 100);   // 名称 + 可选维度
        sheet.CreateRow(2); Set(sheet, 2, 0, "C02"); SetNum(sheet, 2, 2, 200);                                   // 编码
        sheet.CreateRow(3); SetNum(sheet, 3, 0, 1); SetNum(sheet, 3, 2, 300);                                    // 纯数字编码去前导零 → 0001
        sheet.CreateRow(4); Set(sheet, 4, 0, "不存在"); SetNum(sheet, 4, 2, 10);                                 // 未知档案
        sheet.CreateRow(5); Set(sheet, 5, 1, "项目A"); SetNum(sheet, 5, 2, 20);                                  // 缺必填客户
        sheet.CreateRow(6); Set(sheet, 6, 0, "客户甲"); Set(sheet, 6, 1, "项目A"); SetNum(sheet, 6, 2, 30);       // 文件内重复
        sheet.CreateRow(7);                                                                                      // 空行忽略
        return wb;
    }

    [Fact]
    public async Task BuildTemplate_ProducesWorkbookWithSheets()
    {
        var bytes = await _service.BuildTemplateAsync(_accountSet.Id, _account.Id);
        Assert.True(bytes.Length > 0);
        using var wb = new XSSFWorkbook(new MemoryStream(bytes));
        var data = wb.GetSheet("辅助期初");
        Assert.NotNull(data);
        Assert.NotNull(wb.GetSheet("可选档案"));
        // 下拉数据源为隐藏页，且每个有可选档案的维度都配了一个下拉校验（客户、项目各一）。
        var sourceIdx = wb.GetSheetIndex("下拉数据");
        Assert.True(sourceIdx >= 0);
        Assert.Equal(SheetVisibility.Hidden, wb.GetSheetVisibility(sourceIdx));
        // 下拉源逐列写：首列（客户）也必须落数据，防止 XSSF CreateRow 覆盖导致某列被抹空。
        // 源列写的是档案名称；客户按编码 Ordinal 排序首位是 "0001"→「客户丙」。
        var src = wb.GetSheet("下拉数据");
        Assert.Equal("客户丙", src.GetRow(0).GetCell(0).StringCellValue);
        Assert.Equal("项目A", src.GetRow(0).GetCell(1).StringCellValue);
        Assert.Equal(2, ((XSSFSheet)data).GetDataValidations().Count);
        var header = data.GetRow(0);
        Assert.Equal("客户*", header.GetCell(0).StringCellValue);
        Assert.Equal("期初余额", header.GetCell(2).StringCellValue);
    }

    [Fact]
    public void BuildFileName_IsDynamicAndSanitized()
    {
        var name = OpeningAssistImportService.BuildFileName("1122", "应收账款/往来");
        Assert.Contains("1122", name);
        Assert.Contains("应收账款", name);
        Assert.DoesNotContain("/", name);
        Assert.EndsWith(".xlsx", name);
    }

    [Fact]
    public async Task Parse_ResolvesCombosAndReportsFailures()
    {
        var result = await _service.ParseAsync(_accountSet.Id, _account.Id, ToStream(BuildWorkbook()));

        // 三条合法组合：客户甲+项目A、C02、0001。
        Assert.Equal(3, result.Items.Count);
        var byName = result.Items.Single(i => i.Row == 2);
        Assert.Contains(byName.Assists, x => x.Type == (int)AssistType.Customer && x.ItemId == _custA);
        Assert.Contains(byName.Assists, x => x.Type == (int)AssistType.Project && x.ItemId == _projA);
        Assert.Equal(100m, byName.Amount);
        Assert.Contains(result.Items.Single(i => i.Row == 3).Assists, x => x.ItemId == _custB);
        Assert.Contains(result.Items.Single(i => i.Row == 4).Assists, x => x.ItemId == _custNum);

        // 未知档案、缺必填、文件内重复各一条失败。
        Assert.Contains(result.Failures, f => f.Row == 5 && f.Reason.Contains("不存在"));
        Assert.Contains(result.Failures, f => f.Row == 6 && f.Reason.Contains("必填"));
        Assert.Contains(result.Failures, f => f.Row == 7 && f.Reason.Contains("重复"));
    }

    [Fact]
    public async Task Parse_RejectsComboAlreadyPersisted()
    {
        // 先落库一条「客户甲」本币组合，再导入同名行 → 视为已存在。
        var opening = new OpeningBalanceService(
            new AccountSetRepository(_db.Context),
            new AccountRepository(_db.Context),
            null,
            new AssistItemRepository(_db.Context));
        await opening.SaveAsync(_accountSet.Id, new SaveOpeningBalancesRequest
        {
            Items = [new OpeningBalanceItem
            {
                AccountId = _account.Id,
                AssistLines = [new OpeningAssistLineInput
                {
                    CurrencyId = Guid.Empty,
                    Assists = [new AssistRefDto { Type = (int)AssistType.Customer, ItemId = _custA }],
                    Amount = 500m,
                }],
            }],
        });
        _db.DetachAll();

        var wb = new XSSFWorkbook();
        var sheet = wb.CreateSheet("辅助期初");
        var header = sheet.CreateRow(0);
        header.CreateCell(0).SetCellValue("客户");
        header.CreateCell(1).SetCellValue("期初余额");
        sheet.CreateRow(1); Set(sheet, 1, 0, "客户甲"); SetNum(sheet, 1, 1, 600);

        var result = await _service.ParseAsync(_accountSet.Id, _account.Id, ToStream(wb));
        Assert.Empty(result.Items);
        Assert.Single(result.Failures);
        Assert.Contains("已存在", result.Failures[0].Reason);
    }
}
