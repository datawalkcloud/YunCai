using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Ledgers.Application;
using YunCai.Modules.Reports.Application;
using YunCai.Modules.Vouchers.Domain;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Reports;

/// <summary>
/// 科目余额表 <see cref="TrialBalanceService"/> 的口径测试——它是账簿侧最常被引用的一张表，
/// 三条核心口径都在这里落地（AGENTS.md「领域须知」/ 设计文档 §0）：
/// 只统计已过账凭证；查询区间归一到自然月；内部按「借 - 贷」净额累计，只在输出层拆回借/贷两栏。
/// 另附试算平衡不变式：每张凭证借贷平衡且期初经校验 ⇒ 期初合计、本期合计、期末合计三组恒借贷相等。
/// </summary>
public sealed class TrialBalanceServiceTests : IDisposable
{
    private readonly LedgerHarness _h = new();
    private readonly TrialBalanceService _service;
    private readonly Account _cash;
    private readonly Account _payable;
    private readonly Account _revenue;
    private readonly Account _expense;

    public TrialBalanceServiceTests()
    {
        _service = new TrialBalanceService(_h.NewFactory());
        _cash = _h.AddAccount("1001", "库存现金", AccountCategory.Asset, BalanceDirection.Debit);
        _payable = _h.AddAccount("2101", "应付账款", AccountCategory.Liability, BalanceDirection.Credit);
        _revenue = _h.AddAccount("6001", "主营业务收入", AccountCategory.ProfitAndLoss, BalanceDirection.Credit);
        _expense = _h.AddAccount("6602", "管理费用", AccountCategory.ProfitAndLoss, BalanceDirection.Debit);
    }

    public void Dispose() => _h.Dispose();

    private TrialBalanceRowDto Row(TrialBalanceDto dto, string code)
        => dto.Rows.Single(r => r.Code == code);

    [Fact]
    public async Task GetAsync_ChildNameOmitsExplicitParentPrefix()
    {
        var prefixed = _h.AddChild(_expense, "6602001", "管理费用-办公费", opening: 3m);
        var unchanged = _h.AddChild(_expense, "6602002", "管理费用调整", opening: 5m);
        var dto = await _service.GetAsync(_h.AccountSet.Id, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31));

