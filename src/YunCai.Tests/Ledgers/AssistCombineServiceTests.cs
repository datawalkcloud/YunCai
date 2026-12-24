using YunCai.Modules.Accounting.Application;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Assist.Domain;
using YunCai.Modules.Assist.Infrastructure;
using YunCai.Modules.Ledgers.Application;
using YunCai.Modules.Ledgers.Infrastructure;
using YunCai.Modules.Vouchers.Domain;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Ledgers;

/// <summary>
/// 核算项目组合表口径测试：一行一个「主档案 × 次档案」，列期初 / 本期 / 期末的借贷两栏。
/// 断言盯住三件容易写错的事——期初只取起始日之前已过账分录的净额（与科目余额表同口径，
/// 只在输出层按正负拆回借贷）、一条分录在同维度挂多个档案时按笛卡尔组合重复计入、
/// 以及「显示科目」「显示主辅助类别合计」两个开关各自的行形态。
/// </summary>
public sealed class AssistCombineServiceTests : IDisposable
{
    private static readonly DateOnly Jan1 = new(2026, 1, 1);
    private static readonly DateOnly Jan31 = new(2026, 1, 31);
    private static readonly DateOnly Feb1 = new(2026, 2, 1);
    private static readonly DateOnly Feb28 = new(2026, 2, 28);

    private readonly LedgerHarness _h = new();
    private readonly AssistLedgerService _service;
    private readonly Account _cash;
    private readonly Account _ar;
    private readonly Account _arA;
    private readonly Account _arB;
    private readonly Account _revenue;
    private readonly AssistItem _custA;
    private readonly AssistItem _custB;
    private readonly AssistItem _vendorA;
    private readonly AssistItem _vendorB;

    public AssistCombineServiceTests()
    {
        // 期初要回查起始日之前的分录，走的是 ILedgerSource 直连查询，不经装载器，故与生产注册一样注入真实实现。
        _service = new AssistLedgerService(_h.NewFactory(), new LedgerSource(_h.Context));
        _cash = _h.AddAccount("1001", "库存现金", AccountCategory.Asset, BalanceDirection.Debit);
        _ar = _h.AddAccount("1122", "应收账款", AccountCategory.Asset, BalanceDirection.Debit);
        _arA = _h.AddChild(_ar, "112201", "应收账款—甲");
        _arB = _h.AddChild(_ar, "112202", "应收账款—乙");
        _revenue = _h.AddAccount("6001", "主营业务收入", AccountCategory.ProfitAndLoss, BalanceDirection.Credit);
        _custA = _h.AddAssistItem(AssistType.Customer, "0001", "甲公司");
        _custB = _h.AddAssistItem(AssistType.Customer, "0002", "乙公司");
        _vendorA = _h.AddAssistItem(AssistType.Vendor, "1001", "丙工厂");
        _vendorB = _h.AddAssistItem(AssistType.Vendor, "1002", "丁工厂");
    }

    public void Dispose() => _h.Dispose();

    private Task<AssistCombineDto> GetAsync(DateOnly start, DateOnly end, bool showAccount = false, bool showPrimaryTotal = false, bool showQty = false)
        => _service.GetCombineAsync(_h.AccountSet.Id, new LedgerQueryOptions
        {
            StartDate = start,
            EndDate = end,
            AssistType = AssistType.Customer,
            SecondaryAssistType = AssistType.Vendor,
            ShowAccount = showAccount,
            ShowPrimaryTotal = showPrimaryTotal,
            ShowQtyAmount = showQty,
        });

    private AssistRef Customer(AssistItem item) => _h.Ref(AssistType.Customer, item);

    private AssistRef Vendor(AssistItem item) => _h.Ref(AssistType.Vendor, item);

