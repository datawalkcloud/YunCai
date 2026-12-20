using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.Uninvoiced.Application;
using YunCai.Modules.Uninvoiced.Domain;
using YunCai.Modules.Uninvoiced.Infrastructure;
using YunCai.Modules.Vouchers.Domain;
using YunCai.Modules.Vouchers.Infrastructure;
using YunCai.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace YunCai.Tests.Uninvoiced;

/// <summary>
/// 无票业务服务测试：单据 CRUD 与明细校验、免征与不得抵扣口径下不得填写税额、
/// 所属期推导与校验、由单据生成凭证的分录方向（收入借对方 / 贷收入+销项税额，
/// 成本费用借科目 / 贷对方且不出税额行）、默认科目按编码解析、凭证日期优先级、
/// 生成后即过账（进账簿口径）、批量出票的幂等跳过、已入账单据的改删保护、
/// 手工改写「已入账」被拒，以及凭证被删除后列表查询的自愈。
/// </summary>
public sealed class UninvoicedServiceTests : IDisposable
{
    private readonly SqliteTestContext _db = new();
    private readonly AccountSet _accountSet;
    private readonly UninvoicedDocRepository _docs;
    private readonly VoucherRepository _vouchers;
    private readonly UninvoicedService _service;

    public UninvoicedServiceTests()
    {
        _accountSet = _db.AddAccountSet("测试账套");
        _docs = new UninvoicedDocRepository(_db.Context);
        _vouchers = new VoucherRepository(_db.Context);
        _service = new UninvoicedService(
            new AccountSetRepository(_db.Context),
            _docs,
            new AccountRepository(_db.Context),
            _vouchers,
            new UninvoicedAttachmentRepository(_db.Context));
    }

    public void Dispose() => _db.Dispose();

    // —— 种子助手 ——

    /// <summary>建齐收入端与成本费用端的默认科目（按编码解析需要）。</summary>
    private void SeedBookingAccounts()
    {
        _db.AddAccount(_accountSet, "1122", "应收账款");
        _db.AddAccount(_accountSet, "5001", "主营业务收入");
        _db.AddAccount(_accountSet, "222100105", "销项税额");
        _db.AddAccount(_accountSet, "2202", "应付账款");
        _db.AddAccount(_accountSet, "1405", "库存商品");
    }

    private static SaveUninvoicedDocRequest NewRequest(
        int direction = (int)UninvoicedDirection.Income,
        int treatment = (int)UninvoicedTaxTreatment.OutputTax,
        string counterparty = "顾客甲",
        string evidenceType = "平台结算账单",
        DateOnly? bizDate = null,
        int? taxPeriod = null,
        decimal amount = 100m,
        decimal taxAmount = 13m) => new()
        {
            Direction = direction,
            TaxTreatment = treatment,
            InputDate = new DateOnly(2026, 2, 3),
            BizDate = bizDate ?? new DateOnly(2026, 2, 1),
            TaxPeriod = taxPeriod,
            Counterparty = counterparty,
            EvidenceType = evidenceType,
            EvidenceNo = "SO-2026-0001",
            BizType = "零售",
            Lines =
            [
                new SaveUninvoicedLineRequest { GoodsName = "键盘", Amount = amount, TaxRate = 13m, TaxAmount = taxAmount },
            ],
        };

    private async Task<UninvoicedDocDto> SeedAsync(SaveUninvoicedDocRequest? request = null)
        => await _service.CreateAsync(_accountSet.Id, request ?? NewRequest());

    /// <summary>把账套按顺序结账到 2026 年第 month 个月（结账须先结转、逐月推进）。</summary>
    private async Task CloseThroughAsync(int month)
    {
        var set = await _db.Context.AccountSets.SingleAsync(s => s.Id == _accountSet.Id);
        for (var m = 1; m <= month; m++)
        {
            set.MarkCarried(2026, m);
            set.ClosePeriod(2026, m);
        }

        await _db.Context.SaveChangesAsync();
        _db.DetachAll();
    }

