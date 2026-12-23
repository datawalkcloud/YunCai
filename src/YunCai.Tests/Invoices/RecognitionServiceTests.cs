using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Invoices.Application;
using YunCai.Modules.Invoices.Domain;
using YunCai.Modules.Invoices.Infrastructure;
using YunCai.Tests.Support;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace YunCai.Tests.Invoices;

/// <summary>
/// 识别导入服务测试：票号查重、方向/主体校验、金额校验、
/// 税额尾差容差、防重、批量部分成功。
/// </summary>
public sealed class RecognitionServiceTests : IDisposable
{
    private readonly SqliteTestContext _db = new();
    private readonly AccountSet _accountSet;
    private readonly InvoiceRepository _invoices;
    private readonly RecognitionService _service;

    public RecognitionServiceTests()
    {
        _accountSet = _db.AddAccountSet("测试账套");
        _invoices = new InvoiceRepository(_db.Context);
        _service = new RecognitionService(
            new AccountSetRepository(_db.Context),
            _invoices,
            NullLogger<RecognitionService>.Instance);
    }

    public void Dispose() => _db.Dispose();

    // ─── 查重 ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task Check_ExistingInvoiceNo_ReturnsIt()
    {
        await SeedInvoice(InvoiceDirection.Purchase, "2531700001");

        var res = await _service.CheckAsync(_accountSet.Id, new RecognitionCheckRequest
        {
            Direction = 2,
            InvoiceNos = ["2531700001", "9999999999"],
        });

        Assert.Single(res.ExistingInvoiceNos);
        Assert.Contains("2531700001", res.ExistingInvoiceNos);
    }

    [Fact]
    public async Task Check_NormalizesFullWidth_Digits()
    {
        await SeedInvoice(InvoiceDirection.Purchase, "12345678");

        var res = await _service.CheckAsync(_accountSet.Id, new RecognitionCheckRequest
        {
            Direction = 2,
            InvoiceNos = ["１２３４５６７８"],
        });

        Assert.Contains("12345678", res.ExistingInvoiceNos);
    }

    [Fact]
    public async Task Check_WrongDirection_NotFound()
    {
        await SeedInvoice(InvoiceDirection.Sales, "10001");

        var res = await _service.CheckAsync(_accountSet.Id, new RecognitionCheckRequest
        {
            Direction = 2,
            InvoiceNos = ["10001"],
        });

        Assert.Empty(res.ExistingInvoiceNos);
    }

    // ─── 确认导入 ──────────────────────────────────────────────────────────

    [Fact]
    public async Task Confirm_Purchase_CorrectParty_CreatesInvoice()
    {
        SetTaxpayer("BUYERTAX001");

        var res = await _service.ConfirmAsync(_accountSet.Id, new RecognitionConfirmRequest
        {
            Direction = 2,
            Items = [BuildItem(
                invoiceNo: "INV20260101",
                buyer: ("测试购买方", "BUYERTAX001"),
                seller: ("测试销售方", "SELLERTAX002"),
                totals: ("100.00", "13.00", "113.00"),
                lines: [("办公用品", "100.00", "13", "13.00")])],
        });

        Assert.Single(res.Results);
        Assert.Equal("created", res.Results[0].Status);
        Assert.NotNull(res.Results[0].InvoiceId);

        var stored = await _invoices.GetRangeAsync(_accountSet.Id, InvoiceDirection.Purchase);
        Assert.Single(stored);
        Assert.Equal("INV20260101", stored[0].InvoiceNo);
        Assert.Equal("测试销售方", stored[0].PartnerName);
        Assert.Equal("文件识别", stored[0].Source);
    }

    [Fact]
    public async Task Confirm_DuplicateInvoiceNo_ReturnsDuplicate()
    {
        SetTaxpayer("BUYERTAX001");
        await SeedInvoice(InvoiceDirection.Purchase, "DUP001");

        var res = await _service.ConfirmAsync(_accountSet.Id, new RecognitionConfirmRequest
        {
            Direction = 2,
            Items = [BuildItem(
                invoiceNo: "DUP001",
                buyer: ("购买方", "BUYERTAX001"),
                seller: ("销售方", "SELLER001"),
                totals: ("50.00", "6.50", "56.50"),
                lines: [("服务", "50.00", "13", "6.50")])],
        });

        Assert.Equal("duplicate", res.Results[0].Status);
    }

