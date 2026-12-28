using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Assist.Domain;
using YunCai.Modules.Vouchers.Application;
using YunCai.Modules.Vouchers.Domain;
using Xunit;

namespace YunCai.Tests.Vouchers;

/// <summary>
/// 凭证打印的科目层级全名回归（对应「打印只显示二级名称」问题）：
/// 分录从领域投影到 <see cref="VoucherEntryDto"/> 时须给出「上级名称-本级名称」的 AccountPath，
/// 供后端 VoucherPdfBuilder 按录入页 <c>accountLabel</c> 口径打印，而不再只印末级名称。
/// </summary>
public sealed class VoucherPrintAccountPathTests
{
    private static readonly Guid SetId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly IReadOnlyDictionary<Guid, AssistItem> NoAssists = new Dictionary<Guid, AssistItem>();

    /// <summary>把若干科目灌入字典后，用一条挂在末级科目上的分录投影出 DTO。</summary>
    private static VoucherEntryDto Project(Account leaf, params Account[] all)
    {
        var accountsById = all.ToDictionary(a => a.Id, a => a);
        var voucher = Voucher.Create(SetId, "记", 1, new DateOnly(2026, 3, 1), "制单人");
        voucher.AddEntry("测试摘要", leaf.Id, 100m, 0m);

        var detail = VoucherDetailDto.FromDomain(voucher, accountsById, NoAssists);
        return Assert.Single(detail.Entries);
    }

    [Fact]
    public void TwoLevel_JoinsParentAndLeaf_WithDash()
    {
        var expense = Account.CreateRoot(SetId, "5602", "管理费用", AccountCategory.ProfitAndLoss, BalanceDirection.Debit);
        var office = expense.AddChild("5602004", "办公费");

        var entry = Project(office, expense, office);

        Assert.Equal("办公费", entry.AccountName); // 本级名保持不变，供其他展示沿用
        Assert.Equal("管理费用-办公费", entry.AccountPath); // 打印取此，含上级归属
    }

    [Fact]
    public void ThreeLevel_JoinsWholeChainFromRoot()
    {
        var bank = Account.CreateRoot(SetId, "1002", "银行存款", AccountCategory.Asset, BalanceDirection.Debit);
        var icbc = bank.AddChild("100201", "工商银行");
        var acct = icbc.AddChild("10020101", "基本户");

        var entry = Project(acct, bank, icbc, acct);

        Assert.Equal("银行存款-工商银行-基本户", entry.AccountPath);
    }

    [Fact]
    public void TopLevel_FallsBackToOwnName()
    {
        var cash = Account.CreateRoot(SetId, "1001", "库存现金", AccountCategory.Asset, BalanceDirection.Debit);

        var entry = Project(cash, cash);

        Assert.Equal("库存现金", entry.AccountPath);
    }

    [Fact]
    public void LeafAlreadyContainsParentPath_NotDoubled()
    {
        // 导入数据常见本级名已写成「管理费用-办公费」，拼路径时不得重复叠加。
        var expense = Account.CreateRoot(SetId, "5602", "管理费用", AccountCategory.ProfitAndLoss, BalanceDirection.Debit);
        var office = expense.AddChild("5602004", "管理费用-办公费");

        var entry = Project(office, expense, office);

        Assert.Equal("管理费用-办公费", entry.AccountPath);
    }

    [Fact]
    public void MissingParentInDictionary_FallsBackToOwnName()
    {
        // 上级不在字典（跨账套脏数据）时安全回退本级名，不抛异常。
        var expense = Account.CreateRoot(SetId, "5602", "管理费用", AccountCategory.ProfitAndLoss, BalanceDirection.Debit);
        var office = expense.AddChild("5602004", "办公费");

        var entry = Project(office, office); // 只喂末级，缺上级

        Assert.Equal("办公费", entry.AccountPath);
    }
}
