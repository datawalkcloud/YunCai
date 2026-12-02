using Microsoft.EntityFrameworkCore;
using MiniExcelLibs;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Accounting.Application;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.Assist.Infrastructure;
using YunCai.Modules.Expenses.Application;
using YunCai.Modules.Expenses.Domain;
using YunCai.Modules.Expenses.Infrastructure;
using YunCai.Modules.Vouchers.Application;
using YunCai.Modules.Vouchers.Infrastructure;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Expenses;

/// <summary>
/// 费用单据导入导出测试：按单据编号 upsert、金额千分位与货币符号剥离、
/// 坏行逐行报错不整批失败、已入账单据不被文件覆盖，以及导出列名/日期格式与导入侧对得上。
/// </summary>
public sealed class ExpenseImportExportTests : IDisposable
{
    private readonly SqliteTestContext _db = new();
    private readonly AccountSet _accountSet;
    private readonly ExpenseRepository _expenses;
    private readonly ExpenseService _service;

    public ExpenseImportExportTests()
    {
        _accountSet = _db.AddAccountSet("费用账套");
        _expenses = new ExpenseRepository(_db.Context);
        var accountRepository = new AccountRepository(_db.Context);
        _service = new ExpenseService(
            new AccountSetRepository(_db.Context),
            _expenses,
            accountRepository,
            new VoucherService(
                new AccountSetRepository(_db.Context),
                accountRepository,
                new AssistItemRepository(_db.Context),
                new VoucherRepository(_db.Context),
                new AccountAssistGuard()));
    }

    public void Dispose() => _db.Dispose();

    private static ExpenseImportRow Row(
        int row,
        string? billNo = "FY-0001",
        string? billDate = "2026-02-10",
        string? amount = "113",
        string? tax = "13",
        string? reason = "办公费报销",
        string? expenseType = "办公费") => new()
    {
        Row = row,
        BillNo = billNo,
        BillDate = billDate,
        Amount = amount,
        DeductibleTax = tax,
        Reason = reason,
        ExpenseType = expenseType,
        Payee = "张三",
        SettleMethod = "银行转账",
    };

    private async Task<ExpenseBill> SeedBill(string billNo, decimal amount = 113m, decimal tax = 13m, bool posted = false)
    {
        var bill = ExpenseBill.Create(_accountSet.Id, billNo, new DateOnly(2026, 2, 10), "原事由", "办公费", "张三", "银行转账", amount, tax);
        await _expenses.AddBillAsync(bill);
        await _expenses.SaveChangesAsync();
        if (posted)
        {
            // 直接改库置为已入账：导入侧要拦的是状态，不需要真的跑一遍出票
            await _db.Context.Database.ExecuteSqlRawAsync(
                "UPDATE expense_bills SET status = {0} WHERE id = {1}", (int)ExpenseBillStatus.Posted, bill.Id);
            _db.DetachAll();
        }

        return bill;
    }

    [Fact]
    public async Task Import_InvalidDate_ReportsThatRowAndStillImportsTheRest()
    {
        var result = await _service.ImportBillsAsync(_accountSet.Id,
        [
            Row(2, billNo: "FY-0001", billDate: "2026-02-10"),
            Row(3, billNo: "FY-0002", billDate: "2026-02-30"),
        ]);

        Assert.Equal(1, result.Imported);
        var failure = Assert.Single(result.Failures);
        Assert.Equal(3, failure.Row);
        Assert.Equal("单据日期格式不正确，应为 yyyy-MM-dd。", failure.Reason);
        Assert.Equal(["FY-0001"], (await _service.GetBillsAsync(_accountSet.Id)).Select(b => b.BillNo).ToArray());
    }

    [Fact]
    public async Task Import_AmountStripsThousandsAndYuanSigns()
    {
        var result = await _service.ImportBillsAsync(_accountSet.Id,
        [
            Row(2, amount: "￥1,130.00", tax: "130"),
        ]);

        Assert.Equal(1, result.Imported);
        var bill = Assert.Single(await _service.GetBillsAsync(_accountSet.Id));
        Assert.Equal(1130m, bill.Amount);
        Assert.Equal(130m, bill.DeductibleTax);
        // 不含税净额由金额与税额相减得出，是凭证分录的取数口径
        Assert.Equal(1000m, bill.NetAmount);
    }

    [Fact]
    public async Task Import_NonNumericAmount_ReportsThatRowWithoutCreatingAnything()
    {
        var result = await _service.ImportBillsAsync(_accountSet.Id, [Row(4, amount: "一千三")]);

        Assert.Equal(0, result.Imported);
        var failure = Assert.Single(result.Failures);
        Assert.Equal(4, failure.Row);
        Assert.Equal("金额格式不正确，应填写数字（如 1000.00）。", failure.Reason);
        Assert.Empty(await _db.Context.ExpenseBills.ToListAsync());
    }

