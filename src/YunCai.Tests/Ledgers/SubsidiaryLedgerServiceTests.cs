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

    [Fact]
    public async Task GetAsync_RedLetterBalance_ShowsNatureSignedBalanceAndNatureDirection()
    {
        // 主流代账软件 2025-11 真实业务镜像：管理费用借 3.83 后红字冲回，再红字 0.01；
        // 主流代账软件口径下余额按科目自然方向带符号（-0.01），方向列恒为自然方向「借」，零余额列「平」。
        var expense = _h.AddAccount("6602", "管理费用", AccountCategory.ProfitAndLoss, BalanceDirection.Debit);
        var payable = _h.AddAccount("2202", "应付账款", AccountCategory.Liability, BalanceDirection.Credit);
        _h.AddVoucher(new DateOnly(2026, 10, 15), VoucherStatus.Posted,
            _h.Entry("付办公费", expense.Id, 3.83m, 0m),
            _h.Entry("付办公费", _cash.Id, 0m, 3.83m));
        _h.AddVoucher(new DateOnly(2026, 10, 16), VoucherStatus.Posted,
            _h.Entry("转账退款", expense.Id, -3.83m, 0m),
            _h.Entry("转账退款", _cash.Id, 0m, -3.83m));
        _h.AddVoucher(new DateOnly(2026, 10, 17), VoucherStatus.Posted,
            _h.Entry("微信支付认证", expense.Id, -0.01m, 0m),
            _h.Entry("微信支付认证", payable.Id, 0m, -0.01m));

        var dto = await GetAsync("6602");
        var section = Assert.Single(dto.Accounts);
        var entries = section.Rows.Where(row => row.Kind == SubsidiaryRowKind.Entry).ToList();

        // 逐笔余额：3.83 → 0（平）→ -0.01（借），红字余额带符号列示
        Assert.Equal(3.83m, entries[0].Balance);
        Assert.Equal("借", entries[0].Direction);
        Assert.Equal(0m, entries[1].Balance);
        Assert.Equal("平", entries[1].Direction);
        Assert.Equal(-0.01m, entries[2].Balance);
        Assert.Equal("借", entries[2].Direction);

        // 贷方科目（应付账款）：贷方余额按自然方向列正数（主流代账软件 2025-11 应付账款 100/贷 同口径）
        var payableSection = Assert.Single((await GetAsync("2202")).Accounts);
        Assert.Equal("2202", payableSection.Code);
        var payableEntry = Assert.Single(payableSection.Rows, row => row.Kind == SubsidiaryRowKind.Entry);
        Assert.Equal(-0.01m, payableEntry.Balance);
        Assert.Equal("贷", payableEntry.Direction);
    }

    [Fact]
    public async Task GetAsync_BackdatedVoucher_ListsInVoucherNumberOrderLikeLegacySoftware()
    {
        // 主流代账软件 2025-11 真实业务镜像：投资款 100 凭证日期 11-04，但后补录入拿到更大的凭证号，
        // 明细账按凭证号排列，逐笔余额跟着凭证号推进（排在 11-22 的凭证后面），不按日期重排。
        var payable2 = _h.AddAccount("2203", "应付账款-乙", AccountCategory.Liability, BalanceDirection.Credit);
        _h.AddVoucher(new DateOnly(2026, 10, 20), VoucherStatus.Posted,
            _h.Entry("十月支出", _cash.Id, 5m, 0m),
            _h.Entry("十月支出", payable2.Id, 0m, 5m));
        _h.AddVoucher(new DateOnly(2026, 10, 10), VoucherStatus.Posted,
            _h.Entry("补录投资款", _cash.Id, 100m, 0m),
            _h.Entry("补录投资款", payable2.Id, 0m, 100m));

        var section = Assert.Single((await GetAsync("1001")).Accounts);
        var entries = section.Rows.Where(row => row.Kind == SubsidiaryRowKind.Entry).ToList();

        // 先录入的 10-20 凭证在前（凭证号小），回日期的 10-10 凭证在后
        Assert.Equal(["2026-10-20", "2026-10-10"], entries.Select(row => row.Date).ToArray());
        Assert.Equal(5m, entries[0].Balance);
        Assert.Equal(105m, entries[1].Balance);
    }

    [Fact]
    public async Task GetAsync_ShowQtyAmount_RendersQuantityUnitPriceColumns()
    {
        // 原材料：期初 100 件 / 2000 元（单价 20）；入库 100 件×30；出库 50 件×30。
        var material = _h.AddAccount("1403", "原材料", AccountCategory.Asset, BalanceDirection.Debit,
            opening: 2000m, quantityUnit: "件", openingQty: 100m);
        _h.AddVoucher(new DateOnly(2026, 10, 10), VoucherStatus.Posted,
            _h.QtyEntry("采购入库", material.Id, 3000m, 0m, 100m, 30m),
            _h.Entry("采购入库", _cash.Id, 0m, 3000m));
        _h.AddVoucher(new DateOnly(2026, 10, 20), VoucherStatus.Posted,
            _h.Entry("领用", _cash.Id, 1500m, 0m),
            _h.QtyEntry("生产领用", material.Id, 0m, 1500m, 50m, 30m));

        var dto = await _service.GetAsync(_h.AccountSet.Id, new LedgerQueryOptions
        {
            StartDate = new DateOnly(2026, 10, 1),
            EndDate = new DateOnly(2026, 10, 31),
            AccountFrom = "1403",
            AccountTo = "1403",
            ShowQtyAmount = true,
        });

        var section = Assert.Single(dto.Accounts);
        var opening = section.Rows.Single(r => r.Kind == SubsidiaryRowKind.Opening);
        Assert.Equal(100m, opening.BalanceQty);
        Assert.Equal(20m, opening.BalancePrice); // 2000 / 100

        var entries = section.Rows.Where(r => r.Kind == SubsidiaryRowKind.Entry).ToList();
        Assert.Equal(2, entries.Count);
        Assert.Equal(100m, entries[0].DebitQty);   // 入库数量
        Assert.Equal(30m, entries[0].DebitPrice);
        Assert.Equal(200m, entries[0].BalanceQty); // 100 + 100
        Assert.Equal(25m, entries[0].BalancePrice); // 5000 / 200

        Assert.Equal(50m, entries[1].CreditQty);    // 出库数量
        Assert.Equal(30m, entries[1].CreditPrice);
        Assert.Equal(150m, entries[1].BalanceQty);  // 200 - 50
        Assert.Equal(23.3333m, entries[1].BalancePrice); // 3500 / 150
    }

    [Fact]
    public async Task GetAsync_WithoutQtyAmount_QtyColumnsStayZero()
    {
        var material = _h.AddAccount("1403", "原材料", AccountCategory.Asset, BalanceDirection.Debit,
            opening: 2000m, quantityUnit: "件", openingQty: 100m);
        _h.AddVoucher(new DateOnly(2026, 10, 10), VoucherStatus.Posted,
            _h.QtyEntry("采购入库", material.Id, 3000m, 0m, 100m, 30m),
            _h.Entry("采购入库", _cash.Id, 0m, 3000m));

        var section = Assert.Single((await GetAsync("1403")).Accounts);
        var entry = Assert.Single(section.Rows, r => r.Kind == SubsidiaryRowKind.Entry);
        Assert.Equal(0m, entry.DebitQty);
        Assert.Equal(0m, entry.BalanceQty);
    }
}