    private async Task<Voucher> LoadVoucherAsync(Guid id)
    {
        var voucher = await _db.Context.Vouchers
            .Include(v => v.Entries)
            .AsNoTracking()
            .FirstAsync(v => v.Id == id);
        return voucher;
    }

    // —— 录入与校验 ——

    [Fact]
    public async Task Create_IncomeDoc_PersistsTotalsAndLines()
    {
        var dto = await SeedAsync();

        Assert.Equal((int)UninvoicedDirection.Income, dto.Direction);
        Assert.Equal("收入", dto.DirectionText);
        Assert.Equal("计提销项税额", dto.TaxTreatmentText);
        Assert.Equal(100m, dto.TotalAmount);
        Assert.Equal(13m, dto.TotalTax);
        Assert.Equal(113m, dto.TotalWithTax);
        Assert.Equal("未入账", dto.StatusText);
        Assert.Single(dto.Lines);
        Assert.Equal("键盘", dto.Lines[0].GoodsName);
    }

    [Fact]
    public async Task Create_TaxPeriodDerivedFromBizDateWhenOmitted()
    {
        var dto = await SeedAsync(NewRequest(bizDate: new DateOnly(2026, 7, 19)));

        Assert.Equal(202607, dto.TaxPeriod);
    }

    [Fact]
    public async Task Create_TaxPeriodKeptSeparateFromBizDate()
    {
        // 所属期可与业务发生日期不同：补记上月业务时按上月所属期归集。
        var dto = await SeedAsync(NewRequest(bizDate: new DateOnly(2026, 2, 3), taxPeriod: 202601));

        Assert.Equal(202601, dto.TaxPeriod);
    }

    [Fact]
    public async Task Create_InvalidTaxPeriod_ThrowsUninvoicedException()
    {
        await Assert.ThrowsAsync<UninvoicedException>(
            () => SeedAsync(NewRequest(taxPeriod: 202613)));
    }

    [Fact]
    public async Task Create_ExemptWithTaxAmount_Rejected()
    {
        // 免征口径不计提销项，明细行填了税额直接拒绝，避免凭证出现无依据的税额行。
        var ex = await Assert.ThrowsAsync<UninvoicedException>(() => SeedAsync(
            NewRequest(treatment: (int)UninvoicedTaxTreatment.Exempt, taxAmount: 13m)));

        Assert.Contains("免征", ex.Message);
    }

    [Fact]
    public async Task Create_NoDeductWithTaxAmount_Rejected()
    {
        // 非扣税凭证只能列支成本，不得抵扣进项。
        var ex = await Assert.ThrowsAsync<UninvoicedException>(() => SeedAsync(
            NewRequest(direction: (int)UninvoicedDirection.Expense,
                treatment: (int)UninvoicedTaxTreatment.NoDeduct, taxAmount: 6m)));

        Assert.Contains("不能抵扣进项税额", ex.Message);
    }

    [Fact]
    public async Task Create_MissingCounterpartyOrEvidence_Rejected()
    {
        await Assert.ThrowsAsync<UninvoicedException>(() => SeedAsync(NewRequest(counterparty: " ")));
        await Assert.ThrowsAsync<UninvoicedException>(() => SeedAsync(NewRequest(evidenceType: " ")));
    }

    [Fact]
    public async Task Create_EmptyLines_Rejected()
    {
        await Assert.ThrowsAsync<UninvoicedException>(() => SeedAsync(new SaveUninvoicedDocRequest
        {
            Direction = (int)UninvoicedDirection.Income,
            TaxTreatment = (int)UninvoicedTaxTreatment.OutputTax,
            InputDate = new DateOnly(2026, 2, 3),
            BizDate = new DateOnly(2026, 2, 1),
            Counterparty = "顾客甲",
            EvidenceType = "自制结算单",
            Lines = [],
        }));
    }

    [Fact]
    public async Task Create_NonPositiveLineAmount_Rejected()
    {
        await Assert.ThrowsAsync<UninvoicedException>(() => SeedAsync(NewRequest(amount: 0m)));
    }

