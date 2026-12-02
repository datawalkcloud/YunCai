using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Ledgers.Application;
using YunCai.Modules.Vouchers.Domain;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Ledgers;

/// <summary>
/// 多栏账口径测试。它与明细账同构：行序列按自然月推进（期初 → 逐笔 → 每月「本月合计」「本年累计」「期末余额」），
/// 期初行借贷与各栏是本年初至查询起始月之前的累计发生额、方向/余额取真实期初净额；
/// 每个栏目只出一列带符号金额（按主科目方向取号，红字为负），与主流代账软件导出一致；
/// 另验证未指定科目时按「有下级、借方方向、本年有发生额」挑默认费用科目，让页面一打开就有账。
/// </summary>
public sealed class MultiColumnLedgerServiceTests : IDisposable
{
    private readonly LedgerHarness _h = new();
    private readonly MultiColumnLedgerService _service;
    private readonly Account _cash;
    private readonly Account _expense;
    private readonly Account _office;
    private readonly Account _rent;

    public MultiColumnLedgerServiceTests()
    {
        _service = new MultiColumnLedgerService(_h.NewFactory());
        _cash = _h.AddAccount("1001", "库存现金", AccountCategory.Asset, BalanceDirection.Debit);
        _expense = _h.AddAccount("6602", "管理费用", AccountCategory.ProfitAndLoss, BalanceDirection.Debit);
        _office = _h.AddChild(_expense, "660201", "办公费");
        _rent = _h.AddChild(_expense, "660202", "房租");
    }

    public void Dispose() => _h.Dispose();

    private Task<MultiColumnDto> GetAsync(DateOnly start, DateOnly end, Guid? accountId = null)
        => _service.GetAsync(_h.AccountSet.Id, new LedgerQueryOptions
        {
            StartDate = start,
            EndDate = end,
            SingleAccountId = accountId,
        });

    private static IReadOnlyList<MultiColumnRowDto> TotalsOf(MultiColumnDto dto, SubsidiaryRowKind kind)
        => dto.Rows.Where(row => row.Kind == kind).ToList();

    [Fact]
    public async Task GetAsync_NoAccountChosen_PicksExpenseAccountWithActivity()
    {
        // 销售费用虽有下级，但本年分文未动；主营业务收入有发生额却是贷方——都不该当默认科目
        var selling = _h.AddAccount("6601", "销售费用", AccountCategory.ProfitAndLoss, BalanceDirection.Debit);
        _h.AddChild(selling, "660101", "展览费");
        var revenue = _h.AddAccount("6001", "主营业务收入", AccountCategory.ProfitAndLoss, BalanceDirection.Credit);
        _h.AddChild(revenue, "600101", "货款");

        _h.AddVoucher(new DateOnly(2026, 2, 10), VoucherStatus.Posted,
            _h.Entry("收到货款", _cash.Id, 500m, 0m), _h.Entry("收到货款", revenue.Id, 0m, 500m));
        _h.AddVoucher(new DateOnly(2026, 1, 8), VoucherStatus.Posted,
            _h.Entry("买办公用品", _office.Id, 300m, 0m), _h.Entry("买办公用品", _cash.Id, 0m, 300m));

        var dto = await GetAsync(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));

