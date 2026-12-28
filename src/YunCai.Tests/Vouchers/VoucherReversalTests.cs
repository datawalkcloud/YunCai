using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Accounting.Application;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.Assist.Infrastructure;
using YunCai.Modules.Vouchers.Application;
using YunCai.Modules.Vouchers.Domain;
using YunCai.Modules.Vouchers.Infrastructure;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Vouchers;

/// <summary>
/// 整张红冲防线（工单 02/03）与摘要长度（工单 05）：
/// 暂存凭证不可红冲；每张原单至多一张有效红字单；红字单与原单建立双向关联；
/// 红冲摘要为来源前缀预留长度（超限截断原文副本，原单全文不变）。
/// </summary>
public sealed class VoucherReversalTests : IDisposable
{
    private readonly SqliteTestContext _db = new();
    private readonly AccountSet _accountSet;
    private readonly Account _cash;
    private readonly Account _counter;
    private readonly VoucherService _service;
    private readonly VoucherRepository _vouchers;

    public VoucherReversalTests()
    {
        _accountSet = _db.AddAccountSet("红冲测试账套");
        _cash = _db.AddAccount(_accountSet, "1001", "库存现金");
        _counter = _db.AddAccount(_accountSet, "6602", "管理费用");

        _service = new VoucherService(
            new AccountSetRepository(_db.Context),
            new AccountRepository(_db.Context),
            new AssistItemRepository(_db.Context),
            new VoucherRepository(_db.Context),
            new AccountAssistGuard());
        _vouchers = new VoucherRepository(_db.Context);
    }

    public void Dispose() => _db.Dispose();

    private async Task<VoucherDetailDto> CreatePostedAsync(string summary = "测试", DateOnly? date = null)
    {
        var request = new CreateVoucherRequest
        {
            Word = "记",
            Date = date ?? new DateOnly(2026, 2, 15),
            Entries =
            [
                new CreateVoucherEntryRequest { Summary = summary, AccountId = _cash.Id, Debit = 100m },
                new CreateVoucherEntryRequest { Summary = summary, AccountId = _counter.Id, Credit = 100m },
            ],
        };
        return await _service.CreateAsync(_accountSet.Id, "制单人", request);
    }

    private async Task<VoucherDetailDto> CreateDraftAsync(string summary = "测试", DateOnly? date = null)
    {
        var posted = await CreatePostedAsync(summary, date);
        return await _service.UnpostAsync(_accountSet.Id, posted.Id) ?? throw new InvalidOperationException("反过账失败");
    }

    [Fact]
    public async Task Reverse_DraftVoucher_IsRejected()
    {
        var draft = await CreateDraftAsync();

        var ex = await Assert.ThrowsAsync<VoucherException>(() =>
            _service.ReverseAsync(_accountSet.Id, draft.Id, "制单人"));

        Assert.Contains("尚未入账", ex.Message);
    }

    [Fact]
    public async Task Reverse_PostedVoucher_CreatesLinkedRedVoucher()
    {
        var source = await CreatePostedAsync("报销餐费");

        var reversal = await _service.ReverseAsync(_accountSet.Id, source.Id, "制单人");

        Assert.Equal((int)VoucherStatus.Posted, reversal.Status);
        Assert.Equal(source.Id, reversal.ReversalOfVoucherId);
        Assert.All(reversal.Entries, e => Assert.StartsWith($"冲销{source.Date:yyyyMM}记-{source.Number}_", e.Summary));

        // 红字分录与原单同方向、金额相反（借 -100 / 贷 -100）。
        Assert.Equal(-100m, reversal.Entries.Single(e => e.AccountId == _cash.Id).Debit);
        Assert.Equal(-100m, reversal.Entries.Single(e => e.AccountId == _counter.Id).Credit);

        // 原单保留且内容不变。
        _db.DetachAll();
        var reloadedSource = await _vouchers.GetByIdAsync(_accountSet.Id, source.Id);
        Assert.NotNull(reloadedSource);
        Assert.Equal(VoucherStatus.Posted, reloadedSource.Status);
        Assert.All(reloadedSource.Entries, e => Assert.Equal("报销餐费", e.Summary));
    }

