using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Assist.Domain;
using YunCai.Modules.Funds.Infrastructure;
using YunCai.Modules.Invoices.Application;
using YunCai.Modules.Invoices.Domain;
using YunCai.Modules.Invoices.Infrastructure;
using YunCai.Modules.Vouchers.Domain;
using YunCai.Modules.Vouchers.Infrastructure;
using YunCai.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace YunCai.Tests.Invoices;

/// <summary>
/// 发票服务测试：进销项发票的 CRUD 与明细行金额 / 税额校验、发票号按方向判重、
/// 入账状态流转与进项认证、由发票生成凭证的分录方向（销项借对方 / 贷收入+销项税额，
/// 进项借商品+进项税额 / 贷对方）与默认科目按编码解析、凭证日期优先级（请求传入 > 发票开票日）、
/// 批量出票的幂等跳过与单条业务失败明细、
/// 以及凭证被删除后列表查询的自愈（清残留引用并回退未入账）。
/// </summary>
public sealed class InvoiceServiceTests : IDisposable
{
    private readonly SqliteTestContext _db = new();
    private readonly AccountSet _accountSet;
    private readonly InvoiceRepository _invoices;
    private readonly VoucherRepository _vouchers;
    private readonly InvoiceService _service;

    public InvoiceServiceTests()
    {
        _accountSet = _db.AddAccountSet("测试账套");
        _invoices = new InvoiceRepository(_db.Context);
        _vouchers = new VoucherRepository(_db.Context);
        _service = new InvoiceService(
            new AccountSetRepository(_db.Context),
            _invoices,
            new JournalRepository(_db.Context),
            new AccountRepository(_db.Context),
            _vouchers,
            new InvoiceAttachmentRepository(_db.Context));
    }

    public void Dispose() => _db.Dispose();

    // —— 种子助手 ——

    private async Task<Invoice> SeedInvoice(
        InvoiceDirection direction = InvoiceDirection.Sales,
        string invoiceNo = "25317000",
        string partner = "客户甲",
        InvoiceStatus status = InvoiceStatus.Pending,
        Guid? voucherId = null,
        decimal amount = 100m,
        decimal taxRate = 13m,
        decimal taxAmount = 13m)
    {
        var invoice = Invoice.Create(
            _accountSet.Id, direction, "增值税专用发票",
            new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 1),
            invoiceNo, partner, null, "手工新增", null);
        invoice.ReplaceLines([("商品", amount, taxRate, taxAmount)]);
        if (voucherId is { } id)
        {
            invoice.AttachVoucher(id);
        }

        if (status != InvoiceStatus.Pending)
        {
            invoice.ChangeStatus(status);
        }

