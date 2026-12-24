using YunCai.Modules.Accounting.Application;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Assist.Domain;
using YunCai.Modules.Assist.Infrastructure;
using YunCai.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace YunCai.Tests.Accounting;

/// <summary>
/// 辅助核算科目期初明细的读写校验（见《设计-辅助核算期初》第 1/4/5 节）：
/// 组合键归一、必填维度、重复组合、跨账套档案、删除保护、版本并发、总额派生与「未录入辅助核算」承接旧额。
/// </summary>
public sealed class OpeningBalanceAssistTests : IDisposable
{
    private readonly SqliteTestContext _db = new();
    private readonly AccountSet _accountSet;
    private readonly Account _account;
    private readonly Guid _custA;
    private readonly Guid _custB;
    private readonly OpeningBalanceService _service;

    public OpeningBalanceAssistTests()
    {
        _accountSet = _db.AddAccountSet("测试账套");
        _account = _db.AddAccount(_accountSet, "1122", "应收账款");
        _account.SetAssistTypes([(AssistType.Customer, true)]);
        _accountSet.SetEnabledAssistTypes([AssistType.Customer]);

        var a = AssistItem.Create(_accountSet.Id, AssistType.Customer, "C01", "客户甲");
        var b = AssistItem.Create(_accountSet.Id, AssistType.Customer, "C02", "客户乙");
        _db.Context.AssistItems.AddRange(a, b);
        _db.Context.SaveChanges();
        _custA = a.Id;
        _custB = b.Id;
        _db.DetachAll();

        _service = new OpeningBalanceService(
            new AccountSetRepository(_db.Context),
            new AccountRepository(_db.Context),
            null,
            new AssistItemRepository(_db.Context));
    }

    public void Dispose() => _db.Dispose();

    private static OpeningAssistLineInput Line(Guid? id, Guid itemId, decimal amount, int? version = null)
        => new()
        {
            Id = id,
            CurrencyId = Guid.Empty,
            Assists = [new AssistRefDto { Type = (int)AssistType.Customer, ItemId = itemId }],
            Amount = amount,
            ExpectedVersion = version,
        };

    [Fact]
    public async Task Save_ContinueSplitAfterReload_RejectsInflatedTotal()
    {
        // 旧余额 2000，第一次分配：未分配 500 + 客户甲 1500。
        var legacyAcc = await new AccountRepository(_db.Context).GetAllWithSettingsAsync(_accountSet.Id);
        legacyAcc.First(a => a.Id == _account.Id).SetOpeningBalance(2000m);
        await _db.Context.SaveChangesAsync();
        _db.DetachAll();

        await _service.SaveAsync(_accountSet.Id, new SaveOpeningBalancesRequest
        {
            Items = [new OpeningBalanceItem
            {
                AccountId = _account.Id,
                AssistLines =
                [
                    new OpeningAssistLineInput { CurrencyId = Guid.Empty, Assists = Array.Empty<AssistRefDto>(), Amount = 500m },
                    Line(null, _custA, 1500m),
                ],
            }],
        });
        _db.DetachAll();

        // 重新打开后继续分配（模拟旧逻辑错误：未分配没扣减、甲加到 2000 → 合计 2500）→ 必须拒绝。
        await Assert.ThrowsAsync<OpeningBalanceException>(() => _service.SaveAsync(_accountSet.Id, new SaveOpeningBalancesRequest
        {
            Items = [new OpeningBalanceItem
            {
                AccountId = _account.Id,
                AssistLines =
                [
                    new OpeningAssistLineInput { CurrencyId = Guid.Empty, Assists = Array.Empty<AssistRefDto>(), Amount = 500m },
                    Line(null, _custA, 2000m),
                ],
            }],
        }));
        _db.DetachAll();

        // 正确载荷：未分配扣到 0、甲 2000 → 合计仍 2000，通过。
        await _service.SaveAsync(_accountSet.Id, new SaveOpeningBalancesRequest
        {
            Items = [new OpeningBalanceItem
            {
                AccountId = _account.Id,
                AssistLines =
                [
                    new OpeningAssistLineInput { CurrencyId = Guid.Empty, Assists = Array.Empty<AssistRefDto>(), Amount = 0m },
                    Line(null, _custA, 2000m),
                ],
            }],
        });

        var acc = await _db.NewContext().Accounts.SingleAsync(a => a.Id == _account.Id);
        Assert.Equal(2000m, acc.OpeningBalance); // 分次拆分后不虚增
    }