    [Fact]
    public async Task GetCombineAsync_RangeStartingLaterMonth_RollsPriorPairsIntoOpening()
    {
        // 1 月：甲公司 × 丙工厂 借 1000、乙公司 × 丙工厂 贷 400；查 2 月 ⇒ 两笔都落到期初
        _h.AddVoucher(new DateOnly(2026, 1, 10), VoucherStatus.Posted,
            _h.Entry("赊销", _arA.Id, 1000m, 0m, Customer(_custA), Vendor(_vendorA)),
            _h.Entry("赊销", _revenue.Id, 0m, 1000m));
        _h.AddVoucher(new DateOnly(2026, 1, 20), VoucherStatus.Posted,
            _h.Entry("收到乙公司货款", _cash.Id, 400m, 0m),
            // 贷方挂在乙公司 × 丙工厂上：净额为负 ⇒ 输出层拆进贷方两栏
            _h.Entry("收到乙公司货款", _arA.Id, 0m, 400m, Customer(_custB), Vendor(_vendorA)));
        // 草稿不入账：即使同时挂了两类档案也不该出现在组合表
        _h.AddVoucher(new DateOnly(2026, 1, 25), VoucherStatus.Draft,
            _h.Entry("草稿赊销", _arB.Id, 999m, 0m, Customer(_custB), Vendor(_vendorB)),
            _h.Entry("草稿赊销", _revenue.Id, 0m, 999m));

        var dto = await GetAsync(Feb1, Feb28);

        Assert.Equal("客户", dto.AssistTypeText);
        Assert.Equal("供应商", dto.SecondaryAssistTypeText);
        // 只过期初、本期无发生额的对照样出行；按主档案编码排序，乙公司的贷方落在贷栏
        Assert.Equal(["0001", "0002"], dto.Rows.Select(r => r.PrimaryCode).ToArray());
        var debit = dto.Rows[0];
        Assert.Equal(1000m, debit.OpeningDebit);
        Assert.Equal(0m, debit.OpeningCredit);
        Assert.Equal(0m, debit.PeriodDebit);
        Assert.Equal(1000m, debit.EndingDebit);
        var credit = dto.Rows[1];
        Assert.Equal(0m, credit.OpeningDebit);
        Assert.Equal(400m, credit.OpeningCredit);
        Assert.Equal(0m, credit.EndingDebit);
        Assert.Equal(400m, credit.EndingCredit);
        Assert.Equal(1000m, dto.TotalOpeningDebit);
        Assert.Equal(400m, dto.TotalOpeningCredit);
        Assert.Equal(0m, dto.TotalPeriodDebit);
    }

    [Fact]
    public async Task GetCombineAsync_SameEntryWithSeveralPrimaries_CountsEachPairInFull()
    {
        // 一笔分录同时挂两个客户 × 一个供应商 ⇒ 两个组合各计全额，脚注合计按明细行显示值累加
        _h.AddVoucher(new DateOnly(2026, 1, 10), VoucherStatus.Posted,
            _h.Entry("共同赊销", _arA.Id, 600m, 0m, Customer(_custA), Customer(_custB), Vendor(_vendorA)),
            _h.Entry("共同赊销", _revenue.Id, 0m, 600m));

        var dto = await GetAsync(Jan1, Jan31);

        Assert.Equal(["0001", "0002"], dto.Rows.Select(r => r.PrimaryCode).ToArray());
        Assert.Equal([600m, 600m], dto.Rows.Select(r => r.PeriodDebit).ToArray());
        Assert.Equal(1200m, dto.TotalPeriodDebit);
        Assert.Equal(1200m, dto.TotalEndingDebit);
    }

