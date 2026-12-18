using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.Assist.Domain;
using YunCai.Modules.Assist.Infrastructure;
using YunCai.Modules.Settlement.Application;
using YunCai.Modules.Settlement.Infrastructure;
using YunCai.Modules.Vouchers.Domain;
using YunCai.Modules.Vouchers.Infrastructure;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Settlement;

/// <summary>
/// 往来核销 <see cref="SettlementService"/> 测试：客户按应收（借方挂账）列为可核销来源、
/// 核销进度（未核销 = 原始 − 已核销）、超额分摊拒绝、删除回退、供应商口径（贷方挂账）。
/// </summary>
public sealed class SettlementServiceTests : IDisposable
{
    private readonly LedgerHarness _h = new();
    private readonly SettlementService _service;

    public SettlementServiceTests()
    {
        var ctx = _h.Context;
        _service = new SettlementService(
            new SettlementRepository(ctx),
            new AccountSetRepository(ctx),
            new AccountRepository(ctx),
            new VoucherRepository(ctx),
            new AssistItemRepository(ctx));
    }

    public void Dispose() => _h.Dispose();

    private Guid ReceivableAccount() =>
        _h.AddAccount("1122", "应收账款", AccountCategory.Asset, BalanceDirection.Debit).Id;

    private Guid PayableAccount() =>
        _h.AddAccount("2202", "应付账款", AccountCategory.Liability, BalanceDirection.Credit).Id;

    private Guid RevenueAccount() =>
        _h.AddAccount("6001", "主营业务收入", AccountCategory.ProfitAndLoss, BalanceDirection.Credit).Id;

    [Fact]
    public async Task Customer_Outstanding_ListsDebitReceivables()
    {
        var ar = ReceivableAccount();
        var revenue = RevenueAccount();
        var cust = _h.AddAssistItem(AssistType.Customer, "C01", "甲公司");

        var v = _h.AddVoucher(new DateOnly(2026, 1, 10), VoucherStatus.Posted,
            _h.Entry("销售", ar, 1000m, 0m, _h.Ref(AssistType.Customer, cust)),
            _h.Entry("销售", revenue, 0m, 1000m));
        // 收入分录无客户辅助核算，不应出现在应收来源里。

        var list = await _service.GetOutstandingAsync(_h.AccountSet.Id, AssistType.Customer, cust.Id);

        Assert.Single(list.Entries);
        Assert.Equal(v.Entries[0].Id, list.Entries[0].VoucherEntryId);
        Assert.Equal(1000m, list.Entries[0].GrossAmount);
        Assert.Equal(1000m, list.Entries[0].UnsettledAmount);
        Assert.Equal(1000m, list.TotalUnsettled);
    }

    [Fact]
    public async Task Create_Settlement_ReducesOutstanding()
    {
        var ar = ReceivableAccount();
        var revenue = RevenueAccount();
        var cust = _h.AddAssistItem(AssistType.Customer, "C01", "甲公司");
        var v = _h.AddVoucher(new DateOnly(2026, 1, 10), VoucherStatus.Posted,
            _h.Entry("销售", ar, 1000m, 0m, _h.Ref(AssistType.Customer, cust)),
            _h.Entry("销售", revenue, 0m, 1000m));

        var record = await _service.CreateAsync(_h.AccountSet.Id, new SaveSettlementRequest
        {
            AssistType = AssistType.Customer,
            AssistItemId = cust.Id,
            Date = new DateOnly(2026, 2, 1),
            Memo = "收款核销",
            Allocations = [new SaveSettlementAllocationRequest { VoucherEntryId = v.Entries[0].Id, Amount = 600m }],
        });

        Assert.Equal(600m, record.TotalAmount);
        var list = await _service.GetOutstandingAsync(_h.AccountSet.Id, AssistType.Customer, cust.Id);
        Assert.Equal(600m, list.Entries[0].SettledAmount);
        Assert.Equal(400m, list.Entries[0].UnsettledAmount);
        Assert.Equal(400m, list.TotalUnsettled);
    }

