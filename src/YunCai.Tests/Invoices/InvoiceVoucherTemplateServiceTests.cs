using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Invoices.Application;
using YunCai.Modules.Invoices.Domain;
using YunCai.Modules.Invoices.Infrastructure;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Invoices;

/// <summary>
/// 发票凭证模板服务测试：CRUD 与账套内名称唯一、科目校验、启用停用，
/// 以及关键字匹配的核心口径——命中 / 未命中回落、方向过滤、停用不参与、
/// 多张命中按「优先级升序、命中得分降序」择一、同组取最长命中。
/// </summary>
public sealed class InvoiceVoucherTemplateServiceTests : IDisposable
{
    private readonly SqliteTestContext _db = new();
    private readonly YunCai.Modules.AccountSets.Domain.AccountSet _accountSet;
    private readonly InvoiceVoucherTemplateRepository _templates;
    private readonly InvoiceVoucherTemplateService _service;

    public InvoiceVoucherTemplateServiceTests()
    {
        _accountSet = _db.AddAccountSet("测试账套");
        _templates = new InvoiceVoucherTemplateRepository(_db.Context);
        _service = new InvoiceVoucherTemplateService(
            new AccountSetRepository(_db.Context),
            _templates,
            new AccountRepository(_db.Context));
    }

    public void Dispose() => _db.Dispose();