    [Fact]
    public async Task GetCombineAsync_ShowAccount_SplitsOnePairIntoPerAccountRows()
    {
        // 同一组合挂在两个明细科目上：默认并成一行（发生额相加，不能被后一个科目覆盖）
        _h.AddVoucher(new DateOnly(2026, 1, 10), VoucherStatus.Posted,
            _h.Entry("甲科目赊销", _arA.Id, 300m, 0m, Customer(_custA), Vendor(_vendorA)),
            _h.Entry("甲科目赊销", _revenue.Id, 0m, 300m));
        _h.AddVoucher(new DateOnly(2026, 1, 20), VoucherStatus.Posted,
            _h.Entry("乙科目赊销", _arB.Id, 200m, 0m, Customer(_custA), Vendor(_vendorA)),
            _h.Entry("乙科目赊销", _revenue.Id, 0m, 200m));

        var merged = Assert.Single((await GetAsync(Jan1, Jan31)).Rows);
        Assert.Equal(500m, merged.PeriodDebit);
        Assert.Null(merged.AccountCode);

        var split = await GetAsync(Jan1, Jan31, showAccount: true);
        Assert.Equal("112201,112202", string.Join(",", split.Rows.Select(r => r.AccountCode)));
        Assert.Equal([300m, 200m], split.Rows.Select(r => r.PeriodDebit).ToArray());
        // 拆行只改行粒度，总计不变
        Assert.Equal(500m, split.TotalPeriodDebit);
    }

    [Fact]
    public async Task GetCombineAsync_ShowPrimaryTotal_AppendsTotalRowAfterEachPrimary()
    {
        _h.AddVoucher(new DateOnly(2026, 1, 10), VoucherStatus.Posted,
            _h.Entry("对丙工厂", _arA.Id, 600m, 0m, Customer(_custA), Vendor(_vendorA)),
            _h.Entry("对丙工厂", _revenue.Id, 0m, 600m));
        _h.AddVoucher(new DateOnly(2026, 1, 15), VoucherStatus.Posted,
            _h.Entry("对丁工厂", _arA.Id, 400m, 0m, Customer(_custA), Vendor(_vendorB)),
            _h.Entry("对丁工厂", _revenue.Id, 0m, 400m));
        _h.AddVoucher(new DateOnly(2026, 1, 20), VoucherStatus.Posted,
            _h.Entry("乙公司", _arA.Id, 100m, 0m, Customer(_custB), Vendor(_vendorA)),
            _h.Entry("乙公司", _revenue.Id, 0m, 100m));

        var plain = await GetAsync(Jan1, Jan31);
        Assert.Equal(3, plain.Rows.Count);

        var dto = await GetAsync(Jan1, Jan31, showPrimaryTotal: true);
        // 明细按主档案连续排列，甲公司之后插一条合计行，乙公司之后再来一条
        Assert.Equal([0, 0, 1, 0, 1], dto.Rows.Select(r => (int)r.Kind).ToArray());
        var total = dto.Rows[2];
        Assert.Equal("0001", total.PrimaryCode);
        Assert.Equal("合计", total.SecondaryName);
        Assert.Null(total.SecondaryCode);
        Assert.Equal(1000m, total.PeriodDebit);
        Assert.Equal(1000m, total.EndingDebit);
        // 脚注总计只累加明细行，合计行不重复计入
        Assert.Equal(1100m, dto.TotalPeriodDebit);
    }

    [Fact]
    public async Task GetCombineAsync_MissingSecondaryType_ThrowsChineseHint()
    {
        var error = await Assert.ThrowsAsync<LedgerException>(() => _service.GetCombineAsync(
            _h.AccountSet.Id,
            new LedgerQueryOptions { StartDate = Jan1, EndDate = Jan31, AssistType = AssistType.Customer }));

        Assert.Equal("组合表需要同时指定主、次两个辅助核算类别。", error.Message);
    }

