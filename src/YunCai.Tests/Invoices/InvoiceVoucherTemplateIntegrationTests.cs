using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Funds.Infrastructure;
using YunCai.Modules.Invoices.Application;
using YunCai.Modules.Invoices.Domain;
using YunCai.Modules.Invoices.Infrastructure;
using YunCai.Modules.Vouchers.Infrastructure;
using YunCai.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace YunCai.Tests.Invoices;

/// <summary>
/// 发票凭证模板与「由发票生成凭证」的联动测试：
/// 科目留空（auto）时命中模板则用模板科目、未命中回落系统默认编码；
/// 显式传入科目优先于模板；模板试算端点返回命中模板名与三档科目。
/// </summary>
public sealed class InvoiceVoucherTemplateIntegrationTests : IDisposable
{
    private readonly SqliteTestContext _db = new();
    private readonly YunCai.Modules.AccountSets.Domain.AccountSet _accountSet;
    private readonly InvoiceRepository _invoices;
    private readonly VoucherRepository _vouchers;
    private readonly InvoiceVoucherTemplateRepository _templates;
    private readonly InvoiceVoucherTemplateService _templateService;
    private readonly InvoiceService _service;

    public InvoiceVoucherTemplateIntegrationTests()
    {
        _accountSet = _db.AddAccountSet("测试账套");
        _invoices = new InvoiceRepository(_db.Context);
        _vouchers = new VoucherRepository(_db.Context);
        _templates = new InvoiceVoucherTemplateRepository(_db.Context);
        _templateService = new InvoiceVoucherTemplateService(
            new AccountSetRepository(_db.Context),
            _templates,
            new AccountRepository(_db.Context));
        _service = new InvoiceService(
            new AccountSetRepository(_db.Context),
            _invoices,
            new JournalRepository(_db.Context),
            new AccountRepository(_db.Context),
            _vouchers,
            new InvoiceAttachmentRepository(_db.Context),
            _templateService);
    }

    public void Dispose() => _db.Dispose();

    /// <summary>销项默认科目 1122/5001/222100105。</summary>
    private void SeedSalesDefaults()
    {
        _db.AddAccount(_accountSet, "1122", "应收账款");
        _db.AddAccount(_accountSet, "5001", "主营业务收入");
        _db.AddAccount(_accountSet, "222100105", "销项税额");
    }

    private async Task<Invoice> SeedInvoice(string goods = "商品", string partner = "客户甲", string invoiceNo = "25317000")
    {
        var invoice = Invoice.Create(
            _accountSet.Id, InvoiceDirection.Sales, "增值税专用发票",
            new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 1),
            invoiceNo, partner, null, "手工新增", null);
        invoice.ReplaceLines([(goods, 100m, 13m, 13m)]);
        await _invoices.AddAsync(invoice);
        await _invoices.SaveChangesAsync();
        return invoice;
    }

    [Fact]
    public async Task Auto_WithTemplateHit_UsesTemplateAccounts()
    {
        SeedSalesDefaults();
        // 模板把「收入科目」改成 6001 主营业务收入（另一科目），命中「运费」。
        var freightIncome = _db.AddAccount(_accountSet, "6001", "其他业务收入");
        await _templateService.CreateAsync(_accountSet.Id, new CreateInvoiceVoucherTemplateRequest
        {
            Name = "运费模板",
            GoodsKeywords = "运输",
            SubjectAccountId = freightIncome.Id,
        });

        var invoice = await SeedInvoice(goods: "运输费");
        var result = await _service.GenerateVoucherAsync(
            _accountSet.Id, invoice.Id, "测试员", new GenerateInvoiceVoucherRequest());

        var voucher = await _vouchers.GetByIdAsync(_accountSet.Id, result.VoucherId);
        Assert.NotNull(voucher);
        // 贷方收入行应落到模板指定的 6001，而非默认 5001。
        Assert.Contains(voucher!.Entries, e => e.AccountId == freightIncome.Id && e.Credit == 100m);
        Assert.DoesNotContain(voucher.Entries, e => e.AccountId == freightIncome.Id && e.Debit > 0m);
    }

    [Fact]
    public async Task Auto_NoTemplateHit_FallsBackToDefaultCode()
    {
        SeedSalesDefaults();
        await _templateService.CreateAsync(_accountSet.Id, new CreateInvoiceVoucherTemplateRequest
        {
            Name = "运费模板",
            GoodsKeywords = "运输",
        });

        var invoice = await SeedInvoice(goods: "钢材");
        var result = await _service.GenerateVoucherAsync(
            _accountSet.Id, invoice.Id, "测试员", new GenerateInvoiceVoucherRequest());

        var voucher = await _vouchers.GetByIdAsync(_accountSet.Id, result.VoucherId);
        var income5001 = (await _db.Context.Accounts.SingleAsync(a => a.Code == "5001")).Id;
        Assert.Contains(voucher!.Entries, e => e.AccountId == income5001 && e.Credit == 100m);
    }

    [Fact]
    public async Task ExplicitAccount_OverridesTemplate()
    {
        SeedSalesDefaults();
        var templateIncome = _db.AddAccount(_accountSet, "6001", "其他业务收入");
        var manualIncome = _db.AddAccount(_accountSet, "6051", "其他业务收入-手工");
        await _templateService.CreateAsync(_accountSet.Id, new CreateInvoiceVoucherTemplateRequest
        {
            Name = "运费模板",
            GoodsKeywords = "运输",
            SubjectAccountId = templateIncome.Id,
        });

        var invoice = await SeedInvoice(goods: "运输费");
        var result = await _service.GenerateVoucherAsync(
            _accountSet.Id, invoice.Id, "测试员",
            new GenerateInvoiceVoucherRequest { SubjectAccountId = manualIncome.Id });

        var voucher = await _vouchers.GetByIdAsync(_accountSet.Id, result.VoucherId);
        Assert.Contains(voucher!.Entries, e => e.AccountId == manualIncome.Id && e.Credit == 100m);
        Assert.DoesNotContain(voucher.Entries, e => e.AccountId == templateIncome.Id);
    }

    [Fact]
    public async Task Preview_ReturnsMatchedTemplateAndAccounts()
    {
        SeedSalesDefaults();
        var income = _db.AddAccount(_accountSet, "6001", "其他业务收入");
        await _templateService.CreateAsync(_accountSet.Id, new CreateInvoiceVoucherTemplateRequest
        {
            Name = "运费模板",
            GoodsKeywords = "运输",
            SubjectAccountId = income.Id,
        });

        var hit = await SeedInvoice(goods: "运输费");
        var miss = await SeedInvoice(invoiceNo: "25317001", goods: "钢材");

        var preview = await _service.PreviewVouchersAsync(_accountSet.Id, [hit.Id, miss.Id]);

        var hitRow = Assert.Single(preview.Suggestions, p => p.InvoiceId == hit.Id);
        Assert.Equal("运费模板", hitRow.TemplateName);
        Assert.Equal(income.Id, hitRow.SubjectAccountId);

        var missRow = Assert.Single(preview.Suggestions, p => p.InvoiceId == miss.Id);
        Assert.Null(missRow.TemplateName);
        Assert.NotNull(missRow.SubjectAccountId);
        Assert.Contains("主营业务收入", missRow.SubjectAccountText);
        Assert.NotNull(preview.Token);
        Assert.NotEmpty(preview.Accounts);
    }
}