    [Fact]
    public async Task Confirm_TaxpayerMismatch_Rejected()
    {
        SetTaxpayer("OURTAX001");

        var res = await _service.ConfirmAsync(_accountSet.Id, new RecognitionConfirmRequest
        {
            Direction = 2,
            Items = [BuildItem(
                invoiceNo: "MISMATCH001",
                buyer: ("无关方", "THEIRTAX999"),
                seller: ("销售方", "SELLER001"),
                totals: ("100.00", "13.00", "113.00"),
                lines: [("商品", "100.00", "13", "13.00")])],
        });

        Assert.Equal("rejected", res.Results[0].Status);
        Assert.Contains(res.Results[0].Issues, x => x.Code == "TAXPAYER_MISMATCH");
    }

    [Fact]
    public async Task Confirm_MissingTaxpayer_NumberRequiresConfirmation()
    {
        SetTaxpayer("OURTAX001");

        var res = await _service.ConfirmAsync(_accountSet.Id, new RecognitionConfirmRequest
        {
            Direction = 2,
            Items = [BuildItem(
                invoiceNo: "NOTAX001",
                buyer: ("购买方", null),
                seller: ("销售方", null),
                totals: ("100.00", "13.00", "113.00"),
                lines: [("商品", "100.00", "13", "13.00")])],
        });

        Assert.Equal("rejected", res.Results[0].Status);
        Assert.Contains(res.Results[0].Issues, x => x.Code == "CONFIRMATION_REQUIRED");
    }

    [Fact]
    public async Task Confirm_NoAccountTaxpayer_CreatesWithoutConfirmation()
    {
        // 账套未设置纳税人识别号：不做主体对碰、不设确认闸门，直接放行（2026-12-23 定）。
        var res = await _service.ConfirmAsync(_accountSet.Id, new RecognitionConfirmRequest
        {
            Direction = 2,
            Items = [BuildItem(
                invoiceNo: "NOTAXGATE1",
                buyer: ("测试购买方", "BUYERTAX001"),
                seller: ("测试销售方", "SELLERTAX002"),
                totals: ("100.00", "13.00", "113.00"),
                lines: [("商品", "100.00", "13", "13.00")])],
        });

        Assert.Equal("created", res.Results[0].Status);
    }

    [Fact]
    public async Task Confirm_TotalMismatch_Rejected()
    {
        SetTaxpayer("BUYERTAX001");

        var res = await _service.ConfirmAsync(_accountSet.Id, new RecognitionConfirmRequest
        {
            Direction = 2,
            Items = [BuildItem(
                invoiceNo: "BADTOTAL001",
                buyer: ("购买方", "BUYERTAX001"),
                seller: ("销售方", "SELLER001"),
                totals: ("100.00", "13.00", "113.00"),
                lines: [("商品A", "60.00", "13", "7.80"), ("商品B", "30.00", "13", "3.90")])],
        });

        Assert.Equal("rejected", res.Results[0].Status);
        Assert.Contains(res.Results[0].Issues, x => x.Code == "TOTAL_MISMATCH");
    }

    [Fact]
    public async Task Confirm_TaxRounding_WithinTolerance_CreatesWithConfirmation()
    {
        SetTaxpayer("BUYERTAX001");

        // 3 行，每行税额独立四舍五入后 Σ=13.01，票面=13.00，差 0.01 ≤ 容差 0.03
        var res = await _service.ConfirmAsync(_accountSet.Id, new RecognitionConfirmRequest
        {
            Direction = 2,
            Items = [BuildItem(
                invoiceNo: "ROUND001",
                buyer: ("购买方", "BUYERTAX001"),
                seller: ("销售方", "SELLER001"),
                totals: ("100.00", "13.00", "113.00"),
                lines: [
                    ("A", "33.33", "13", "4.33"),
                    ("B", "33.33", "13", "4.33"),
                    ("C", "33.34", "13", "4.34"),
                ],
                confirmations: ["taxRounding"])],
        });

        Assert.Equal("created", res.Results[0].Status);
    }

    [Fact]
    public async Task Confirm_LineTaxInconsistentWithRate_Rejected()
    {
        SetTaxpayer("BUYERTAX001");

        // 评审 P0-2：三合计内部一致（100 + 50 = 150），但行税额与金额×税率（100@13% 应为 13.00）严重不符。
        var res = await _service.ConfirmAsync(_accountSet.Id, new RecognitionConfirmRequest
        {
            Direction = 2,
            Items = [BuildItem(
                invoiceNo: "LINETAX01",
                buyer: ("购买方", "BUYERTAX001"),
                seller: ("销售方", "SELLER001"),
                totals: ("100.00", "50.00", "150.00"),
                lines: [("货", "100.00", "13", "50.00")])],
        });

        Assert.Equal("rejected", res.Results[0].Status);
        Assert.Contains(res.Results[0].Issues, x => x.Code == "INVALID_LINE" && x.Field == "lines[0].taxAmount");
        Assert.Empty(_db.Context.Invoices);
    }

