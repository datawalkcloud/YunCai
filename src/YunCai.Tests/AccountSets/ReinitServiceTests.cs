using YunCai.Modules.Accounting.Application;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.AccountSets.Application;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Auditing.Application;
using YunCai.Modules.Auditing.Infrastructure;
using YunCai.Modules.Funds.Domain;
using YunCai.Modules.Funds.Infrastructure;
using YunCai.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace YunCai.Tests.AccountSets;

/// <summary>
/// 重新初始化测试：清空业务数据之外，还要把预置档案恢复成默认。
/// 预置功能之前建的账套整套科目都不带预置标记，清空时会被整批删掉，
/// 所以这里锁住「删空后按账套准则重种默认科目表」这条链路，以及资金预置（收支类别 + 现金账户）的恢复。
/// </summary>
public sealed class ReinitServiceTests : IDisposable
{
    private readonly SqliteTestContext _db = new();
    private readonly ReinitService _service;
    private readonly AccountRepository _accounts;
    private readonly EntryCategoryRepository _categories;
    private readonly JournalRepository _journals;

    public ReinitServiceTests()
    {
        _accounts = new AccountRepository(_db.Context);
        _categories = new EntryCategoryRepository(_db.Context);
        _journals = new JournalRepository(_db.Context);

        _service = new ReinitService(
            new AccountSetRepository(_db.Context),
            new ReinitRepository(_db.Context),
            new PresetAccountRepository(_db.Context),
            _accounts,
            _categories,
            _journals,
            new OperationLogService(new OperationLogRepository(_db.Context)));
    }

    public void Dispose() => _db.Dispose();

    private Task<ReinitResultDto> Wipe(AccountSet accountSet) =>
        _service.WipeAsync(accountSet.Id, accountSet.Name, "u1", "测试员");

    /// <summary>把聚合内新建的辅助期初明细行显式入库（仓储读的是 AsNoTracking，导航集合不会被跟踪）。</summary>
    private void SaveOpeningLines(Account account)
    {
        foreach (var line in account.OpeningAssistLines)
        {
            _db.Context.Set<AccountOpeningAssistLine>().Add(line);
        }
        _db.Context.SaveChanges();
    }

    [Fact]
    public async Task Wipe_LegacyAccountSet_RestoresDefaultChartForItsStandard()
    {
        // 旧建账路径：整套科目都是普通科目（is_preset=false），清空时一律删除。
        var accountSet = _db.AddAccountSet("老账套", standard: AccountingStandard.SmallBusiness);
        var oldCash = _db.AddAccount(accountSet, "1001", "现金");
        _db.AddAccount(accountSet, "5601", "财务费用");
        _db.DetachAll();

        await Wipe(accountSet);
        _db.DetachAll();

        var all = await _accounts.GetAllAsync(accountSet.Id);
        Assert.Equal(210, all.Count);
        Assert.All(all, account => Assert.True(account.IsPreset));
        // 默认表里的科目名与旧表可以同名（1001 库存现金），但 id 是重种的新一代。
        Assert.Contains("1001", all.Select(a => a.Code));

        // 资金预置同样恢复：19 条收支类别 + 指向新 1001 的现金账户。
        Assert.Equal(19, (await _categories.GetAllAsync(accountSet.Id)).Count);
        var cashJournal = Assert.Single(await _journals.GetAllAsync(accountSet.Id));
        Assert.Equal(all.Single(a => a.Code == "1001").Id, cashJournal.AccountId);
        Assert.NotEqual(oldCash.Id, cashJournal.AccountId);
    }

