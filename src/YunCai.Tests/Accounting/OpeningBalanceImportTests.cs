using System.IO;
using YunCai.Modules.Accounting.Application;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Tests.Support;
using Microsoft.EntityFrameworkCore;
using NPOI.SS.UserModel;
using NPOI.XSSF.UserModel;
using Xunit;

namespace YunCai.Tests.Accounting;

/// <summary>
/// 旧账导入只带「科目编码 + 金额」时，不得把科目既有的期初数量与借贷累计清零（设计第 3 节，P0）。
/// </summary>
public sealed class OpeningBalanceImportTests : IDisposable
{
    private readonly SqliteTestContext _db = new();
    private readonly AccountSet _accountSet;
    private readonly Account _account;

    public OpeningBalanceImportTests()
    {
        // 年中启用才有「年初至启用月前」的借/贷累计（1 月启用会锁零）。
        _accountSet = _db.AddAccountSet("导入测试账套", startMonth: 7);
        _account = _db.AddAccount(_accountSet, "1001", "库存现金");
        _account.SetQuantityAccounting(true, "件");
        _db.Context.SaveChanges();

        // 先写入既有：金额 6000、数量 10、借累计 100、贷累计 50。
        var service = BuildService();
        service.SaveAsync(_accountSet.Id, new SaveOpeningBalancesRequest
        {
            Items = [new OpeningBalanceItem { AccountId = _account.Id, Amount = 6000m, Quantity = 10m, DebitAccum = 100m, CreditAccum = 50m }],
        }).GetAwaiter().GetResult();
        _db.DetachAll();
    }

    public void Dispose() => _db.Dispose();

    private OpeningBalanceService BuildService() => new(
        new AccountSetRepository(_db.Context),
        new AccountRepository(_db.Context),
        null,
        null);

    private OpeningBalanceImportService BuildImportService() => new(BuildService(), new AccountRepository(_db.Context));

    private static Stream BuildWorkbook(string code, decimal balance)
    {
        using var wb = new XSSFWorkbook();
        var sheet = wb.CreateSheet("科目余额表");
        var header = sheet.CreateRow(0);
        header.CreateCell(0).SetCellValue("科目编码");
        header.CreateCell(1).SetCellValue("期初余额");
        var data = sheet.CreateRow(1);
        data.CreateCell(0).SetCellValue(code);
        data.CreateCell(1).SetCellValue((double)balance);
        var ms = new MemoryStream();
        wb.Write(ms, true); // leaveOpen=true：写完不关流，回到起点供导入读取
        ms.Position = 0;
        return ms;
    }

    [Fact]
    public async Task Import_AmountOnly_PreservesExistingQuantityAndAccum()
    {
        var result = await BuildImportService().ImportAsync(_accountSet.Id, BuildWorkbook("1001", 7000m));
        Assert.Empty(result.Failures);
        Assert.Equal(1, result.Updated);

        var acc = await _db.NewContext().Accounts.SingleAsync(a => a.Id == _account.Id);
        var lines = await _db.NewContext().AccountOpeningAssistLines.Where(l => l.AccountId == _account.Id).ToListAsync();
        Assert.Empty(lines); // 普通科目不产生辅助明细
        // 金额被更新为导入值。
        Assert.Equal(7000m, acc.OpeningBalance);
        // 数量与借贷累计必须保留，不被清零（P0 回归）。
        Assert.Equal(10m, acc.OpeningQuantity);
        Assert.Equal(100m, acc.OpeningDebitAccum);
        Assert.Equal(50m, acc.OpeningCreditAccum);
    }
}