    private Invoice MakeInvoice(
        InvoiceDirection direction = InvoiceDirection.Sales,
        string partner = "客户甲",
        string invoiceType = "增值税专用发票",
        string? bizType = null,
        string goods = "商品")
    {
        var invoice = Invoice.Create(
            _accountSet.Id, direction, invoiceType,
            new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 1),
            "25317000", partner, bizType, "手工新增", null);
        invoice.ReplaceLines([(goods, 100m, 13m, 13m)]);
        return invoice;
    }

    // —— CRUD ——

    [Fact]
    public async Task Create_ResolvesAccountCodes_And_Lists()
    {
        var counter = _db.AddAccount(_accountSet, "1122", "应收账款");
        var created = await _service.CreateAsync(_accountSet.Id, new CreateInvoiceVoucherTemplateRequest
        {
            Name = "运费模板",
            Direction = (int)TemplateDirection.Sales,
            GoodsKeywords = "运费,运输",
            CounterAccountId = counter.Id,
        });

        Assert.Equal("运费模板", created.Name);
        Assert.Equal("销项", created.DirectionText);
        Assert.Equal("1122", created.CounterAccountCode);
        Assert.Equal("应收账款", created.CounterAccountName);

        var list = await _service.ListAsync(_accountSet.Id);
        Assert.Single(list);
        Assert.Equal(created.Id, list[0].Id);
    }

    [Fact]
    public async Task Create_DuplicateName_Rejected()
    {
        await _service.CreateAsync(_accountSet.Id, new CreateInvoiceVoucherTemplateRequest { Name = "同名" });
        await Assert.ThrowsAsync<InvoiceException>(() =>
            _service.CreateAsync(_accountSet.Id, new CreateInvoiceVoucherTemplateRequest { Name = "同名" }));
    }

    [Fact]
    public async Task Create_NonExistentAccount_Rejected()
    {
        await Assert.ThrowsAsync<InvoiceException>(() =>
            _service.CreateAsync(_accountSet.Id, new CreateInvoiceVoucherTemplateRequest
            {
                Name = "坏科目",
                CounterAccountId = Guid.NewGuid(),
            }));
    }

    [Fact]
    public async Task Update_ClearAccount_ByEmptyGuid()
    {
        var counter = _db.AddAccount(_accountSet, "1122", "应收账款");
        var created = await _service.CreateAsync(_accountSet.Id, new CreateInvoiceVoucherTemplateRequest
        {
            Name = "模板",
            CounterAccountId = counter.Id,
        });
        Assert.NotNull(created.CounterAccountId);

        _db.DetachAll();
        var updated = await _service.UpdateAsync(_accountSet.Id, created.Id, new UpdateInvoiceVoucherTemplateRequest
        {
            Name = "模板",
            CounterAccountId = Guid.Empty,
        });
        Assert.Null(updated!.CounterAccountId);
    }

    [Fact]
    public async Task Delete_RemovesTemplate()
    {
        var created = await _service.CreateAsync(_accountSet.Id, new CreateInvoiceVoucherTemplateRequest { Name = "待删" });
        Assert.True(await _service.DeleteAsync(_accountSet.Id, created.Id));
        Assert.Empty(await _service.ListAsync(_accountSet.Id));
    }

    // —— 匹配 ——

    [Fact]
    public async Task Match_GoodsKeywordHit_ReturnsTemplate()
    {
        await _service.CreateAsync(_accountSet.Id, new CreateInvoiceVoucherTemplateRequest
        {
            Name = "运费",
            GoodsKeywords = "运费,运输服务",
        });

        var matched = await _service.MatchAsync(_accountSet.Id, MakeInvoice(goods: "运输服务费"));
        Assert.NotNull(matched);
        Assert.Equal("运费", matched!.Name);
    }

    [Fact]
    public async Task Match_NoHit_ReturnsNull()
    {
        await _service.CreateAsync(_accountSet.Id, new CreateInvoiceVoucherTemplateRequest
        {
            Name = "运费",
            GoodsKeywords = "运费",
        });

        Assert.Null(await _service.MatchAsync(_accountSet.Id, MakeInvoice(goods: "钢材")));
    }

    [Fact]
    public async Task Match_DirectionFilter_PurchaseTemplateSkipsSalesInvoice()
    {
        await _service.CreateAsync(_accountSet.Id, new CreateInvoiceVoucherTemplateRequest
        {
            Name = "进项专用",
            Direction = (int)TemplateDirection.Purchase,
            GoodsKeywords = "运费",
        });

        Assert.Null(await _service.MatchAsync(_accountSet.Id, MakeInvoice(InvoiceDirection.Sales, goods: "运费")));
        Assert.NotNull(await _service.MatchAsync(_accountSet.Id, MakeInvoice(InvoiceDirection.Purchase, goods: "运费")));
    }

    [Fact]
    public async Task Match_DisabledTemplateNotUsed()
    {
        var created = await _service.CreateAsync(_accountSet.Id, new CreateInvoiceVoucherTemplateRequest
        {
            Name = "停用",
            GoodsKeywords = "运费",
        });
        await _service.SetEnabledAsync(_accountSet.Id, created.Id, false);

        Assert.Null(await _service.MatchAsync(_accountSet.Id, MakeInvoice(goods: "运费")));
    }

    [Fact]
    public async Task Match_PriorityAscending_WinsOverHigherScore()
    {
        // 低优先级（数值小）即便命中得分更低也应胜出。
        await _service.CreateAsync(_accountSet.Id, new CreateInvoiceVoucherTemplateRequest
        {
            Name = "高优先",
            GoodsKeywords = "运输",
            Priority = 10,
        });
        await _service.CreateAsync(_accountSet.Id, new CreateInvoiceVoucherTemplateRequest
        {
            Name = "低优先",
            GoodsKeywords = "运输服务费",
            Priority = 50,
        });

        var matched = await _service.MatchAsync(_accountSet.Id, MakeInvoice(goods: "运输服务费"));
        Assert.Equal("高优先", matched!.Name);
    }

    [Fact]
    public async Task Match_SamePriority_LongestScoreWins()
    {
        await _service.CreateAsync(_accountSet.Id, new CreateInvoiceVoucherTemplateRequest
        {
            Name = "短",
            GoodsKeywords = "运输",
            Priority = 100,
        });
        await _service.CreateAsync(_accountSet.Id, new CreateInvoiceVoucherTemplateRequest
        {
            Name = "长",
            GoodsKeywords = "运输服务费",
            Priority = 100,
        });

        var matched = await _service.MatchAsync(_accountSet.Id, MakeInvoice(goods: "运输服务费"));
        Assert.Equal("长", matched!.Name);
    }

    [Fact]
    public async Task Match_PartnerAndTypeKeywords()
    {
        await _service.CreateAsync(_accountSet.Id, new CreateInvoiceVoucherTemplateRequest
        {
            Name = "按客户",
            PartnerKeywords = "甲公司",
        });
        await _service.CreateAsync(_accountSet.Id, new CreateInvoiceVoucherTemplateRequest
        {
            Name = "按种类",
            TypeKeywords = "普通发票",
        });

        Assert.Equal("按客户", (await _service.MatchAsync(_accountSet.Id, MakeInvoice(partner: "甲公司"))!)?.Name);
        Assert.Equal("按种类", (await _service.MatchAsync(_accountSet.Id, MakeInvoice(invoiceType: "增值税普通发票"))!)?.Name);
    }
}
