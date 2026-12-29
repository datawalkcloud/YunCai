using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.Funds.Application;
using YunCai.Modules.Funds.Domain;
using YunCai.Modules.Funds.Infrastructure;
using YunCai.Modules.Vouchers.Domain;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Funds;

/// <summary>
/// 出纳流水重复登记提示测试：只匹配「未关联凭证」且与已过账凭证同科目、同日期、同方向同金额的流水；
/// 草稿 / 已删除凭证不参与匹配；已关联凭证的流水不算重复；可按账簿类型、日期区间与科目范围过滤。
/// </summary>
public sealed class JournalDuplicateServiceTests : IDisposable
{
    private readonly SqliteTestContext _db = new();
    private readonly AccountSet _accountSet;
    private readonly Account _cash;
    private readonly Account _bankA;
    private readonly Account _bankB;
    private readonly Account _revenue;
    private readonly Account _expense;
    private readonly JournalDuplicateService _service;

    public JournalDuplicateServiceTests()
    {
        _accountSet = _db.AddAccountSet("重复提示测试");
        _cash = _db.AddAccount(_accountSet, "100101", "库存现金");
        _bankA = _db.AddAccount(_accountSet, "100201", "工商银行");
        _bankB = _db.AddAccount(_accountSet, "100202", "建设银行");
        _revenue = _db.AddAccount(_accountSet, "600101", "主营业务收入");
        _expense = _db.AddAccount(_accountSet, "560201", "管理费用");
        _service = new JournalDuplicateService(
            new AccountSetRepository(_db.Context),
            new AccountRepository(_db.Context),
            new JournalDuplicateQuery(_db.Context));
    }

    public void Dispose() => _db.Dispose();

    private static DateOnly Mar(int day) => new(2026, 3, day);

    private Voucher SeedVoucher(
        int number,
        DateOnly date,
        Guid debitAccount,
        decimal debit,
        Guid creditAccount,
        decimal credit,
        bool post = true,
        bool softDelete = false)
    {
        var voucher = Voucher.Create(_accountSet.Id, "记", number, date, "测试制单人");
        voucher.AddEntry("测试分录", debitAccount, debit, 0m);
        voucher.AddEntry("测试分录", creditAccount, 0m, credit);
        if (post)
        {
            voucher.Post();
        }

        if (softDelete)
        {
            voucher.SoftDelete(DateTimeOffset.UtcNow);
        }

        _db.Context.Vouchers.Add(voucher);
        _db.Context.SaveChanges();
        return voucher;
    }

    private Journal SeedJournal(JournalType type, Account account, string code, params (DateOnly Date, string Summary, decimal Income, decimal Expense, Guid? VoucherId)[] entries)
    {
        var journal = Journal.Create(_accountSet.Id, type, $"{code} {account.Name}", account.Id, 0m, code);
        foreach (var entry in entries)
        {
            journal.AddEntry(entry.Date, entry.Summary, entry.Income, entry.Expense, voucherId: entry.VoucherId);
        }

        _db.Context.Journals.Add(journal);
        _db.Context.SaveChanges();
        return journal;
    }

    [Fact]
    public async Task CheckAsync_MatchesUnlinkedEntriesAgainstPostedVouchersOnly()
    {
        var sale = SeedVoucher(1, Mar(5), _cash.Id, 500m, _revenue.Id, 500m);
        var pay = SeedVoucher(2, Mar(6), _expense.Id, 200m, _cash.Id, 200m);
        SeedVoucher(3, Mar(7), _cash.Id, 300m, _revenue.Id, 300m, post: false); // 草稿
        SeedVoucher(4, Mar(9), _cash.Id, 400m, _revenue.Id, 400m, softDelete: true); // 回收站

        var journal = SeedJournal(JournalType.Cash, _cash, "001",
            (Mar(5), "收款匹配", 500m, 0m, null),
            (Mar(6), "付款匹配", 0m, 200m, null),
            (Mar(7), "草稿不匹配", 300m, 0m, null),
            (Mar(5), "金额不同", 501m, 0m, null),
            (Mar(8), "日期不同", 500m, 0m, null),
            (Mar(5), "已关联凭证", 500m, 0m, sale.Id),
            (Mar(9), "已删凭证不匹配", 400m, 0m, null));

        var result = await _service.CheckAsync(
            _accountSet.Id, JournalType.Cash, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31));

        Assert.Equal(2, result.Count);
        Assert.Equal(2, result.Matches.Count);
        var income = Assert.Single(result.Matches, m => m.Summary == "收款匹配");
        Assert.Equal(journal.Id, income.JournalId);
        Assert.Equal(journal.Name, income.JournalName);
        Assert.Equal(Mar(5), income.Date);
        Assert.Equal(500m, income.Income);
        Assert.Equal(0m, income.Expense);
        Assert.Equal(sale.Id, income.VoucherId);
        Assert.Equal("记-001", income.VoucherNo);
        Assert.Contains(journal.Entries, e => e.Id == income.EntryId && e.Summary == "收款匹配");