    [Fact]
    public async Task Wipe_ClearsOpeningAssistLinesAndAccountOpeningFigures()
    {
        var accountSet = _db.AddAccountSet("辅助期初账套", standard: AccountingStandard.Enterprise);
        await AccountPresetSeeder.SeedAsync(
            accountSet.Id, accountSet.Standard, accountSet.AccountCodingScheme,
            new PresetAccountRepository(_db.Context), _accounts);
        _db.DetachAll();

        // 预置末级科目：带辅助期初明细（本币空组合 + 外币组合）与科目自身期初口径。
        var cash = (await _accounts.GetAllAsync(accountSet.Id))
            .First(a => a.IsLeaf && a.Code.StartsWith("1002", StringComparison.Ordinal));
        // 科目期初字段直接落库（实例来自不跟踪的查询，改了再存不一定回写）。
        _db.Context.Accounts.Where(a => a.Id == cash.Id)
            .ExecuteUpdate(s => s
                .SetProperty(a => a.IsQuantityAccounted, true)
                .SetProperty(a => a.Unit, "件")
                .SetProperty(a => a.OpeningBalance, 100m)
                .SetProperty(a => a.OpeningQuantity, 5m)
                .SetProperty(a => a.OpeningDebitAccum, (decimal?)1000m)
                .SetProperty(a => a.OpeningCreditAccum, (decimal?)20m));
        var localLine = cash.GetOrCreateOpeningAssistLine(OpeningAssistCombo.LocalCurrencyId, string.Empty);
        localLine.SetAmounts(100m, 5m);
        localLine.SetAccumulations(1000m, 20m);
        var foreignLine = cash.GetOrCreateOpeningAssistLine(Guid.NewGuid(), "1:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa");
        foreignLine.SetAmounts(70m, 0m);
        foreignLine.SetForeign(10m, 7m, 1);
        SaveOpeningLines(cash);

        // 非预置科目同样挂了明细行：科目被删时明细必须一起走，不能留孤儿行。
        var manual = Account.CreateRoot(accountSet.Id, "1091", "自定义辅助科目", AccountCategory.Asset, BalanceDirection.Debit);
        _db.Context.Accounts.Add(manual);
        _db.Context.SaveChanges();
        var manualLine = manual.GetOrCreateOpeningAssistLine(OpeningAssistCombo.LocalCurrencyId, string.Empty);
        manualLine.SetAmounts(60m, 0m);
        SaveOpeningLines(manual);
        _db.DetachAll();

        await Wipe(accountSet);
        _db.DetachAll();

        Assert.Equal(0, await _db.Context.Set<AccountOpeningAssistLine>().CountAsync());
        var reloaded = (await _accounts.GetAllAsync(accountSet.Id)).Single(a => a.Code == cash.Code);
        Assert.Equal(0m, reloaded.OpeningBalance);
        Assert.Equal(0m, reloaded.OpeningQuantity);
        Assert.Null(reloaded.OpeningDebitAccum);
        Assert.Null(reloaded.OpeningCreditAccum);
        Assert.DoesNotContain("1091", (await _accounts.GetAllAsync(accountSet.Id)).Select(a => a.Code));
    }

    [Fact]
    public async Task Wipe_KeepsOtherAccountSetOpeningAssistLines()
    {
        var target = _db.AddAccountSet("被清空", standard: AccountingStandard.Enterprise);
        var other = _db.AddAccountSet("旁观", standard: AccountingStandard.Enterprise);
        var targetAccount = _db.AddAccount(target, "1122", "辅助科目");
        var otherAccount = _db.AddAccount(other, "1122", "辅助科目");

        var targetLine = targetAccount.GetOrCreateOpeningAssistLine(OpeningAssistCombo.LocalCurrencyId, string.Empty);
        targetLine.SetAmounts(11m, 0m);
        var otherLine = otherAccount.GetOrCreateOpeningAssistLine(OpeningAssistCombo.LocalCurrencyId, "1:bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb");
        otherLine.SetAmounts(22m, 0m);
        otherLine.SetAccumulations(30m, 4m);
        _db.Context.Accounts.Where(a => a.Id == otherAccount.Id)
            .ExecuteUpdate(s => s.SetProperty(a => a.OpeningBalance, 999m));
        _db.Context.SaveChanges();

        _db.DetachAll();

        await Wipe(target);
        _db.DetachAll();

        // 账套隔离：只清本账套的明细行与期初口径。
        Assert.Equal(
            new[] { otherAccount.Id },
            (await _db.Context.Set<AccountOpeningAssistLine>().ToListAsync()).Select(l => l.AccountId).Distinct().ToArray());
        var survivor = Assert.Single(await _db.Context.Set<AccountOpeningAssistLine>().Where(l => l.AccountSetId == other.Id).ToListAsync());
        Assert.Equal(22m, survivor.OpeningBalance);
        // 本账套已删空并按准则重种默认科目表，期初一律归零；旁观账套的期初分毫不动。
        Assert.All(await _accounts.GetAllAsync(target.Id), a => Assert.Equal(0m, a.OpeningBalance));
        Assert.Equal(999m, (await _accounts.GetAllAsync(other.Id)).Single().OpeningBalance);
    }