        Assert.Equal("6602", dto.Code);
        Assert.Equal("借方", dto.ColumnDirection);
        Assert.Equal(["660201", "660202"], dto.Columns.Select(c => c.Code).ToArray());
        var entry = Assert.Single(dto.Rows, row => row.Kind == SubsidiaryRowKind.Entry);
        Assert.Equal(300m, entry.Debit);
        Assert.Equal([300m, 0m], entry.Amounts.ToArray());
    }

    [Fact]
    public async Task GetAsync_NoExpenseAccountWithActivity_ThrowsChineseHint()
    {
        // 有下级但本年无发生额、无期初 ⇒ 没有可默认的多栏科目，回到「请先选择科目」
        var error = await Assert.ThrowsAsync<LedgerException>(() =>
            GetAsync(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31)));

        Assert.Equal("多栏账需要先选择科目。", error.Message);
    }

    [Fact]
    public async Task GetAsync_OpeningRow_CarriesYearToDateActivityAndRealBalance()
    {
        // 一月办公费 100、二月房租 40，查三月：期初行各栏是本年初至三月的累计发生额，余额取真实期初净额
        _h.AddVoucher(new DateOnly(2026, 1, 10), VoucherStatus.Posted,
            _h.Entry("一月办公费", _office.Id, 100m, 0m), _h.Entry("一月办公费", _cash.Id, 0m, 100m));
        _h.AddVoucher(new DateOnly(2026, 2, 10), VoucherStatus.Posted,
            _h.Entry("二月房租", _rent.Id, 40m, 0m), _h.Entry("二月房租", _cash.Id, 0m, 40m));

        var dto = await GetAsync(new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31), _expense.Id);
        var opening = Assert.Single(dto.Rows, row => row.Kind == SubsidiaryRowKind.Opening);

        Assert.Equal("2026-03-01", opening.Date);
        Assert.Equal([100m, 40m], opening.Amounts.ToArray());
        Assert.Equal(140m, opening.Debit);
        Assert.Equal(0m, opening.Credit);
        Assert.Equal("借", opening.Direction);
        Assert.Equal(140m, opening.Balance);
        // 三月无发生额：逐笔行为零，但期初与本年累计照列
        Assert.DoesNotContain(dto.Rows, row => row.Kind == SubsidiaryRowKind.Entry);
    }

    [Fact]
    public async Task GetAsync_IdleMonthWithinRange_StillEmitsBothTotalRows()
    {
        _h.AddVoucher(new DateOnly(2026, 1, 10), VoucherStatus.Posted,
            _h.Entry("一月办公费", _office.Id, 100m, 0m), _h.Entry("一月办公费", _cash.Id, 0m, 100m));

        var dto = await GetAsync(new DateOnly(2026, 1, 1), new DateOnly(2026, 3, 31), _expense.Id);

        // 行序列按自然月连续：一、二、三月各有「本月合计」「本年累计」「期末余额」，二月与三月的本月合计为零
        var monthTotals = TotalsOf(dto, SubsidiaryRowKind.MonthTotal);
        var yearTotals = TotalsOf(dto, SubsidiaryRowKind.YearTotal);
        var endingRows = TotalsOf(dto, SubsidiaryRowKind.EndingBalance);
        Assert.Equal(3, monthTotals.Count);
        Assert.Equal(3, yearTotals.Count);
        Assert.Equal(3, endingRows.Count);
        Assert.Equal("2026-01-31,2026-02-28,2026-03-31", string.Join(",", monthTotals.Select(row => row.Date)));
        Assert.Equal([100m, 0m], monthTotals[0].Amounts.ToArray());
        Assert.Equal([0m, 0m], monthTotals[1].Amounts.ToArray());
        Assert.Equal([100m, 0m], yearTotals[2].Amounts.ToArray());
        // 合计行带滚到的余额方向，供打印与页面末行核对
        Assert.Equal("借", monthTotals[1].Direction);
        Assert.Equal(100m, yearTotals[2].Balance);
        // 期末余额行只填方向与余额，各栏留空
        Assert.Equal([0m, 0m], endingRows[2].Amounts.ToArray());
        Assert.Equal(100m, endingRows[2].Balance);
    }

    [Fact]
    public async Task GetAsync_ReversalInLaterMonth_ColumnCarriesSignedAmount()
    {
        // 一月挂 100、二月从贷方冲回：栏目按主科目方向取号，冲回直接出负数；本年累计归零但借贷两栏保留毛发生额
        _h.AddVoucher(new DateOnly(2026, 1, 10), VoucherStatus.Posted,
            _h.Entry("一月办公费", _office.Id, 100m, 0m), _h.Entry("一月办公费", _cash.Id, 0m, 100m));
        _h.AddVoucher(new DateOnly(2026, 2, 10), VoucherStatus.Posted,
            _h.Entry("二月冲回", _cash.Id, 100m, 0m), _h.Entry("二月冲回", _office.Id, 0m, 100m));

        var dto = await GetAsync(new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28), _expense.Id);
        var opening = Assert.Single(dto.Rows, row => row.Kind == SubsidiaryRowKind.Opening);
        var entry = Assert.Single(dto.Rows, row => row.Kind == SubsidiaryRowKind.Entry);
        var monthTotal = TotalsOf(dto, SubsidiaryRowKind.MonthTotal).Single();
        var yearTotal = TotalsOf(dto, SubsidiaryRowKind.YearTotal).Single();

        Assert.Equal([100m, 0m], opening.Amounts.ToArray());
        Assert.Equal("借", opening.Direction);
        Assert.Equal(100m, opening.Balance);
        // 冲回登记在贷方，逐笔滚到零
        Assert.Equal([-100m, 0m], entry.Amounts.ToArray());
        Assert.Equal(0m, entry.Debit);
        Assert.Equal(100m, entry.Credit);
        Assert.Equal("平", monthTotal.Direction);
        Assert.Equal(0m, monthTotal.Balance);
        Assert.Equal([0m, 0m], yearTotal.Amounts.ToArray());
        Assert.Equal(100m, yearTotal.Debit);
        Assert.Equal(100m, yearTotal.Credit);
    }

    [Fact]
    public async Task GetAsync_DirectPostingOnParent_AddsSelfColumn()
    {
        // 分录直接登记在上级科目上时追加「本级」栏，逐笔金额不因找不到栏而丢失
        _h.AddVoucher(new DateOnly(2026, 1, 10), VoucherStatus.Posted,
            _h.Entry("直接挂管理费用", _expense.Id, 60m, 0m), _h.Entry("直接挂管理费用", _cash.Id, 0m, 60m));

        var dto = await GetAsync(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31), _expense.Id);

        Assert.Equal(["660201", "660202", "6602"], dto.Columns.Select(c => c.Code).ToArray());
        var entry = Assert.Single(dto.Rows, row => row.Kind == SubsidiaryRowKind.Entry);
        Assert.Equal([0m, 0m, 60m], entry.Amounts.ToArray());
    }

    [Fact]
    public async Task GetAsync_LeafAccount_DegeneratesToSingleColumn()
    {
        _h.AddVoucher(new DateOnly(2026, 1, 10), VoucherStatus.Posted,
            _h.Entry("收现", _cash.Id, 100m, 0m), _h.Entry("收现", _office.Id, 0m, 100m));

        var dto = await GetAsync(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31), _cash.Id);

        Assert.Equal(["1001"], dto.Columns.Select(c => c.Code).ToArray());
        var entry = Assert.Single(dto.Rows, row => row.Kind == SubsidiaryRowKind.Entry);
        Assert.Equal([100m], entry.Amounts.ToArray());
        Assert.Equal(100m, entry.Debit);
        Assert.Equal("借", entry.Direction);
        Assert.Equal(100m, entry.Balance);
    }

    [Fact]
    public async Task GetAsync_AccountFromAnotherSet_ThrowsChineseHint()
    {
        var error = await Assert.ThrowsAsync<LedgerException>(() =>
            GetAsync(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31), Guid.NewGuid()));

        Assert.Equal("选定的科目不属于当前账套。", error.Message);
    }
}