        var expense = Assert.Single(result.Matches, m => m.Summary == "付款匹配");
        Assert.Equal(Mar(6), expense.Date);
        Assert.Equal(200m, expense.Expense);
        Assert.Equal(0m, expense.Income);
        Assert.Equal(pay.Id, expense.VoucherId);
        Assert.Equal("记-002", expense.VoucherNo);
        Assert.DoesNotContain(result.Matches, m => m.Summary == "草稿不匹配");
        Assert.DoesNotContain(result.Matches, m => m.Summary == "已删凭证不匹配");
        Assert.DoesNotContain(result.Matches, m => m.Summary == "金额不同");
        Assert.DoesNotContain(result.Matches, m => m.Summary == "日期不同");
        Assert.DoesNotContain(result.Matches, m => m.Summary == "已关联凭证");
    }

    [Fact]
    public async Task CheckAsync_HonorsDateRangeAndTypeAndAccountScope()
    {
        SeedVoucher(1, Mar(5), _cash.Id, 500m, _revenue.Id, 500m);
        SeedVoucher(2, Mar(6), _bankA.Id, 600m, _revenue.Id, 600m);
        SeedVoucher(3, Mar(6), _bankB.Id, 700m, _revenue.Id, 700m);

        var cashJournal = SeedJournal(JournalType.Cash, _cash, "001",
            (Mar(5), "现金匹配", 500m, 0m, null));
        var bankAJournal = SeedJournal(JournalType.BankDeposit, _bankA, "001",
            (Mar(6), "工行匹配", 600m, 0m, null));
        var bankBJournal = SeedJournal(JournalType.BankDeposit, _bankB, "002",
            (Mar(6), "建行匹配", 700m, 0m, null));

        // 日期区间只保留 6 日之后：现金那笔 5 日的不在结果里。
        var ranged = await _service.CheckAsync(
            _accountSet.Id, JournalType.Cash, new DateOnly(2026, 3, 6), new DateOnly(2026, 3, 31));
        Assert.Empty(ranged.Matches);

        // 省略日期区间：现金匹配 1 笔。
        var allCash = await _service.CheckAsync(_accountSet.Id, JournalType.Cash, null, null);
        var cashMatch = Assert.Single(allCash.Matches);
        Assert.Equal(cashJournal.Id, cashMatch.JournalId);

        // 银行类型合并两个账户：两笔都命中。
        var allBank = await _service.CheckAsync(_accountSet.Id, JournalType.BankDeposit, null, null);
        Assert.Equal(2, allBank.Count);
        Assert.Contains(allBank.Matches, m => m.JournalId == bankAJournal.Id);
        Assert.Contains(allBank.Matches, m => m.JournalId == bankBJournal.Id);

        // 限定工行科目：只返回工行账簿的匹配，不带出现金或建行。
        var onlyA = await _service.CheckAsync(
            _accountSet.Id, JournalType.BankDeposit, null, null, accountId: _bankA.Id);
        var onlyAMatch = Assert.Single(onlyA.Matches);
        Assert.Equal(bankAJournal.Id, onlyAMatch.JournalId);

        // 银行类型选现金科目 / 现金类型选银行科目都应拒绝。
        var wrongBank = await Assert.ThrowsAsync<JournalException>(() => _service.CheckAsync(
            _accountSet.Id, JournalType.BankDeposit, null, null, accountId: _cash.Id));
        Assert.Equal("所选科目不属于银行存款科目。", wrongBank.Message);
        var wrongCash = await Assert.ThrowsAsync<JournalException>(() => _service.CheckAsync(
            _accountSet.Id, JournalType.Cash, null, null, accountId: _bankA.Id));
        Assert.Equal("所选科目不属于库存现金科目。", wrongCash.Message);

        var reversed = await Assert.ThrowsAsync<JournalException>(() => _service.CheckAsync(
            _accountSet.Id, JournalType.Cash, new DateOnly(2026, 3, 31), new DateOnly(2026, 3, 1)));
        Assert.Equal("起始日期不能晚于截止日期。", reversed.Message);
    }

    [Fact]
    public async Task CheckAsync_MultipleVouchersForSameEntry_ReportsEarliestVoucherOnce()
    {
        var first = SeedVoucher(1, Mar(5), _cash.Id, 500m, _revenue.Id, 500m);
        SeedVoucher(2, Mar(5), _cash.Id, 500m, _revenue.Id, 500m);
        SeedJournal(JournalType.Cash, _cash, "001", (Mar(5), "重复收款", 500m, 0m, null));

        var result = await _service.CheckAsync(_accountSet.Id, JournalType.Cash, null, null);

        var match = Assert.Single(result.Matches);
        Assert.Equal(first.Id, match.VoucherId);
        Assert.Equal("记-001", match.VoucherNo);
    }
}