    [Fact]
    public async Task Wipe_PresetAccountSet_KeepsChartAndDropsManualAccounts()
    {
        var accountSet = _db.AddAccountSet("新账套", standard: AccountingStandard.Enterprise);
        await AccountPresetSeeder.SeedAsync(
            accountSet.Id, accountSet.Standard, accountSet.AccountCodingScheme,
            new PresetAccountRepository(_db.Context), _accounts);

        // 用户自己加的科目：清空后不保留；预置科目留下但期初余额清零。
        var manual = Account.CreateRoot(accountSet.Id, "1091", "自定义科目", AccountCategory.Asset, BalanceDirection.Debit);
        _db.Context.Accounts.Add(manual);
        _db.Context.Accounts.Where(a => a.AccountSetId == accountSet.Id && a.Code == "1001")
            .ExecuteUpdate(s => s.SetProperty(a => a.OpeningBalance, 888m));
        _db.DetachAll();

        await Wipe(accountSet);
        _db.DetachAll();

        var all = await _accounts.GetAllAsync(accountSet.Id);
        Assert.Equal(257, all.Count);
        Assert.DoesNotContain("1091", all.Select(a => a.Code));
        Assert.Equal(0m, all.Single(a => a.Code == "1001").OpeningBalance);
    }

    [Fact]
    public async Task Wipe_DoesNotTouchCurrenciesOrVoucherWords()
    {
        var accountSet = _db.AddAccountSet("只清业务数据", standard: AccountingStandard.Enterprise);
        _db.Context.Currencies.Add(Currency.Create(accountSet.Id, "CNY", "人民币", 1m, CurrencyConvertType.Multiply, true));
        _db.Context.VoucherWords.Add(VoucherWord.Create(accountSet.Id, "记", "记账凭证", true));
        _db.Context.SaveChanges();
        _db.DetachAll();

        await Wipe(accountSet);
        _db.DetachAll();

        Assert.Equal(1, await _db.Context.Currencies.CountAsync(c => c.AccountSetId == accountSet.Id));
        Assert.Equal(1, await _db.Context.VoucherWords.CountAsync(w => w.AccountSetId == accountSet.Id));
    }

    [Fact]
    public async Task Wipe_WrongConfirmName_ThrowsAndKeepsData()
    {
        var accountSet = _db.AddAccountSet("口令不对", standard: AccountingStandard.Enterprise);
        await AccountPresetSeeder.SeedAsync(
            accountSet.Id, accountSet.Standard, accountSet.AccountCodingScheme,
            new PresetAccountRepository(_db.Context), _accounts);
        _db.DetachAll();

        await Assert.ThrowsAsync<ReinitException>(() => _service.WipeAsync(accountSet.Id, "别的名字", "u1", "测试员"));
        _db.DetachAll();

        Assert.Equal(257, (await _accounts.GetAllAsync(accountSet.Id)).Count);
    }
}