    [Fact]
    public async Task Import_MatchingBillNo_UpdatesExistingBillInsteadOfAddingAnother()
    {
        await SeedBill("FY-0001", amount: 113m);

        var result = await _service.ImportBillsAsync(_accountSet.Id,
        [
            new ExpenseImportRow { Row = 2, BillNo = " FY-0001 ", BillDate = "2026-03-05", Amount = "226", DeductibleTax = "26", Reason = "改后的事由", ExpenseType = "差旅费" },
        ]);

        Assert.Equal(0, result.Imported);
        Assert.Equal(1, result.Updated);
        var bill = Assert.Single(await _service.GetBillsAsync(_accountSet.Id));
        Assert.Equal(226m, bill.Amount);
        Assert.Equal(200m, bill.NetAmount);
        Assert.Equal(new DateOnly(2026, 3, 5), bill.BillDate);
        Assert.Equal("改后的事由", bill.Reason);
        Assert.Equal("差旅费", bill.ExpenseType);
    }

    [Fact]
    public async Task Import_BlankBillNo_AutoAssignsSmallestFreeNumber()
    {
        await SeedBill("FY-0001");

        var result = await _service.ImportBillsAsync(_accountSet.Id, [Row(2, billNo: "   ")]);

        Assert.Equal(1, result.Imported);
        Assert.Equal(["FY-0001", "FY-0002"], (await _service.GetBillsAsync(_accountSet.Id)).Select(b => b.BillNo).ToArray());
    }

    [Fact]
    public async Task Import_TwoRowsWithoutBillNoInOneFile_GetDistinctNumbers()
    {
        var result = await _service.ImportBillsAsync(_accountSet.Id,
        [
            Row(2, billNo: null),
            Row(3, billNo: null),
        ]);

        Assert.Equal(2, result.Imported);
        Assert.Equal(["FY-0001", "FY-0002"], (await _service.GetBillsAsync(_accountSet.Id)).Select(b => b.BillNo).ToArray());
    }

    [Fact]
    public async Task Import_SameBillNoTwiceInOneFile_KeepsOneBillPerNumber()
    {
        var result = await _service.ImportBillsAsync(_accountSet.Id,
        [
            Row(2, amount: "113"),
            Row(3, amount: "226"),
        ]);

        // 同一个文件里重复的编号按「后者覆盖前者」处理，不能因唯一索引把整份文件打成 500
        Assert.Empty(result.Failures);
        var bill = Assert.Single(await _service.GetBillsAsync(_accountSet.Id));
        Assert.Equal("FY-0001", bill.BillNo);
        Assert.Equal(226m, bill.Amount);
    }

    [Fact]
    public async Task Import_PostedBill_IsRejectedPerRowWithoutTouchingTheBill()
    {
        await SeedBill("FY-0001", amount: 113m, posted: true);

        var result = await _service.ImportBillsAsync(_accountSet.Id,
        [
            Row(2, billNo: "FY-0002", amount: "500", tax: "0"),
            Row(3, billNo: "FY-0001", amount: "999", tax: "0"),
        ]);

        Assert.Equal(1, result.Imported);
        Assert.Equal(0, result.Updated);
        var failure = Assert.Single(result.Failures);
        Assert.Equal(3, failure.Row);
        Assert.Contains("请先删除凭证再修改", failure.Reason);

        var posted = Assert.Single(await _db.Context.ExpenseBills.Where(b => b.BillNo == "FY-0001").ToListAsync());
        Assert.Equal(113m, posted.Amount);
    }

    [Fact]
    public async Task Import_DomainValidationFailure_ReportsChineseReasonWithoutParameterSuffix()
    {
        var result = await _service.ImportBillsAsync(_accountSet.Id, [Row(2, amount: "100", tax: "100")]);

        Assert.Equal(0, result.Imported);
        var failure = Assert.Single(result.Failures);
        Assert.Equal("可抵扣税额必须小于单据金额。", failure.Reason);
        Assert.DoesNotContain("(Parameter", failure.Reason);
    }

    [Fact]
    public async Task Import_MissingReason_FailsThatRowOnly()
    {
        var result = await _service.ImportBillsAsync(_accountSet.Id,
        [
            Row(2, billNo: "FY-0001", reason: "  "),
            Row(3, billNo: "FY-0002"),
        ]);

        Assert.Equal(1, result.Imported);
        var failure = Assert.Single(result.Failures);
        Assert.Equal(2, failure.Row);
        Assert.Equal("费用事由不能为空。", failure.Reason);
    }

