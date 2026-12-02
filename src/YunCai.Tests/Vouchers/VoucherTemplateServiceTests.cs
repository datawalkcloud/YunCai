using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.Vouchers.Application;
using YunCai.Modules.Vouchers.Domain;
using YunCai.Modules.Vouchers.Infrastructure;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Vouchers;

/// <summary>
/// 凭证模板服务测试：模板允许非末级科目（只存摘要/科目/方向，制单时再落到末级），
/// 但科目须存在且启用；停用科目仍被拒绝。
/// </summary>
public sealed class VoucherTemplateServiceTests : IDisposable
{
    private readonly SqliteTestContext _db = new();
    private readonly VoucherTemplateService _service;

    public VoucherTemplateServiceTests()
    {
        _service = new VoucherTemplateService(
            new AccountSetRepository(_db.Context),
            new VoucherTemplateRepository(_db.Context),
            new AccountRepository(_db.Context));
    }

    public void Dispose() => _db.Dispose();

    private (AccountSet Set, Account Parent) AddParentWithChildren()
    {
        var set = _db.AddAccountSet("模板账套", "4-2-2-2");
        var parent = _db.AddAccount(set, "1403", "原材料");
        parent.AddChild("140301", "甲材料");
        parent.AddChild("140302", "乙材料");
        _db.Context.SaveChanges();
        return (set, parent);
    }

    private static SaveVoucherTemplateRequest Request(Guid accountId) => new()
    {
        Name = "测试模板",
        Type = (int)VoucherTemplateType.DailyExpense,
        Lines =
        [
            new SaveVoucherTemplateLineRequest { Summary = "购入材料", AccountId = accountId, IsDebit = true },
        ],
    };

    [Fact]
    public async Task Create_WithNonLeafAccount_Succeeds()
    {
        var (set, parent) = AddParentWithChildren();

        var dto = await _service.CreateAsync(set.Id, Request(parent.Id));

        Assert.Equal("测试模板", dto.Name);
        var line = Assert.Single(dto.Lines);
        Assert.Equal("1403", line.AccountCode);
        Assert.Equal("原材料", line.AccountName);
    }

    [Fact]
    public async Task Create_WithDisabledAccount_Throws()
    {
        var set = _db.AddAccountSet("停用账套", "4-2-2-2");
        var disabled = _db.AddAccount(set, "1403", "原材料");
        disabled.Disable();
        _db.Context.SaveChanges();

        var ex = await Assert.ThrowsAsync<VoucherException>(
            () => _service.CreateAsync(set.Id, Request(disabled.Id)));

        Assert.Contains("1403 原材料", ex.Message);
        Assert.Contains("已停用", ex.Message);
    }
}
