using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.Reports.Application;
using YunCai.Modules.Reports.Domain;
using YunCai.Modules.Reports.Infrastructure;
using YunCai.Modules.Vouchers.Domain;
using YunCai.Modules.Vouchers.Infrastructure;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Reports;

/// <summary>
/// 自定义报表（数据透视表）：报表定义维护 + 「科目 × 12 个月」矩阵渲染。
/// 依据 AGENTS.md：余额口径为各月末借-贷净额、发生额口径为各月借-贷净发生额，合计列余额口径取年末余额；
/// 只统计已过账凭证；期初按科目方向换算成借-贷净额；跨年渲染必须把上年累计结转进年初。
/// </summary>
public sealed class CustomReportServiceTests : IDisposable
{
    private readonly SqliteTestContext _db = new();
    private readonly AccountSet _accountSet;
    private readonly Account _bank;     // 1002 银行存款（借方，期初 0）
    private readonly Account _payable;  // 2202 应付账款（贷方，期初 500）
    private readonly Account _income;   // 6001 主营业务收入
    private readonly CustomReportService _service;

    public CustomReportServiceTests()
    {
        _accountSet = _db.AddAccountSet("测试账套");
        _bank = AddAccount("1002", "银行存款", AccountCategory.Asset, BalanceDirection.Debit);
        _payable = AddAccount("2202", "应付账款", AccountCategory.Liability, BalanceDirection.Credit, opening: 500m);
        _income = AddAccount("6001", "主营业务收入", AccountCategory.ProfitAndLoss, BalanceDirection.Credit);

        _service = new CustomReportService(
            new CustomReportRepository(_db.Context),
            new AccountRepository(_db.Context),
            new VoucherRepository(_db.Context));
    }

    public void Dispose() => _db.Dispose();

    private Account AddAccount(
        string code, string name, AccountCategory category, BalanceDirection direction, decimal opening = 0m)
    {
        var account = Account.CreateRoot(_accountSet.Id, code, name, category, direction);
        if (opening != 0m)
        {
            account.SetOpeningBalance(opening);
        }
        _db.Context.Accounts.Add(account);
        _db.Context.SaveChanges();
        return account;
    }

    private Task<CustomReportDto> CreateAsync(string code, string name, CustomReportValueType valueType) =>
        _service.CreateAsync(_accountSet.Id, new SaveCustomReportRequest { Code = code, Name = name, ValueType = valueType }, "张三");

    private async Task<CustomReportDto> DefinitionAsync(CustomReportValueType valueType)
    {
        if (valueType == CustomReportValueType.EndingBalance)
        {
            return await CreateAsync("R-BAL", "余额表", valueType);
        }
        return await CreateAsync("R-AMT", "发生额表", valueType);
    }

    /// <summary>按分录三元组建一张凭证（借方在前，贷方在后），可选直接过账。</summary>
    private void AddVoucher(DateOnly date, bool posted, params (Account Account, decimal Debit, decimal Credit)[] entries)
    {
        var voucher = Voucher.Create(_accountSet.Id, "记", _db.Context.Vouchers.Count() + 1, date, "测试制单人");
        foreach (var (account, debit, credit) in entries)
        {
            voucher.AddEntry("测试分录", account.Id, debit, credit);
        }
        if (posted)
        {
            voucher.Post();
        }
        _db.Context.Vouchers.Add(voucher);
        _db.Context.SaveChanges();
    }

    private async Task<CustomReportRenderRowDto> RowAsync(CustomReportRenderDto render, string code) =>
        Assert.Single(render.Rows, r => r.Code == code);

    /* ---------------- 报表定义 ---------------- */

    [Fact]
    public async Task Create_TrimsCodeAndRejectsDuplicateWithinAccountSet()
    {
        await CreateAsync("R01", "资金月报", CustomReportValueType.EndingBalance);

        // 判重按 Trim 后的编码：带空格重复必须拦住，否则列表里会出现两条语义相同的定义。
        var ex = await Assert.ThrowsAsync<ReportException>(() => CreateAsync(" R01 ", "资金月报副本", CustomReportValueType.PeriodAmount));

        Assert.Equal("报表编码「R01」已存在。", ex.Message);
        Assert.Equal("R01", (await _service.GetListAsync(_accountSet.Id)).Single().Code);
    }