    [Fact]
    public async Task Import_BillNoFromAnotherAccountSet_CreatesANewBillHere()
    {
        var other = _db.AddAccountSet("另一个账套");
        var otherRepo = new ExpenseRepository(_db.Context);
        var foreign = ExpenseBill.Create(other.Id, "FY-0001", new DateOnly(2026, 1, 1), "别账套的单据", "办公费", null, null, 10m, 0m);
        await otherRepo.AddBillAsync(foreign);
        await otherRepo.SaveChangesAsync();

        var result = await _service.ImportBillsAsync(_accountSet.Id, [Row(2, billNo: "FY-0001")]);

        Assert.Equal(1, result.Imported);
        Assert.Equal(0, result.Updated);
        Assert.Single(await _service.GetBillsAsync(_accountSet.Id));
        Assert.Equal(10m, (await _service.GetBillsAsync(other.Id)).Single().Amount);
    }

    [Fact]
    public async Task Import_ForUnknownAccountSet_Throws()
    {
        var ex = await Assert.ThrowsAsync<ExpenseException>(() => _service.ImportBillsAsync(Guid.NewGuid(), [Row(2)]));

        Assert.Equal("指定的账套不存在。", ex.Message);
    }

    [Fact]
    public async Task Export_WritesColumnsAndDateShapeTheImporterReads()
    {
        await SeedBill("FY-0001", amount: 1130.5m, tax: 130.5m);

        var rows = ReadSheet(await _service.ExportBillsAsync(_accountSet.Id));

        Assert.Equal(
            ["单据编号", "单据日期", "费用事由", "费用类型", "收款人", "结算方式", "可抵扣税额", "单据金额（含税）", "状态", "关联凭证"],
            rows[0]);
        var data = rows[1];
        Assert.Equal("FY-0001", data[0]);
        // 导入侧用 DateOnly.TryParse(yyyy-MM-dd) 严格解析，导出若改成分隔符/带时间就会整批报「日期格式不正确」
        Assert.Equal("2026-02-10", data[1]);
        Assert.Equal("原事由", data[2]);
        Assert.Equal("130.5", data[6]);
        Assert.Equal("1130.5", data[7]);
        Assert.Equal("已登记", data[8]);
        Assert.Equal(string.Empty, data[9]);
    }

    [Fact]
    public async Task Export_CarriesStatusAndVoucherTextForPostedBill()
    {
        var bill = await SeedBill("FY-0001");
        var voucher = YunCai.Modules.Vouchers.Domain.Voucher.Create(_accountSet.Id, "记", 3, new DateOnly(2026, 2, 10), "管理员");
        _db.Context.Vouchers.Add(voucher);
        await _db.Context.SaveChangesAsync();
        bill.MarkPosted(voucher.Id);
        await _expenses.SaveChangesAsync();

        var rows = ReadSheet(await _service.ExportBillsAsync(_accountSet.Id));

        Assert.Equal("已入账", rows[1][8]);
        Assert.Equal("记-3", rows[1][9]);
    }

    [Fact]
    public void BuildImportTemplate_UsesTheSameHeadersAsExport()
    {
        var rows = ReadSheet(_service.BuildImportTemplate());

        Assert.Equal(
            ["单据编号", "单据日期", "费用事由", "费用类型", "收款人", "结算方式", "可抵扣税额", "单据金额（含税）", "状态", "关联凭证"],
            rows[0]);
    }

    [Fact]
    public async Task Export_ThenReimportIntoSameBook_RoundTripsWithoutTouchingAmounts()
    {
        await SeedBill("FY-0001", amount: 226m, tax: 26m);

        var result = await _service.ImportBillsAsync(_accountSet.Id, ToImportRows(ReadSheet(await _service.ExportBillsAsync(_accountSet.Id))));

        // 导出文件原样回传必须幂等：既不重复建单，也不把金额改坏
        Assert.Equal(0, result.Imported);
        Assert.Equal(1, result.Updated);
        Assert.Empty(result.Failures);
        var bill = Assert.Single(await _service.GetBillsAsync(_accountSet.Id));
        Assert.Equal(226m, bill.Amount);
        Assert.Equal(26m, bill.DeductibleTax);
    }

    private static List<ExpenseImportRow> ToImportRows(List<string[]> rows) => rows.Skip(1).Select((r, i) => new ExpenseImportRow
    {
        Row = i + 2,
        BillNo = r[0],
        BillDate = r[1],
        Reason = r[2],
        ExpenseType = r[3],
        Payee = r[4],
        SettleMethod = r[5],
        DeductibleTax = r[6],
        Amount = r[7],
    }).ToList();

    private static List<string[]> ReadSheet(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        return stream.Query(excelType: ExcelType.XLSX)
            .Cast<IDictionary<string, object>>()
            .Select(row => row.Values.Select(v => v?.ToString() ?? string.Empty).ToArray())
            .ToList();
    }
}