        Assert.Equal("办公费", Row(dto, prefixed.Code).Name);
        Assert.Equal("管理费用调整", Row(dto, unchanged.Code).Name);
        Assert.Equal("6602", Row(dto, prefixed.Code).ParentCode);
    }

    [Fact]
    public async Task GetAsync_UnpostedVouchers_AreAbsentFromBalances()
    {
        _h.AddVoucher(new DateOnly(2026, 3, 5), VoucherStatus.Draft,
            _h.Entry("草稿", _cash.Id, 8_000m, 0m), _h.Entry("草稿", _revenue.Id, 0m, 8_000m));
        _h.AddVoucher(new DateOnly(2026, 3, 6), VoucherStatus.Draft,
            _h.Entry("未过账草稿", _cash.Id, 7_000m, 0m), _h.Entry("未过账草稿", _revenue.Id, 0m, 7_000m));
        _h.AddVoucher(new DateOnly(2026, 3, 7), VoucherStatus.Posted,
            _h.Entry("已过账", _cash.Id, 300m, 0m), _h.Entry("已过账", _revenue.Id, 0m, 300m));

        var dto = await _service.GetAsync(_h.AccountSet.Id, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31));

        // 制单后必须审核并过账，余额表才有数字（AGENTS.md 领域须知第一条）
        Assert.Equal(300m, Row(dto, "1001").PeriodDebit);
        Assert.Equal(2, dto.Rows.Count);
    }

    [Fact]
    public async Task GetAsync_UserPicksMidMonth_ReturnsWholeNaturalMonth()
    {
        _h.AddVoucher(new DateOnly(2026, 3, 3), VoucherStatus.Posted,
            _h.Entry("月初三", _cash.Id, 100m, 0m), _h.Entry("月初三", _revenue.Id, 0m, 100m));
        _h.AddVoucher(new DateOnly(2026, 3, 29), VoucherStatus.Posted,
            _h.Entry("月末二十九", _cash.Id, 200m, 0m), _h.Entry("月末二十九", _revenue.Id, 0m, 200m));

        var dto = await _service.GetAsync(_h.AccountSet.Id, new DateOnly(2026, 3, 15), new DateOnly(2026, 3, 20));

        // 用户只选了 3-15~3-20，但期间归一到自然月：月初与月末两张都要在内
        Assert.Equal("2026-03-01", dto.StartDate);
        Assert.Equal("2026-03-31", dto.EndDate);
        Assert.Equal("2026-03-01 至 2026-03-31", dto.PeriodText);
        Assert.Equal(300m, Row(dto, "1001").PeriodDebit);
    }

    [Fact]
    public async Task GetAsync_CreditBalance_SplitIntoCreditColumnOnly()
    {
        _h.AddVoucher(new DateOnly(2026, 3, 10), VoucherStatus.Posted,
            _h.Entry("赊购", _cash.Id, 500m, 0m), _h.Entry("赊购", _payable.Id, 0m, 500m));

        var dto = await _service.GetAsync(_h.AccountSet.Id, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31));
        var payable = Row(dto, "2101");

        // 净额 -500 只在输出层拆回贷方，期初/期末两栏都不得出现借方数
        Assert.Equal(0m, payable.PeriodDebit);
        Assert.Equal(500m, payable.PeriodCredit);
        Assert.Equal(0m, payable.EndingDebit);
        Assert.Equal(500m, payable.EndingCredit);
        Assert.Equal(0m, payable.OpeningCredit);
    }

    [Fact]
    public async Task GetAsync_EveryRow_SatisfiesEndingEqualsOpeningPlusPeriodNet()
    {
        var bank = _h.AddAccount("1002", "银行存款", AccountCategory.Asset, BalanceDirection.Debit, opening: 1_000m);
        _h.AddVoucher(new DateOnly(2026, 3, 10), VoucherStatus.Posted,
            _h.Entry("现金存银行", _cash.Id, 400m, 0m), _h.Entry("现金存银行", bank.Id, 0m, 400m));

        var dto = await _service.GetAsync(_h.AccountSet.Id, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31));

        Assert.NotEmpty(dto.Rows);
        foreach (var row in dto.Rows)
        {
            var openingNet = row.OpeningDebit - row.OpeningCredit;
            var periodNet = row.PeriodDebit - row.PeriodCredit;
            Assert.Equal(openingNet + periodNet, row.EndingDebit - row.EndingCredit);
        }
    }

    [Fact]
    public async Task GetAsync_TrialBalanceHolds_OnOpeningPeriodAndEndingTotals()
    {
        // 期初本身平衡（银行存款借 2_000 = 实收资本贷 2_000），本期每张凭证借贷平衡
        var bank = _h.AddAccount("1002", "银行存款", AccountCategory.Asset, BalanceDirection.Debit, opening: 2_000m);
        _h.AddAccount("3001", "实收资本", AccountCategory.Equity, BalanceDirection.Credit, opening: 2_000m);

        _h.AddVoucher(new DateOnly(2026, 3, 10), VoucherStatus.Posted,
            _h.Entry("支付办公费", _expense.Id, 600m, 0m), _h.Entry("支付办公费", bank.Id, 0m, 600m));
        _h.AddVoucher(new DateOnly(2026, 3, 20), VoucherStatus.Posted,
            _h.Entry("收到货款", bank.Id, 1_500m, 0m), _h.Entry("收到货款", _revenue.Id, 0m, 1_500m));

        var dto = await _service.GetAsync(_h.AccountSet.Id, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31));

        // 上级行已含下级合计，试算平衡只取一级科目累加
        var roots = dto.Rows.Where(r => r.ParentCode is null).ToList();
        Assert.Equal(roots.Sum(r => r.OpeningDebit), roots.Sum(r => r.OpeningCredit));
        Assert.Equal(roots.Sum(r => r.PeriodDebit), roots.Sum(r => r.PeriodCredit));
        Assert.Equal(roots.Sum(r => r.EndingDebit), roots.Sum(r => r.EndingCredit));
        // 数字本身也要对得上：期末银行存款 2_000 - 600 + 1_500 = 2_900（借方）
        Assert.Equal(2_900m, Row(dto, "1002").EndingDebit);
    }

    [Fact]
    public async Task GetAsync_AccountWithNoBalanceAndNoActivity_IsNotListed()
    {
        var idle = _h.AddAccount("1122", "应收账款", AccountCategory.Asset, BalanceDirection.Debit);
        _h.AddVoucher(new DateOnly(2026, 3, 10), VoucherStatus.Posted,
            _h.Entry("收现", _cash.Id, 10m, 0m), _h.Entry("收现", _revenue.Id, 0m, 10m));

        var dto = await _service.GetAsync(_h.AccountSet.Id, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31));

        Assert.DoesNotContain(idle.Code, dto.Rows.Select(r => r.Code));
        Assert.Equal(2, dto.Rows.Count);
    }

    [Fact]
    public async Task GetAsync_UsedEarlierThisYear_ListedAsBlankRowInLaterMonth()
    {
        // 一月挂上、二月冲回：管理费用本年用过但本期（三月）分文未动、余额为零
        _h.AddVoucher(new DateOnly(2026, 1, 10), VoucherStatus.Posted,
            _h.Entry("一月办公费", _expense.Id, 100m, 0m), _h.Entry("一月办公费", _cash.Id, 0m, 100m));
        _h.AddVoucher(new DateOnly(2026, 2, 10), VoucherStatus.Posted,
            _h.Entry("二月冲回", _cash.Id, 100m, 0m), _h.Entry("二月冲回", _expense.Id, 0m, 100m));
        _h.AddVoucher(new DateOnly(2026, 3, 10), VoucherStatus.Posted,
            _h.Entry("三月收现", _cash.Id, 10m, 0m), _h.Entry("三月收现", _revenue.Id, 0m, 10m));

        var dto = await _service.GetAsync(_h.AccountSet.Id, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31));
        var expense = Row(dto, "6602");

        // 主流代账软件口径：本年用过的科目即使本期空发生也要占一行，不能整行消失
        Assert.Equal(0m, expense.OpeningDebit);
        Assert.Equal(0m, expense.PeriodDebit);
        Assert.Equal(0m, expense.PeriodCredit);
        Assert.Equal(0m, expense.EndingDebit);
    }

    [Fact]
    public async Task GetAsync_ClosedOutExpense_KeepsBothSidesOfPeriodActivity()
    {
        // 生产同款：计提所得税 借 6602 / 贷 2101，期末结转 借 3103 / 贷 6602，科目余额归零但发生额两侧都在
        var profit = _h.AddAccount("3103", "本年利润", AccountCategory.Equity, BalanceDirection.Credit);
        _h.AddVoucher(new DateOnly(2026, 10, 10), VoucherStatus.Posted,
            _h.Entry("计提所得税", _expense.Id, 2.09m, 0m), _h.Entry("计提所得税", _payable.Id, 0m, 2.09m));
        _h.AddVoucher(new DateOnly(2026, 10, 31), VoucherStatus.Posted,
            _h.Entry("期末结转损益", profit.Id, 2.09m, 0m), _h.Entry("期末结转损益", _expense.Id, 0m, 2.09m));

        var dto = await _service.GetAsync(_h.AccountSet.Id, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31));
        var expense = Row(dto, "6602");

        // 发生额两栏按借贷分别累计，不因净额为零而只出一栏
        Assert.Equal(2.09m, expense.PeriodDebit);
        Assert.Equal(2.09m, expense.PeriodCredit);
        Assert.Equal(0m, expense.EndingDebit);
        Assert.Equal(0m, expense.EndingCredit);

        var roots = dto.Rows.Where(r => r.ParentCode is null).ToList();
        Assert.Equal(roots.Sum(r => r.PeriodDebit), roots.Sum(r => r.PeriodCredit));

        // 「余额为0不显示」按字面裁掉这类科目，发生额合计随之少计——默认不勾，勾了要能裁掉
        var hidden = await _service.GetAsync(_h.AccountSet.Id, new LedgerQueryOptions
        {
            StartDate = new DateOnly(2026, 10, 1),
            EndDate = new DateOnly(2026, 10, 31),
            HideZeroBalance = true,
        });
        Assert.DoesNotContain("6602", hidden.Rows.Select(r => r.Code));
    }

    [Fact]
    public async Task GetAsync_RowsOrderedByAccountCode()
    {
        // 用构造函数未占用的号段（1001/2101/6001/6602 已建），且每个都带期初——
        // 无余额又无本期发生额的科目不入表，只有 0 期初的科目会被剔除。
        _h.AddAccount("6401", "主营业务成本", AccountCategory.ProfitAndLoss, BalanceDirection.Debit, opening: 5m);
        _h.AddAccount("1122", "应收账款", AccountCategory.Asset, BalanceDirection.Debit, opening: 5m);
        _h.AddAccount("2202", "应付账款——明细", AccountCategory.Liability, BalanceDirection.Credit, opening: 5m);

        var dto = await _service.GetAsync(_h.AccountSet.Id, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));

        // 建表顺序是 6401→1122→2202（插入序），断言输出按编码升序，说明排序取的是编码而非入库顺序。
        Assert.Equal(["1122", "2202", "6401"], dto.Rows.Select(r => r.Code).ToArray());
    }

    [Fact]
    public async Task GetAsync_PriorPeriodVouchers_AppearAsOpeningNotPeriodActivity()
    {
        _h.AddVoucher(new DateOnly(2026, 1, 15), VoucherStatus.Posted,
            _h.Entry("上年一月", _cash.Id, 700m, 0m), _h.Entry("上年一月", _revenue.Id, 0m, 700m));
        _h.AddVoucher(new DateOnly(2026, 3, 15), VoucherStatus.Posted,
            _h.Entry("本期三月", _cash.Id, 300m, 0m), _h.Entry("本期三月", _revenue.Id, 0m, 300m));

        var dto = await _service.GetAsync(_h.AccountSet.Id, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31));
        var cash = Row(dto, "1001");

        // 1 月那张进期初，不该混进本期发生额
        Assert.Equal(700m, cash.OpeningDebit);
        Assert.Equal(300m, cash.PeriodDebit);
        Assert.Equal(1_000m, cash.EndingDebit);
    }

    [Fact]
    public async Task GetAsync_PeriodStraddlesMonths_CumulativeActivityBothMonths()
    {
        _h.AddVoucher(new DateOnly(2026, 3, 10), VoucherStatus.Posted,
            _h.Entry("三月", _cash.Id, 100m, 0m), _h.Entry("三月", _revenue.Id, 0m, 100m));
        _h.AddVoucher(new DateOnly(2026, 4, 10), VoucherStatus.Posted,
            _h.Entry("四月", _cash.Id, 200m, 0m), _h.Entry("四月", _revenue.Id, 0m, 200m));

        var dto = await _service.GetAsync(_h.AccountSet.Id, new DateOnly(2026, 3, 1), new DateOnly(2026, 4, 30));

        // 跨月查询按区间累计发生额，边界仍归一到自然月
        Assert.Equal("2026-03-01 至 2026-04-30", dto.PeriodText);
        Assert.Equal(300m, Row(dto, "1001").PeriodDebit);
    }

    [Fact]
    public async Task GetAsync_NoDates_DefaultsFromEnabledPeriodToLastVoucherMonth()
    {
        _h.AddVoucher(new DateOnly(2026, 3, 10), VoucherStatus.Posted,
            _h.Entry("只有三月有凭证", _cash.Id, 100m, 0m), _h.Entry("只有三月有凭证", _revenue.Id, 0m, 100m));

        var dto = await _service.GetAsync(_h.AccountSet.Id, null, null);

        // 启用期间 2026-01 起算，末月取最后一张凭证所在月
        Assert.Equal("2026-01-01 至 2026-03-31", dto.PeriodText);
        Assert.Equal(100m, Row(dto, "1001").PeriodDebit);
    }

    [Fact]
    public async Task GetAsync_NonLeafParent_RollsUpChildAmounts()
    {
        var parent = _h.AddAccount("1122", "应收账款", AccountCategory.Asset, BalanceDirection.Debit);
        var child = _h.AddChild(parent, "112201", "甲公司");
        var grandchild = _h.AddChild(child, "11220101", "乙公司");
        _h.AddVoucher(new DateOnly(2026, 3, 10), VoucherStatus.Posted,
            _h.Entry("挂明细", grandchild.Id, 500m, 0m), _h.Entry("挂明细", _revenue.Id, 0m, 500m));

        var dto = await _service.GetAsync(_h.AccountSet.Id, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31));

        // 上级行汇总整棵子树：1122、112201 都没有直接挂账，但凭最末级的 500 也要层层汇总；前端据此挂成树
        var parentRow = Row(dto, "1122");
        Assert.Equal(1, parentRow.Level);
        Assert.Null(parentRow.ParentCode);
        Assert.Equal(500m, parentRow.PeriodDebit);
        Assert.Equal(500m, parentRow.EndingDebit);

        var childRow = Row(dto, "112201");
        Assert.Equal(2, childRow.Level);
        Assert.Equal("1122", childRow.ParentCode);
        Assert.Equal(500m, childRow.PeriodDebit);

        var grandchildRow = Row(dto, "11220101");
        Assert.Equal(3, grandchildRow.Level);
        Assert.Equal("112201", grandchildRow.ParentCode);
        Assert.Equal(500m, grandchildRow.PeriodDebit);
    }

    [Fact]
    public async Task GetAsync_StartAfterEnd_ThrowsChineseHint()
    {
        var error = await Assert.ThrowsAsync<LedgerException>(() =>
            _service.GetAsync(_h.AccountSet.Id, new DateOnly(2026, 5, 31), new DateOnly(2026, 3, 31)));

        Assert.Equal("起始日期不能晚于截止日期。", error.Message);
    }

    [Fact]
    public async Task GetAsync_UnknownAccountSet_ThrowsChineseHint()
    {
        var error = await Assert.ThrowsAsync<LedgerException>(() =>
            _service.GetAsync(Guid.NewGuid(), new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31)));

        Assert.Equal("指定的账套不存在。", error.Message);
    }

    [Fact]
    public async Task GetAsync_ShowQtyAmount_PopulatesQuantityColumns()
    {
        var material = _h.AddAccount("1403", "原材料", AccountCategory.Asset, BalanceDirection.Debit,
            opening: 2000m, quantityUnit: "件", openingQty: 100m);
        _h.AddVoucher(new DateOnly(2026, 3, 5), VoucherStatus.Posted,
            _h.QtyEntry("采购入库", material.Id, 3000m, 0m, 100m, 30m),
            _h.Entry("采购入库", _cash.Id, 0m, 3000m));
        _h.AddVoucher(new DateOnly(2026, 3, 15), VoucherStatus.Posted,
            _h.Entry("生产领用", _expense.Id, 1500m, 0m),
            _h.QtyEntry("生产领用", material.Id, 0m, 1500m, 50m, 30m));

        var dto = await _service.GetAsync(_h.AccountSet.Id, new LedgerQueryOptions
        {
            StartDate = new DateOnly(2026, 3, 1),
            EndDate = new DateOnly(2026, 3, 31),
            ShowQtyAmount = true,
        });

        var row = Row(dto, "1403");
        Assert.True(row.IsQuantityAccounted);
        Assert.Equal("件", row.Unit);
        Assert.Equal(100m, row.OpeningQty);
        Assert.Equal(100m, row.PeriodInQty);
        Assert.Equal(50m, row.PeriodOutQty);
        Assert.Equal(150m, row.EndingQty);
    }

    [Fact]
    public async Task GetAsync_WithoutQtyAmount_QuantityColumnsStayZero()
    {
        var material = _h.AddAccount("1403", "原材料", AccountCategory.Asset, BalanceDirection.Debit,
            opening: 2000m, quantityUnit: "件", openingQty: 100m);
        _h.AddVoucher(new DateOnly(2026, 3, 5), VoucherStatus.Posted,
            _h.QtyEntry("采购入库", material.Id, 3000m, 0m, 100m, 30m),
            _h.Entry("采购入库", _cash.Id, 0m, 3000m));

        var dto = await _service.GetAsync(_h.AccountSet.Id, new LedgerQueryOptions
        {
            StartDate = new DateOnly(2026, 3, 1),
            EndDate = new DateOnly(2026, 3, 31),
            ShowQtyAmount = false,
        });

        var row = Row(dto, "1403");
        Assert.False(row.IsQuantityAccounted);
        Assert.Equal(0m, row.EndingQty);
    }

    [Fact]
    public async Task GetAsync_CurrencyView_SplitsForeignAndLocalAndHidesOtherCurrency()
    {
        // 美元（原币 * 汇率 = 本位币），银行存款外币核算，启用期初 100 美元 = 700 元
        var usd = _h.AddCurrency("USD", "美元", 7m);
        var bank = _h.AddAccount("1002", "银行存款", AccountCategory.Asset, BalanceDirection.Debit, opening: 700m);
        _h.SetForeignOpening(bank, usd, 100m, 7m);

        // 三月：物流费 50 美元（本位币 350）走银行存款、对方是人民币管理费用
        _h.AddVoucher(new DateOnly(2026, 3, 10), VoucherStatus.Posted,
            _h.ForeignEntry("物流费", bank.Id, 350m, 0m, usd, 50m, 7m),
            _h.Entry("物流费", _expense.Id, 0m, 350m));
        // 三月：再付 30 美元（本位币 210）
        _h.AddVoucher(new DateOnly(2026, 3, 20), VoucherStatus.Posted,
            _h.ForeignEntry("平台佣金", bank.Id, 210m, 0m, usd, 30m, 7m),
            _h.Entry("平台佣金", _expense.Id, 0m, 210m));

        var dto = await _service.GetAsync(_h.AccountSet.Id, new LedgerQueryOptions
        {
            StartDate = new DateOnly(2026, 3, 1),
            EndDate = new DateOnly(2026, 3, 31),
            CurrencyId = usd.Id,
        });

        // 美元口径只列该币别有发生 / 余额的科目：银行存款在表，人民币费用科目不在表
        var bankRow = Row(dto, "1002");
        Assert.DoesNotContain(_expense.Code, dto.Rows.Select(r => r.Code));

        // 期初：原币借 100、本位币借 700
        Assert.Equal(100m, bankRow.OpeningDebitForeign);
        Assert.Equal(700m, bankRow.OpeningDebit);
        // 本期：原币借 80、本位币借 560
        Assert.Equal(80m, bankRow.PeriodDebitForeign);
        Assert.Equal(560m, bankRow.PeriodDebit);
        // 期末：原币借 180、本位币借 1260
        Assert.Equal(180m, bankRow.EndingDebitForeign);
        Assert.Equal(1260m, bankRow.EndingDebit);
        // 起始期即一月之外、本年更早无美元分录 ⇒ 本年累计 = 本期
        Assert.Equal(80m, bankRow.YearDebitForeign);
        Assert.Equal(560m, bankRow.YearDebit);
    }

    [Fact]
    public async Task GetAsync_CurrencyView_YearToDateAccumulatesEarlierMonth()
    {
        var usd = _h.AddCurrency("USD", "美元", 7m);
        var bank = _h.AddAccount("1002", "银行存款", AccountCategory.Asset, BalanceDirection.Debit, opening: 140m);
        _h.SetForeignOpening(bank, usd, 20m, 7m);

        // 一月：20 美元（本位币 140）
        _h.AddVoucher(new DateOnly(2026, 1, 10), VoucherStatus.Posted,
            _h.ForeignEntry("一月", bank.Id, 140m, 0m, usd, 20m, 7m),
            _h.Entry("一月", _expense.Id, 0m, 140m));
        // 三月：50 美元（本位币 350）
        _h.AddVoucher(new DateOnly(2026, 3, 10), VoucherStatus.Posted,
            _h.ForeignEntry("三月", bank.Id, 350m, 0m, usd, 50m, 7m),
            _h.Entry("三月", _expense.Id, 0m, 350m));

        var dto = await _service.GetAsync(_h.AccountSet.Id, new LedgerQueryOptions
        {
            StartDate = new DateOnly(2026, 3, 1),
            EndDate = new DateOnly(2026, 3, 31),
            CurrencyId = usd.Id,
        });

        var bankRow = Row(dto, "1002");
        // 本期只有三月：原币 50 / 本位币 350
        Assert.Equal(50m, bankRow.PeriodDebitForeign);
        Assert.Equal(350m, bankRow.PeriodDebit);
        // 本年累计 = 一月 + 三月：原币 70 / 本位币 490
        Assert.Equal(70m, bankRow.YearDebitForeign);
        Assert.Equal(490m, bankRow.YearDebit);
    }

    [Fact]
    public async Task GetAsync_BaseView_PopulatesYearToDateInLocalCurrency()
    {
        _h.AddVoucher(new DateOnly(2026, 1, 10), VoucherStatus.Posted,
            _h.Entry("一月收现", _cash.Id, 100m, 0m), _h.Entry("一月收现", _revenue.Id, 0m, 100m));
        _h.AddVoucher(new DateOnly(2026, 3, 10), VoucherStatus.Posted,
            _h.Entry("三月收现", _cash.Id, 200m, 0m), _h.Entry("三月收现", _revenue.Id, 0m, 200m));

        var dto = await _service.GetAsync(_h.AccountSet.Id, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31));
        var cash = Row(dto, "1001");
        var revenue = Row(dto, "6001");

        // 综合本位币：本期只三月 200，本年累计含一月 = 300
        Assert.Equal(200m, cash.PeriodDebit);
        Assert.Equal(300m, cash.YearDebit);
        // 现金本年无贷方发生；收入的贷方才累计到 300
        Assert.Equal(0m, cash.YearCredit);
        Assert.Equal(300m, revenue.YearCredit);
        // 综合本位币不输出原币列
        Assert.Equal(0m, cash.PeriodDebitForeign);
    }

    [Fact]
    public async Task GetAsync_RmbView_ExcludesPureForeignAccounts_SingleColumn()
    {
        // 本位币人民币 + 外币美元各建一个纯币别科目：仅人民币视图应只列人民币科目、单栏借/贷、无原币列。
        var rmb = _h.AddCurrency("RMB", "人民币", 1m, isBase: true);
        var usd = _h.AddCurrency("USD", "美元", 7m);

        // 纯人民币科目（用未占用的 1003）与纯外币科目（1002 银行存款）
        var cash = _h.AddAccount("1003", "其他现金", AccountCategory.Asset, BalanceDirection.Debit, opening: 500m);
        var bank = _h.AddAccount("1002", "银行存款", AccountCategory.Asset, BalanceDirection.Debit, opening: 700m);
        _h.SetForeignOpening(bank, usd, 100m, 7m);

        _h.AddVoucher(new DateOnly(2026, 3, 10), VoucherStatus.Posted,
            _h.Entry("收现", cash.Id, 200m, 0m), _h.Entry("收现", _revenue.Id, 0m, 200m));
        _h.AddVoucher(new DateOnly(2026, 3, 20), VoucherStatus.Posted,
            _h.ForeignEntry("美金付款", bank.Id, 350m, 0m, usd, 50m, 7m),
            _h.Entry("美金付款", _expense.Id, 0m, 350m));

        var service = new TrialBalanceService(_h.NewFactory(), new CurrencyRepository(_h.Context));
        var dto = await service.GetAsync(_h.AccountSet.Id, new LedgerQueryOptions
        {
            StartDate = new DateOnly(2026, 3, 1),
            EndDate = new DateOnly(2026, 3, 31),
            CurrencyId = rmb.Id,
        });

        // 仅人民币视图：人民币科目在表，纯外币科目整行不出现；这是与综合本位币的关键差异。
        Assert.Contains(cash.Code, dto.Rows.Select(r => r.Code));
        Assert.DoesNotContain(bank.Code, dto.Rows.Select(r => r.Code));

        // 单栏借/贷、原币列全空（IsForeignView=false 供页面/打印据此不展开四列）。
        var cashRow = Row(dto, cash.Code);
        Assert.Equal(500m, cashRow.OpeningDebit);
        Assert.Equal(200m, cashRow.PeriodDebit);
        Assert.Equal(0m, cashRow.PeriodDebitForeign);
        Assert.Equal(0m, cashRow.OpeningDebitForeign);

        Assert.False(dto.IsForeignView);
        Assert.Equal(rmb.Id, dto.CurrencyId);
        Assert.Equal("人民币", dto.CurrencyName);
    }

    [Fact]
    public async Task GetAsync_MidYearStart_YearToDateFoldsPreEnableAccum()
    {
        // 场景回归：账套 7 月启用（启用期不是 1 月），科目期初按启用月月初口径录入 700，
        // 借方累计 300 / 贷方累计 100 记录「年初至启用月前」的发生；本年累计必须把这段补进来。
        var trackedSet = _h.Context.AccountSets.Find(_h.AccountSet.Id)
            ?? throw new InvalidOperationException("前置：账套应先入库。");
        trackedSet.ChangeStartPeriod(2026, 7);
        _h.Context.SaveChanges();
        _h.DetachAll();

        var stock = _h.AddAccount("1405", "库存商品", AccountCategory.Asset, BalanceDirection.Debit, opening: 700m);
        var tracked = _h.Context.Accounts.Find(stock.Id)
            ?? throw new InvalidOperationException("前置：库存商品应先入库。");
        tracked.SetOpeningAccumulations(debitAccum: 300m, creditAccum: 100m);
        _h.Context.SaveChanges();
        _h.DetachAll();

        // 启用当月查启用当月：本期无凭证发生；Year 列不能为空。
        var dto = await _service.GetAsync(_h.AccountSet.Id, new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31));
        var row = Row(dto, "1405");

        Assert.Equal(300m, row.YearDebit);
        Assert.Equal(100m, row.YearCredit);
        // 期初仍取启用月月初 700，不能被累计冲掉；期末＝期初（本期无发生）。
        Assert.Equal(700m, row.OpeningDebit);
        Assert.Equal(700m, row.EndingDebit);
    }

    [Fact]
    public async Task GetAsync_QtyOnlyOpening_RemainsVisibleUnderQuantityMode()
    {
        // 纯期初「5 件 0 元」：数量核算科目在启用时只录数量不录金额（如受赠物资未定价、赠品入库）。
        // 开启数量金额式后必须仍出现在科目余额表上，不能被「余额与发生皆零」的默认过滤整行裁掉。
        _h.AddAccount("1409", "受托代销商品", AccountCategory.Asset, BalanceDirection.Debit,
            quantityUnit: "件", openingQty: 5m);

        var dto = await _service.GetAsync(_h.AccountSet.Id, new LedgerQueryOptions
        {
            StartDate = new DateOnly(2026, 3, 1),
            EndDate = new DateOnly(2026, 3, 31),
            ShowQtyAmount = true,
        });
        var row = Row(dto, "1409");

        Assert.True(row.IsQuantityAccounted);
        Assert.Equal("件", row.Unit);
        Assert.Equal(5m, row.OpeningQty);
        Assert.Equal(5m, row.EndingQty);
        // 金额仍为 0：不能被折算成任何借贷栏位；本年累计同理保持零。
        Assert.Equal(0m, row.OpeningDebit);
        Assert.Equal(0m, row.OpeningCredit);
        Assert.Equal(0m, row.EndingDebit);
        Assert.Equal(0m, row.EndingCredit);
        Assert.Equal(0m, row.YearDebit);
        Assert.Equal(0m, row.YearCredit);
    }

    [Fact]
    public async Task GetAsync_RmbView_ParentRollsUpOnlyRmbPortion()
    {
        // 同一上级下既有人民币明细又有外币明细：仅人民币视图上级行只汇总人民币部分（综合本位币扣减全部外币）。
        var rmb = _h.AddCurrency("RMB", "人民币", 1m, isBase: true);
        var usd = _h.AddCurrency("USD", "美元", 7m);

        var parent = _h.AddAccount("1012", "其他货币资金", AccountCategory.Asset, BalanceDirection.Debit);
        var rmbChild = _h.AddChild(parent, "101201", "淘宝平台", opening: 1_000m);
        var usdChild = _h.AddChild(parent, "101202", "速卖通平台", opening: 630m);
        _h.SetForeignOpening(usdChild, usd, 90m, 7m); // 90 × 7 = 630 本位币

        var service = new TrialBalanceService(_h.NewFactory(), new CurrencyRepository(_h.Context));
        var rmbDto = await service.GetAsync(_h.AccountSet.Id, new LedgerQueryOptions
        {
            StartDate = new DateOnly(2026, 3, 1),
            EndDate = new DateOnly(2026, 3, 31),
            CurrencyId = rmb.Id,
        });

        // 上级行只算人民币部分：1_000，外币子科目（630）被扣掉、自身也不进表。
        Assert.Equal(1_000m, Row(rmbDto, "1012").OpeningDebit);
        Assert.Equal(1_000m, Row(rmbDto, rmbChild.Code).OpeningDebit);
        Assert.DoesNotContain(usdChild.Code, rmbDto.Rows.Select(r => r.Code));

        // 对照综合本位币：同一上级行含外币折算额 = 1_630，证明仅人民币确为「综合 − 外币」。
        var baseDto = await service.GetAsync(_h.AccountSet.Id, new LedgerQueryOptions
        {
            StartDate = new DateOnly(2026, 3, 1),
            EndDate = new DateOnly(2026, 3, 31),
        });
        Assert.Equal(1_630m, Row(baseDto, "1012").OpeningDebit);
    }
}