    [Fact]
    public async Task Create_UnknownAccountSet_Rejected()
    {
        await Assert.ThrowsAsync<UninvoicedException>(
            () => _service.CreateAsync(Guid.NewGuid(), NewRequest()));
    }

    // —— 生成凭证 ——

    [Fact]
    public async Task GenerateVoucher_IncomeWithOutputTax_BooksCounterDebitAndIncomeTaxCredit()
    {
        SeedBookingAccounts();
        var doc = await SeedAsync();

        var result = await _service.GenerateVoucherAsync(_accountSet.Id, doc.Id, "制单人", new GenerateUninvoicedVoucherRequest());

        Assert.Equal("记-1", result.VoucherNo);
        var voucher = await LoadVoucherAsync(result.VoucherId);
        Assert.Equal(3, voucher.Entries.Count);
        Assert.Contains(voucher.Entries, e => e.Debit == 113m && e.Credit == 0m);
        Assert.Contains(voucher.Entries, e => e.AccountId == FindAccountId("5001") && e.Credit == 100m);
        Assert.Contains(voucher.Entries, e => e.AccountId == FindAccountId("222100105") && e.Credit == 13m);
        Assert.Contains(voucher.Entries, e => e.Summary.Contains("平台结算账单"));
    }

    [Fact]
    public async Task GenerateVoucher_MarksVoucherPosted_SoItEntersLedgers()
    {
        // 制单即入账：凭证若停在草稿态，账簿与报表都不会统计它，无票收入等于没入账。
        SeedBookingAccounts();
        var doc = await SeedAsync();

        var result = await _service.GenerateVoucherAsync(_accountSet.Id, doc.Id, "制单人", new GenerateUninvoicedVoucherRequest());
        var voucher = await LoadVoucherAsync(result.VoucherId);

        Assert.Equal(VoucherStatus.Posted, voucher.Status);
    }

    [Fact]
    public async Task GenerateVoucher_ExpenseNoDeduct_BooksTwoEntriesWithoutTaxLine()
    {
        SeedBookingAccounts();
        var doc = await SeedAsync(NewRequest(
            direction: (int)UninvoicedDirection.Expense,
            treatment: (int)UninvoicedTaxTreatment.NoDeduct,
            counterparty: "境外货代",
            evidenceType: "境外商业发票",
            taxAmount: 0m));

        var result = await _service.GenerateVoucherAsync(_accountSet.Id, doc.Id, "制单人", new GenerateUninvoicedVoucherRequest());

        var voucher = await LoadVoucherAsync(result.VoucherId);
        Assert.Equal(2, voucher.Entries.Count);
        Assert.Contains(voucher.Entries, e => e.AccountId == FindAccountId("1405") && e.Debit == 100m);
        Assert.Contains(voucher.Entries, e => e.AccountId == FindAccountId("2202") && e.Credit == 100m);
        Assert.DoesNotContain(voucher.Entries, e => e.AccountId == FindAccountId("222100105"));
    }

    [Fact]
    public async Task GenerateVoucher_IncomeExempt_OmitsTaxEntry()
    {
        SeedBookingAccounts();
        var doc = await SeedAsync(NewRequest(treatment: (int)UninvoicedTaxTreatment.Exempt, taxAmount: 0m));

        var result = await _service.GenerateVoucherAsync(_accountSet.Id, doc.Id, "制单人", new GenerateUninvoicedVoucherRequest());

        var voucher = await LoadVoucherAsync(result.VoucherId);
        Assert.Equal(2, voucher.Entries.Count);
        Assert.Equal(VoucherStatus.Posted, voucher.Status);
    }

    [Fact]
    public async Task GenerateVoucher_AttachesVoucherAndMarksDocPosted()
    {
        SeedBookingAccounts();
        var doc = await SeedAsync();

        var result = await _service.GenerateVoucherAsync(_accountSet.Id, doc.Id, "制单人", new GenerateUninvoicedVoucherRequest());

        _db.DetachAll();
        var reloaded = await _docs.GetByIdAsync(_accountSet.Id, doc.Id);
        Assert.Equal(UninvoicedStatus.Posted, reloaded!.Status);
        Assert.Equal(result.VoucherId, reloaded.VoucherId);
    }