    [Fact]
    public async Task Reverse_SecondTime_IsIdempotentAndKeepsSingleReversal()
    {
        var source = await CreatePostedAsync();
        var first = await _service.ReverseAsync(_accountSet.Id, source.Id, "制单人");

        // 重试（连续点击 / 响应丢失后再试）幂等返回已有红字单，不产生第二张。
        var retry = await _service.ReverseAsync(_accountSet.Id, source.Id, "制单人");

        Assert.Equal(first.Id, retry.Id);
        Assert.Equal(first.Number, retry.Number);

        _db.DetachAll();
        var reversals = (await _vouchers.GetAllAsync(_accountSet.Id))
            .Where(v => v.ReversalOfVoucherId == source.Id)
            .ToList();
        Assert.Single(reversals);
    }

    [Fact]
    public async Task Reverse_DeletedReversal_AllowsNewReversal()
    {
        var source = await CreatePostedAsync();
        await _service.ReverseAsync(_accountSet.Id, source.Id, "制单人");

        _db.DetachAll();
        var reversal = (await _vouchers.GetAllAsync(_accountSet.Id)).Single(v => v.ReversalOfVoucherId == source.Id);
        var tracked = await _vouchers.GetByIdAsync(_accountSet.Id, reversal.Id);
        tracked.SoftDelete(DateTimeOffset.UtcNow);
        await _vouchers.SaveChangesAsync();
        _db.DetachAll();

        // 红字单进回收站后不再算「有效」，可重新红冲（唯一索引对已删除行放行）。
        var second = await _service.ReverseAsync(_accountSet.Id, source.Id, "制单人");
        Assert.NotEqual(reversal.Id, second.Id);
    }

    [Fact]
    public async Task Reverse_LongSummary_TruncatesCopyOnlyWithinLimit()
    {
        var longSummary = new string('长', Voucher.SummaryMaxLength); // 恰好 200 字
        var source = await CreatePostedAsync(longSummary);

        var reversal = await _service.ReverseAsync(_accountSet.Id, source.Id, "制单人");

        Assert.All(reversal.Entries, e =>
        {
            Assert.True(e.Summary.Length <= Voucher.SummaryMaxLength);
            Assert.StartsWith("冲销", e.Summary);
            // 前缀完整保留，原文副本被截断。
            Assert.Contains($"冲销{source.Date:yyyyMM}记-{source.Number}_", e.Summary);
        });
    }

    [Fact]
    public async Task Create_OverLengthSummary_IsRejectedWithChinese400()
    {
        var tooLong = new string('长', Voucher.SummaryMaxLength + 1);

        var request = new CreateVoucherRequest
        {
            Word = "记",
            Date = new DateOnly(2026, 2, 15),
            Entries =
            [
                new CreateVoucherEntryRequest { Summary = tooLong, AccountId = _cash.Id, Debit = 100m },
                new CreateVoucherEntryRequest { Summary = "贷方", AccountId = _counter.Id, Credit = 100m },
            ],
        };

        var ex = await Assert.ThrowsAsync<VoucherException>(() => _service.CreateAsync(_accountSet.Id, "制单人", request));
        Assert.Contains("摘要超过 200 字上限", ex.Message);
        Assert.Contains("第 1 行", ex.Message);
    }

    [Fact]
    public async Task Update_OverLengthSummary_IsRejected()
    {
        var draft = await CreateDraftAsync();
        var tooLong = new string('长', Voucher.SummaryMaxLength + 1);

        var request = new UpdateVoucherRequest
        {
            Date = new DateOnly(2026, 2, 15),
            Entries =
            [
                new CreateVoucherEntryRequest { Summary = tooLong, AccountId = _cash.Id, Debit = 100m },
                new CreateVoucherEntryRequest { Summary = "贷方", AccountId = _counter.Id, Credit = 100m },
            ],
        };

        var ex = await Assert.ThrowsAsync<VoucherException>(() =>
            _service.UpdateAsync(_accountSet.Id, draft.Id, request));
        Assert.Contains("摘要超过", ex.Message);
    }
}