    [Fact]
    public async Task Create_BlankCodeOrName_IsRejectedBeforeHittingDatabase()
    {
        await Assert.ThrowsAsync<ReportException>(() => CreateAsync("  ", "空编码", CustomReportValueType.EndingBalance));
        await Assert.ThrowsAsync<ReportException>(() =>
            _service.CreateAsync(_accountSet.Id, new SaveCustomReportRequest { Code = "R02", Name = " ", ValueType = CustomReportValueType.EndingBalance }, "张三"));

        Assert.Empty(await _service.GetListAsync(_accountSet.Id));
    }

    [Fact]
    public async Task GetList_IsOrderedByCode()
    {
        await CreateAsync("R90", "靠后", CustomReportValueType.EndingBalance);
        await CreateAsync("R10", "靠前", CustomReportValueType.PeriodAmount);
        await CreateAsync("R50", "中间", CustomReportValueType.PeriodAmount);

        Assert.Equal(["R10", "R50", "R90"], (await _service.GetListAsync(_accountSet.Id)).Select(r => r.Code).ToArray());
    }

    [Fact]
    public async Task Update_ChangesNameAndValueType_ButNeverTheCode()
    {
        var created = await CreateAsync("R01", "旧名称", CustomReportValueType.EndingBalance);

        var updated = await _service.UpdateAsync(_accountSet.Id, created.Id,
            new SaveCustomReportRequest { Code = "R99", Name = " 新名称 ", ValueType = CustomReportValueType.PeriodAmount }, "李四");

        // 接口允许带 code 但域对象不接受改编码：静默保留原编码，前端据此回显。
        Assert.Equal("R01", updated!.Code);
        Assert.Equal("新名称", updated.Name);
        Assert.Equal(CustomReportValueType.PeriodAmount, updated.ValueType);
        Assert.Equal("李四", updated.ModifiedBy);
        Assert.NotNull(updated.ModifiedAt);
    }

    [Fact]
    public async Task Update_CollidesWithAnotherDefinition_IsRejected()
    {
        var first = await CreateAsync("R01", "甲表", CustomReportValueType.EndingBalance);
        var second = await CreateAsync("R02", "乙表", CustomReportValueType.EndingBalance);

        var ex = await Assert.ThrowsAsync<ReportException>(() => _service.UpdateAsync(
            _accountSet.Id, second.Id, new SaveCustomReportRequest { Code = "R01", Name = "乙表", ValueType = CustomReportValueType.EndingBalance }, "李四"));

        Assert.Contains("已存在", ex.Message);
        // 自身编码回填不算冲突（前端每次保存都会把原编码带回来）。
        await _service.UpdateAsync(_accountSet.Id, first.Id,
            new SaveCustomReportRequest { Code = "R01", Name = "甲表改名", ValueType = CustomReportValueType.PeriodAmount }, "李四");
        Assert.Equal("甲表改名", (await _service.GetListAsync(_accountSet.Id)).Single(r => r.Id == first.Id).Name);
    }

    [Fact]
    public async Task Update_And_Delete_OnMissingDefinition_ReturnNeutralResults()
    {
        Assert.Null(await _service.UpdateAsync(_accountSet.Id, Guid.NewGuid(),
            new SaveCustomReportRequest { Code = "R01", Name = "不存在", ValueType = CustomReportValueType.EndingBalance }, "李四"));
        Assert.False(await _service.DeleteAsync(_accountSet.Id, Guid.NewGuid()));

        var created = await CreateAsync("R01", "甲表", CustomReportValueType.EndingBalance);
        Assert.True(await _service.DeleteAsync(_accountSet.Id, created.Id));
        Assert.Empty(await _service.GetListAsync(_accountSet.Id));
    }

    [Fact]
    public async Task Render_MissingDefinition_IsRejectedWithChineseMessage()
    {
        var ex = await Assert.ThrowsAsync<ReportException>(() => _service.RenderAsync(_accountSet.Id, Guid.NewGuid(), 2026));

        Assert.Equal("自定义报表不存在或已被删除。", ex.Message);
    }

    /* ---------------- 渲染口径 ---------------- */