    [Fact]
    public async Task GenerateVoucher_DateFallsBackToBizDateAndRequestOverrides()
    {
        SeedBookingAccounts();
        var doc = await SeedAsync(NewRequest(bizDate: new DateOnly(2026, 2, 1)));

        var byDefault = await _service.GenerateVoucherAsync(_accountSet.Id, doc.Id, "制单人", new GenerateUninvoicedVoucherRequest());
        Assert.Equal(new DateOnly(2026, 2, 1), (await LoadVoucherAsync(byDefault.VoucherId)).Date);

        _db.DetachAll();
        var second = await SeedAsync(NewRequest(bizDate: new DateOnly(2026, 3, 1)));
        var overridden = await _service.GenerateVoucherAsync(_accountSet.Id, second.Id, "制单人",
            new GenerateUninvoicedVoucherRequest { Date = new DateOnly(2026, 3, 28), Word = "记" });

        var voucher = await LoadVoucherAsync(overridden.VoucherId);
        Assert.Equal(new DateOnly(2026, 3, 28), voucher.Date);
        Assert.Equal(2, voucher.Number);
    }

    [Fact]
    public async Task GenerateVoucher_MissingDefaultSubject_ThrowsWithCodeHint()
    {
        // 只建往来与销项科目，缺 5001 → 应点名默认编码并引导手工指定。
        _db.AddAccount(_accountSet, "1122", "应收账款");
        _db.AddAccount(_accountSet, "222100105", "销项税额");
        var doc = await SeedAsync();

        var ex = await Assert.ThrowsAsync<UninvoicedException>(
            () => _service.GenerateVoucherAsync(_accountSet.Id, doc.Id, "制单人", new GenerateUninvoicedVoucherRequest()));

        Assert.Contains("5001", ex.Message);
    }

    [Fact]
    public async Task GenerateVoucher_NonLeafDefaultAccount_GuidesToSpecifyChild()
    {
        _db.AddAccount(_accountSet, "5001", "主营业务收入");
        _db.AddAccount(_accountSet, "1122", "应收账款");
        _db.AddAccount(_accountSet, "222100105", "销项税额");
        // 挂上下级后 5001 变为非末级科目，不能替用户猜测该记哪个明细。
        var parent = await _db.Context.Accounts.FirstAsync(a => a.Code == "5001");
        parent.AddChild("500101", "内销收入");
        await _db.Context.SaveChangesAsync();
        _db.DetachAll();

        var doc = await SeedAsync();
        var ex = await Assert.ThrowsAsync<UninvoicedException>(
            () => _service.GenerateVoucherAsync(_accountSet.Id, doc.Id, "制单人", new GenerateUninvoicedVoucherRequest()));

        Assert.Contains("不是末级科目", ex.Message);
    }

    [Fact]
    public async Task GenerateVoucher_AlreadyPosted_Throws()
    {
        SeedBookingAccounts();
        var doc = await SeedAsync();
        await _service.GenerateVoucherAsync(_accountSet.Id, doc.Id, "制单人", new GenerateUninvoicedVoucherRequest());

        _db.DetachAll();
        await Assert.ThrowsAsync<UninvoicedException>(
            () => _service.GenerateVoucherAsync(_accountSet.Id, doc.Id, "制单人", new GenerateUninvoicedVoucherRequest()));
    }

    [Fact]
    public async Task GenerateVoucher_Suspended_Throws()
    {
        SeedBookingAccounts();
        var doc = await SeedAsync();
        await _service.ChangeStatusAsync(_accountSet.Id, doc.Id, new ChangeUninvoicedStatusRequest { Status = (int)UninvoicedStatus.Suspended });

        _db.DetachAll();
        var ex = await Assert.ThrowsAsync<UninvoicedException>(
            () => _service.GenerateVoucherAsync(_accountSet.Id, doc.Id, "制单人", new GenerateUninvoicedVoucherRequest()));
        Assert.Contains("暂不入账", ex.Message);
    }

