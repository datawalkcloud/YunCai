using YunCai.Modules.Accounting.Application;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Assist.Domain;
using YunCai.Modules.Assist.Infrastructure;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Accounting;

/// <summary>
/// 期初余额页「年初余额」列的反算口径（见《设计-辅助核算期初》第 1 节）：
/// 借方科目年初＝期初＋本年累计贷方－本年累计借方，贷方科目年初＝期初＋本年累计借方－本年累计贷方；
/// 累计留空按 0 计，年初启用（1 月）账套累计锁定为零、年初即期初；上级行按子树同口径汇总。
/// </summary>
public sealed class OpeningBalanceYearTests : IDisposable
{
    private readonly SqliteTestContext _db = new();

    public void Dispose() => _db.Dispose();

    private OpeningBalanceService NewService() => new(
        new AccountSetRepository(_db.Context),
        new AccountRepository(_db.Context),
        null,
        new AssistItemRepository(_db.Context));

    private Guid SeedAccount(AccountSet set, string code, string name, BalanceDirection direction)
    {
        var account = Account.CreateRoot(set.Id, code, name,
            direction == BalanceDirection.Debit ? AccountCategory.Asset : AccountCategory.Liability, direction);
        _db.Context.Accounts.Add(account);
        _db.Context.SaveChanges();
        _db.DetachAll();
        return account.Id;
    }

    [Fact]
    public async Task YearOpening_MidYearStart_DebitAndCreditDirectionsFollowFormula()
    {
        var set = _db.AddAccountSet("年中启用账套", startMonth: 7);
        var debit = SeedAccount(set, "1001", "库存现金", BalanceDirection.Debit);
        var credit = SeedAccount(set, "2202", "应付账款", BalanceDirection.Credit);
        var service = NewService();

        var dto = await service.SaveAsync(set.Id, new SaveOpeningBalancesRequest
        {
            Items =
            [
                new OpeningBalanceItem { AccountId = debit, Amount = 10000m, DebitAccum = 3000m, CreditAccum = 1000m },
                new OpeningBalanceItem { AccountId = credit, Amount = 10000m, DebitAccum = 3000m, CreditAccum = 1000m },
            ],
        });

        // 借方科目：10000 + 1000 - 3000 = 8000；贷方科目：10000 + 3000 - 1000 = 12000。
        Assert.Equal(8000m, dto.Rows.Single(r => r.AccountId == debit).YearOpeningBalance);
        Assert.Equal(12000m, dto.Rows.Single(r => r.AccountId == credit).YearOpeningBalance);
    }

    [Fact]
    public async Task YearOpening_MidYearStart_BlankAccumTreatedAsZero()
    {
        var set = _db.AddAccountSet("年中启用账套", startMonth: 7);
        var account = SeedAccount(set, "1012", "其他货币资金", BalanceDirection.Debit);
        var service = NewService();

        var dto = await service.SaveAsync(set.Id, new SaveOpeningBalancesRequest
        {
            Items = [new OpeningBalanceItem { AccountId = account, Amount = 33m }],
        });

        Assert.Equal(33m, dto.Rows.Single().YearOpeningBalance);
    }

    [Fact]
    public async Task YearOpening_JanuaryStart_LocksAccumAndEqualsOpening()
    {
        var set = _db.AddAccountSet("年初启用账套", startMonth: 1);
        var account = SeedAccount(set, "1001", "库存现金", BalanceDirection.Debit);
        var service = NewService();

        var dto = await service.SaveAsync(set.Id, new SaveOpeningBalancesRequest
        {
            Items = [new OpeningBalanceItem { AccountId = account, Amount = 10000m, DebitAccum = 3000m, CreditAccum = 1000m }],
        });

        // 1 月启用时累计一律按零，年初＝期初；提交的累计不落库。
        Assert.Equal(10000m, dto.Rows.Single().YearOpeningBalance);
        var reloaded = (await new AccountRepository(_db.NewContext()).GetAllWithSettingsAsync(set.Id))
            .Single(a => a.Id == account);
        Assert.Null(reloaded.OpeningDebitAccum);
        Assert.Null(reloaded.OpeningCreditAccum);
    }

    [Fact]
    public async Task YearOpening_NonLeafAccount_RollsUpSubtreeFormula()
    {
        var set = _db.AddAccountSet("年中启用账套", startMonth: 7);
        var parent = _db.AddAccount(set, "1001", "库存现金");
        var child = parent.AddChild("100101", "人民币");
        _db.Context.Accounts.Add(child);
        _db.Context.SaveChanges();
        _db.DetachAll();
        var service = NewService();

        var dto = await service.SaveAsync(set.Id, new SaveOpeningBalancesRequest
        {
            Items = [new OpeningBalanceItem { AccountId = child.Id, Amount = 10000m, DebitAccum = 3000m, CreditAccum = 1000m }],
        });

        // 上级行与明细同口径：10000 + 1000 - 3000 = 8000，不再直接取期初余额。
        Assert.Equal(8000m, dto.Rows.Single(r => r.AccountId == parent.Id).YearOpeningBalance);
        Assert.Equal(8000m, dto.Rows.Single(r => r.AccountId == child.Id).YearOpeningBalance);
    }

    [Fact]
    public async Task YearOpening_AssistAccount_ComputesPerLineAndRollsUp()
    {
        var set = _db.AddAccountSet("年中启用账套", startMonth: 7);
        var account = _db.AddAccount(set, "1122", "应收账款");
        account.SetAssistTypes([(AssistType.Customer, true)]);
        set.SetEnabledAssistTypes([AssistType.Customer]);
        var a = AssistItem.Create(set.Id, AssistType.Customer, "C01", "客户甲");
        var b = AssistItem.Create(set.Id, AssistType.Customer, "C02", "客户乙");
        _db.Context.AssistItems.AddRange(a, b);
        _db.Context.SaveChanges();
        _db.DetachAll();
        var service = NewService();

        var dto = await service.SaveAsync(set.Id, new SaveOpeningBalancesRequest
        {
            Items =
            [
                new OpeningBalanceItem
                {
                    AccountId = account.Id,
                    AssistLines =
                    [
                        new OpeningAssistLineInput
                        {
                            CurrencyId = Guid.Empty,
                            Assists = [new AssistRefDto { Type = (int)AssistType.Customer, ItemId = a.Id }],
                            Amount = 1500m,
                            DebitAccum = 200m,
                            CreditAccum = 100m,
                        },
                        new OpeningAssistLineInput
                        {
                            CurrencyId = Guid.Empty,
                            Assists = [new AssistRefDto { Type = (int)AssistType.Customer, ItemId = b.Id }],
                            Amount = 500m,
                        },
                    ],
                },
            ],
        });

        var row = dto.Rows.Single(r => r.AccountId == account.Id);
        // 客户甲：1500 + 100 - 200 = 1400；客户乙累计留空按 0：500；科目行汇总 1900。
        Assert.Equal(1400m, row.AssistRows!.Single(x => x.ComboKey.Contains(a.Id.ToString("N"))).YearOpeningBalance);
        Assert.Equal(500m, row.AssistRows!.Single(x => x.ComboKey.Contains(b.Id.ToString("N"))).YearOpeningBalance);
        Assert.Equal(1900m, row.YearOpeningBalance);
    }
}