    [Fact]
    public async Task Render_EndingBalanceAccumulatesMonthByMonthAndTotalIsYearEnd()
    {
        AddVoucher(new DateOnly(2026, 1, 15), true, (_bank, 1000m, 0m), (_income, 0m, 1000m));
        AddVoucher(new DateOnly(2026, 2, 10), true, (_income, 400m, 0m), (_bank, 0m, 400m));
        var definition = await DefinitionAsync(CustomReportValueType.EndingBalance);

        var render = await _service.RenderAsync(_accountSet.Id, definition.Id, 2026);

        var bank = await RowAsync(render, "1002");
        Assert.Equal(1000m, bank.Months[0]);
        Assert.Equal(600m, bank.Months[1]);
        // 无发生的月份继续结转上月余额，而不是留空——透视表的「余额」列语义是月末时点数。
        Assert.Equal(600m, bank.Months[11]);
        Assert.Equal(600m, bank.Total);
    }

    [Fact]
    public async Task Render_PeriodAmountUsesMonthlyNetAndFullYearTotal()
    {
        AddVoucher(new DateOnly(2026, 1, 15), true, (_bank, 1000m, 0m), (_income, 0m, 1000m));
        AddVoucher(new DateOnly(2026, 2, 10), true, (_income, 400m, 0m), (_bank, 0m, 400m));
        var definition = await DefinitionAsync(CustomReportValueType.PeriodAmount);

        var render = await _service.RenderAsync(_accountSet.Id, definition.Id, 2026);

        var bank = await RowAsync(render, "1002");
        Assert.Equal(1000m, bank.Months[0]);
        Assert.Equal(-400m, bank.Months[1]);
        Assert.Equal(0m, bank.Months[2]);
        // 发生额口径的合计是全年净发生额，与余额口径取年末数不同。
        Assert.Equal(600m, bank.Total);

        var income = await RowAsync(render, "6001");
        Assert.Equal(-1000m, income.Months[0]);
        Assert.Equal(400m, income.Months[1]);
    }

    [Fact]
    public async Task Render_PriorYearEntriesBecomeOpeningCarryForward()
    {
        // 跨年渲染最容易被漏掉：上年凭证不在本年的 12 个月里，但必须进年初结转。
        AddVoucher(new DateOnly(2025, 12, 20), true, (_bank, 300m, 0m), (_income, 0m, 300m));
        AddVoucher(new DateOnly(2026, 1, 15), true, (_bank, 1000m, 0m), (_income, 0m, 1000m));
        var definition = await DefinitionAsync(CustomReportValueType.EndingBalance);

        var render = await _service.RenderAsync(_accountSet.Id, definition.Id, 2026);

        var bank = await RowAsync(render, "1002");
        Assert.Equal(1300m, bank.Months[0]);
        Assert.Equal(1300m, bank.Total);

        // 上年自身渲染时，300 是当年 12 月发生额而不是结转。
        var prior = await _service.RenderAsync(_accountSet.Id, definition.Id, 2025);
        Assert.Equal(300m, (await RowAsync(prior, "1002")).Months[11]);
    }

    [Fact]
    public async Task Render_DraftVouchersAreExcluded()
    {
        AddVoucher(new DateOnly(2026, 1, 15), true, (_bank, 1000m, 0m), (_income, 0m, 1000m));
        AddVoucher(new DateOnly(2026, 1, 20), false, (_bank, 9999m, 0m), (_income, 0m, 9999m));
        var definition = await DefinitionAsync(CustomReportValueType.PeriodAmount);

        var render = await _service.RenderAsync(_accountSet.Id, definition.Id, 2026);

        // 草稿未入账，进透视表会让报表与账簿对不上（AGENTS.md：账簿与报表只统计已过账凭证）。
        Assert.Equal(1000m, (await RowAsync(render, "1002")).Months[0]);
    }

    [Fact]
    public async Task Render_CreditOpeningBalanceIsCarriedAsNegativeNet()
    {
        // 期初按科目方向存正数，进借-贷净额口径时贷方科目必须取负。
        var definition = await DefinitionAsync(CustomReportValueType.EndingBalance);

        var render = await _service.RenderAsync(_accountSet.Id, definition.Id, 2026);

        var payable = await RowAsync(render, "2202");
        Assert.Equal(-500m, payable.Months[0]);
        Assert.Equal(-500m, payable.Months[11]);
        Assert.Equal(-500m, payable.Total);
    }