    [Fact]
    public async Task GenerateVouchers_Batch_SkipsPostedAndMissingWithoutFailing()
    {
        SeedBookingAccounts();
        var first = await SeedAsync(NewRequest(counterparty: "顾客甲"));
        _db.DetachAll();
        var second = await SeedAsync(NewRequest(counterparty: "顾客乙"));
        _db.DetachAll();

        var firstOnly = await _service.GenerateVouchersAsync(_accountSet.Id,
            [first.Id, second.Id, Guid.NewGuid()], "制单人", new GenerateUninvoicedVoucherRequest());
        Assert.Equal(2, firstOnly.Created);
        Assert.Equal(1, firstOnly.Skipped);
        Assert.Empty(firstOnly.Failures);

        _db.DetachAll();
        var again = await _service.GenerateVouchersAsync(_accountSet.Id,
            [first.Id, second.Id], "制单人", new GenerateUninvoicedVoucherRequest());
        Assert.Equal(0, again.Created);
        Assert.Equal(2, again.Skipped);
    }

    [Fact]
    public async Task GenerateVouchers_Batch_CollectsFailurePerDoc()
    {
        // 缺收入科目：整批不应崩掉，失败原因按单据回传。
        _db.AddAccount(_accountSet, "1122", "应收账款");
        var doc = await SeedAsync();

        var result = await _service.GenerateVouchersAsync(_accountSet.Id,
            [doc.Id], "制单人", new GenerateUninvoicedVoucherRequest());

        Assert.Equal(0, result.Created);
        var failure = Assert.Single(result.Failures);
        Assert.Equal(doc.Id, failure.DocId);
        Assert.Equal("SO-2026-0001", failure.EvidenceNo);
        Assert.Contains("5001", failure.Reason);
    }

    // —— 改删与状态保护 ——

    [Fact]
    public async Task Update_PostedDoc_Rejected()
    {
        SeedBookingAccounts();
        var doc = await SeedAsync();
        await _service.GenerateVoucherAsync(_accountSet.Id, doc.Id, "制单人", new GenerateUninvoicedVoucherRequest());

        _db.DetachAll();
        await Assert.ThrowsAsync<UninvoicedException>(
            () => _service.UpdateAsync(_accountSet.Id, doc.Id, NewRequest(counterparty: "改名")));
    }

    [Fact]
    public async Task Delete_PostedDoc_CascadesVoucherToRecycleBin()
    {
        // 删除单据 = 撤销入账：凭证先反过账再进回收站，账上不留无来源凭证。
        SeedBookingAccounts();
        var doc = await SeedAsync();
        var result = await _service.GenerateVoucherAsync(_accountSet.Id, doc.Id, "制单人", new GenerateUninvoicedVoucherRequest());

        _db.DetachAll();
        Assert.True(await _service.DeleteAsync(_accountSet.Id, doc.Id));

        _db.DetachAll();
        Assert.Null(await _docs.GetByIdAsync(_accountSet.Id, doc.Id));
        var voucher = await _db.Context.Vouchers.IgnoreQueryFilters().FirstAsync(v => v.Id == result.VoucherId);
        Assert.NotNull(voucher.DeletedAt);
    }

    [Fact]
    public async Task Delete_DocInClosedPeriod_RejectedAndVoucherKept()
    {
        SeedBookingAccounts();
        var doc = await SeedAsync(NewRequest(bizDate: new DateOnly(2026, 1, 10)));
        var result = await _service.GenerateVoucherAsync(_accountSet.Id, doc.Id, "制单人", new GenerateUninvoicedVoucherRequest());
        _db.DetachAll();

        await CloseThroughAsync(1);

        var ex = await Assert.ThrowsAsync<UninvoicedException>(() => _service.DeleteAsync(_accountSet.Id, doc.Id));
        Assert.Contains("已结账", ex.Message);

        _db.DetachAll();
        Assert.NotNull(await _docs.GetByIdAsync(_accountSet.Id, doc.Id));
        var voucher = await _db.Context.Vouchers.SingleAsync(v => v.Id == result.VoucherId);
        Assert.Null(voucher.DeletedAt);
        Assert.Equal(VoucherStatus.Posted, voucher.Status);
    }