    [Fact]
    public async Task Confirm_LineTaxOneCentOff_RequiresConfirmationThenCreates()
    {
        SetTaxpayer("BUYERTAX001");

        // 行税额与金额×税率差 1 分（100@13% = 13.00，票面 13.01），票面原值优先：未确认拒绝，带 taxRounding 通过。
        var item = new Func<string[], RecognitionInvoiceItem>(confirms => BuildItem(
            invoiceNo: "LINECENT01",
            buyer: ("购买方", "BUYERTAX001"),
            seller: ("销售方", "SELLER001"),
            totals: ("100.00", "13.01", "113.01"),
            lines: [("货", "100.00", "13", "13.01")],
            confirmations: confirms));

        var unconfirmed = await _service.ConfirmAsync(_accountSet.Id, new RecognitionConfirmRequest
        {
            Direction = 2,
            Items = [item([])],
        });
        Assert.Equal("rejected", unconfirmed.Results[0].Status);
        Assert.Contains(unconfirmed.Results[0].Issues,
            x => x.Code == "CONFIRMATION_REQUIRED" && x.Field == "lines[0].taxAmount");
        Assert.Empty(_db.Context.Invoices);

        var confirmed = await _service.ConfirmAsync(_accountSet.Id, new RecognitionConfirmRequest
        {
            Direction = 2,
            Items = [item(["taxRounding"])],
        });
        Assert.Equal("created", confirmed.Results[0].Status);
    }

    [Fact]
    public async Task Confirm_RateZeroWithNonzeroTax_Rejected()
    {
        SetTaxpayer("BUYERTAX001");

        var res = await _service.ConfirmAsync(_accountSet.Id, new RecognitionConfirmRequest
        {
            Direction = 2,
            Items = [BuildItem(
                invoiceNo: "ZERO01",
                buyer: ("购买方", "BUYERTAX001"),
                seller: ("销售方", "SELLER001"),
                totals: ("100.00", "5.00", "105.00"),
                lines: [("免税货", "100.00", "0", "5.00")])],
        });

        Assert.Equal("rejected", res.Results[0].Status);
        Assert.Contains(res.Results[0].Issues, x => x.Code == "INVALID_LINE" && x.Field == "lines[0].taxAmount");
    }

    [Fact]
    public async Task Confirm_BothPartiesMatchOwnTaxNo_Rejected()
    {
        SetTaxpayer("SAMETAX99");

        // 购销双方税号同时命中账套税号：无法判定主体，拒绝转人工。
        var res = await _service.ConfirmAsync(_accountSet.Id, new RecognitionConfirmRequest
        {
            Direction = 2,
            Items = [BuildItem(
                invoiceNo: "BOTH001",
                buyer: ("购买方", "SAMETAX99"),
                seller: ("销售方", "SAMETAX99"),
                totals: ("100.00", "13.00", "113.00"),
                lines: [("货", "100.00", "13", "13.00")])],
        });

        Assert.Equal("rejected", res.Results[0].Status);
        Assert.Contains(res.Results[0].Issues, x => x.Code == "TAXPAYER_MISMATCH");
    }

    [Fact]
    public async Task Confirm_UnsupportedType_Rejected()
    {
        SetTaxpayer("BUYERTAX001");

        var res = await _service.ConfirmAsync(_accountSet.Id, new RecognitionConfirmRequest
        {
            Direction = 2,
            Items = [BuildItem(
                invoiceNo: "UNINV001",
                buyer: ("购买方", "BUYERTAX001"),
                seller: ("销售方", "SELLER001"),
                totals: ("100.00", "0.00", "100.00"),
                lines: [("商品", "100.00", "0", "0.00")],
                invoiceType: "未开具发票")],
        });

        Assert.Equal("rejected", res.Results[0].Status);
        Assert.Contains(res.Results[0].Issues, x => x.Code == "UNSUPPORTED_TYPE");
    }