    [Fact]
    public async Task Save_LegacySplit_ResidualKeepsTotalConstant()
    {
        // 拆分模式落地：未分配残差 500 + 职员甲 1500 = 科目总额 2000（前端负责算残差，后端按明细求和）。
        await _service.SaveAsync(_accountSet.Id, new SaveOpeningBalancesRequest
        {
            Items = [new OpeningBalanceItem
            {
                AccountId = _account.Id,
                AssistLines =
                [
                    new OpeningAssistLineInput { CurrencyId = Guid.Empty, Assists = Array.Empty<AssistRefDto>(), Amount = 500m },
                    Line(null, _custA, 1500m),
                ],
            }],
        });

        var acc = await _db.NewContext().Accounts.SingleAsync(a => a.Id == _account.Id);
        Assert.Equal(2000m, acc.OpeningBalance); // 不重复累计
    }

    [Fact]
    public async Task ComboKey_Normalize_IsOrderIndependent()
    {
        var x = OpeningAssistCombo.Normalize([
            new AssistRef(AssistType.Project, Guid.Parse("00000000-0000-0000-0000-000000000002")),
            new AssistRef(AssistType.Customer, Guid.Parse("00000000-0000-0000-0000-000000000001")),
        ]);
        var y = OpeningAssistCombo.Normalize([
            new AssistRef(AssistType.Customer, Guid.Parse("00000000-0000-0000-0000-000000000001")),
            new AssistRef(AssistType.Project, Guid.Parse("00000000-0000-0000-0000-000000000002")),
        ]);
        Assert.Equal(x, y);
        Assert.NotEqual(string.Empty, x);
        Assert.True(OpeningAssistCombo.IsEmpty(OpeningAssistCombo.Normalize([])));
    }

    [Fact]
    public async Task Save_TwoCustomerLines_AccountTotalIsSum()
    {
        var dto = await _service.SaveAsync(_accountSet.Id, new SaveOpeningBalancesRequest
        {
            Items = [new OpeningBalanceItem
            {
                AccountId = _account.Id,
                AssistLines = [Line(null, _custA, 600m), Line(null, _custB, 400m)],
            }],
        });

        var row = Assert.Single(dto.Rows, r => r.AccountId == _account.Id);
        Assert.Equal(1000m, row.OpeningBalance);
        Assert.Equal(2, row.AssistRows.Count(a => !OpeningAssistCombo.IsEmpty(a.ComboKey)));

        var reloaded = await new AccountRepository(_db.NewContext()).GetAllWithSettingsAsync(_accountSet.Id);
        var savedAccount = reloaded.First(a => a.Id == _account.Id);
        Assert.Equal(1000m, savedAccount.OpeningBalance);
        Assert.Equal(2, savedAccount.OpeningAssistLines.Count);
    }

    [Fact]
    public async Task Save_MissingRequiredDimension_Throws()
    {
        // 空组合（未录入辅助核算）作为待分配承接允许，但缺必填维度的「部分填写」组合应拒绝：
        // 这里构造一个引用了未配置维度（项目）的组合来触发维度校验。
        await Assert.ThrowsAsync<OpeningBalanceException>(() => _service.SaveAsync(_accountSet.Id, new SaveOpeningBalancesRequest
        {
            Items = [new OpeningBalanceItem
            {
                AccountId = _account.Id,
                AssistLines = [new OpeningAssistLineInput
                {
                    CurrencyId = Guid.Empty,
                    Assists = [new AssistRefDto { Type = (int)AssistType.Project, ItemId = _custA }],
                    Amount = 100m,
                }],
            }],
        }));
    }