    [Fact]
    public async Task Deletemany_MixedStates_BlockedItemCountedAsFailure()
    {
        SeedBookingAccounts();
        var ok = await SeedAsync(NewRequest(counterparty: "顾客甲"));
        _db.DetachAll();
        var blocked = await SeedAsync(NewRequest(bizDate: new DateOnly(2026, 1, 10), counterparty: "顾客乙"));
        _db.DetachAll();
        await _service.GenerateVoucherAsync(_accountSet.Id, blocked.Id, "制单人", new GenerateUninvoicedVoucherRequest());
        _db.DetachAll();

        await CloseThroughAsync(1);

        var result = await _service.DeleteManyAsync(_accountSet.Id, [ok.Id, blocked.Id, Guid.NewGuid()]);

        Assert.Equal(1, result.Affected);
        Assert.Equal(2, result.Skipped);
        Assert.Single(result.Failures);

        _db.DetachAll();
        Assert.Null(await _docs.GetByIdAsync(_accountSet.Id, ok.Id));
        Assert.NotNull(await _docs.GetByIdAsync(_accountSet.Id, blocked.Id));
    }

    [Fact]
    public async Task ChangeStatus_ManualPosted_Rejected()
    {
        var doc = await SeedAsync();

        var ex = await Assert.ThrowsAsync<UninvoicedException>(() => _service.ChangeStatusAsync(
            _accountSet.Id, doc.Id, new ChangeUninvoicedStatusRequest { Status = (int)UninvoicedStatus.Posted }));
        Assert.Contains("不能手工设置", ex.Message);
    }

    [Fact]
    public async Task ChangeStatus_InvalidValue_Rejected()
    {
        var doc = await SeedAsync();

        await Assert.ThrowsAsync<UninvoicedException>(() => _service.ChangeStatusAsync(
            _accountSet.Id, doc.Id, new ChangeUninvoicedStatusRequest { Status = 99 }));
    }

    // —— 列表、隔离与自愈 ——

    [Fact]
    public async Task GetRange_FiltersByDirectionAndStatus()
    {
        var income = await SeedAsync(NewRequest(counterparty: "顾客甲"));
        _db.DetachAll();
        await SeedAsync(NewRequest(direction: (int)UninvoicedDirection.Expense,
            treatment: (int)UninvoicedTaxTreatment.NoDeduct, counterparty: "货代", taxAmount: 0m));
        _db.DetachAll();

        var incomes = await _service.GetRangeAsync(_accountSet.Id, UninvoicedDirection.Income);
        Assert.Single(incomes);
        Assert.Equal(income.Id, incomes[0].Id);

        var pending = await _service.GetRangeAsync(_accountSet.Id, status: UninvoicedStatus.Pending);
        Assert.Equal(2, pending.Count);
    }

    [Fact]
    public async Task GetRange_IsolatedByAccountSet()
    {
        await SeedAsync();
        var other = _db.AddAccountSet("另一个账套");

        Assert.Empty(await _service.GetRangeAsync(other.Id));
    }

    [Fact]
    public async Task GetRange_HealsStaleVoucherLink_BackToPending()
    {
        SeedBookingAccounts();
        var doc = await SeedAsync();
        var result = await _service.GenerateVoucherAsync(_accountSet.Id, doc.Id, "制单人", new GenerateUninvoicedVoucherRequest());

        var voucher = await _db.Context.Vouchers.FirstAsync(v => v.Id == result.VoucherId);
        voucher.SoftDelete(DateTimeOffset.UtcNow);
        await _db.Context.SaveChangesAsync();
        _db.DetachAll();

        var listed = await _service.GetRangeAsync(_accountSet.Id);
        Assert.Null(Assert.Single(listed).VoucherText);

        _db.DetachAll();
        var reloaded = await _docs.GetByIdAsync(_accountSet.Id, doc.Id);
        Assert.Null(reloaded!.VoucherId);
        Assert.Equal(UninvoicedStatus.Pending, reloaded.Status);
    }

