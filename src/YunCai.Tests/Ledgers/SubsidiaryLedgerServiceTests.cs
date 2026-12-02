using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Ledgers.Application;
using YunCai.Modules.Vouchers.Domain;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Ledgers;

/// <summary>
/// 明细账科目段口径测试。重点盯总账下钻：分录直接挂在上级科目（如 1002 银行存款，其下只有从未用过的
/// 1002001 杭州银行）时，「只显示明细科目」挑出的下级全是空段，整页会一片空白，
/// 此时必须回退列示该上级科目自己的合并明细。
/// </summary>
public sealed class SubsidiaryLedgerServiceTests : IDisposable
{
    private readonly LedgerHarness _h = new();
    private readonly SubsidiaryLedgerService _service;
    private readonly Account _cash;
    private readonly Account _bank;
    private readonly Account _bankDetail;
    private readonly Account _tax;
    private readonly Account _taxDetail;

    public SubsidiaryLedgerServiceTests()
    {
        _service = new SubsidiaryLedgerService(_h.NewFactory());
        _cash = _h.AddAccount("1001", "库存现金", AccountCategory.Asset, BalanceDirection.Debit);
        _bank = _h.AddAccount("1002", "银行存款", AccountCategory.Asset, BalanceDirection.Debit);
        _bankDetail = _h.AddChild(_bank, "1002001", "杭州银行");
        _tax = _h.AddAccount("2221", "应交税费", AccountCategory.Liability, BalanceDirection.Credit);
        _taxDetail = _h.AddChild(_tax, "222111", "应交所得税");
    }

    public void Dispose() => _h.Dispose();

    private Task<SubsidiaryLedgerDto> GetAsync(string code)
        => _service.GetAsync(_h.AccountSet.Id, new LedgerQueryOptions
        {
            StartDate = new DateOnly(2026, 10, 1),
            EndDate = new DateOnly(2026, 10, 31),
            AccountFrom = code,
            AccountTo = code,
        });

    [Fact]
    public async Task GetAsync_DrillDownOnParentWithOwnEntries_ListsParentInsteadOfBlankPage()
    {
        // 生产实样：转入款记在上级 1002 上，下级 1002001 分文未动
        _h.AddVoucher(new DateOnly(2026, 10, 20), VoucherStatus.Posted,
            _h.Entry("收到转入", _bank.Id, 20010.18m, 0m),
            _h.Entry("收到转入", _cash.Id, -20010.18m, 0m));

        var dto = await GetAsync("1002");
        var section = Assert.Single(dto.Accounts);

        Assert.Equal("1002", section.Code);
        Assert.Equal(20010.18m, section.TotalDebit);
        Assert.Equal(0m, section.TotalCredit);
        // 逐笔行按上级科目列示，末行余额与科目余额表期末一致
        var entry = Assert.Single(section.Rows, row => row.Kind == SubsidiaryRowKind.Entry);
        Assert.Equal("2026-10-20", entry.Date);
        Assert.Equal(20010.18m, entry.Balance);
    }

    [Fact]
    public async Task GetAsync_DrillDownOnParentWithActiveDetail_StillListsOnlyTheDetail()
    {
        // 下级有发生额时口径不变：明细账仍按明细科目分段，不把上级整段搬进来
        _h.AddVoucher(new DateOnly(2026, 10, 28), VoucherStatus.Posted,
            _h.Entry("计提所得税", _taxDetail.Id, 0m, 2.09m),
            _h.Entry("计提所得税", _cash.Id, 2.09m, 0m));

        var dto = await GetAsync("2221");

        Assert.Equal(["222111"], dto.Accounts.Select(a => a.Code).ToArray());
    }

    [Fact]
    public async Task GetAsync_DrillDownOnIdleDetail_KeepsPageEmpty()
    {
        // 点名的是明细科目本身且全期无发生额：不套用上级回退，行为与改动前一致
        _h.AddVoucher(new DateOnly(2026, 10, 20), VoucherStatus.Posted,
            _h.Entry("收到转入", _bank.Id, 100m, 0m),
            _h.Entry("收到转入", _cash.Id, -100m, 0m));

        Assert.Equal("1002001", _bankDetail.Code);
        var dto = await GetAsync(_bankDetail.Code);

        Assert.Empty(dto.Accounts);
    }

    [Fact]
    public async Task GetAsync_PrefixConditionNotNamingOneAccount_KeepsLeafSelection()
    {
        // 只填起始编码（前缀条件）不算「点名」，下级有发生额时照旧按明细科目分段
        _h.AddVoucher(new DateOnly(2026, 10, 28), VoucherStatus.Posted,
            _h.Entry("计提所得税", _taxDetail.Id, 0m, 2.09m),
            _h.Entry("计提所得税", _cash.Id, 2.09m, 0m));

        var dto = await _service.GetAsync(_h.AccountSet.Id, new LedgerQueryOptions
        {
            StartDate = new DateOnly(2026, 10, 1),
            EndDate = new DateOnly(2026, 10, 31),
            AccountFrom = "2221",
        });

        Assert.Equal(["222111"], dto.Accounts.Select(a => a.Code).ToArray());
    }

    [Fact]
    public async Task GetAsync_ActiveAccountCodes_KeepsAccountsHiddenByDisplaySwitches()
    {
        // 本月借贷对冲、期末归零：勾了「余额为0不显示」表体整段不列，右侧科目树仍要能点进来
        _h.AddVoucher(new DateOnly(2026, 10, 12), VoucherStatus.Posted,
            _h.Entry("支付", _cash.Id, 100m, 0m),
            _h.Entry("支付", _bankDetail.Id, 0m, 100m));
        _h.AddVoucher(new DateOnly(2026, 10, 26), VoucherStatus.Posted,
            _h.Entry("收回", _cash.Id, 0m, 100m),
            _h.Entry("收回", _bankDetail.Id, 100m, 0m));

        var dto = await _service.GetAsync(_h.AccountSet.Id, new LedgerQueryOptions
        {
            StartDate = new DateOnly(2026, 10, 1),
            EndDate = new DateOnly(2026, 10, 31),
            HideZeroBalance = true,
        });

        Assert.Empty(dto.Accounts);
        Assert.Equal(["1001", "1002001"], dto.ActiveAccountCodes.ToArray());
    }

    [Fact]
    public async Task GetAsync_ActiveAccountCodes_CountsOpeningBalanceButNotSettledHistory()
    {
        // 有期初挂账、本期未动：树上要留着
        var receivable = _h.AddAccount("1122", "应收账款", AccountCategory.Asset, BalanceDirection.Debit, 500m);
        // 9 月挂账当月结清、10 月分文未动：既无发生额也无余额，不该出现
        _h.AddVoucher(new DateOnly(2026, 9, 10), VoucherStatus.Posted,
            _h.Entry("九月挂账", _taxDetail.Id, 0m, 50m),
            _h.Entry("九月挂账", receivable.Id, 50m, 0m));
        _h.AddVoucher(new DateOnly(2026, 9, 25), VoucherStatus.Posted,
            _h.Entry("九月结清", _taxDetail.Id, 50m, 0m),
            _h.Entry("九月结清", receivable.Id, 0m, 50m));

        var dto = await _service.GetAsync(_h.AccountSet.Id, new LedgerQueryOptions
        {
            StartDate = new DateOnly(2026, 10, 1),
            EndDate = new DateOnly(2026, 10, 31),
        });

        Assert.Equal(["1122"], dto.ActiveAccountCodes.ToArray());
    }
}
