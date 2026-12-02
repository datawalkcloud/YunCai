using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Assist.Domain;
using YunCai.Modules.Assist.Infrastructure;
using YunCai.Modules.Reports.Application;
using YunCai.Modules.Vouchers.Domain;
using YunCai.Modules.Vouchers.Infrastructure;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Reports;

/// <summary>
/// 项目利润表 <see cref="AssistIncomeService.GetByProjectAsync"/> 的列头口径：
/// 列头取「项目」档案里启用中的末级项目（本期没有发生额也列，金额为 0），
/// 并保留期间实际引用到的已停用档案，避免合计漏掉历史发生额。
/// </summary>
public sealed class AssistIncomeServiceTests : IDisposable
{
    private readonly LedgerHarness _h = new();
    private readonly AssistIncomeService _service;
    private readonly Account _cash;
    private readonly Account _revenue;

    public AssistIncomeServiceTests()
    {
        _service = new AssistIncomeService(
            new AccountSetRepository(_h.Context),
            new AccountRepository(_h.Context),
            new VoucherRepository(_h.Context),
            new AssistItemRepository(_h.Context));
        _cash = _h.AddAccount("1001", "库存现金", AccountCategory.Asset, BalanceDirection.Debit);
        _revenue = _h.AddAccount("6001", "主营业务收入", AccountCategory.ProfitAndLoss, BalanceDirection.Credit);
    }

    public void Dispose() => _h.Dispose();

    /// <summary>登记一笔已过账收入，收入分录挂指定项目。</summary>
    private void PostRevenue(decimal amount, AssistItem project) => _h.AddVoucher(
        new DateOnly(2026, 3, 5),
        VoucherStatus.Posted,
        _h.Entry("销售", _cash.Id, amount, 0m),
        _h.Entry("销售", _revenue.Id, 0m, amount, _h.Ref(AssistType.Project, project)));

    private async Task<ProjectIncomeDto> GetReport() => await _service.GetByProjectAsync(_h.AccountSet.Id, 2026, 3);

    [Fact]
    public async Task GetByProjectAsync_ArchiveProjectWithoutAmount_ListedWithZero()
    {
        var used = _h.AddAssistItem(AssistType.Project, "01", "A 项目");
        _h.AddAssistItem(AssistType.Project, "02", "B 项目"); // 只在档案里，没有任何凭证引用
        PostRevenue(100m, used);

        var dto = await GetReport();

        Assert.Equal(new[] { "A 项目", "B 项目" }, dto.Projects.Select(p => p.Name));
        var revenueRow = dto.Rows.Single(r => r.Item == "营业收入");
        Assert.Equal(100m, revenueRow.Amounts[0].Current);
        Assert.Equal(0m, revenueRow.Amounts[1].Current);
        Assert.Equal(100m, revenueRow.Total.Current);
    }

    [Fact]
    public async Task GetByProjectAsync_DisabledProjectWithAmount_StillListed()
    {
        var kept = _h.AddAssistItem(AssistType.Project, "01", "A 项目");
        var disabled = _h.AddAssistItem(AssistType.Project, "02", "B 项目");
        PostRevenue(60m, disabled);
        disabled = _h.Context.AssistItems.Find(disabled.Id)!;
        disabled.Disable();
        _h.Context.SaveChanges();

        var dto = await GetReport();

        Assert.Equal(new[] { "A 项目", "B 项目" }, dto.Projects.Select(p => p.Name));
        var revenueRow = dto.Rows.Single(r => r.Item == "营业收入");
        Assert.Equal(60m, revenueRow.Amounts[1].Current);
        Assert.Equal(60m, revenueRow.Total.Current);
    }

    [Fact]
    public async Task GetByProjectAsync_ParentProject_NotListed()
    {
        var parent = _h.AddAssistItem(AssistType.Project, "03", "C 项目");
        var trackedParent = _h.Context.AssistItems.Find(parent.Id)!;
        trackedParent.AddChild("0301", "C1 子项目");
        _h.Context.SaveChanges();

        var dto = await GetReport();

        Assert.Equal(new[] { "C1 子项目" }, dto.Projects.Select(p => p.Name));
    }
}