    [Fact]
    public async Task GetSummary_GroupsByTaxPeriodSplittingIncomeAndExpense()
    {
        await SeedAsync(NewRequest(bizDate: new DateOnly(2026, 1, 5), counterparty: "顾客甲"));
        _db.DetachAll();
        await SeedAsync(NewRequest(bizDate: new DateOnly(2026, 2, 5), counterparty: "顾客乙"));
        _db.DetachAll();
        await SeedAsync(NewRequest(direction: (int)UninvoicedDirection.Expense,
            treatment: (int)UninvoicedTaxTreatment.NoDeduct, counterparty: "货代", taxAmount: 0m));
        _db.DetachAll();

        var summary = await _service.GetSummaryAsync(_accountSet.Id);

        Assert.Equal(3, summary.Count);
        Assert.Equal(2, summary.Periods.Count);
        Assert.Equal(202602, summary.Periods[0].TaxPeriod);
        Assert.Equal(113m, summary.Periods[0].IncomeWithTax);
        Assert.Equal(13m, summary.Periods[0].IncomeTax);
        Assert.Equal(100m, summary.Periods[0].ExpenseWithTax);
        Assert.Equal(113m, summary.Periods[1].IncomeWithTax);
    }

    [Fact]
    public async Task Update_ChangesHeadAndReplacesLines()
    {
        var doc = await SeedAsync();
        _db.DetachAll();

        var updated = await _service.UpdateAsync(_accountSet.Id, doc.Id, NewRequest(
            counterparty: "顾客丙", evidenceType: "收款截图", amount: 300m, taxAmount: 39m));

        Assert.Equal("顾客丙", updated!.Counterparty);
        Assert.Equal("收款截图", updated.EvidenceType);
        Assert.Equal(339m, updated.TotalWithTax);
        Assert.Single(updated.Lines);
    }

    private Guid FindAccountId(string code)
        => _db.Context.Accounts.AsNoTracking().First(a => a.AccountSetId == _accountSet.Id && a.Code == code).Id;

    [Fact]
    public async Task GenerateVoucher_ClosedPeriod_Rejected()
    {
        // 无票收入常在次月补记，若所属期间已结账，凭证不能再生成进去，否则账账不一致。
        SeedBookingAccounts();
        var doc = await SeedAsync(NewRequest(bizDate: new DateOnly(2026, 1, 10)));

        await CloseThroughAsync(1);

        var ex = await Assert.ThrowsAsync<UninvoicedException>(
            () => _service.GenerateVoucherAsync(_accountSet.Id, doc.Id, "制单人", new GenerateUninvoicedVoucherRequest()));

        Assert.Contains("已结账", ex.Message);
    }

    [Fact]
    public async Task GenerateVoucher_WordOutsideAccountSetList_Rejected()
    {
        SeedBookingAccounts();
        var doc = await SeedAsync();

        var ex = await Assert.ThrowsAsync<UninvoicedException>(() => _service.GenerateVoucherAsync(
            _accountSet.Id, doc.Id, "制单人", new GenerateUninvoicedVoucherRequest { Word = "现" }));

        Assert.Contains("凭证字", ex.Message);
    }

    // —— 第一轮修复回归：重复入账 / 状态流转 / 原子性 / 数据生命周期 ——