    [Fact]
    public async Task GetCombineAsync_ShowQtyAmount_PopulatesPairQuantity()
    {
        _h.AddVoucher(Feb1, VoucherStatus.Posted,
            _h.QtyEntry("甲向丙采购", _arA.Id, 3000m, 0m, 100m, 30m, Customer(_custA), Vendor(_vendorA)),
            _h.Entry("甲向丙采购", _revenue.Id, 0m, 3000m));
        _h.AddVoucher(new DateOnly(2026, 2, 10), VoucherStatus.Posted,
            _h.QtyEntry("退回", _arA.Id, 0m, 900m, 30m, 30m, Customer(_custA), Vendor(_vendorA)),
            _h.Entry("退回", _revenue.Id, 900m, 0m));

        var dto = await GetAsync(Feb1, Feb28, showQty: true);
        var row = Assert.Single(dto.Rows);
        Assert.True(dto.ShowQtyAmount);
        Assert.Equal(100m, row.PeriodInQty);
        Assert.Equal(30m, row.PeriodOutQty);
        Assert.Equal(0m, row.OpeningQty);
        Assert.Equal(70m, row.EndingQty);

        // 未开启时数量列保持为 0，不影响既有口径。
        var plain = Assert.Single((await GetAsync(Feb1, Feb28)).Rows);
        Assert.Equal(0m, plain.EndingQty);
    }

    [Fact]
    public async Task GetSubsidiaryAsync_ItemWithOnlyAssistOpening_NoVoucher_StillAppears()
    {
        // 场景回归：辅助核算科目在期初页把余额拆到「甲公司 500」，2 月一张凭证都没挂甲公司——
        // 核算项目明细账必须仍把甲公司列出来（期初行 + 期末行），不能因区间内无分录而整段消失。
        var ar = _h.AddAccount("1123", "应收账款（仅期初）", AccountCategory.Asset, BalanceDirection.Debit);

        // 打开账套与客户维度的辅助核算总开关；再给科目挂上「客户」必填。
        var trackedSet = _h.Context.AccountSets.Find(_h.AccountSet.Id)
            ?? throw new InvalidOperationException("前置：账套应先入库。");
        trackedSet.SetEnabledAssistTypes([AssistType.Customer]);
        var trackedAcc = _h.Context.Accounts.Find(ar.Id)
            ?? throw new InvalidOperationException("前置：应收账款科目应先入库。");
        trackedAcc.SetAssistTypes([(AssistType.Customer, true)]);
        _h.Context.SaveChanges();
        _h.DetachAll();

        // 通过期初服务把 500 拆到「客户 甲公司」；不建任何凭证。
        var openingService = new OpeningBalanceService(
            new AccountSetRepository(_h.Context),
            new AccountRepository(_h.Context),
            null,
            new AssistItemRepository(_h.Context));
        await openingService.SaveAsync(_h.AccountSet.Id, new SaveOpeningBalancesRequest
        {
            Items = [new OpeningBalanceItem
            {
                AccountId = ar.Id,
                AssistLines = [new OpeningAssistLineInput
                {
                    CurrencyId = Guid.Empty,
                    Assists = [new AssistRefDto { Type = (int)AssistType.Customer, ItemId = _custA.Id }],
                    Amount = 500m,
                }],
            }],
        });
        _h.DetachAll();

        var dto = await _service.GetSubsidiaryAsync(_h.AccountSet.Id, new LedgerQueryOptions
        {
            StartDate = Feb1,
            EndDate = Feb28,
            AssistType = AssistType.Customer,
        });

        // 该科目在明细账里必须成段；档案段以「甲公司」为唯一条目——纯期初无凭证也要出现。
        var section = Assert.Single(dto.Accounts, a => a.Code == ar.Code);
        var item = Assert.Single(section.Items, i => i.Code == _custA.Code);
        // 区间内无任何分录：借贷发生合计为零；Rows 至少含「期初余额」与「期末余额」两行（此处只锁存在性，
        // 具体字段与「明细账」同口径，见 SubsidiaryLedgerService 的既有测试）。
        Assert.Equal(0m, item.TotalDebit);
        Assert.Equal(0m, item.TotalCredit);
        Assert.NotEmpty(item.Rows);
    }
}