    [Fact]
    public async Task Render_SkipsLeafAccountsWithNoActivityButKeepsThoseWithOpening()
    {
        AddAccount("1122", "预付账款", AccountCategory.Asset, BalanceDirection.Debit);
        var parent = AddAccount("1221", "其他应收款", AccountCategory.Asset, BalanceDirection.Debit);
        parent.AddChild("122101", "押金");
        _db.Context.SaveChanges();
        var definition = await DefinitionAsync(CustomReportValueType.PeriodAmount);

        var render = await _service.RenderAsync(_accountSet.Id, definition.Id, 2026);

        Assert.DoesNotContain(render.Rows, r => r.Code == "1122");
        // 期初非零但全年无发生：发生额口径下仍是全 0 行，也要保留（否则资产负债表式核对会少科目）。
        Assert.Contains(render.Rows, r => r.Code == "2202");
        // 非末级科目不列行，数据都在明细科目上。
        Assert.DoesNotContain(render.Rows, r => r.Code == "1221");
    }

    [Fact]
    public async Task Render_WithoutYearFallsBackToLatestPostedVoucherYear()
    {
        AddVoucher(new DateOnly(2024, 5, 6), true, (_bank, 200m, 0m), (_income, 0m, 200m));
        AddVoucher(new DateOnly(2026, 1, 15), true, (_bank, 1000m, 0m), (_income, 0m, 1000m));
        var definition = await DefinitionAsync(CustomReportValueType.PeriodAmount);

        var render = await _service.RenderAsync(_accountSet.Id, definition.Id, null);

        Assert.Equal(2026, render.Year);
        Assert.Equal(1000m, (await RowAsync(render, "1002")).Months[0]);
    }

    [Fact]
    public async Task Render_YearOfOneEmptyDefinitionStillRendersHeaders()
    {
        var definition = await DefinitionAsync(CustomReportValueType.EndingBalance);

        var render = await _service.RenderAsync(_accountSet.Id, definition.Id, 2019);

        Assert.Equal(2019, render.Year);
        Assert.Equal("R-BAL", render.Code);
        Assert.Equal(CustomReportValueType.EndingBalance, render.ValueType);
        // 渲染结果不落库：定义改名后重渲染立即生效。
        Assert.DoesNotContain(render.Rows, r => r.Code == "1002");
    }

    [Fact]
    public async Task Render_RejectsYearOutOfRange()
    {
        var definition = await DefinitionAsync(CustomReportValueType.EndingBalance);

        var ex = await Assert.ThrowsAsync<ReportException>(() => _service.RenderAsync(_accountSet.Id, definition.Id, 1899));

        Assert.Equal("年份不合法。", ex.Message);
    }

    [Fact]
    public async Task Render_RoundsToTwoDecimalsWithBankerRounding()
    {
        AddVoucher(new DateOnly(2026, 1, 15), true, (_bank, 100.125m, 0m), (_income, 0m, 100.125m));
        var definition = await DefinitionAsync(CustomReportValueType.PeriodAmount);

        var render = await _service.RenderAsync(_accountSet.Id, definition.Id, 2026);

        // 半数位向偶数舍入：账簿合计与凭证明细核对时口径必须与后端各处一致。
        Assert.Equal(100.12m, (await RowAsync(render, "1002")).Months[0]);
        Assert.Equal(100.12m, (await RowAsync(render, "1002")).Total);
    }

    [Fact]
    public async Task Render_IsScopedToItsOwnAccountSet()
    {
        AddVoucher(new DateOnly(2026, 1, 15), true, (_bank, 1000m, 0m), (_income, 0m, 1000m));
        var definition = await DefinitionAsync(CustomReportValueType.PeriodAmount);
        var other = _db.AddAccountSet("另一个账套");
        var otherDefinition = await _service.CreateAsync(other.Id,
            new SaveCustomReportRequest { Code = "R01", Name = "同编码不同账套", ValueType = CustomReportValueType.EndingBalance }, "张三");

        // 同编码在不同账套可共存（判重键是 账套 + 编码），且渲染不会串账套数据。
        var render = await _service.RenderAsync(other.Id, otherDefinition.Id, 2026);
        Assert.DoesNotContain(render.Rows, r => r.Code == "1002");
        Assert.Equal(1000m, (await RowAsync(await _service.RenderAsync(_accountSet.Id, definition.Id, 2026), "1002")).Months[0]);
    }
}