    [Fact]
    public async Task Confirm_BatchMix_GoodAndDuplicateAndBad()
    {
        SetTaxpayer("BUYERTAX001");
        await SeedInvoice(InvoiceDirection.Purchase, "EXIST001");

        var res = await _service.ConfirmAsync(_accountSet.Id, new RecognitionConfirmRequest
        {
            Direction = 2,
            Items =
            [
                BuildItem(clientId: "c1", invoiceNo: "NEW001",
                    buyer: ("购买方", "BUYERTAX001"), seller: ("销售方", "S1"),
                    totals: ("10.00", "1.30", "11.30"), lines: [("货", "10.00", "13", "1.30")]),
                BuildItem(clientId: "c2", invoiceNo: "EXIST001",
                    buyer: ("购买方", "BUYERTAX001"), seller: ("销售方", "S2"),
                    totals: ("20.00", "2.60", "22.60"), lines: [("货", "20.00", "13", "2.60")]),
                BuildItem(clientId: "c3", invoiceNo: "BAD001",
                    buyer: ("购买方", "OTHER999"), seller: ("销售方", "S3"),
                    totals: ("30.00", "3.90", "33.90"), lines: [("货", "30.00", "13", "3.90")]),
            ],
        });

        Assert.Equal(3, res.Results.Count);
        Assert.Equal("created", res.Results[0].Status);
        Assert.Equal("duplicate", res.Results[1].Status);
        Assert.Equal("rejected", res.Results[2].Status);
    }

    [Fact]
    public async Task Confirm_InvalidDirection_Throws()
    {
        await Assert.ThrowsAsync<InvoiceException>(
            () => _service.ConfirmAsync(_accountSet.Id, new RecognitionConfirmRequest
            {
                Direction = 99,
                Items = [BuildItem(invoiceNo: "X", buyer: ("买", "T"), seller: ("卖", "T"),
                    totals: ("1.00", "0.00", "1.00"), lines: [("货", "1.00", "0", "0.00")])],
            }));
    }

    // ─── NormalizeInvoiceNo ───────────────────────────────────────────────

    [Theory]
    [InlineData(" 12345678 ", "12345678")]
    [InlineData("０１２３４５６７８９", "0123456789")]
    [InlineData("aB-3!x", "AB3X")]
    [InlineData("", "")]
    public void NormalizeInvoiceNo_Works(string input, string expected)
    {
        Assert.Equal(expected, RecognitionService.NormalizeInvoiceNo(input));
    }

    // ─── 辅助 ──────────────────────────────────────────────────────────────

    private void SetTaxpayer(string taxNo)
    {
        _accountSet.UpdateTaxInfo(taxNo, 13m, 25m);
        _db.Context.SaveChanges();
    }

    private async Task SeedInvoice(InvoiceDirection direction, string invoiceNo)
    {
        var inv = Invoice.Create(_accountSet.Id, direction, "增值税专用发票",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1), invoiceNo, "客户", null, "手工新增", null);
        inv.ReplaceLines([new Invoice.LineDraft("商品", 100m, 13m, 13m)]);
        await _invoices.AddAsync(inv);
        await _invoices.SaveChangesAsync();
    }

    private static RecognitionInvoiceItem BuildItem(
        string clientId = "test-1",
        string invoiceNo = "TEST001",
        string invoiceType = "增值税专用发票",
        (string name, string? taxNo) buyer = default,
        (string name, string? taxNo) seller = default,
        (string amount, string tax, string withTax) totals = default,
        (string goodsName, string amount, string taxRate, string taxAmount)[] lines = null!,
        string[] confirmations = null!)
    {
        buyer = buyer == default ? ("购买方", "BUYERTAX") : buyer;
        seller = seller == default ? ("销售方", "SELLERTAX") : seller;
        totals = totals == default ? ("100.00", "13.00", "113.00") : totals;
        lines ??= [("商品", totals.amount, "13", totals.tax)];
        confirmations ??= [];

        return new RecognitionInvoiceItem
        {
            ClientId = clientId,
            Format = "xml",
            InvoiceType = invoiceType,
            InvoiceCode = null,
            InvoiceNo = invoiceNo,
            IssueDate = new DateOnly(2026, 1, 1),
            InputDate = new DateOnly(2026, 1, 1),
            Buyer = new PartyDto { Name = buyer.name, TaxNo = buyer.taxNo },
            Seller = new PartyDto { Name = seller.name, TaxNo = seller.taxNo },
            Totals = new TotalsDto { Amount = totals.amount, TaxAmount = totals.tax, WithTax = totals.withTax },
            Lines = lines.Select(l => new RecognitionLineItem
            {
                GoodsName = l.goodsName,
                Amount = l.amount,
                TaxRate = l.taxRate,
                TaxAmount = l.taxAmount,
            }).ToList(),
            Confirmations = confirmations,
            Remark = null,
        };
    }
}