    [Fact]
    public async Task Create_OverAllocation_Rejected()
    {
        var ar = ReceivableAccount();
        var revenue = RevenueAccount();
        var cust = _h.AddAssistItem(AssistType.Customer, "C01", "甲公司");
        var v = _h.AddVoucher(new DateOnly(2026, 1, 10), VoucherStatus.Posted,
            _h.Entry("销售", ar, 1000m, 0m, _h.Ref(AssistType.Customer, cust)),
            _h.Entry("销售", revenue, 0m, 1000m));

        await Assert.ThrowsAsync<SettlementException>(() => _service.CreateAsync(_h.AccountSet.Id, new SaveSettlementRequest
        {
            AssistType = AssistType.Customer,
            AssistItemId = cust.Id,
            Date = new DateOnly(2026, 2, 1),
            Allocations = [new SaveSettlementAllocationRequest { VoucherEntryId = v.Entries[0].Id, Amount = 1200m }],
        }));
    }

    [Fact]
    public async Task CumulativeAllocation_BeyondBalance_Rejected()
    {
        var ar = ReceivableAccount();
        var revenue = RevenueAccount();
        var cust = _h.AddAssistItem(AssistType.Customer, "C01", "甲公司");
        var v = _h.AddVoucher(new DateOnly(2026, 1, 10), VoucherStatus.Posted,
            _h.Entry("销售", ar, 1000m, 0m, _h.Ref(AssistType.Customer, cust)),
            _h.Entry("销售", revenue, 0m, 1000m));

        await _service.CreateAsync(_h.AccountSet.Id, new SaveSettlementRequest
        {
            AssistType = AssistType.Customer,
            AssistItemId = cust.Id,
            Date = new DateOnly(2026, 2, 1),
            Allocations = [new SaveSettlementAllocationRequest { VoucherEntryId = v.Entries[0].Id, Amount = 700m }],
        });

        // 再核销 400 就超出 1000 原始额。
        await Assert.ThrowsAsync<SettlementException>(() => _service.CreateAsync(_h.AccountSet.Id, new SaveSettlementRequest
        {
            AssistType = AssistType.Customer,
            AssistItemId = cust.Id,
            Date = new DateOnly(2026, 2, 20),
            Allocations = [new SaveSettlementAllocationRequest { VoucherEntryId = v.Entries[0].Id, Amount = 400m }],
        }));
    }

    [Fact]
    public async Task Delete_Settlement_RestoresOutstanding()
    {
        var ar = ReceivableAccount();
        var revenue = RevenueAccount();
        var cust = _h.AddAssistItem(AssistType.Customer, "C01", "甲公司");
        var v = _h.AddVoucher(new DateOnly(2026, 1, 10), VoucherStatus.Posted,
            _h.Entry("销售", ar, 1000m, 0m, _h.Ref(AssistType.Customer, cust)),
            _h.Entry("销售", revenue, 0m, 1000m));
        var record = await _service.CreateAsync(_h.AccountSet.Id, new SaveSettlementRequest
        {
            AssistType = AssistType.Customer,
            AssistItemId = cust.Id,
            Date = new DateOnly(2026, 2, 1),
            Allocations = [new SaveSettlementAllocationRequest { VoucherEntryId = v.Entries[0].Id, Amount = 600m }],
        });

        Assert.True(await _service.DeleteAsync(_h.AccountSet.Id, record.Id));

        var list = await _service.GetOutstandingAsync(_h.AccountSet.Id, AssistType.Customer, cust.Id);
        Assert.Equal(1000m, list.Entries[0].UnsettledAmount);
        Assert.Empty(await _service.ListAsync(_h.AccountSet.Id));
    }

    [Fact]
    public async Task Vendor_UsesCreditPayablesAsOrigin()
    {
        var ap = PayableAccount();
        var expense = _h.AddAccount("6602", "管理费用", AccountCategory.ProfitAndLoss, BalanceDirection.Debit).Id;
        var vendor = _h.AddAssistItem(AssistType.Vendor, "V01", "乙供应商");

        var v = _h.AddVoucher(new DateOnly(2026, 1, 12), VoucherStatus.Posted,
            _h.Entry("采购", expense, 800m, 0m),
            _h.Entry("采购", ap, 0m, 800m, _h.Ref(AssistType.Vendor, vendor)));

        var list = await _service.GetOutstandingAsync(_h.AccountSet.Id, AssistType.Vendor, vendor.Id);
        Assert.Single(list.Entries);
        Assert.Equal(v.Entries[1].Id, list.Entries[0].VoucherEntryId); // 贷方应付分录
        Assert.Equal(800m, list.Entries[0].GrossAmount);
        Assert.Equal("应付", list.Entries[0].Direction);
    }
}
