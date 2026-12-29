using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Auditing.Application;
using YunCai.Modules.Auditing.Infrastructure;
using YunCai.Modules.Funds.Domain;
using YunCai.SharedKernel.Infrastructure.Data;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests;

/// <summary>
/// 其他账套的备份只允许恢复到空白账套：这里锁的是「空白账套」的判定口径——
/// 建账预置（预置科目、默认现金账户、收支类别）不算业务数据；凭证、流水、期初、自定义科目等一旦有就不算空白。
/// </summary>
public sealed class BackupBlankAccountSetTests : IDisposable
{
    private readonly SqliteTestContext _db = new();

    public void Dispose() => _db.Dispose();

    private AccountSetBackupService Service(AppDbContext context)
        => new(context, new OperationLogService(new OperationLogRepository(context)));

    private Account MakeAccount(AccountSet set, string code, string name, bool isPreset)
    {
        var account = Account.CreateRoot(set.Id, code, name, AccountCategory.Asset, BalanceDirection.Debit, isPreset: isPreset);
        _db.Context.Accounts.Add(account);
        _db.Context.SaveChanges();
        return account;
    }

    [Fact]
    public async Task SeedOnlyAccountSet_WithPresetAccountAndDefaultJournal_IsBlank()
    {
        var set = _db.AddAccountSet("刚建的账套");
        var cash = MakeAccount(set, "1001", "库存现金", isPreset: true);
        var journal = Journal.Create(set.Id, JournalType.Cash, "现金", cash.Id, 0m, "001");
        _db.Context.Journals.Add(journal);
        _db.Context.EntryCategories.Add(EntryCategory.Create(set.Id, EntryCategoryType.Income, "销售收入", "1"));
        _db.Context.SaveChanges();
        _db.DetachAll();

        using var context = _db.NewContext();
        Assert.True(await Service(context).IsBlankAccountSetAsync(set.Id));
    }

    [Fact]
    public async Task AccountSetWithPostedVoucher_IsNotBlank()
    {
        var set = _db.AddAccountSet("有凭证的账套");
        var cash = MakeAccount(set, "1001", "库存现金", isPreset: true);
        var income = MakeAccount(set, "6001", "主营业务收入", isPreset: true);
        _db.AddVoucher(set.Id, "记", 1, new DateOnly(2026, 1, 15), cash.Id, income.Id);
        _db.DetachAll();

        using var context = _db.NewContext();
        Assert.False(await Service(context).IsBlankAccountSetAsync(set.Id));
    }

    [Fact]
    public async Task AccountSetWithCustomAccount_IsNotBlank()
    {
        var set = _db.AddAccountSet("加过科目的账套");
        MakeAccount(set, "1001", "库存现金", isPreset: true);
        MakeAccount(set, "1601", "自建固定资产", isPreset: false);
        _db.DetachAll();

        using var context = _db.NewContext();
        Assert.False(await Service(context).IsBlankAccountSetAsync(set.Id));
    }

    [Fact]
    public async Task AccountSetWithOpeningBalance_IsNotBlank()
    {
        var set = _db.AddAccountSet("录过期初的账套");
        var cash = MakeAccount(set, "1001", "库存现金", isPreset: true);
        cash.SetOpeningBalance(1000m);
        _db.Context.SaveChanges();
        _db.DetachAll();

        using var context = _db.NewContext();
        Assert.False(await Service(context).IsBlankAccountSetAsync(set.Id));
    }

    [Fact]
    public async Task AccountSetWithJournalEntry_IsNotBlank()
    {
        var set = _db.AddAccountSet("有流水的账套");
        var cash = MakeAccount(set, "1001", "库存现金", isPreset: true);
        var journal = Journal.Create(set.Id, JournalType.Cash, "现金", cash.Id, 0m, "001");
        journal.AddEntry(new DateOnly(2026, 1, 15), "收到货款", 500m, 0m);
        _db.Context.Journals.Add(journal);
        _db.Context.SaveChanges();
        _db.DetachAll();

        using var context = _db.NewContext();
        Assert.False(await Service(context).IsBlankAccountSetAsync(set.Id));
    }

    [Fact]
    public async Task AccountSetWithCashJournalOpeningBalance_IsNotBlank()
    {
        var set = _db.AddAccountSet("现金账有期初的账套");
        var cash = MakeAccount(set, "1001", "库存现金", isPreset: true);
        var journal = Journal.Create(set.Id, JournalType.Cash, "现金", cash.Id, 200m, "001");
        _db.Context.Journals.Add(journal);
        _db.Context.SaveChanges();
        _db.DetachAll();

        using var context = _db.NewContext();
        Assert.False(await Service(context).IsBlankAccountSetAsync(set.Id));
    }

    [Fact]
    public async Task AnotherBlankAccountSet_IsNotAffectedBySiblingAccountSetData()
    {
        var blank = _db.AddAccountSet("空白账套");
        MakeAccount(blank, "1001", "库存现金", isPreset: true);

        var used = _db.AddAccountSet("在用账套");
        var cash = MakeAccount(used, "1001", "库存现金", isPreset: true);
        var income = MakeAccount(used, "6001", "主营业务收入", isPreset: true);
        _db.AddVoucher(used.Id, "记", 1, new DateOnly(2026, 1, 15), cash.Id, income.Id);
        _db.DetachAll();

        using var context = _db.NewContext();
        var service = Service(context);
        Assert.False(await service.IsBlankAccountSetAsync(used.Id));
        Assert.True(await service.IsBlankAccountSetAsync(blank.Id));
    }
}
