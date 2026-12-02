using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Ledgers.Application;
using YunCai.Modules.Vouchers.Domain;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Ledgers;

/// <summary>
/// 多栏账每月的「期末余额」行：主流代账软件在每月两行合计之后单出这一行，只填方向与余额，各栏留空。
/// 少了它，多栏账看不到该科目的期末挂账，与原厂对不上。
/// </summary>
public sealed class MultiColumnEndingBalanceTests : IDisposable
{
    private readonly LedgerHarness _h = new();
    private readonly MultiColumnLedgerService _service;
    private readonly Account _cash;
    private readonly Account _expense;
    private readonly Account _office;
    private readonly Account _rent;

    public MultiColumnEndingBalanceTests()
    {
        _service = new MultiColumnLedgerService(_h.NewFactory());
        _cash = _h.AddAccount("1001", "库存现金", AccountCategory.Asset, BalanceDirection.Debit);
        _expense = _h.AddAccount("6602", "管理费用", AccountCategory.ProfitAndLoss, BalanceDirection.Debit);
        _office = _h.AddChild(_expense, "660201", "办公费");
        _rent = _h.AddChild(_expense, "660202", "房租");
    }

    public void Dispose() => _h.Dispose();

    [Fact]
    public async Task GetAsync_LastRowIsEndingBalance_OnlyDirectionAndAmount()
    {
        _h.AddVoucher(new DateOnly(2026, 1, 10), VoucherStatus.Posted,
            _h.Entry("买办公用品", _office.Id, 100m, 0m),
            _h.Entry("买办公用品", _cash.Id, 0m, 100m));
        _h.AddVoucher(new DateOnly(2026, 2, 12), VoucherStatus.Posted,
            _h.Entry("付房租", _rent.Id, 40m, 0m),
            _h.Entry("付房租", _cash.Id, 0m, 40m));

        var dto = await _service.GetAsync(_h.AccountSet.Id, new LedgerQueryOptions
        {
            StartDate = new DateOnly(2026, 1, 1),
            EndDate = new DateOnly(2026, 2, 28),
            SingleAccountId = _expense.Id,
        });

        var row = dto.Rows[^1];
        Assert.Equal(SubsidiaryRowKind.EndingBalance, row.Kind);
        Assert.Equal("期末余额", row.Summary);
        Assert.Equal("2026-02-28", row.Date);
        Assert.Equal("借", row.Direction);
        Assert.Equal(140m, row.Balance);
        // 各栏留空：期末余额是合计数，不再拆到具体栏目，避免与逐笔行重复
        Assert.Equal([0m, 0m], row.Amounts.ToArray());
        Assert.Equal(0m, row.Debit);
        Assert.Equal(0m, row.Credit);

        // 每月收尾一行，与「本月合计」「本年累计」同月；期末余额行不参与发生额
        Assert.Equal(2, dto.Rows.Count(r => r.Kind == SubsidiaryRowKind.EndingBalance));
        Assert.Equal(4, dto.Rows.Count(r => r.Kind is SubsidiaryRowKind.MonthTotal or SubsidiaryRowKind.YearTotal));
        Assert.Equal(140m, dto.Rows.Where(r => r.Kind == SubsidiaryRowKind.Entry).Sum(r => r.Debit));
    }
}