        await _invoices.AddAsync(invoice);
        await _invoices.SaveChangesAsync();
        return invoice;
    }

    /// <summary>直接种一张凭证（不经过凭证服务，供回填关联 / 自愈测试使用）。</summary>
    private Voucher SeedVoucher(int number)
    {
        var voucher = Voucher.Create(_accountSet.Id, "记", number, new DateOnly(2026, 2, 1), "测试制单人");
        _db.Context.Vouchers.Add(voucher);
        _db.Context.SaveChanges();
        return voucher;
    }

    private static SaveInvoiceRequest NewRequest(
        string invoiceNo = "8801",
        string partner = "客户甲",
        IReadOnlyList<SaveInvoiceLineRequest>? lines = null) => new()
    {
        InvoiceType = "增值税专用发票",
        InputDate = new DateOnly(2026, 3, 1),
        IssueDate = new DateOnly(2026, 3, 1),
        InvoiceNo = invoiceNo,
        PartnerName = partner,
        Lines = lines ??
        [
            new SaveInvoiceLineRequest { GoodsName = "键盘", Amount = 100m, TaxRate = 13m, TaxAmount = 13m },
            new SaveInvoiceLineRequest { GoodsName = "鼠标", Amount = 200m, TaxRate = 13m, TaxAmount = 26m },
        ],
    };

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

    private static GenerateInvoiceVoucherRequest NewVoucherRequest(
        Guid? counterAccountId = null,
        Guid? subjectAccountId = null,
        Guid? taxAccountId = null,
        DateOnly? date = null) => new()
    {
        CounterAccountId = counterAccountId,
        SubjectAccountId = subjectAccountId,
        TaxAccountId = taxAccountId,
        Date = date,
    };

    private async Task<Voucher> LoadVoucherAsync(Guid voucherId)
        => await _db.Context.Vouchers.Include(v => v.Entries).SingleAsync(v => v.Id == voucherId);

    // —— 新建发票 ——

    [Fact]
    public async Task Create_SalesInvoice_PersistsLinesAndTotals()
    {
        var dto = await _service.CreateAsync(_accountSet.Id, InvoiceDirection.Sales, NewRequest());

        Assert.Equal(300m, dto.TotalAmount);
        Assert.Equal(39m, dto.TotalTax);
        Assert.Equal(339m, dto.TotalWithTax);
        Assert.Equal(2, dto.Lines.Count);
        Assert.Equal("手工新增", dto.Source);
        Assert.Equal("未入账", dto.StatusText);
    }

    [Fact]
    public async Task Create_DuplicateInvoiceNoSameDirection_ThrowsInvoiceException()
    {
        await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8801");

        var ex = await Assert.ThrowsAsync<InvoiceException>(
            () => _service.CreateAsync(_accountSet.Id, InvoiceDirection.Sales, NewRequest(invoiceNo: "8801")));

        Assert.Contains("8801", ex.Message);
        Assert.Contains("已存在", ex.Message);
    }

    [Fact]
    public async Task Create_SameInvoiceNoDifferentDirection_Succeeds()
    {
        // 发票号唯一范围是「账套 + 方向」，销项用过的号进项可以再用。
        await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8801");

        var dto = await _service.CreateAsync(_accountSet.Id, InvoiceDirection.Purchase, NewRequest(invoiceNo: "8801"));

        Assert.Equal("8801", dto.InvoiceNo);
        var reloaded = await _invoices.GetByIdAsync(_accountSet.Id, dto.Id);
        Assert.NotNull(reloaded);
    }

    [Fact]
    public async Task Create_WithoutLines_ThrowsInvoiceException()
    {
        var ex = await Assert.ThrowsAsync<InvoiceException>(
            () => _service.CreateAsync(_accountSet.Id, InvoiceDirection.Sales, NewRequest(lines: [])));

        Assert.Contains("至少要有一行商品明细", ex.Message);
    }

    [Fact]
    public async Task Create_NonPositiveAmount_ThrowsInvoiceException()
    {
        var ex = await Assert.ThrowsAsync<InvoiceException>(
            () => _service.CreateAsync(_accountSet.Id, InvoiceDirection.Sales, NewRequest(lines:
            [
                new SaveInvoiceLineRequest { GoodsName = "商品", Amount = 0m, TaxRate = 13m, TaxAmount = 0m },
            ])));

        Assert.Contains("金额必须大于零", ex.Message);
    }

    [Fact]
    public async Task Create_TaxRateOutOfRange_ThrowsInvoiceException()
    {
        var ex = await Assert.ThrowsAsync<InvoiceException>(
            () => _service.CreateAsync(_accountSet.Id, InvoiceDirection.Sales, NewRequest(lines:
            [
                new SaveInvoiceLineRequest { GoodsName = "商品", Amount = 100m, TaxRate = 101m, TaxAmount = 13m },
            ])));

        Assert.Contains("税率必须在 0-100 之间", ex.Message);
    }

    [Fact]
    public async Task Create_NegativeTaxAmount_ThrowsInvoiceException()
    {
        var ex = await Assert.ThrowsAsync<InvoiceException>(
            () => _service.CreateAsync(_accountSet.Id, InvoiceDirection.Sales, NewRequest(lines:
            [
                new SaveInvoiceLineRequest { GoodsName = "商品", Amount = 100m, TaxRate = 13m, TaxAmount = -1m },
            ])));

        Assert.Contains("税额不能为负数", ex.Message);
    }

    [Fact]
    public async Task Create_UnknownAccountSet_ThrowsInvoiceException()
    {
        var ex = await Assert.ThrowsAsync<InvoiceException>(
            () => _service.CreateAsync(Guid.NewGuid(), InvoiceDirection.Sales, NewRequest()));

        Assert.Contains("账套不存在", ex.Message);
    }

    // —— 销项未开具发票（未开票收入）——

    private static SaveInvoiceRequest NewUninvoicedRequest(
        string partner = "顾客",
        DateOnly? issueDate = null) => new()
    {
        InvoiceType = Invoice.UninvoicedType,
        InputDate = new DateOnly(2026, 3, 1),
        IssueDate = issueDate ?? new DateOnly(2026, 3, 1),
        InvoiceNo = "",
        PartnerName = partner,
        Lines =
        [
            new SaveInvoiceLineRequest { GoodsName = "虚拟产品服务", Amount = 1000m, TaxRate = 13m, TaxAmount = 130m },
        ],
    };

    [Fact]
    public async Task Create_Uninvoiced_BlankInvoiceNo_GeneratesPlaceholder()
    {
        // 未开具发票不要求真实票号，系统按「WK + 开票年月 + 当月序号」生成占位号。
        var dto = await _service.CreateAsync(_accountSet.Id, InvoiceDirection.Sales, NewUninvoicedRequest());

        Assert.Equal(Invoice.UninvoicedType, dto.InvoiceType);
        Assert.Equal("WK202603-1", dto.InvoiceNo);
        Assert.Equal(1000m, dto.TotalAmount);
        Assert.Equal("未入账", dto.StatusText);
    }

    [Fact]
    public async Task Create_Uninvoiced_MultipleRows_GetDistinctSequence()
    {
        // 同月多张未开票收入：占位号逐张递增，互不冲突（无需手填即可区分）。
        var first = await _service.CreateAsync(_accountSet.Id, InvoiceDirection.Sales, NewUninvoicedRequest("顾客甲"));
        var second = await _service.CreateAsync(_accountSet.Id, InvoiceDirection.Sales, NewUninvoicedRequest("顾客乙"));

        Assert.Equal("WK202603-1", first.InvoiceNo);
        Assert.Equal("WK202603-2", second.InvoiceNo);
    }

    [Fact]
    public async Task Create_Uninvoiced_PeriodFromIssueDate()
    {
        // 占位号年月锚定开票日期所属期，跨月各自成段。
        var dto = await _service.CreateAsync(
            _accountSet.Id, InvoiceDirection.Sales, NewUninvoicedRequest(issueDate: new DateOnly(2026, 8, 5)));

        Assert.Equal("WK202608-1", dto.InvoiceNo);
    }

    [Fact]
    public async Task Update_Uninvoiced_KeepsPlaceholderAndSkipsDupCheck()
    {
        // 编辑未开具发票：占位号只读沿用，改客户名不重新编号、不误判重号。
        var created = await _service.CreateAsync(_accountSet.Id, InvoiceDirection.Sales, NewUninvoicedRequest("顾客甲"));

        var dto = await _service.UpdateAsync(_accountSet.Id, created.Id, new SaveInvoiceRequest
        {
            InvoiceType = Invoice.UninvoicedType,
            InputDate = new DateOnly(2026, 3, 1),
            IssueDate = new DateOnly(2026, 3, 1),
            InvoiceNo = "",
            PartnerName = "顾客乙",
            Lines = [new SaveInvoiceLineRequest { GoodsName = "虚拟产品服务", Amount = 1000m, TaxRate = 13m, TaxAmount = 130m }],
        });

        Assert.NotNull(dto);
        Assert.Equal("WK202603-1", dto!.InvoiceNo);
        Assert.Equal("顾客乙", dto.PartnerName);
    }

    [Fact]
    public async Task GenerateVoucher_UninvoicedSales_BooksRevenueLikeNormalInvoice()
    {
        // 未开票收入照常确认销售额：借 应收账款 价税合计 / 贷 收入、贷 销项税额。
        var counter = _db.AddAccount(_accountSet, "1122", "应收账款");
        var income = _db.AddAccount(_accountSet, "5001", "主营业务收入");
        var tax = _db.AddAccount(_accountSet, "222100105", "销项税额");
        var invoice = await _service.CreateAsync(_accountSet.Id, InvoiceDirection.Sales, NewUninvoicedRequest());

        var result = await _service.GenerateVoucherAsync(
            _accountSet.Id, invoice.Id, "制单人", NewVoucherRequest(counter.Id, income.Id, tax.Id));

        var voucher = await LoadVoucherAsync(result.VoucherId);
        Assert.Contains(voucher.Entries, e => e.AccountId == counter.Id && e.Debit == 1130m && e.Credit == 0m);
        Assert.Contains(voucher.Entries, e => e.AccountId == income.Id && e.Credit == 1000m);
        Assert.Contains(voucher.Entries, e => e.AccountId == tax.Id && e.Credit == 130m);

        var reloaded = await _invoices.GetByIdAsync(_accountSet.Id, invoice.Id);
        Assert.Equal(InvoiceStatus.Posted, reloaded!.Status);
    }

    // —— 进项未取得发票（无票费用）——

    private static SaveInvoiceRequest NewUninvoicedPurchaseRequest(
        string partner = "无票供应商",
        DateOnly? issueDate = null) => new()
    {
        InvoiceType = Invoice.UninvoicedTypePurchase,
        InputDate = new DateOnly(2026, 3, 1),
        IssueDate = issueDate ?? new DateOnly(2026, 3, 1),
        InvoiceNo = "",
        PartnerName = partner,
        Lines = [new SaveInvoiceLineRequest { GoodsName = "无票费用", Amount = 800m, TaxRate = 0m, TaxAmount = 0m }],
    };

    [Fact]
    public async Task Create_UninvoicedPurchase_BlankInvoiceNo_GeneratesPlaceholder()
    {
        // 进项无票费用同样免真实票号，按方向生成占位号（与销项各自独立判重）。
        var dto = await _service.CreateAsync(_accountSet.Id, InvoiceDirection.Purchase, NewUninvoicedPurchaseRequest());

        Assert.Equal(Invoice.UninvoicedTypePurchase, dto.InvoiceType);
        Assert.Equal("WK202603-1", dto.InvoiceNo);
        Assert.Equal(0m, dto.TotalTax);
    }

    [Fact]
    public async Task GenerateVoucher_UninvoicedPurchase_BooksCostWithoutInputTax()
    {
        // 无扣税凭证不得抵扣进项：税额为 0，只产生「借 成本 / 贷 应付」两行，不出进项税额行。
        var counter = _db.AddAccount(_accountSet, "2202", "应付账款");
        var goods = _db.AddAccount(_accountSet, "1405", "库存商品");
        _db.AddAccount(_accountSet, "222100101", "进项税额");
        var invoice = await _service.CreateAsync(_accountSet.Id, InvoiceDirection.Purchase, NewUninvoicedPurchaseRequest());

        var result = await _service.GenerateVoucherAsync(
            _accountSet.Id, invoice.Id, "制单人", NewVoucherRequest(counter.Id, goods.Id, null));

        var voucher = await LoadVoucherAsync(result.VoucherId);
        Assert.Equal(2, voucher.Entries.Count);
        Assert.Contains(voucher.Entries, e => e.AccountId == goods.Id && e.Debit == 800m);
        Assert.Contains(voucher.Entries, e => e.AccountId == counter.Id && e.Credit == 800m);
    }

    // —— 录入增强字段（税号 / 辅助核算 / 模板 / 税务归类）——

    [Fact]
    public async Task Create_WithEntryEnhancements_RoundTripsAllFields()
    {
        var projectId = Guid.NewGuid();
        var departmentId = Guid.NewGuid();
        var employeeId = Guid.NewGuid();
        var templateId = Guid.NewGuid();
        var dto = await _service.CreateAsync(_accountSet.Id, InvoiceDirection.Sales, new SaveInvoiceRequest
        {
            InvoiceType = "增值税专用发票",
            InputDate = new DateOnly(2026, 3, 1),
            IssueDate = new DateOnly(2026, 3, 1),
            InvoiceNo = "ENH-01",
            PartnerName = "客户甲",
            PartnerTaxNo = "91330100MA2ABC0X",
            ProjectId = projectId,
            DepartmentId = departmentId,
            EmployeeId = employeeId,
            VoucherTemplateId = templateId,
            Lines =
            [
                new SaveInvoiceLineRequest
                {
                    GoodsName = "货物", Amount = 1000m, TaxRate = 13m, TaxAmount = 130m,
                    TaxItem = "货物", TaxMethod = 0, StampTaxItem = "买卖合同", StampTaxSubitem = "动产",
                },
            ],
        });

        Assert.Equal("91330100MA2ABC0X", dto.PartnerTaxNo);
        Assert.Equal(projectId, dto.ProjectId);
        Assert.Equal(departmentId, dto.DepartmentId);
        Assert.Equal(employeeId, dto.EmployeeId);
        Assert.Equal(templateId, dto.VoucherTemplateId);
        var line = Assert.Single(dto.Lines);
        Assert.Equal("货物", line.TaxItem);
        Assert.Equal(0, line.TaxMethod);
        Assert.Equal("买卖合同", line.StampTaxItem);
        Assert.Equal("动产", line.StampTaxSubitem);

        // 重新加载确认落库（非仅内存 DTO）。
        var list = await _service.GetRangeAsync(_accountSet.Id, InvoiceDirection.Sales);
        var reloaded = Assert.Single(list, i => i.InvoiceNo == "ENH-01");
        Assert.Equal(projectId, reloaded.ProjectId);
        Assert.Equal("买卖合同", reloaded.Lines.Single().StampTaxItem);
    }

    [Fact]
    public async Task Create_InvalidTaxMethod_ThrowsInvoiceException()
    {
        // 计税方法只允许 0 一般 / 1 简易，越界拒绝。
        var ex = await Assert.ThrowsAsync<InvoiceException>(
            () => _service.CreateAsync(_accountSet.Id, InvoiceDirection.Sales, new SaveInvoiceRequest
            {
                InvoiceType = "增值税专用发票",
                InputDate = new DateOnly(2026, 3, 1),
                IssueDate = new DateOnly(2026, 3, 1),
                InvoiceNo = "ENH-BAD",
                PartnerName = "客户甲",
                Lines = [new SaveInvoiceLineRequest { GoodsName = "货物", Amount = 100m, TaxRate = 13m, TaxAmount = 13m, TaxMethod = 5 }],
            }));

        Assert.Contains("计税方法", ex.Message);
    }

    [Fact]
    public async Task GenerateVoucher_CarriesHeaderAssistsOntoSubjectLineOnly()
    {
        // 表头 项目/部门/职员 应挂到收入（本科目）行，往来行与税额行不带辅助核算。
        var counter = _db.AddAccount(_accountSet, "1122", "应收账款");
        var income = _db.AddAccount(_accountSet, "5001", "主营业务收入");
        var tax = _db.AddAccount(_accountSet, "222100105", "销项税额");
        var project = AssistItem.Create(_accountSet.Id, AssistType.Project, "P01", "电商项目");
        var dept = AssistItem.Create(_accountSet.Id, AssistType.Department, "D01", "运营部");
        var emp = AssistItem.Create(_accountSet.Id, AssistType.Employee, "E01", "张三");
        _db.Context.AssistItems.AddRange(project, dept, emp);
        await _db.Context.SaveChangesAsync();
        _db.DetachAll();

        var invoice = await _service.CreateAsync(_accountSet.Id, InvoiceDirection.Sales, new SaveInvoiceRequest
        {
            InvoiceType = "增值税专用发票",
            InputDate = new DateOnly(2026, 3, 1),
            IssueDate = new DateOnly(2026, 3, 1),
            InvoiceNo = "AST-01",
            PartnerName = "客户甲",
            ProjectId = project.Id,
            DepartmentId = dept.Id,
            EmployeeId = emp.Id,
            Lines = [new SaveInvoiceLineRequest { GoodsName = "货物", Amount = 1000m, TaxRate = 13m, TaxAmount = 130m }],
        });

        var result = await _service.GenerateVoucherAsync(
            _accountSet.Id, invoice.Id, "制单人", NewVoucherRequest(counter.Id, income.Id, tax.Id));

        var voucher = await LoadVoucherAsync(result.VoucherId);
        var subject = voucher.Entries.Single(e => e.AccountId == income.Id);
        Assert.Equal(3, subject.Assists.Count);
        Assert.Contains(subject.Assists, a => a.Type == AssistType.Project && a.AssistItemId == project.Id);
        Assert.Contains(subject.Assists, a => a.Type == AssistType.Department && a.AssistItemId == dept.Id);
        Assert.Contains(subject.Assists, a => a.Type == AssistType.Employee && a.AssistItemId == emp.Id);

        // 往来行不带辅助核算。
        var counterEntry = voucher.Entries.Single(e => e.AccountId == counter.Id);
        Assert.Empty(counterEntry.Assists);
    }

    // —— 补票冲销 ——

    private static SaveInvoiceRequest NewRealRequest(
        string invoiceNo = "REAL-01",
        string partner = "顾客",
        DateOnly? issueDate = null,
        decimal amount = 1000m,
        decimal tax = 130m) => new()
    {
        InvoiceType = "增值税专用发票",
        InputDate = issueDate ?? new DateOnly(2026, 3, 5),
        IssueDate = issueDate ?? new DateOnly(2026, 3, 5),
        InvoiceNo = invoiceNo,
        PartnerName = partner,
        Lines = [new SaveInvoiceLineRequest { GoodsName = "商品", Amount = amount, TaxRate = 13m, TaxAmount = tax }],
    };

    [Fact]
    public async Task OffsetSuggestions_MatchesSamePartnerPeriodAmount()
    {
        // 同客户 + 同属期 + 同价税合计：真实发票应建议冲销那条未开票收入。
        await _service.CreateAsync(_accountSet.Id, InvoiceDirection.Sales, NewUninvoicedRequest("顾客"));
        await _service.CreateAsync(_accountSet.Id, InvoiceDirection.Sales, NewRealRequest());

        var suggestions = await _service.GetOffsetSuggestionsAsync(_accountSet.Id);

        var match = Assert.Single(suggestions);
        Assert.Equal("REAL-01", match.RealInvoiceNo);
        var candidate = Assert.Single(match.Candidates);
        Assert.Equal("WK202603-1", candidate.InvoiceNo);
        Assert.Equal(1130m, candidate.TotalWithTax);
    }

    [Fact]
    public async Task OffsetSuggestions_DifferentAmountOrPartner_NoMatch()
    {
        await _service.CreateAsync(_accountSet.Id, InvoiceDirection.Sales, NewUninvoicedRequest("顾客"));
        // 金额不同 → 不匹配。
        await _service.CreateAsync(_accountSet.Id, InvoiceDirection.Sales, NewRealRequest(invoiceNo: "R-AMT", amount: 999m, tax: 130m));
        // 客户不同 → 不匹配。
        await _service.CreateAsync(_accountSet.Id, InvoiceDirection.Sales, NewRealRequest(invoiceNo: "R-PTR", partner: "别家"));

        var suggestions = await _service.GetOffsetSuggestionsAsync(_accountSet.Id);

        Assert.Empty(suggestions);
    }

    [Fact]
    public async Task Offset_MarksUninvoicedAndBlocksSeparateVoucher()
    {
        // 冲销后未开票行置为已补票，且不能再单独生成凭证。
        _db.AddAccount(_accountSet, "1122", "应收账款");
        _db.AddAccount(_accountSet, "5001", "主营业务收入");
        _db.AddAccount(_accountSet, "222100105", "销项税额");
        var wk = await _service.CreateAsync(_accountSet.Id, InvoiceDirection.Sales, NewUninvoicedRequest("顾客"));
        var real = await _service.CreateAsync(_accountSet.Id, InvoiceDirection.Sales, NewRealRequest());

        var result = await _service.OffsetAsync(_accountSet.Id, new OffsetInvoiceRequest
        {
            RealInvoiceId = real.Id,
            UninvoicedIds = [wk.Id],
        });

        Assert.Equal(1, result.Affected);
        var reloaded = await _invoices.GetByIdAsync(_accountSet.Id, wk.Id);
        Assert.Equal(InvoiceStatus.Offset, reloaded!.Status);
        Assert.Equal(real.Id, reloaded.OffsetByInvoiceId);

        // 已补票的未开票行再单独出凭证应被拒。
        var ex = await Assert.ThrowsAsync<InvoiceException>(
            () => _service.GenerateVoucherAsync(_accountSet.Id, wk.Id, "制单人", NewVoucherRequest()));
        Assert.Contains("补票冲销", ex.Message);
    }

    [Fact]
    public async Task Offset_PostedUninvoiced_ReversesItsVoucher()
    {
        // 未开票收入已生成凭证：冲销时先反过账回收，避免与真实发票重复确认收入。
        var counter = _db.AddAccount(_accountSet, "1122", "应收账款");
        var income = _db.AddAccount(_accountSet, "5001", "主营业务收入");
        var tax = _db.AddAccount(_accountSet, "222100105", "销项税额");
        var wk = await _service.CreateAsync(_accountSet.Id, InvoiceDirection.Sales, NewUninvoicedRequest("顾客"));
        var wkVoucher = await _service.GenerateVoucherAsync(_accountSet.Id, wk.Id, "制单人", NewVoucherRequest(counter.Id, income.Id, tax.Id));
        var real = await _service.CreateAsync(_accountSet.Id, InvoiceDirection.Sales, NewRealRequest());

        var result = await _service.OffsetAsync(_accountSet.Id, new OffsetInvoiceRequest
        {
            RealInvoiceId = real.Id,
            UninvoicedIds = [wk.Id],
        });

        Assert.Equal(1, result.Affected);
        var voucher = await LoadVoucherAsync(wkVoucher.VoucherId);
        Assert.NotNull(voucher.DeletedAt); // 原凭证已进回收站
        var reloaded = await _invoices.GetByIdAsync(_accountSet.Id, wk.Id);
        Assert.Equal(InvoiceStatus.Offset, reloaded!.Status);
        Assert.Null(reloaded.VoucherId);
    }

    [Fact]
    public async Task Offset_Twice_IsIdempotent()
    {
        // 重复冲销同一条未开票收入：第二次计入跳过，不报错、不重复反过账。
        var wk = await _service.CreateAsync(_accountSet.Id, InvoiceDirection.Sales, NewUninvoicedRequest("顾客"));
        var real = await _service.CreateAsync(_accountSet.Id, InvoiceDirection.Sales, NewRealRequest());
        await _service.OffsetAsync(_accountSet.Id, new OffsetInvoiceRequest { RealInvoiceId = real.Id, UninvoicedIds = [wk.Id] });

        var second = await _service.OffsetAsync(_accountSet.Id, new OffsetInvoiceRequest { RealInvoiceId = real.Id, UninvoicedIds = [wk.Id] });

        Assert.Equal(0, second.Affected);
        Assert.Equal(1, second.Skipped);
    }

    [Fact]
    public async Task Offset_RealCannotBeUninvoicedRecord()
    {
        // 承接方必须是真实发票，不能拿另一条未开票收入当承接方。
        var wk = await _service.CreateAsync(_accountSet.Id, InvoiceDirection.Sales, NewUninvoicedRequest("顾客"));
        var wk2 = await _service.CreateAsync(_accountSet.Id, InvoiceDirection.Sales, NewUninvoicedRequest("顾客"));

        var ex = await Assert.ThrowsAsync<InvoiceException>(
            () => _service.OffsetAsync(_accountSet.Id, new OffsetInvoiceRequest { RealInvoiceId = wk2.Id, UninvoicedIds = [wk.Id] }));
        Assert.Contains("未开具发票", ex.Message);
    }

    // —— 修改发票 ——

    [Fact]
    public async Task Update_ExistingInvoice_AppliesHeaderAndLines()
    {
        var invoice = await SeedInvoice();

        var dto = await _service.UpdateAsync(_accountSet.Id, invoice.Id, NewRequest(
            invoiceNo: "8802",
            partner: "客户乙",
            lines:
            [
                new SaveInvoiceLineRequest { GoodsName = "显示器", Amount = 1000m, TaxRate = 13m, TaxAmount = 130m },
            ]));

        Assert.NotNull(dto);
        Assert.Equal("8802", dto!.InvoiceNo);
        Assert.Equal("客户乙", dto.PartnerName);
        Assert.Equal(1000m, dto.TotalAmount);
        Assert.Equal(130m, dto.TotalTax);
        Assert.Single(dto.Lines);
        Assert.Equal("显示器", dto.Lines[0].GoodsName);
    }

    [Fact]
    public async Task Update_DuplicateInvoiceNo_ThrowsInvoiceException()
    {
        var invoice = await SeedInvoice(invoiceNo: "8801");
        await SeedInvoice(invoiceNo: "8802");

        var ex = await Assert.ThrowsAsync<InvoiceException>(
            () => _service.UpdateAsync(_accountSet.Id, invoice.Id, NewRequest(invoiceNo: "8802")));

        Assert.Contains("已存在", ex.Message);
    }

    [Fact]
    public async Task Update_KeepingOwnInvoiceNo_Succeeds()
    {
        // 判重排除自身：不改号仅改其他字段的修改不应被拦截。
        var invoice = await SeedInvoice(invoiceNo: "8801");

        var dto = await _service.UpdateAsync(_accountSet.Id, invoice.Id, NewRequest(invoiceNo: "8801", partner: "客户乙"));

        Assert.NotNull(dto);
        Assert.Equal("客户乙", dto!.PartnerName);
    }

    [Fact]
    public async Task Update_NonExistent_ReturnsNull()
    {
        var dto = await _service.UpdateAsync(_accountSet.Id, Guid.NewGuid(), NewRequest());

        Assert.Null(dto);
    }

    // —— 删除发票 ——

    [Fact]
    public async Task Delete_ExistingInvoice_ReturnsTrueAndRemoves()
    {
        var invoice = await SeedInvoice();

        Assert.True(await _service.DeleteAsync(_accountSet.Id, invoice.Id));
        Assert.Null(await _invoices.GetByIdAsync(_accountSet.Id, invoice.Id));
    }

    [Fact]
    public async Task Delete_NonExistentInvoice_ReturnsFalse()
    {
        Assert.False(await _service.DeleteAsync(_accountSet.Id, Guid.NewGuid()));
    }

    [Fact]
    public async Task DeleteMany_DeduplicatesIdsAndCountsSkipped()
    {
        var invoice = await SeedInvoice();
        var missingId = Guid.NewGuid();

        var result = await _service.DeleteManyAsync(_accountSet.Id, [invoice.Id, invoice.Id, missingId]);

        Assert.Equal(1, result.Affected);
        Assert.Equal(1, result.Skipped);
    }

    // —— 状态流转与认证 ——

    [Fact]
    public async Task ChangeStatus_Purchase_TogglesSuspendAndRestore()
    {
        // 进项未挂凭证：正常 ↔ 暂不入账 可自由切换。
        var invoice = await SeedInvoice(InvoiceDirection.Purchase, invoiceNo: "P-CS");

        var suspended = await _service.ChangeStatusAsync(_accountSet.Id, invoice.Id, new ChangeInvoiceStatusRequest { Status = (int)InvoiceStatus.Suspended });
        Assert.NotNull(suspended);
        Assert.Equal("暂不入账", suspended!.StatusText);

        var restored = await _service.ChangeStatusAsync(_accountSet.Id, invoice.Id, new ChangeInvoiceStatusRequest { Status = (int)InvoiceStatus.Pending });
        Assert.NotNull(restored);
        Assert.Equal("未入账", restored!.StatusText);
    }

    [Fact]
    public async Task ChangeStatus_SalesInvoice_Rejected()
    {
        // 暂不入账仅进项；销项切换应被方向守卫拒绝。
        var invoice = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "S-CS");

        var ex = await Assert.ThrowsAsync<InvoiceException>(
            () => _service.ChangeStatusAsync(_accountSet.Id, invoice.Id, new ChangeInvoiceStatusRequest { Status = (int)InvoiceStatus.Suspended }));

        Assert.Contains("仅进项发票支持暂不入账", ex.Message);
    }

    [Fact]
    public async Task ChangeStatus_WithVoucher_Rejected()
    {
        // 已生成凭证的进项：禁止切换入账状态。
        var invoice = await SeedInvoice(InvoiceDirection.Purchase, invoiceNo: "P-VCH", voucherId: Guid.NewGuid());

        var ex = await Assert.ThrowsAsync<InvoiceException>(
            () => _service.ChangeStatusAsync(_accountSet.Id, invoice.Id, new ChangeInvoiceStatusRequest { Status = (int)InvoiceStatus.Suspended }));

        Assert.Contains("已生成凭证", ex.Message);
    }

    [Fact]
    public async Task ChangeStatus_InvalidTarget_ThrowsInvoiceException()
    {
        // 目标状态非「正常/暂不」——如直接写已入账(2)——被守卫拒绝并给出切换约束提示。
        var invoice = await SeedInvoice(InvoiceDirection.Purchase, invoiceNo: "P-INV");

        var ex = await Assert.ThrowsAsync<InvoiceException>(
            () => _service.ChangeStatusAsync(_accountSet.Id, invoice.Id, new ChangeInvoiceStatusRequest { Status = (int)InvoiceStatus.Posted }));

        Assert.Contains("只能在「正常入账」与「暂不入账」之间切换", ex.Message);
    }

    [Fact]
    public async Task ChangeStatus_NonExistent_ReturnsNull()
    {
        Assert.Null(await _service.ChangeStatusAsync(_accountSet.Id, Guid.NewGuid(), new ChangeInvoiceStatusRequest { Status = 2 }));
    }

    [Fact]
    public async Task ChangeStatusMany_SkipsSalesPostedAndAlreadyTarget()
    {
        // 进项未挂凭证可切；销项、已挂凭证、已是目标态各计入跳过，不整批失败。
        var ok = await SeedInvoice(InvoiceDirection.Purchase, invoiceNo: "B-OK");
        var sales = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "B-S");
        var posted = await SeedInvoice(InvoiceDirection.Purchase, invoiceNo: "B-V", voucherId: Guid.NewGuid());
        var alreadySuspended = await SeedInvoice(InvoiceDirection.Purchase, invoiceNo: "B-AS", status: InvoiceStatus.Suspended);

        var result = await _service.ChangeStatusManyAsync(
            _accountSet.Id, [ok.Id, sales.Id, posted.Id, alreadySuspended.Id], InvoiceStatus.Suspended);

        Assert.Equal(1, result.Affected);   // 仅 ok 生效
        Assert.Equal(3, result.Skipped);    // 销项 + 已挂凭证 + 已是目标态
    }

    [Fact]
    public async Task ChangeStatusMany_InvalidTarget_RejectsWholeBatch()
    {
        var invoice = await SeedInvoice(InvoiceDirection.Purchase, invoiceNo: "B-BAD");

        var ex = await Assert.ThrowsAsync<InvoiceException>(
            () => _service.ChangeStatusManyAsync(_accountSet.Id, [invoice.Id], InvoiceStatus.Posted));

        Assert.Contains("只能在「正常入账」与「暂不入账」之间切换", ex.Message);
    }

    [Fact]
    public async Task GetRange_Purchase_ExcludesSuspendedByDefault_AndSummaryMatches()
    {
        // 进项未显式传状态：正常页签排除暂不入账，合计同口径；显式 status=3 才见暂不。
        await SeedInvoice(InvoiceDirection.Purchase, invoiceNo: "L-1", amount: 100m, taxAmount: 13m);
        await SeedInvoice(InvoiceDirection.Purchase, invoiceNo: "L-2", status: InvoiceStatus.Suspended, amount: 500m, taxAmount: 65m);

        var listed = await _service.GetRangeAsync(_accountSet.Id, InvoiceDirection.Purchase);
        Assert.DoesNotContain(listed, i => i.InvoiceNo == "L-2");
        var summary = await _service.GetSummaryAsync(_accountSet.Id, InvoiceDirection.Purchase);
        Assert.Equal(100m, summary.TotalAmount);
        Assert.Equal(1, summary.Count);

        var suspended = await _service.GetRangeAsync(_accountSet.Id, InvoiceDirection.Purchase, status: InvoiceStatus.Suspended);
        Assert.Contains(suspended, i => i.InvoiceNo == "L-2");
    }

    [Fact]
    public async Task GetRange_Sales_UnaffectedBySuspendedExclusion()
    {
        // 销项不套用进项的默认排除：即便存在暂缓态也照常返回，销项本轮不动。
        await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "S-N");
        await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "S-S", status: InvoiceStatus.Suspended);

        var listed = await _service.GetRangeAsync(_accountSet.Id, InvoiceDirection.Sales);
        Assert.Equal(2, listed.Count); // 销项：pending + suspended 都在，未套用进项排除
        Assert.Contains(listed, i => i.InvoiceNo == "S-S");
    }

    [Fact]
    public async Task Create_Purchase_SuspendedFlag_SetsSuspended()
    {
        // 录入勾选「暂不入账」：新建即置暂缓；销项忽略该字段。
        var dto = await _service.CreateAsync(_accountSet.Id, InvoiceDirection.Purchase, new SaveInvoiceRequest
        {
            InvoiceType = "增值税专用发票",
            InputDate = new DateOnly(2026, 3, 1),
            IssueDate = new DateOnly(2026, 3, 1),
            InvoiceNo = "C-SUS",
            PartnerName = "供应商甲",
            Suspended = true,
            Lines = [new SaveInvoiceLineRequest { GoodsName = "商品", Amount = 100m, TaxRate = 13m, TaxAmount = 13m }],
        });
        Assert.Equal("暂不入账", dto.StatusText);

        var salesDto = await _service.CreateAsync(_accountSet.Id, InvoiceDirection.Sales, new SaveInvoiceRequest
        {
            InvoiceType = "增值税专用发票",
            InputDate = new DateOnly(2026, 3, 1),
            IssueDate = new DateOnly(2026, 3, 1),
            InvoiceNo = "C-SUS-S",
            PartnerName = "客户甲",
            Suspended = true,
            Lines = [new SaveInvoiceLineRequest { GoodsName = "商品", Amount = 100m, TaxRate = 13m, TaxAmount = 13m }],
        });
        Assert.Equal("未入账", salesDto.StatusText);
    }

    [Fact]
    public async Task Update_Purchase_TogglesBySuspendedFlag_AndVoucherIgnored()
    {
        // 编辑：勾选置暂缓、取消勾选恢复；字段为空保持原状态；已挂凭证忽略该字段。
        var invoice = await SeedInvoice(InvoiceDirection.Purchase, invoiceNo: "U-SUS");

        var susp = await _service.UpdateAsync(_accountSet.Id, invoice.Id, PurchRequest("U-SUS", suspended: true));
        Assert.Equal("暂不入账", susp!.StatusText);

        var back = await _service.UpdateAsync(_accountSet.Id, invoice.Id, PurchRequest("U-SUS", suspended: false));
        Assert.Equal("未入账", back!.StatusText);

        var keep = await _service.UpdateAsync(_accountSet.Id, invoice.Id, PurchRequest("U-SUS", partner: "供应商乙"));
        Assert.Equal("未入账", keep!.StatusText); // 未传字段 → 不改状态，但改了客户

        var vch = await SeedInvoice(InvoiceDirection.Purchase, invoiceNo: "U-VCH", voucherId: Guid.NewGuid());
        var ignored = await _service.UpdateAsync(_accountSet.Id, vch.Id, PurchRequest("U-VCH", suspended: true));
        Assert.NotEqual("暂不入账", ignored!.StatusText); // 已挂凭证：切换被忽略
    }

    private static SaveInvoiceRequest PurchRequest(string invoiceNo, string partner = "供应商甲", bool? suspended = null) => new()
    {
        InvoiceType = "增值税专用发票",
        InputDate = new DateOnly(2026, 3, 1),
        IssueDate = new DateOnly(2026, 3, 1),
        InvoiceNo = invoiceNo,
        PartnerName = partner,
        Suspended = suspended,
        Lines = [new SaveInvoiceLineRequest { GoodsName = "商品", Amount = 100m, TaxRate = 13m, TaxAmount = 13m }],
    };

    [Fact]
    public async Task Authenticate_PurchaseInvoice_SetsAuthDateAndTaxPeriod()
    {
        var invoice = await SeedInvoice(InvoiceDirection.Purchase);

        var dto = await _service.AuthenticateAsync(
            _accountSet.Id, invoice.Id, new AuthenticateInvoiceRequest { AuthDate = new DateOnly(2026, 3, 5), TaxPeriod = 202603 });

        Assert.NotNull(dto);
        Assert.Equal(new DateOnly(2026, 3, 5), dto!.AuthDate);
        Assert.Equal(202603, dto.TaxPeriod);
    }

    [Fact]
    public async Task Authenticate_SalesInvoice_ThrowsInvoiceException()
    {
        var invoice = await SeedInvoice(InvoiceDirection.Sales);

        var ex = await Assert.ThrowsAsync<InvoiceException>(
            () => _service.AuthenticateAsync(
                _accountSet.Id, invoice.Id, new AuthenticateInvoiceRequest { AuthDate = new DateOnly(2026, 3, 5) }));

        Assert.Contains("仅进项发票可以认证", ex.Message);
    }

    [Fact]
    public async Task AuthenticateMany_SkipsSalesAndMissing_WithoutFailingBatch()
    {
        var purchase = await SeedInvoice(InvoiceDirection.Purchase, invoiceNo: "8801");
        var sales = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8802");
        var missingId = Guid.NewGuid();

        var result = await _service.AuthenticateManyAsync(
            _accountSet.Id, [purchase.Id, sales.Id, missingId], new DateOnly(2026, 3, 5), 202603);

        Assert.Equal(1, result.Affected);
        Assert.Equal(2, result.Skipped);
        var reloaded = await _invoices.GetByIdAsync(_accountSet.Id, purchase.Id);
        Assert.Equal(new DateOnly(2026, 3, 5), reloaded!.AuthDate);
    }

    // —— 由发票生成凭证 ——

    [Fact]
    public async Task GenerateVoucher_SalesWithExplicitAccounts_BooksCounterDebitAndIncomeTaxCredit()
    {
        // 销项：借 对方科目 价税合计 / 贷 收入科目 金额、贷 销项税额科目 税额。
        var counter = _db.AddAccount(_accountSet, "1122", "应收账款");
        var income = _db.AddAccount(_accountSet, "5001", "主营业务收入");
        var tax = _db.AddAccount(_accountSet, "222100105", "销项税额");
        var invoice = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8801");

        var result = await _service.GenerateVoucherAsync(
            _accountSet.Id, invoice.Id, "制单人", NewVoucherRequest(counter.Id, income.Id, tax.Id));

        Assert.Equal("记-1", result.VoucherNo);
        var voucher = await LoadVoucherAsync(result.VoucherId);
        Assert.Equal(3, voucher.Entries.Count);
        Assert.Contains(voucher.Entries, e => e.AccountId == counter.Id && e.Debit == 113m && e.Credit == 0m);
        Assert.Contains(voucher.Entries, e => e.AccountId == income.Id && e.Debit == 0m && e.Credit == 100m);
        Assert.Contains(voucher.Entries, e => e.AccountId == tax.Id && e.Debit == 0m && e.Credit == 13m);

        var reloaded = await _invoices.GetByIdAsync(_accountSet.Id, invoice.Id);
        Assert.Equal(InvoiceStatus.Posted, reloaded!.Status);
        Assert.Equal(voucher.Id, reloaded.VoucherId);
    }

    [Fact]
    public async Task GenerateVoucher_PurchaseWithDefaultAccounts_BooksGoodsAndTaxDebit()
    {
        // 进项：借 商品科目 金额、借 进项税额科目 税额 / 贷 对方科目 价税合计；
        // 三个科目都省略时按编码取默认（2202 / 1405 / 222100101）。
        var counter = _db.AddAccount(_accountSet, "2202", "应付账款");
        var goods = _db.AddAccount(_accountSet, "1405", "库存商品");
        var tax = _db.AddAccount(_accountSet, "222100101", "进项税额");
        var invoice = await SeedInvoice(InvoiceDirection.Purchase, invoiceNo: "8801");

        var result = await _service.GenerateVoucherAsync(_accountSet.Id, invoice.Id, "制单人", NewVoucherRequest());

        var voucher = await LoadVoucherAsync(result.VoucherId);
        Assert.Contains(voucher.Entries, e => e.AccountId == goods.Id && e.Debit == 100m);
        Assert.Contains(voucher.Entries, e => e.AccountId == tax.Id && e.Debit == 13m);
        Assert.Contains(voucher.Entries, e => e.AccountId == counter.Id && e.Credit == 113m);
    }

    [Fact]
    public async Task GenerateVoucher_SalesWithDefaultAccounts_ResolvesByCode()
    {
        var counter = _db.AddAccount(_accountSet, "1122", "应收账款");
        var income = _db.AddAccount(_accountSet, "5001", "主营业务收入");
        var tax = _db.AddAccount(_accountSet, "222100105", "销项税额");
        var invoice = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8801");

        var result = await _service.GenerateVoucherAsync(_accountSet.Id, invoice.Id, "制单人", NewVoucherRequest());

        var voucher = await LoadVoucherAsync(result.VoucherId);
        Assert.Contains(voucher.Entries, e => e.AccountId == counter.Id && e.Debit == 113m);
        Assert.Contains(voucher.Entries, e => e.AccountId == income.Id && e.Credit == 100m);
        Assert.Contains(voucher.Entries, e => e.AccountId == tax.Id && e.Credit == 13m);
    }

    [Fact]
    public async Task GenerateVoucher_TemplateCostAllocation_SplitsByRatioAcrossLines()
    {
        // 采购模板把发票金额按 70% / 30% 分摊到两个成本科目，往来（价税合计）全额挂应付账款。
        // 修复前生成只取「首个同来源科目」且完全忽略比例，会把整笔 10000 记到主营业务成本；
        // 修复后按模板行 + 取值来源 + 比例逐行分摊，且凭证借贷平衡。
        var counter = _db.AddAccount(_accountSet, "2202", "应付账款");
        var cogs = _db.AddAccount(_accountSet, "5401", "主营业务成本");
        var admin = _db.AddAccount(_accountSet, "6602", "管理费用");

        var template = VoucherTemplate.Create(_accountSet.Id, "采购分摊", VoucherTemplateType.Purchase);
        template.SetDirection(TemplateDirection.Purchase);
        template.SetGoodsKeywords("商品");
        template.ReplaceLines(
        [
            ("采购入库", counter.Id, false, TemplateValueSource.InvoiceTotal, 100m),
            ("主营业务成本", cogs.Id, true, TemplateValueSource.InvoiceAmount, 70m),
            ("管理费用", admin.Id, true, TemplateValueSource.InvoiceAmount, 30m),
        ]);
        _db.Context.VoucherTemplates.Add(template);
        await _db.Context.SaveChangesAsync();

        var service = new InvoiceService(
            new AccountSetRepository(_db.Context),
            _invoices,
            new JournalRepository(_db.Context),
            new AccountRepository(_db.Context),
            _vouchers,
            new InvoiceAttachmentRepository(_db.Context),
            new VoucherTemplateRepository(_db.Context));
        var invoice = await SeedInvoice(InvoiceDirection.Purchase, invoiceNo: "8801", amount: 10000m, taxRate: 0m, taxAmount: 0m);

        var result = await service.GenerateVoucherAsync(_accountSet.Id, invoice.Id, "制单人", NewVoucherRequest());

        var voucher = await LoadVoucherAsync(result.VoucherId);
        Assert.True(voucher.IsBalanced);
        Assert.Equal(3, voucher.Entries.Count);
        Assert.Contains(voucher.Entries, e => e.AccountId == cogs.Id && e.Debit == 7000m && e.Credit == 0m);
        Assert.Contains(voucher.Entries, e => e.AccountId == admin.Id && e.Debit == 3000m && e.Credit == 0m);
        Assert.Contains(voucher.Entries, e => e.AccountId == counter.Id && e.Credit == 10000m && e.Debit == 0m);
    }

    [Fact]
    public async Task GenerateVoucher_TemplateHit_SingleLinePerSource_UnchangedFromLegacy()
    {
        // 每个取值来源仅一行、比例 100% 的常见模板：分摊路径与既有三档全额逻辑结果一致，保证不回归。
        var counter = _db.AddAccount(_accountSet, "1122", "应收账款");
        var income = _db.AddAccount(_accountSet, "5001", "主营业务收入");
        var tax = _db.AddAccount(_accountSet, "222100105", "销项税额");
        var template = VoucherTemplate.Create(_accountSet.Id, "销售货物", VoucherTemplateType.Sales);
        template.SetDirection(TemplateDirection.Sales);
        template.SetGoodsKeywords("商品");
        template.ReplaceLines(
        [
            ("销售商品", counter.Id, true, TemplateValueSource.InvoiceTotal, 100m),
            ("销售收入", income.Id, false, TemplateValueSource.InvoiceAmount, 100m),
            ("销项税额", tax.Id, false, TemplateValueSource.InvoiceTax, 100m),
        ]);
        _db.Context.VoucherTemplates.Add(template);
        await _db.Context.SaveChangesAsync();

        var service = new InvoiceService(
            new AccountSetRepository(_db.Context),
            _invoices,
            new JournalRepository(_db.Context),
            new AccountRepository(_db.Context),
            _vouchers,
            new InvoiceAttachmentRepository(_db.Context),
            new VoucherTemplateRepository(_db.Context));
        var invoice = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8801", amount: 100m, taxAmount: 13m);

        var result = await service.GenerateVoucherAsync(_accountSet.Id, invoice.Id, "制单人", NewVoucherRequest());

        var voucher = await LoadVoucherAsync(result.VoucherId);
        Assert.True(voucher.IsBalanced);
        Assert.Equal(3, voucher.Entries.Count);
        Assert.Contains(voucher.Entries, e => e.AccountId == counter.Id && e.Debit == 113m);
        Assert.Contains(voucher.Entries, e => e.AccountId == income.Id && e.Credit == 100m);
        Assert.Contains(voucher.Entries, e => e.AccountId == tax.Id && e.Credit == 13m);
    }

    // —— 手工指定模板优先级、错误模板阻止、预览令牌核验（缺陷 #5 / #6 / #2 / #3）——

    private InvoiceService TemplateService() => new(
        new AccountSetRepository(_db.Context),
        _invoices,
        new JournalRepository(_db.Context),
        new AccountRepository(_db.Context),
        _vouchers,
        new InvoiceAttachmentRepository(_db.Context),
        new VoucherTemplateRepository(_db.Context));

    [Fact]
    public async Task GenerateVoucher_ManuallySelectedTemplate_OverridesAutoMatch()
    {
        // 缺陷 #5：录入页手工选定的模板优先于关键字自动匹配，不再被自动匹配覆盖。
        var autoCounter = _db.AddAccount(_accountSet, "1122", "应收账款");
        var autoIncome = _db.AddAccount(_accountSet, "5001", "主营业务收入");
        var autoTax = _db.AddAccount(_accountSet, "222100105", "销项税额");
        var manualIncome = _db.AddAccount(_accountSet, "5002", "其他业务收入");
        var manualTax = _db.AddAccount(_accountSet, "222100106", "销项税额抵减");

        // 自动匹配模板：命中「商品」关键字，走主营业务收入。
        var autoTpl = VoucherTemplate.Create(_accountSet.Id, "自动命中", VoucherTemplateType.Sales);
        autoTpl.SetDirection(TemplateDirection.Sales);
        autoTpl.SetGoodsKeywords("商品");
        autoTpl.SetPriority(1);
        autoTpl.ReplaceLines(
        [
            ("销售商品", autoCounter.Id, true, TemplateValueSource.InvoiceTotal, 100m),
            ("确认收入", autoIncome.Id, false, TemplateValueSource.InvoiceAmount, 100m),
            ("销项税额", autoTax.Id, false, TemplateValueSource.InvoiceTax, 100m),
        ]);
        // 手工指定模板：无关键字（不会被自动命中），走其他业务收入。
        var manualTpl = VoucherTemplate.Create(_accountSet.Id, "手工指定", VoucherTemplateType.Sales);
        manualTpl.SetDirection(TemplateDirection.Sales);
        manualTpl.ReplaceLines(
        [
            ("销售商品", autoCounter.Id, true, TemplateValueSource.InvoiceTotal, 100m),
            ("其他收入", manualIncome.Id, false, TemplateValueSource.InvoiceAmount, 100m),
            ("销项税额", manualTax.Id, false, TemplateValueSource.InvoiceTax, 100m),
        ]);
        _db.Context.VoucherTemplates.AddRange([autoTpl, manualTpl]);
        await _db.Context.SaveChangesAsync();

        var invoice = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "9001", amount: 100m, taxAmount: 13m);
        invoice.SetBookingContext(null, null, null, null, manualTpl.Id);
        await _db.Context.SaveChangesAsync();

        var result = await TemplateService().GenerateVoucherAsync(_accountSet.Id, invoice.Id, "制单人", NewVoucherRequest());
        var voucher = await LoadVoucherAsync(result.VoucherId);

        Assert.Contains(voucher.Entries, e => e.AccountId == manualIncome.Id && e.Credit == 100m);
        Assert.DoesNotContain(voucher.Entries, e => e.AccountId == autoIncome.Id);
    }

    [Fact]
    public async Task GenerateVoucher_SpecifiedTemplateMissing_ThrowsClearError()
    {
        var income = _db.AddAccount(_accountSet, "5001", "主营业务收入");
        var counter = _db.AddAccount(_accountSet, "1122", "应收账款");
        var tax = _db.AddAccount(_accountSet, "222100105", "销项税额");
        var invoice = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "9002", amount: 100m, taxAmount: 13m);
        invoice.SetBookingContext(null, null, null, null, Guid.NewGuid()); // 指向一个不存在 / 已删除的模板
        await _db.Context.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<InvoiceException>(() =>
            TemplateService().GenerateVoucherAsync(_accountSet.Id, invoice.Id, "制单人", NewVoucherRequest()));
        Assert.Contains("指定", ex.Message);
        Assert.Empty(await _db.Context.Vouchers.Where(v => v.AccountSetId == _accountSet.Id).ToListAsync());
    }

    [Fact]
    public async Task GenerateVoucher_SpecifiedTemplateDisabled_ThrowsClearError()
    {
        _db.AddAccount(_accountSet, "1122", "应收账款");
        _db.AddAccount(_accountSet, "5001", "主营业务收入");
        _db.AddAccount(_accountSet, "222100105", "销项税额");
        var tpl = VoucherTemplate.Create(_accountSet.Id, "停用模板", VoucherTemplateType.Sales);
        tpl.Disable();
        _db.Context.VoucherTemplates.Add(tpl);
        await _db.Context.SaveChangesAsync();

        var invoice = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "9003", amount: 100m, taxAmount: 13m);
        invoice.SetBookingContext(null, null, null, null, tpl.Id);
        await _db.Context.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<InvoiceException>(() =>
            TemplateService().GenerateVoucherAsync(_accountSet.Id, invoice.Id, "制单人", NewVoucherRequest()));
        Assert.Contains("停用", ex.Message);
    }

    [Fact]
    public async Task GenerateVoucher_MatchedTemplateRatioNotHundred_BlockedWithReason()
    {
        // 缺陷 #6：命中模板但比例合计不等于 100% → 阻止生成并给出原因，绝不静默退回默认三档。
        var counter = _db.AddAccount(_accountSet, "2202", "应付账款");
        var cogs = _db.AddAccount(_accountSet, "5401", "主营业务成本");
        var admin = _db.AddAccount(_accountSet, "6602", "管理费用");
        var tpl = VoucherTemplate.Create(_accountSet.Id, "错误比例", VoucherTemplateType.Purchase);
        tpl.SetDirection(TemplateDirection.Purchase);
        tpl.SetGoodsKeywords("商品");
        tpl.ReplaceLines(
        [
            ("采购入库", counter.Id, false, TemplateValueSource.InvoiceTotal, 100m),
            ("主营业务成本", cogs.Id, true, TemplateValueSource.InvoiceAmount, 70m), // 70 + 20 = 90 ≠ 100
            ("管理费用", admin.Id, true, TemplateValueSource.InvoiceAmount, 20m),
        ]);
        _db.Context.VoucherTemplates.Add(tpl);
        await _db.Context.SaveChangesAsync();

        var invoice = await SeedInvoice(InvoiceDirection.Purchase, invoiceNo: "9004", amount: 1000m, taxRate: 0m, taxAmount: 0m);

        var ex = await Assert.ThrowsAsync<InvoiceException>(() =>
            TemplateService().GenerateVoucherAsync(_accountSet.Id, invoice.Id, "制单人", NewVoucherRequest()));
        Assert.Contains("100%", ex.Message);
        Assert.Empty(await _db.Context.Vouchers.Where(v => v.AccountSetId == _accountSet.Id).ToListAsync());
    }

    [Fact]
    public async Task GenerateVoucher_TinyAmountEqualQuarters_ProducesNoNegativeEntry()
    {
        // 缺陷 #3：0.02 元四行各 25% 旧算法首行会变 −0.01；新分摊保证每行非负且合计精确、凭证平衡。
        var counter = _db.AddAccount(_accountSet, "2202", "应付账款");
        var a = _db.AddAccount(_accountSet, "6601", "费用A");
        var b = _db.AddAccount(_accountSet, "6602", "费用B");
        var c = _db.AddAccount(_accountSet, "6603", "费用C");
        var d = _db.AddAccount(_accountSet, "6604", "费用D");
        var tpl = VoucherTemplate.Create(_accountSet.Id, "四等分", VoucherTemplateType.Purchase);
        tpl.SetDirection(TemplateDirection.Purchase);
        tpl.SetGoodsKeywords("商品");
        tpl.ReplaceLines(
        [
            ("价税合计", counter.Id, false, TemplateValueSource.InvoiceTotal, 100m),
            ("A", a.Id, true, TemplateValueSource.InvoiceAmount, 25m),
            ("B", b.Id, true, TemplateValueSource.InvoiceAmount, 25m),
            ("C", c.Id, true, TemplateValueSource.InvoiceAmount, 25m),
            ("D", d.Id, true, TemplateValueSource.InvoiceAmount, 25m),
        ]);
        _db.Context.VoucherTemplates.Add(tpl);
        await _db.Context.SaveChangesAsync();

        var invoice = await SeedInvoice(InvoiceDirection.Purchase, invoiceNo: "9005", amount: 0.02m, taxRate: 0m, taxAmount: 0m);
        var result = await TemplateService().GenerateVoucherAsync(_accountSet.Id, invoice.Id, "制单人", NewVoucherRequest());
        var voucher = await LoadVoucherAsync(result.VoucherId);

        Assert.True(voucher.IsBalanced);
        Assert.All(voucher.Entries, e => Assert.True(e.Debit >= 0m && e.Credit >= 0m));
        Assert.Equal(0.02m, voucher.Entries.Sum(e => e.Debit));
    }

    [Fact]
    public async Task GenerateVouchers_SmartPreview_TemplateEditedBetweenPreviewAndGenerate_InvalidatesToken()
    {
        // 缺陷 #2：预览后他人改了模板分摊比例 / 科目，令牌须失效并要求重新预览，不能拿旧预览入账新分摊。
        var counter = _db.AddAccount(_accountSet, "1122", "应收账款");
        var income = _db.AddAccount(_accountSet, "5001", "主营业务收入");
        var cost = _db.AddAccount(_accountSet, "6401", "主营业务成本");
        var tax = _db.AddAccount(_accountSet, "222100105", "销项税额");
        var tpl = VoucherTemplate.Create(_accountSet.Id, "销售分摊", VoucherTemplateType.Sales);
        tpl.SetDirection(TemplateDirection.Sales);
        tpl.SetGoodsKeywords("商品");
        tpl.ReplaceLines(
        [
            ("应收", counter.Id, true, TemplateValueSource.InvoiceTotal, 100m),
            ("收入", income.Id, false, TemplateValueSource.InvoiceAmount, 70m),
            ("成本", cost.Id, false, TemplateValueSource.InvoiceAmount, 30m),
            ("税", tax.Id, false, TemplateValueSource.InvoiceTax, 100m),
        ]);
        _db.Context.VoucherTemplates.Add(tpl);
        await _db.Context.SaveChangesAsync();

        var invoice = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "9006", amount: 100m, taxAmount: 13m);
        var service = TemplateService();
        var preview = await service.PreviewVouchersAsync(_accountSet.Id, [invoice.Id]);
        Assert.NotNull(Assert.Single(preview.Suggestions).Entries); // 预览已展开为完整多行分录

        // 改模板：收入 70/成本 30 → 收入 30/成本 70（名称、首个科目都不变）。
        tpl.ReplaceLines(
        [
            ("应收", counter.Id, true, TemplateValueSource.InvoiceTotal, 100m),
            ("收入", income.Id, false, TemplateValueSource.InvoiceAmount, 30m),
            ("成本", cost.Id, false, TemplateValueSource.InvoiceAmount, 70m),
            ("税", tax.Id, false, TemplateValueSource.InvoiceTax, 100m),
        ]);
        await _db.Context.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<InvoiceException>(() => service.GenerateVouchersAsync(
            _accountSet.Id, [invoice.Id], "制单人",
            new GenerateInvoiceVouchersRequest { Ids = [invoice.Id], PreviewToken = preview.Token }));
        Assert.Contains("重新预览", ex.Message);
        Assert.Empty(await _db.Context.Vouchers.Where(v => v.AccountSetId == _accountSet.Id).ToListAsync());
    }

    [Fact]
    public async Task GenerateVoucher_SalesSmallBusinessChart_CreditsRoleMatchedOutputTax()
    {
        // 小企业准则的销项税额编码与企业准则不同；企业准则编码位在该账套是「减免税款」。
        // 只有按科目名称（业务角色）解析才会把税额记到销项税额，而不是按固定编码记到减免税款。
        var counter = _db.AddAccount(_accountSet, "1122", "应收账款");
        var income = _db.AddAccount(_accountSet, "5001", "主营业务收入");
        var relief = _db.AddAccount(_accountSet, "222100105", "减免税款");
        var outputTax = _db.AddAccount(_accountSet, "22210107", "销项税额");
        var invoice = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8801", amount: 800m, taxAmount: 24m);

        var result = await _service.GenerateVoucherAsync(_accountSet.Id, invoice.Id, "制单人", NewVoucherRequest());

        var voucher = await LoadVoucherAsync(result.VoucherId);
        Assert.Contains(voucher.Entries, e => e.AccountId == outputTax.Id && e.Credit == 24m);
        Assert.DoesNotContain(voucher.Entries, e => e.AccountId == relief.Id);
    }

    [Fact]
    public async Task GenerateVoucher_OnlyReliefTaxAtDefaultCode_RejectedWithoutVoucher()
    {
        // 回归 P0：账套只有「减免税款」占了默认编码时，宁可拒绝并要求手动指定，也不能把销项税记过去。
        _db.AddAccount(_accountSet, "1122", "应收账款");
        _db.AddAccount(_accountSet, "5001", "主营业务收入");
        _db.AddAccount(_accountSet, "222100105", "减免税款");
        var invoice = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8801", amount: 800m, taxAmount: 24m);

        var ex = await Assert.ThrowsAsync<InvoiceException>(() =>
            _service.GenerateVoucherAsync(_accountSet.Id, invoice.Id, "制单人", NewVoucherRequest()));

        Assert.Contains("销项税额", ex.Message);
        Assert.Contains("手动指定", ex.Message);
        Assert.Equal(0, await _db.Context.Vouchers.CountAsync(v => v.AccountSetId == _accountSet.Id));
        var reloaded = await _invoices.GetByIdAsync(_accountSet.Id, invoice.Id);
        Assert.Equal(InvoiceStatus.Pending, reloaded!.Status);
        Assert.Null(reloaded.VoucherId);
    }

    [Fact]
    public async Task PreviewVouchers_DefaultTaxRole_ShowsActualCodeAndName()
    {
        // 确认弹窗展示的是按角色解析后的真实科目，而不是写死的默认编码文案。
        _db.AddAccount(_accountSet, "1122", "应收账款");
        _db.AddAccount(_accountSet, "5001", "主营业务收入");
        var tax = _db.AddAccount(_accountSet, "22210107", "销项税额");
        _db.AddAccount(_accountSet, "222100105", "减免税款");
        var invoice = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8801");

        var preview = await _service.PreviewVouchersAsync(_accountSet.Id, [invoice.Id]);

        var row = Assert.Single(preview.Suggestions);
        Assert.Equal($"{tax.Code} {tax.Name}", row.TaxAccountText);
        Assert.Equal(tax.Id, row.TaxAccountId);
        Assert.Null(row.TemplateName);
        Assert.True(row.Eligible);
        Assert.NotEmpty(preview.Token);
        Assert.Contains(preview.Accounts, a => a.Id == tax.Id && a.Code == tax.Code && a.Name == tax.Name);
    }

    [Fact]
    public async Task PreviewVouchers_TemplateHit_ResolvesTemplateAccountsWithReason()
    {
        var counter = _db.AddAccount(_accountSet, "1122", "应收账款");
        var income = _db.AddAccount(_accountSet, "5001", "主营业务收入");
        var tax = _db.AddAccount(_accountSet, "222100105", "销项税额");
        var template = VoucherTemplate.Create(_accountSet.Id, "销售货物", VoucherTemplateType.Sales);
        template.SetDirection(TemplateDirection.Sales);
        template.SetPriority(10);
        template.SetGoodsKeywords("商品");
        template.ReplaceLines(
        [
            ("销售商品", counter.Id, true, TemplateValueSource.InvoiceTotal, 100m),
            ("销售收入", income.Id, false, TemplateValueSource.InvoiceAmount, 100m),
            ("销项税额", tax.Id, false, TemplateValueSource.InvoiceTax, 100m),
        ]);
        _db.Context.VoucherTemplates.Add(template);
        await _db.Context.SaveChangesAsync();
        var service = new InvoiceService(
            new AccountSetRepository(_db.Context),
            _invoices,
            new JournalRepository(_db.Context),
            new AccountRepository(_db.Context),
            _vouchers,
            new InvoiceAttachmentRepository(_db.Context),
            new VoucherTemplateRepository(_db.Context));
        var invoice = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8801");

        var preview = await service.PreviewVouchersAsync(_accountSet.Id, [invoice.Id]);

        var row = Assert.Single(preview.Suggestions);
        Assert.Equal("销售货物", row.TemplateName);
        Assert.Equal(counter.Id, row.CounterAccountId);
        Assert.Equal(income.Id, row.SubjectAccountId);
        Assert.Equal(tax.Id, row.TaxAccountId);
        Assert.Contains("模板「销售货物」", row.Reason);
    }

    [Fact]
    public async Task GenerateVouchers_SmartPreview_AppliesPerInvoiceOverrides()
    {
        var counter = _db.AddAccount(_accountSet, "1122", "应收账款");
        var income = _db.AddAccount(_accountSet, "5001", "主营业务收入");
        var otherIncome = _db.AddAccount(_accountSet, "6051", "其他业务收入");
        var tax = _db.AddAccount(_accountSet, "222100105", "销项税额");
        var first = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8801", amount: 100m, taxAmount: 13m);
        var second = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8802", amount: 200m, taxAmount: 26m);
        _db.DetachAll();

        var preview = await _service.PreviewVouchersAsync(_accountSet.Id, [first.Id, second.Id]);
        Assert.Equal(2, preview.Suggestions.Count);
        Assert.All(preview.Suggestions, s => Assert.Equal(income.Id, s.SubjectAccountId));

        var result = await _service.GenerateVouchersAsync(
            _accountSet.Id,
            [first.Id, second.Id],
            "制单人",
            new GenerateInvoiceVouchersRequest
            {
                Ids = [first.Id, second.Id],
                PreviewToken = preview.Token,
                Overrides =
                [
                    new InvoiceVoucherAccountOverride { InvoiceId = second.Id, SubjectAccountId = otherIncome.Id },
                ],
            });

        Assert.Equal(2, result.Created);
        Assert.Empty(result.Failures);
        Assert.Equal(2, result.Vouchers.Count);
        _db.DetachAll();
        var firstVoucher = await LoadVoucherAsync(result.Vouchers[0].VoucherId);
        var secondVoucher = await LoadVoucherAsync(result.Vouchers[1].VoucherId);
        Assert.Contains(firstVoucher.Entries, e => e.AccountId == income.Id && e.Credit == 100m);
        Assert.Contains(secondVoucher.Entries, e => e.AccountId == otherIncome.Id && e.Credit == 200m);
        Assert.Equal(2, await _db.Context.Invoices.CountAsync(i => i.Status == InvoiceStatus.Posted));
    }

    [Fact]
    public async Task GenerateVouchers_SmartPreview_StaleTokenRejectedWithoutVouchers()
    {
        _db.AddAccount(_accountSet, "1122", "应收账款");
        _db.AddAccount(_accountSet, "5001", "主营业务收入");
        _db.AddAccount(_accountSet, "222100105", "销项税额");
        var invoice = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8801");
        _db.DetachAll();
        await _service.PreviewVouchersAsync(_accountSet.Id, [invoice.Id]);

        var ex = await Assert.ThrowsAsync<InvoiceException>(() => _service.GenerateVouchersAsync(
            _accountSet.Id,
            [invoice.Id],
            "制单人",
            new GenerateInvoiceVouchersRequest { Ids = [invoice.Id], PreviewToken = "stale-token" }));

        Assert.Contains("重新预览", ex.Message);
        _db.DetachAll();
        Assert.Equal(0, await _db.Context.Vouchers.CountAsync(v => v.AccountSetId == _accountSet.Id));
        Assert.Equal(InvoiceStatus.Pending, (await _invoices.GetByIdAsync(_accountSet.Id, invoice.Id))!.Status);
    }

    [Fact]
    public async Task GenerateVouchers_SmartPreview_InvalidOverrideAccountRejected()
    {
        _db.AddAccount(_accountSet, "1122", "应收账款");
        _db.AddAccount(_accountSet, "5001", "主营业务收入");
        _db.AddAccount(_accountSet, "222100105", "销项税额");
        var invoice = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8801");
        _db.DetachAll();
        var preview = await _service.PreviewVouchersAsync(_accountSet.Id, [invoice.Id]);

        var ex = await Assert.ThrowsAsync<InvoiceException>(() => _service.GenerateVouchersAsync(
            _accountSet.Id,
            [invoice.Id],
            "制单人",
            new GenerateInvoiceVouchersRequest
            {
                Ids = [invoice.Id],
                PreviewToken = preview.Token,
                Overrides =
                [
                    new InvoiceVoucherAccountOverride { InvoiceId = invoice.Id, CounterAccountId = Guid.NewGuid() },
                ],
            }));

        Assert.Contains("对方科目不存在", ex.Message);
        _db.DetachAll();
        Assert.Equal(0, await _db.Context.Vouchers.CountAsync(v => v.AccountSetId == _accountSet.Id));
    }

    [Fact]
    public async Task PreviewVouchers_NonPendingInvoice_MarkedIneligibleWithReason()
    {
        var posted = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8801", status: InvoiceStatus.Posted);
        _db.DetachAll();

        var preview = await _service.PreviewVouchersAsync(_accountSet.Id, [posted.Id]);

        var row = Assert.Single(preview.Suggestions);
        Assert.False(row.Eligible);
        Assert.Contains("已入账", row.IneligibleReason);
    }

    [Fact]
    public async Task GenerateVoucher_ZeroTax_OmitsTaxEntry()
    {
        var counter = _db.AddAccount(_accountSet, "1122", "应收账款");
        var income = _db.AddAccount(_accountSet, "5001", "主营业务收入");
        var invoice = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8801", amount: 100m, taxRate: 0m, taxAmount: 0m);

        // 税额为 0 时不产生税额行，分录只有借对方 / 贷收入两行。
        var result = await _service.GenerateVoucherAsync(_accountSet.Id, invoice.Id, "制单人", NewVoucherRequest(counter.Id, income.Id));

        var voucher = await LoadVoucherAsync(result.VoucherId);
        Assert.Equal(2, voucher.Entries.Count);
        Assert.Contains(voucher.Entries, e => e.AccountId == counter.Id && e.Debit == 100m);
        Assert.Contains(voucher.Entries, e => e.AccountId == income.Id && e.Credit == 100m);
    }

    [Fact]
    public async Task GenerateVoucher_DateRule_RequestDateWinsOtherwiseInvoiceIssueDate()
    {
        // 凭证日期口径（InvoiceService.GenerateVoucherAsync 的 request.Date ?? invoice.IssueDate）：
        // 显式传入优先，为空才回落到发票开票日期。
        // 注意发票带税额，必须备齐 222100105 销项税额科目，否则整单在科目解析阶段就被拒。
        var counter = _db.AddAccount(_accountSet, "1122", "应收账款");
        var income = _db.AddAccount(_accountSet, "5001", "主营业务收入");
        var tax = _db.AddAccount(_accountSet, "222100105", "销项税额");

        // 分支一：不传日期 → 取发票开票日期 2026-02-01。
        var fallbackInvoice = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8801");
        _db.DetachAll();
        var fallbackResult = await _service.GenerateVoucherAsync(
            _accountSet.Id, fallbackInvoice.Id, "制单人", NewVoucherRequest(counter.Id, income.Id, tax.Id));
        var fallbackVoucher = await LoadVoucherAsync(fallbackResult.VoucherId);
        Assert.Equal("记-1", fallbackResult.VoucherNo);
        Assert.Equal(new DateOnly(2026, 2, 1), fallbackVoucher.Date);

        // 分支二：显式传日期 → 覆盖开票日期（跨期入账场景）。
        // 一次请求一个新 DbContext：上一条出票留下的跟踪实例不该影响这一条。
        var explicitInvoice = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8802");
        _db.DetachAll();
        var explicitResult = await _service.GenerateVoucherAsync(
            _accountSet.Id, explicitInvoice.Id, "制单人",
            NewVoucherRequest(counter.Id, income.Id, tax.Id, new DateOnly(2026, 3, 20)));
        var explicitVoucher = await LoadVoucherAsync(explicitResult.VoucherId);
        Assert.Equal("记-2", explicitResult.VoucherNo);
        Assert.Equal(new DateOnly(2026, 3, 20), explicitVoucher.Date);

        // 日期规则不影响分录口径：两张都是借对方 113 / 贷收入 100 + 贷销项税额 13。
        Assert.Equal(3, fallbackVoucher.Entries.Count);
        Assert.Equal(3, explicitVoucher.Entries.Count);
        Assert.Contains(explicitVoucher.Entries, e => e.AccountId == counter.Id && e.Debit == 113m);
        Assert.Contains(explicitVoucher.Entries, e => e.AccountId == tax.Id && e.Credit == 13m);
    }

    [Fact]
    public async Task GenerateVoucher_PostedInvoice_ThrowsInvoiceException()
    {
        var counter = _db.AddAccount(_accountSet, "1122", "应收账款");
        var income = _db.AddAccount(_accountSet, "5001", "主营业务收入");
        var invoice = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8801", status: InvoiceStatus.Posted);

        var ex = await Assert.ThrowsAsync<InvoiceException>(
            () => _service.GenerateVoucherAsync(_accountSet.Id, invoice.Id, "制单人", NewVoucherRequest(counter.Id, income.Id)));

        Assert.Contains("已入账", ex.Message);
        Assert.Contains("请勿重复生成凭证", ex.Message);
    }

    [Fact]
    public async Task GenerateVoucher_SuspendedInvoice_ThrowsInvoiceException()
    {
        var invoice = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8801", status: InvoiceStatus.Suspended);

        var ex = await Assert.ThrowsAsync<InvoiceException>(
            () => _service.GenerateVoucherAsync(_accountSet.Id, invoice.Id, "制单人", NewVoucherRequest()));

        Assert.Contains("暂不入账", ex.Message);
    }

    [Fact]
    public async Task GenerateVoucher_NonExistentInvoice_ThrowsInvoiceException()
    {
        var ex = await Assert.ThrowsAsync<InvoiceException>(
            () => _service.GenerateVoucherAsync(_accountSet.Id, Guid.NewGuid(), "制单人", NewVoucherRequest()));

        Assert.Contains("发票不存在", ex.Message);
    }

    [Fact]
    public async Task GenerateVoucher_MissingDefaultAccount_ThrowsOperativeHint()
    {
        // 账套里没有 1122 应收账款：默认科目解析失败，提示须手动指定科目。
        var invoice = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8801");

        var ex = await Assert.ThrowsAsync<InvoiceException>(
            () => _service.GenerateVoucherAsync(_accountSet.Id, invoice.Id, "制单人", NewVoucherRequest()));

        Assert.Contains("应收账款", ex.Message);
        Assert.Contains("1122", ex.Message);
    }

    [Fact]
    public async Task GenerateVouchersAsync_PostedAndMissing_BothCountedAsSkippedWithoutFailures()
    {
        // 批量出票的跳过口径（InvoiceService.GenerateVouchersAsync）：
        // 不存在 / 已入账 / 暂不入账一律只计入 Skipped，不进失败明细——重复勾选幂等不报错，
        // 失败明细只留给「状态可出票但业务校验不过」的发票。
        var counter = _db.AddAccount(_accountSet, "1122", "应收账款");
        var income = _db.AddAccount(_accountSet, "5001", "主营业务收入");
        var tax = _db.AddAccount(_accountSet, "222100105", "销项税额");
        var pendingA = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8801");
        var pendingB = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8802");
        var posted = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8803", status: InvoiceStatus.Posted);
        var missingId = Guid.NewGuid();
        var request = NewVoucherRequest(counter.Id, income.Id, tax.Id);

        _db.DetachAll();
        var result = await _service.GenerateVouchersAsync(
            _accountSet.Id, [pendingA.Id, pendingB.Id, posted.Id, missingId], "制单人", request);

        Assert.Equal(2, result.Created);
        Assert.Equal(2, result.Skipped);
        Assert.Empty(result.Failures);

        // 业务结果：两张未入账各自独立出票并回写「已入账」，已入账那张没被重复出票。
        _db.DetachAll();
        var reloadedA = await _invoices.GetByIdAsync(_accountSet.Id, pendingA.Id);
        Assert.Equal(InvoiceStatus.Posted, reloadedA!.Status);
        Assert.NotNull(reloadedA.VoucherId);
        var reloadedB = await _invoices.GetByIdAsync(_accountSet.Id, pendingB.Id);
        Assert.Equal(InvoiceStatus.Posted, reloadedB!.Status);
        Assert.NotNull(reloadedB.VoucherId);
        Assert.NotEqual(reloadedA.VoucherId, reloadedB.VoucherId);
        var reloadedPosted = await _invoices.GetByIdAsync(_accountSet.Id, posted.Id);
        Assert.Null(reloadedPosted!.VoucherId);
        Assert.Equal(2, await _db.Context.Vouchers.CountAsync(v => v.AccountSetId == _accountSet.Id));
    }

    [Fact]
    public async Task GenerateVouchersAsync_PendingInvoiceFails_RecordsReasonAndKeepsBatchGoing()
    {
        // 失败明细的真实来源：未入账发票出票时业务校验不过（这里让税额科目指向一张不存在的科目），
        // 单条失败计入 Failures（带发票号码与中文原因），其余照常出票，失败的保持未入账。
        var counter = _db.AddAccount(_accountSet, "1122", "应收账款");
        var income = _db.AddAccount(_accountSet, "5001", "主营业务收入");
        var zeroTax = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8801", taxRate: 0m, taxAmount: 0m);
        var withTax = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8802");

        // 税额科目故意指向一张不存在的科目：无税发票走不到税额解析，正常出票；有税发票失败。
        var request = new GenerateInvoiceVoucherRequest
        {
            CounterAccountId = counter.Id,
            SubjectAccountId = income.Id,
            TaxAccountId = Guid.NewGuid(),
        };

        _db.DetachAll();
        var result = await _service.GenerateVouchersAsync(
            _accountSet.Id, [zeroTax.Id, withTax.Id], "制单人", request);

        Assert.Equal(1, result.Created);
        Assert.Equal(0, result.Skipped);
        var failure = Assert.Single(result.Failures);
        Assert.Equal(withTax.Id, failure.InvoiceId);
        Assert.Equal("8802", failure.InvoiceNo);
        Assert.Contains("指定的销项税额科目不存在", failure.Reason);

        _db.DetachAll();
        Assert.Equal(InvoiceStatus.Posted, (await _invoices.GetByIdAsync(_accountSet.Id, zeroTax.Id))!.Status);
        var failed = await _invoices.GetByIdAsync(_accountSet.Id, withTax.Id);
        Assert.Equal(InvoiceStatus.Pending, failed!.Status);
        Assert.Null(failed.VoucherId);
        // 失败的那条不留半成品凭证。
        Assert.Equal(1, await _db.Context.Vouchers.CountAsync(v => v.AccountSetId == _accountSet.Id));
    }

    // —— 列表查询与自愈 ——

    [Fact]
    public async Task GetRangeAsync_IsolatesByDirectionAndStatus()
    {
        await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8801");
        await SeedInvoice(InvoiceDirection.Purchase, invoiceNo: "8802");
        await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8803", status: InvoiceStatus.Posted);

        var sales = await _service.GetRangeAsync(_accountSet.Id, InvoiceDirection.Sales);
        var purchasePending = await _service.GetRangeAsync(
            _accountSet.Id, InvoiceDirection.Purchase, status: InvoiceStatus.Pending);

        Assert.Equal(2, sales.Count);
        var pending = Assert.Single(purchasePending);
        Assert.Equal("8802", pending.InvoiceNo);
    }

    [Fact]
    public async Task GetRangeAsync_UnknownAccountSet_ThrowsInvoiceException()
    {
        var ex = await Assert.ThrowsAsync<InvoiceException>(
            () => _service.GetRangeAsync(Guid.NewGuid(), InvoiceDirection.Sales));

        Assert.Contains("账套不存在", ex.Message);
    }

    [Fact]
    public async Task GetRangeAsync_HealsStaleVoucherLink_AndRollsBackToPending()
    {
        // 凭证被删除后发票仍持有 VoucherId：列表查询应清引用并把已入账回退为未入账。
        var voucher = SeedVoucher(1);
        var invoice = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8801", status: InvoiceStatus.Posted, voucherId: voucher.Id);
        _db.Context.Vouchers.Remove(voucher);
        await _db.Context.SaveChangesAsync();

        // 列表查询按「一次请求一个新 DbContext」跑：播种期留下的被跟踪发票必须清掉，
        // 否则自愈里的 InvoiceRepository.Update → Attach 会和它撞主键。
        _db.DetachAll();
        var rows = await _service.GetRangeAsync(_accountSet.Id, InvoiceDirection.Sales);

        var dto = Assert.Single(rows);
        Assert.Null(dto.VoucherText);
        Assert.Equal("未入账", dto.StatusText);

        // 自愈要真的落库，不能只改内存实例：否则下次刷新时该发票仍因「已入账」被永久排除、无法重新出票。
        _db.DetachAll();
        var reloaded = await _invoices.GetByIdAsync(_accountSet.Id, invoice.Id);
        Assert.Null(reloaded!.VoucherId);
        Assert.Equal(InvoiceStatus.Pending, reloaded.Status);
    }

    [Fact]
    public async Task GetRangeAsync_KeepsVoucherTextForLiveVoucher()
    {
        var voucher = SeedVoucher(7);
        await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8801", status: InvoiceStatus.Posted, voucherId: voucher.Id);

        var rows = await _service.GetRangeAsync(_accountSet.Id, InvoiceDirection.Sales);

        Assert.Equal("记-7", Assert.Single(rows).VoucherText);
    }

    [Fact]
    public async Task GetSummaryAsync_SumsTotalsAcrossInvoices()
    {
        await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8801");
        await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8802");

        var summary = await _service.GetSummaryAsync(_accountSet.Id, InvoiceDirection.Sales);

        Assert.Equal(2, summary.Count);
        Assert.Equal(200m, summary.TotalAmount);
        Assert.Equal(26m, summary.TotalTax);
        Assert.Equal(226m, summary.TotalWithTax);
    }

    [Fact]
    public async Task GenerateVoucher_MarksVoucherPosted_SoItEntersLedgers()
    {
        // 账簿与报表只统计已过账凭证：凭证若停在草稿态，发票虽显示「已入账」，
        // 收入与成本却进不了利润表，与手工制单「保存即入账」的口径也不一致。
        _db.AddAccount(_accountSet, "1122", "应收账款");
        _db.AddAccount(_accountSet, "5001", "主营业务收入");
        _db.AddAccount(_accountSet, "222100105", "销项税额");
        var invoice = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8801");

        var result = await _service.GenerateVoucherAsync(_accountSet.Id, invoice.Id, "制单人", NewVoucherRequest());

        var voucher = await LoadVoucherAsync(result.VoucherId);
        Assert.Equal(VoucherStatus.Posted, voucher.Status);
        Assert.Equal(voucher.Entries.Sum(e => e.Debit), voucher.Entries.Sum(e => e.Credit));
    }

    [Fact]
    public async Task GenerateVouchers_Batch_EachVoucherPosted()
    {
        _db.AddAccount(_accountSet, "1122", "应收账款");
        _db.AddAccount(_accountSet, "5001", "主营业务收入");
        _db.AddAccount(_accountSet, "222100105", "销项税额");
        var first = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8811", partner: "客户甲");
        var second = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8812", partner: "客户乙");

        var batch = await _service.GenerateVouchersAsync(_accountSet.Id, [first.Id, second.Id], "制单人", NewVoucherRequest());

        Assert.Equal(2, batch.Created);
        Assert.Equal(2, await _db.Context.Vouchers.CountAsync(v => v.Status == VoucherStatus.Posted));
    }

    [Fact]
    public async Task GenerateVoucher_ClosedPeriod_Rejected()
    {
        // 凭证过账即进账簿，已结账期间不能再落凭证，否则结账后的报表会被事后改动。
        _db.AddAccount(_accountSet, "1122", "应收账款");
        _db.AddAccount(_accountSet, "5001", "主营业务收入");
        _db.AddAccount(_accountSet, "222100105", "销项税额");
        var invoice = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8801");

        // 结账须先结转、按顺序推进：启 2026-01，故连结 1、2 两月（发票开票日为 2026-02-01）。
        await CloseThroughAsync(2);

        var ex = await Assert.ThrowsAsync<InvoiceException>(
            () => _service.GenerateVoucherAsync(_accountSet.Id, invoice.Id, "制单人", NewVoucherRequest()));

        Assert.Contains("已结账", ex.Message);
    }

    [Fact]
    public async Task Delete_PostedInvoice_CascadesVoucherToRecycleBin()
    {
        // 删除发票 = 撤销入账：凭证先反过账再进回收站，账上不留无来源凭证。
        _db.AddAccount(_accountSet, "1122", "应收账款");
        _db.AddAccount(_accountSet, "5001", "主营业务收入");
        _db.AddAccount(_accountSet, "222100105", "销项税额");
        var invoice = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8801");
        var result = await _service.GenerateVoucherAsync(_accountSet.Id, invoice.Id, "制单人", NewVoucherRequest());

        _db.DetachAll();
        Assert.True(await _service.DeleteAsync(_accountSet.Id, invoice.Id));

        _db.DetachAll();
        Assert.Null(await _invoices.GetByIdAsync(_accountSet.Id, invoice.Id));
        var voucher = await _db.Context.Vouchers.IgnoreQueryFilters().SingleAsync(v => v.Id == result.VoucherId);
        Assert.NotNull(voucher.DeletedAt);
    }

    [Fact]
    public async Task Delete_InvoiceInClosedPeriod_RejectedAndVoucherKept()
    {
        _db.AddAccount(_accountSet, "1122", "应收账款");
        _db.AddAccount(_accountSet, "5001", "主营业务收入");
        _db.AddAccount(_accountSet, "222100105", "销项税额");
        var invoice = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8801");
        var result = await _service.GenerateVoucherAsync(_accountSet.Id, invoice.Id, "制单人", NewVoucherRequest());
        _db.DetachAll();

        await CloseThroughAsync(2);

        var ex = await Assert.ThrowsAsync<InvoiceException>(() => _service.DeleteAsync(_accountSet.Id, invoice.Id));
        Assert.Contains("已结账", ex.Message);

        _db.DetachAll();
        Assert.NotNull(await _invoices.GetByIdAsync(_accountSet.Id, invoice.Id));
        var voucher = await _db.Context.Vouchers.SingleAsync(v => v.Id == result.VoucherId);
        Assert.Null(voucher.DeletedAt);
        Assert.Equal(VoucherStatus.Posted, voucher.Status);
    }

    [Fact]
    public async Task Deletemany_MixedStates_BlockedInvoiceSkippedOthersDeleted()
    {
        // 批量删除不因单张受阻整批失败：受阻的那张留在原地，其余照常删除。
        _db.AddAccount(_accountSet, "1122", "应收账款");
        _db.AddAccount(_accountSet, "5001", "主营业务收入");
        _db.AddAccount(_accountSet, "222100105", "销项税额");
        var closed = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8801", partner: "客户甲");
        await _service.GenerateVoucherAsync(_accountSet.Id, closed.Id, "制单人", NewVoucherRequest());
        _db.DetachAll();
        var free = await SeedInvoice(InvoiceDirection.Sales, invoiceNo: "8802", partner: "客户乙");
        _db.DetachAll();

        await CloseThroughAsync(2);

        var result = await _service.DeleteManyAsync(_accountSet.Id, [closed.Id, free.Id, Guid.NewGuid()]);

        Assert.Equal(1, result.Affected);
        Assert.Equal(2, result.Skipped);

        _db.DetachAll();
        Assert.NotNull(await _invoices.GetByIdAsync(_accountSet.Id, closed.Id));
        Assert.Null(await _invoices.GetByIdAsync(_accountSet.Id, free.Id));
    }
}