    [Fact]
    public async Task Save_DuplicateComboAndCurrency_Throws()
    {
        await Assert.ThrowsAsync<OpeningBalanceException>(() => _service.SaveAsync(_accountSet.Id, new SaveOpeningBalancesRequest
        {
            Items = [new OpeningBalanceItem
            {
                AccountId = _account.Id,
                AssistLines = [Line(null, _custA, 100m), Line(null, _custA, 50m)],
            }],
        }));
    }

    [Fact]
    public async Task Save_AssistItemNotInSet_Throws()
    {
        await Assert.ThrowsAsync<OpeningBalanceException>(() => _service.SaveAsync(_accountSet.Id, new SaveOpeningBalancesRequest
        {
            Items = [new OpeningBalanceItem
            {
                AccountId = _account.Id,
                AssistLines = [Line(null, Guid.NewGuid(), 100m)],
            }],
        }));
    }

    [Fact]
    public async Task Save_VersionConflict_Throws()
    {
        var dto = await _service.SaveAsync(_accountSet.Id, new SaveOpeningBalancesRequest
        {
            Items = [new OpeningBalanceItem
            {
                AccountId = _account.Id,
                AssistLines = [Line(null, _custA, 100m)],
            }],
        });
        var line = dto.Rows.First(r => r.AccountId == _account.Id).AssistRows.First(a => !OpeningAssistCombo.IsEmpty(a.ComboKey));

        // 携带过期的期望版本重放 → 并发覆盖，拒绝。
        await Assert.ThrowsAsync<OpeningBalanceException>(() => _service.SaveAsync(_accountSet.Id, new SaveOpeningBalancesRequest
        {
            Items = [new OpeningBalanceItem
            {
                AccountId = _account.Id,
                AssistLines = [Line(line.Id, _custA, 999m, version: line.Version + 1)],
            }],
        }));
    }

    [Fact]
    public async Task Save_DeleteLineWithData_Throws()
    {
        var dto = await _service.SaveAsync(_accountSet.Id, new SaveOpeningBalancesRequest
        {
            Items = [new OpeningBalanceItem
            {
                AccountId = _account.Id,
                AssistLines = [Line(null, _custA, 100m)],
            }],
        });
        var saved = dto.Rows.First(r => r.AccountId == _account.Id).AssistRows.First(a => !OpeningAssistCombo.IsEmpty(a.ComboKey));

        // 提交里省略了这条有余额的既有行 = 删除有数据行 → 拒绝，静默丢数被挡住。
        await Assert.ThrowsAsync<OpeningBalanceException>(() => _service.SaveAsync(_accountSet.Id, new SaveOpeningBalancesRequest
        {
            Items = [new OpeningBalanceItem
            {
                AccountId = _account.Id,
                AssistLines = [],
            }],
        }));

        // 确认库里那条行未被删除。
        var persistedLineIds = await _db.NewContext().AccountOpeningAssistLines
            .Where(l => l.AccountId == _account.Id)
            .Select(l => l.Id)
            .ToListAsync();
        Assert.Contains(saved.Id, persistedLineIds);
    }

    [Fact]
    public async Task Get_NoAssistLines_VirtualRowCarriesLegacyBalance()
    {
        // 模拟旧数据：科目已有期初总额，但尚未拆任何辅助明细（刚开启辅助核算）。
        var acc = await new AccountRepository(_db.Context).GetByIdWithSettingsAsync(_accountSet.Id, _account.Id);
        acc!.SetOpeningBalance(5000m);
        await _db.Context.SaveChangesAsync();
        _db.DetachAll();

        var dto = await _service.GetAsync(_accountSet.Id);
        var row = Assert.Single(dto.Rows, r => r.AccountId == _account.Id);
        var virtualRow = Assert.Single(row.AssistRows);
        Assert.True(OpeningAssistCombo.IsEmpty(virtualRow.ComboKey));
        // P0：虚拟行承接原额，不因开启辅助核算被清零。
        Assert.Equal(5000m, virtualRow.OpeningBalance);
        Assert.True(row.HasUnassigned);
    }
}
