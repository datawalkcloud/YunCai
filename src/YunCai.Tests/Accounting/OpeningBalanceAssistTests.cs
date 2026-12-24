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
/// 后端不再做拆分保总额、超额分配与数量/累计/外币守恒：科目期初按提交的辅助明细实际值求和，
/// 「未录入辅助核算」行只是普通一行，可调整但保留其独立值；删除已分配行不会回补未分配行，删除须显式声明。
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

    private string ComboA => OpeningAssistCombo.Normalize([new AssistRef(AssistType.Customer, _custA)]);

    private string ComboB => OpeningAssistCombo.Normalize([new AssistRef(AssistType.Customer, _custB)]);

    private static OpeningAssistLineInput Line(Guid? id, Guid itemId, decimal amount, int? version = null)
        => new()
        {
            Id = id,
            CurrencyId = Guid.Empty,
            Assists = [new AssistRefDto { Type = (int)AssistType.Customer, ItemId = itemId }],
            Amount = amount,
            ExpectedVersion = version,
        };

    /// <summary>「未录入辅助核算」空组合行（本币）——现在只是普通明细行，其值由提交决定，不再由后端推算。</summary>
    private static OpeningAssistLineInput Unassigned(decimal amount)
        => new() { CurrencyId = Guid.Empty, Assists = Array.Empty<AssistRefDto>(), Amount = amount };

    /// <summary>显式删除声明：只带行标识与当前版本，无需币种/辅助维度。</summary>
    private static OpeningAssistLineInput DeleteLine(Guid id, int expectedVersion)
        => new() { Id = id, Delete = true, ExpectedVersion = expectedVersion };

    /// <summary>直连库写入辅助明细（绕过服务校验），用于构造历史非法状态。</summary>
    private async Task SeedLinesAsync((Guid Item, decimal Amount)[] nonEmpty, decimal unassignedAmount, decimal accountTotal)
    {
        var acc = (await new AccountRepository(_db.Context).GetAllWithSettingsAsync(_accountSet.Id))
            .First(a => a.Id == _account.Id);
        acc.SetOpeningBalance(accountTotal);
        foreach (var (item, amount) in nonEmpty)
        {
            var combo = OpeningAssistCombo.Normalize([new AssistRef(AssistType.Customer, item)]);
            acc.GetOrCreateOpeningAssistLine(OpeningAssistCombo.LocalCurrencyId, combo).SetAmounts(amount, 0m);
        }

        acc.GetOrCreateOpeningAssistLine(OpeningAssistCombo.LocalCurrencyId, string.Empty).SetAmounts(unassignedAmount, 0m);
        await _db.Context.SaveChangesAsync();
        _db.DetachAll();
    }

    private async Task<(decimal Total, IReadOnlyDictionary<string, decimal> ByCombo)> ReloadAsync()
    {
        var acc = (await new AccountRepository(_db.NewContext()).GetAllWithSettingsAsync(_accountSet.Id))
            .First(a => a.Id == _account.Id);
        return (acc.OpeningBalance, acc.OpeningAssistLines.ToDictionary(l => l.ComboKey, l => l.OpeningBalance));
    }

    [Fact]
    public async Task Save_OverAllocation_AllowedAndUnassignedKeepsItsOwnValue()
    {
        // 旧额 2000，先拆为：未分配 500 + 客户甲 1500（合计 2000）。
        var legacyAcc = (await new AccountRepository(_db.Context).GetAllWithSettingsAsync(_accountSet.Id))
            .First(a => a.Id == _account.Id);
        legacyAcc.SetOpeningBalance(2000m);
        await _db.Context.SaveChangesAsync();
        _db.DetachAll();

        await _service.SaveAsync(_accountSet.Id, new SaveOpeningBalancesRequest
        {
            Items = [new OpeningBalanceItem { AccountId = _account.Id, AssistLines = [Unassigned(500m), Line(null, _custA, 1500m)] }],
        });
        _db.DetachAll();

        // 守恒锁取消后，「超额」只是普通编辑：甲改 2500、未分配仍提交 500 → 总额按明细求和为 3000，
        // 未分配行保留自身独立值，不被后端反向兜底成 −500、也不被清零。
        await _service.SaveAsync(_accountSet.Id, new SaveOpeningBalancesRequest
        {
            Items = [new OpeningBalanceItem { AccountId = _account.Id, AssistLines = [Unassigned(500m), Line(null, _custA, 2500m)] }],
        });

        var (total, byCombo) = await ReloadAsync();
        Assert.Equal(3000m, total);
        Assert.Equal(500m, byCombo[string.Empty]);
        Assert.Equal(2500m, byCombo[ComboA]);
    }

    [Fact]
    public async Task Save_LinesIncludingUnassigned_AccountTotalIsActualSum()
    {
        // 多行按实际值汇总：甲 600 + 乙 400 + 未分配 200 = 1200，后端不要求与任何历史总额相等。
        await _service.SaveAsync(_accountSet.Id, new SaveOpeningBalancesRequest
        {
            Items = [new OpeningBalanceItem { AccountId = _account.Id, AssistLines = [Line(null, _custA, 600m), Line(null, _custB, 400m), Unassigned(200m)] }],
        });

        var (total, byCombo) = await ReloadAsync();
        Assert.Equal(1200m, total);
        Assert.Equal(600m, byCombo[ComboA]);
        Assert.Equal(400m, byCombo[ComboB]);
        Assert.Equal(200m, byCombo[string.Empty]);
    }

    [Fact]
    public async Task Save_QuantityMismatchWithAccount_SumsActualLineValues()
    {
        // 数量核算科目：客户端把数量录成 20 件、旧科目挂 10 件——数量守恒锁取消后不再拒绝，按提交值汇总。
        var qtyAcc = _db.AddAccount(_accountSet, "1405", "库存商品");
        var tracked = _db.Context.Accounts.Find(qtyAcc.Id)
            ?? throw new InvalidOperationException("测试前置：库存商品科目应先入库。");
        tracked.SetQuantityAccounting(true, "件");
        tracked.SetAssistTypes([(AssistType.Customer, true)]);
        tracked.SetOpeningBalance(1000m);
        tracked.SetOpeningQuantity(10m);
        await _db.Context.SaveChangesAsync();
        _db.DetachAll();

        await _service.SaveAsync(_accountSet.Id, new SaveOpeningBalancesRequest
        {
            Items = [new OpeningBalanceItem
            {
                AccountId = qtyAcc.Id,
                AssistLines = [new OpeningAssistLineInput
                {
                    CurrencyId = Guid.Empty,
                    Assists = [new AssistRefDto { Type = (int)AssistType.Customer, ItemId = _custA }],
                    Amount = 1000m,
                    Quantity = 20m,
                }],
            }],
        });

        await using var verify = _db.NewContext();
        var persisted = await verify.Accounts.Include(a => a.OpeningAssistLines).SingleAsync(a => a.Id == qtyAcc.Id);
        Assert.Equal(1000m, persisted.OpeningBalance);
        Assert.Equal(20m, persisted.OpeningQuantity);
        var line = Assert.Single(persisted.OpeningAssistLines);
        Assert.Equal(20m, line.OpeningQuantity);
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
        // 空组合（未录入辅助核算）作为普通明细行允许，但缺必填维度的「部分填写」组合应拒绝：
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

        // 携带错误的期望版本重放 → 并发覆盖，拒绝。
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

        // 提交里省略了这条有余额的既有行 = 隐式删除有数据行 → 拒绝，静默丢数被挡住。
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
    public async Task Save_ExplicitDelete_RemovesLineWithoutCompensatingUnassigned()
    {
        // 甲 1000 + 乙 600，总额按明细求和 = 1600。
        var dto = await _service.SaveAsync(_accountSet.Id, new SaveOpeningBalancesRequest
        {
            Items = [new OpeningBalanceItem
            {
                AccountId = _account.Id,
                AssistLines = [Line(null, _custA, 1000m), Line(null, _custB, 600m)],
            }],
        });
        var rows = dto.Rows.Single(r => r.AccountId == _account.Id);
        var lineA = rows.AssistRows.Single(a => a.ComboKey == ComboA);
        _db.DetachAll();

        // 显式删除甲行（同 assistLines 内声明 Delete），乙行原值提交 → 总额降到 600，余额不转移给「未录入辅助核算」。
        await _service.SaveAsync(_accountSet.Id, new SaveOpeningBalancesRequest
        {
            Items = [new OpeningBalanceItem
            {
                AccountId = _account.Id,
                AssistLines = [DeleteLine(lineA.Id, lineA.Version), Line(null, _custB, 600m)],
            }],
        });

        var (total, byCombo) = await ReloadAsync();
        Assert.Equal(600m, total);
        Assert.Equal(600m, Assert.Single(byCombo).Value);
        Assert.DoesNotContain(ComboA, byCombo.Keys);
        Assert.DoesNotContain(string.Empty, byCombo.Keys);

        var remaining = await _db.NewContext().AccountOpeningAssistLines
            .Where(l => l.AccountId == _account.Id)
            .ToListAsync();
        Assert.Single(remaining);
    }

    [Fact]
    public async Task Save_ExplicitDeleteWithWrongVersion_ThrowsAndKeepsLine()
    {
        var dto = await _service.SaveAsync(_accountSet.Id, new SaveOpeningBalancesRequest
        {
            Items = [new OpeningBalanceItem
            {
                AccountId = _account.Id,
                AssistLines = [Line(null, _custA, 1000m)],
            }],
        });
        var lineA = dto.Rows.Single(r => r.AccountId == _account.Id).AssistRows.Single(a => a.ComboKey == ComboA);
        _db.DetachAll();

        // 显式删除同样受版本并发保护：错误版本 → 拒绝。
        await Assert.ThrowsAsync<OpeningBalanceException>(() => _service.SaveAsync(_accountSet.Id, new SaveOpeningBalancesRequest
        {
            Items = [new OpeningBalanceItem
            {
                AccountId = _account.Id,
                AssistLines = [DeleteLine(lineA.Id, lineA.Version + 1)],
            }],
        }));

        var (total, byCombo) = await ReloadAsync();
        Assert.Equal(1000m, total);
        Assert.Equal(1000m, byCombo[ComboA]);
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
        // 无持久化明细时仍回显实际历史余额，不因开启辅助核算被清零。
        Assert.Equal(5000m, virtualRow.OpeningBalance);
        Assert.True(row.HasUnassigned);
    }

    [Fact]
    public async Task Save_DeletesVirtualLegacyLine_DoesNotRestoreTheOldValues()
    {
        // 旧余额和累计尚无持久明细，删除该行后应一并清除。
        var acc = await new AccountRepository(_db.Context).GetByIdWithSettingsAsync(_accountSet.Id, _account.Id);
        acc!.SetOpeningBalance(5000m);
        acc.SetOpeningAccumulations(60m, 40m);
        await _db.Context.SaveChangesAsync();
        _db.DetachAll();

        await _service.SaveAsync(_accountSet.Id, new SaveOpeningBalancesRequest
        {
            Items = [new OpeningBalanceItem { AccountId = _account.Id, AssistLines = [] }],
        });
        _db.DetachAll();

        var dto = await _service.GetAsync(_accountSet.Id);
        var row = Assert.Single(dto.Rows, r => r.AccountId == _account.Id);
        Assert.Empty(row.AssistRows);
        Assert.Equal(0m, row.OpeningBalance);
        Assert.Null(row.DebitAccum);
        Assert.Null(row.CreditAccum);
        Assert.False(row.HasUnassigned);
    }

    [Fact]
    public async Task Save_FullyAllocatedAccount_AdjustOpeningAllowed()
    {
        // 已分配完成的科目，再次调整按提交值覆盖即可，无须与上次总额相等。
        await _service.SaveAsync(_accountSet.Id, new SaveOpeningBalancesRequest
        {
            Items = [new OpeningBalanceItem { AccountId = _account.Id, AssistLines = [Line(null, _custA, 600m), Line(null, _custB, 400m)] }],
        });
        _db.DetachAll();

        await _service.SaveAsync(_accountSet.Id, new SaveOpeningBalancesRequest
        {
            Items = [new OpeningBalanceItem { AccountId = _account.Id, AssistLines = [Line(null, _custA, 800m), Line(null, _custB, 400m)] }],
        });

        var (total, byCombo) = await ReloadAsync();
        Assert.Equal(1200m, total);
        Assert.Equal(800m, byCombo[ComboA]);
    }

    [Fact]
    public async Task Save_NegativeLine_AllowedAndKeptAsSubmitted()
    {
        // 反向明细行（贷方余额挂在借方科目）按提交值原样落库，总额按含负值的实际明细求和。
        await _service.SaveAsync(_accountSet.Id, new SaveOpeningBalancesRequest
        {
            Items = [new OpeningBalanceItem
            {
                AccountId = _account.Id,
                AssistLines = [Unassigned(300m), Line(null, _custA, 2500m), Line(null, _custB, -500m)],
            }],
        });

        var (total, byCombo) = await ReloadAsync();
        Assert.Equal(2300m, total);
        Assert.Equal(2500m, byCombo[ComboA]);
        Assert.Equal(-500m, byCombo[ComboB]);
        Assert.Equal(300m, byCombo[string.Empty]);
    }

    [Fact]
    public async Task Save_HistoricalLegacyLines_OverwrittenBySubmittedValues()
    {
        // 历史遗留状态（旧版本落库）：甲 2500、未分配 −500、总额 2000。新规则下不按历史额设限，
        // 按提交值覆盖：未分配行可调，甲行改 2000 → 总额 = 求和 = 2000。
        await SeedLinesAsync([(_custA, 2500m)], -500m, 2000m);

        await _service.SaveAsync(_accountSet.Id, new SaveOpeningBalancesRequest
        {
            Items = [new OpeningBalanceItem { AccountId = _account.Id, AssistLines = [Unassigned(0m), Line(null, _custA, 2000m)] }],
        });

        var (total, byCombo) = await ReloadAsync();
        Assert.Equal(2000m, total);
        Assert.Equal(0m, byCombo[string.Empty]);
        Assert.Equal(2000m, byCombo[ComboA]);
    }

    [Fact]
    public async Task Save_ZeroHistoryTotal_NonZeroLines_AllowedAndSummed()
    {
        // 原总额为 0 不再限制拆分（原「无兜底方向」校验取消）：未分配 300、甲 700 → 总额按求和 = 1000。
        await SeedLinesAsync([(_custA, 500m)], -500m, 0m);

        await _service.SaveAsync(_accountSet.Id, new SaveOpeningBalancesRequest
        {
            Items = [new OpeningBalanceItem
            {
                AccountId = _account.Id,
                AssistLines = [Unassigned(300m), Line(null, _custA, 700m)],
            }],
        });

        var (total, byCombo) = await ReloadAsync();
        Assert.Equal(1000m, total);
        Assert.Equal(300m, byCombo[string.Empty]);
        Assert.Equal(700m, byCombo[ComboA]);
    }
}