    [Fact]
    public async Task ChangeStatus_PostedDoc_CannotBeReverted_NoSecondVoucher()
    {
        // P0-1 复现路径：出票后把单据改回未入账再出一次 → 收入与应收翻倍。修后必须挡在状态改写处。
        SeedBookingAccounts();
        var doc = await SeedAsync();
        await _service.GenerateVoucherAsync(_accountSet.Id, doc.Id, "制单人", new GenerateUninvoicedVoucherRequest());
        _db.DetachAll();

        var ex = await Assert.ThrowsAsync<UninvoicedException>(() => _service.ChangeStatusAsync(
            _accountSet.Id, doc.Id, new ChangeUninvoicedStatusRequest { Status = (int)UninvoicedStatus.Pending }));
        Assert.Contains("已入账", ex.Message);

        _db.DetachAll();
        // 状态改不动，也就无法再出一张：账上仍只有那一张已过账凭证。
        using var check = _db.NewContext();
        Assert.Single(check.Vouchers.Where(v => v.AccountSetId == _accountSet.Id));
    }

    [Fact]
    public async Task MarkPostedIfPendingAsync_OnlyFlipsFromPendingOnce()
    {
        // 并发防重的底层保证：条件更新只在仍为未入账时命中，重复调用受影响 0 行。
        var doc = await SeedAsync();
        _db.DetachAll();
        var voucherId = Guid.NewGuid();

        Assert.Equal(1, await _docs.MarkPostedIfPendingAsync(_accountSet.Id, doc.Id, voucherId));
        Assert.Equal(0, await _docs.MarkPostedIfPendingAsync(_accountSet.Id, doc.Id, voucherId));

        _db.DetachAll();
        var reloaded = await _docs.GetByIdAsync(_accountSet.Id, doc.Id);
        Assert.Equal(UninvoicedStatus.Posted, reloaded!.Status);
        Assert.Equal(voucherId, reloaded.VoucherId);
    }

    [Fact]
    public async Task GenerateVoucher_DocFlippedByRace_RollsBackNoOrphanVoucher()
    {
        // P0-3：服务读到的是旧的「未入账」跟踪实例，库里却被另一请求改成已入账。
        // 条件更新命中 0 行 → 抛错回滚，先前写入的凭证不能残留为孤立凭证。
        SeedBookingAccounts();
        var doc = await SeedAsync();

        using (var other = _db.NewContext())
        {
            var raced = other.UninvoicedDocs.Single(d => d.Id == doc.Id);
            raced.ChangeStatus(UninvoicedStatus.Posted);
            other.SaveChanges();
        }

        await Assert.ThrowsAsync<UninvoicedException>(
            () => _service.GenerateVoucherAsync(_accountSet.Id, doc.Id, "制单人", new GenerateUninvoicedVoucherRequest()));

        using var check = _db.NewContext();
        Assert.Empty(check.Vouchers.Where(v => v.AccountSetId == _accountSet.Id));
    }

    [Fact]
    public async Task ReinitWipe_ClearsUninvoicedDocsAndLines()
    {
        // P1-3：重新初始化账套必须清掉无票单据（明细行随主表级联）。
        var doc = await SeedAsync();
        _db.DetachAll();

        var wiped = await new ReinitRepository(_db.Context).WipeBusinessDataAsync(_accountSet.Id);
        Assert.True(wiped.ContainsKey("无票单据"));

        _db.DetachAll();
        Assert.Empty(await _db.Context.UninvoicedDocs.Where(d => d.AccountSetId == _accountSet.Id).ToListAsync());
        Assert.Empty(await _db.Context.UninvoicedDocLines.Where(l => l.DocId == doc.Id).ToListAsync());
    }

    [Fact]
    public async Task DeleteAccountSet_WithUninvoicedDocs_SucceedsAndClears()
    {
        // P1-3：无票单据对账套是 Restrict 外键，删账套前没清它会在删账套行时撞约束、整事务回滚。
        var doc = await SeedAsync();
        _db.DetachAll();

        await new ReinitRepository(_db.Context).DeleteAccountSetAsync(_accountSet.Id);

        _db.DetachAll();
        Assert.Empty(await _db.Context.UninvoicedDocs.Where(d => d.AccountSetId == _accountSet.Id).ToListAsync());
        Assert.Null(await _db.Context.AccountSets.FirstOrDefaultAsync(s => s.Id == _accountSet.Id));
    }
}
