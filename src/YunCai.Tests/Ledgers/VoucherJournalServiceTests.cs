using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Ledgers.Application;
using YunCai.Modules.Vouchers.Domain;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Ledgers;

/// <summary>
/// 序时账的列示口径（对齐主流代账软件）：条件只决定哪些凭证出现，命中的凭证整张列示。
/// 记在非明细科目上的分录不能被「只显示明细科目」吃掉，否则一张凭证被拆掉一笔、借贷合计不再平衡。
/// </summary>
public sealed class VoucherJournalServiceTests : IDisposable
{
    private readonly LedgerHarness _h = new();
    private readonly VoucherJournalService _service;
    private readonly Account _cash;
    private readonly Account _bank;

    public VoucherJournalServiceTests()
    {
        _service = new VoucherJournalService(_h.NewFactory());
        _cash = _h.AddAccount("1001", "库存现金", AccountCategory.Asset, BalanceDirection.Debit);
        _bank = _h.AddAccount("1002", "银行存款", AccountCategory.Asset, BalanceDirection.Debit);
        _h.AddChild(_bank, "1002001", "工商银行");
    }

    public void Dispose() => _h.Dispose();

    private Task<VoucherJournalDto> JournalAsync(bool showOnlyLeaf, string? accountCode = null) =>
        _service.GetAsync(_h.AccountSet.Id, new LedgerQueryOptions
        {
            StartDate = new DateOnly(2026, 10, 1),
            EndDate = new DateOnly(2026, 10, 31),
            ShowOnlyLeaf = showOnlyLeaf,
            AccountFrom = accountCode,
            AccountTo = accountCode,
        });

    /// <summary>生产同款：更正以前期间错挂，红字冲 1001、正常借 1002（非明细科目）。</summary>
    private void AddCorrectionVoucher() =>
        _h.AddVoucher(new DateOnly(2026, 10, 13), VoucherStatus.Posted,
            _h.Entry("更正以前期间科目错挂", _bank.Id, 20_010.18m, 0m),
            _h.Entry("更正以前期间科目错挂", _cash.Id, -20_010.18m, 0m));

    [Fact]
    public async Task NonLeafEntry_IsListedEvenWhenOnlyLeafRequested()
    {
        AddCorrectionVoucher();

        var journal = await JournalAsync(showOnlyLeaf: true);

        Assert.Equal(2, journal.Rows.Count);
        Assert.Contains("1002", journal.Rows.Select(r => r.AccountCode));
        // 红字借方与正常借方相抵：整张凭证都在，合计才不会只剩一笔。
        Assert.Equal(0m, journal.TotalDebit);
        Assert.Equal(0m, journal.TotalCredit);
        Assert.Equal(1, journal.VoucherCount);
    }

    [Fact]
    public async Task AccountFilter_ListsWholeVoucherIncludingCounterEntry()
    {
        AddCorrectionVoucher();

        var journal = await JournalAsync(showOnlyLeaf: false, accountCode: "1001");

        Assert.Equal(2, journal.Rows.Count);
        Assert.Contains("1002", journal.Rows.Select(r => r.AccountCode));
    }

    [Fact]
    public async Task DraftVoucher_IsNotListed()
    {
        AddCorrectionVoucher();
        _h.AddVoucher(new DateOnly(2026, 10, 20), VoucherStatus.Draft,
            _h.Entry("草稿", _cash.Id, 100m, 0m), _h.Entry("草稿", _bank.Id, 0m, 100m));

        var journal = await JournalAsync(showOnlyLeaf: false);

        Assert.Equal(2, journal.Rows.Count);
        Assert.Equal(1, journal.VoucherCount);
    }
}
