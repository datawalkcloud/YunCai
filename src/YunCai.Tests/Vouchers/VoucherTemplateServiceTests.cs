using Microsoft.EntityFrameworkCore;
using MiniExcelLibs;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.Vouchers.Application;
using YunCai.Modules.Vouchers.Domain;
using YunCai.Modules.Vouchers.Infrastructure;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Vouchers;

/// <summary>
/// 凭证模板服务测试：模板允许非末级科目（只存摘要/科目/方向，制单时再落到末级），
/// 但科目须存在且启用；停用科目仍被拒绝。
/// </summary>
public sealed class VoucherTemplateServiceTests : IDisposable
{
    private readonly SqliteTestContext _db = new();
    private readonly VoucherTemplateService _service;

    public VoucherTemplateServiceTests()
    {
        _service = new VoucherTemplateService(
            new AccountSetRepository(_db.Context),
            new VoucherTemplateRepository(_db.Context),
            new AccountRepository(_db.Context));
    }

    public void Dispose() => _db.Dispose();

    private (AccountSet Set, Account Parent) AddParentWithChildren()
    {
        var set = _db.AddAccountSet("模板账套", "4-2-2-2");
        var parent = _db.AddAccount(set, "1403", "原材料");
        parent.AddChild("140301", "甲材料");
        parent.AddChild("140302", "乙材料");
        _db.Context.SaveChanges();
        return (set, parent);
    }

    private static SaveVoucherTemplateRequest Request(Guid accountId) => new()
    {
        Name = "测试模板",
        Type = (int)VoucherTemplateType.DailyExpense,
        Lines =
        [
            new SaveVoucherTemplateLineRequest { Summary = "购入材料", AccountId = accountId, IsDebit = true },
        ],
    };

    private static SaveVoucherTemplateRequest Request(string name, params (string Summary, Guid AccountId, bool IsDebit)[] lines) => new()
    {
        Name = name,
        Type = (int)VoucherTemplateType.DailyExpense,
        Lines = lines.Select(l => new SaveVoucherTemplateLineRequest { Summary = l.Summary, AccountId = l.AccountId, IsDebit = l.IsDebit }).ToList(),
    };

    private static VoucherTemplateImportRow ImportRow(int row, string? name, string? code, string? direction = null, string? typeText = null, string? summary = "购入材料") => new()
    {
        Row = row,
        Name = name,
        TypeText = typeText,
        Summary = summary,
        AccountCode = code,
        Direction = direction,
    };

    [Fact]
    public async Task Create_WithNonLeafAccount_Succeeds()
    {
        var (set, parent) = AddParentWithChildren();

        var dto = await _service.CreateAsync(set.Id, Request(parent.Id));

        Assert.Equal("测试模板", dto.Name);
        var line = Assert.Single(dto.Lines);
        Assert.Equal("1403", line.AccountCode);
        Assert.Equal("原材料", line.AccountName);
    }

    [Fact]
    public async Task Create_WithDisabledAccount_Throws()
    {
        var set = _db.AddAccountSet("停用账套", "4-2-2-2");
        var disabled = _db.AddAccount(set, "1403", "原材料");
        disabled.Disable();
        _db.Context.SaveChanges();

        var ex = await Assert.ThrowsAsync<VoucherException>(
            () => _service.CreateAsync(set.Id, Request(disabled.Id)));

        Assert.Contains("1403 原材料", ex.Message);
        Assert.Contains("已停用", ex.Message);
    }

    [Fact]
    public async Task Create_DuplicateNameComparedAfterTrim_Throws()
    {
        var (set, parent) = AddParentWithChildren();
        await _service.CreateAsync(set.Id, Request(parent.Id));

        // 名称入库前会 Trim，判重必须用同一个口径，否则「测试模板 」能绕过唯一索引
        var ex = await Assert.ThrowsAsync<VoucherException>(
            () => _service.CreateAsync(set.Id, Request("  测试模板  ", ("购入材料", parent.Id, true))));

        Assert.Equal("凭证模板「测试模板」已存在。", ex.Message);
    }

    [Fact]
    public async Task Create_WithoutLines_Throws()
    {
        var (set, parent) = AddParentWithChildren();

        var ex = await Assert.ThrowsAsync<VoucherException>(
            () => _service.CreateAsync(set.Id, Request("空模板")));

        Assert.Equal("模板至少要有一行分录。", ex.Message);
        Assert.Empty(await _service.ListAsync(set.Id));
    }

    [Fact]
    public async Task Create_BlankLineSummary_ReportsOffendingLineNumber()
    {
        var (set, parent) = AddParentWithChildren();

        var ex = await Assert.ThrowsAsync<VoucherException>(() => _service.CreateAsync(set.Id,
            Request("坏行模板", ("购入材料", parent.Id, true), ("   ", parent.Id, false))));

        Assert.Equal("第 2 行模板摘要不能为空。", ex.Message);
    }

    [Fact]
    public async Task Create_LineWithoutAccount_ReportsOffendingLineNumber()
    {
        var (set, parent) = AddParentWithChildren();

        var ex = await Assert.ThrowsAsync<VoucherException>(() => _service.CreateAsync(set.Id,
            Request("缺科目模板", ("购入材料", parent.Id, true), ("付款", Guid.Empty, false))));

        Assert.Equal("第 2 行模板必须选择会计科目。", ex.Message);
    }

    [Fact]
    public async Task Create_AccountFromAnotherBook_IsRejectedAsMissing()
    {
        var (set, parent) = AddParentWithChildren();
        var other = _db.AddAccountSet("别的账套", "4-2-2-2");
        var foreign = _db.AddAccount(other, "1403", "原材料");
        _db.Context.SaveChanges();

        var ex = await Assert.ThrowsAsync<VoucherException>(
            () => _service.CreateAsync(set.Id, Request(foreign.Id)));

        Assert.Equal("模板行会计科目不存在。", ex.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public async Task Create_UndefinedTypeValue_Throws(int type)
    {
        var (set, parent) = AddParentWithChildren();
        var request = new SaveVoucherTemplateRequest
        {
            Name = "类型非法",
            Type = type,
            Lines = [new SaveVoucherTemplateLineRequest { Summary = "购入材料", AccountId = parent.Id, IsDebit = true }],
        };

        var ex = await Assert.ThrowsAsync<VoucherException>(() => _service.CreateAsync(set.Id, request));

        Assert.Equal("模板类型无效。", ex.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Create_BlankName_Throws(string name)
    {
        var (set, parent) = AddParentWithChildren();

        var ex = await Assert.ThrowsAsync<VoucherException>(
            () => _service.CreateAsync(set.Id, Request(name, ("购入材料", parent.Id, true))));

        Assert.Equal("模板名称不能为空。", ex.Message);
    }

    [Fact]
    public async Task Create_ForUnknownAccountSet_Throws()
    {
        var (set, parent) = AddParentWithChildren();

        var ex = await Assert.ThrowsAsync<VoucherException>(
            () => _service.CreateAsync(Guid.NewGuid(), Request(parent.Id)));

        Assert.Equal("指定的账套不存在。", ex.Message);
    }

    [Fact]
    public async Task Create_TrimsNameAndSummaries()
    {
        var (set, parent) = AddParentWithChildren();

        var dto = await _service.CreateAsync(set.Id,
            Request("  差旅报销  ", ("  支付差旅费  ", parent.Id, true)));

        Assert.Equal("差旅报销", dto.Name);
        Assert.Equal("支付差旅费", Assert.Single(dto.Lines).Summary);
    }

    [Fact]
    public async Task List_SortsTemplatesByNameAndLinesByStoredLineNumber()
    {
        var (set, parent) = AddParentWithChildren();
        await _service.CreateAsync(set.Id, Request("乙模板", ("第二行", parent.Id, true), ("第一行", parent.Id, false)));
        await _service.CreateAsync(set.Id, Request("甲模板", ("孤立行", parent.Id, true)));

        var list = await _service.ListAsync(set.Id);

        // 模板名按码位序（乙 U+4E59 在 甲 U+7532 前）：宿主区域性换成中文拼音序时顺序会翻，钉死才不随部署环境漂
        Assert.Equal(["乙模板", "甲模板"], list.Select(t => t.Name).ToArray());
        // 行号决定顺序，不是插入顺序：否则套模板后分录前后颠倒
        Assert.Equal(["第二行", "第一行"], list[0].Lines.Select(l => l.Summary).ToArray());
        Assert.Equal([1, 2], list[0].Lines.Select(l => l.LineNumber).ToArray());
    }

    [Fact]
    public async Task List_RendersLinesByLineNumberEvenWhenPhysicalOrderDiffers()
    {
        var (set, parent) = AddParentWithChildren();
        var created = await _service.CreateAsync(set.Id,
            Request("行号乱序", ("首行", parent.Id, true), ("末行", parent.Id, false)));

        // 把「首行」的行号改到末行之后，模拟库里物理顺序与行号不一致
        var firstLineId = created.Lines.First(l => l.Summary == "首行").Id;
        _db.DetachAll();
        await _db.Context.Database.ExecuteSqlRawAsync(
            "UPDATE voucher_template_lines SET line_number = 99 WHERE id = {0}", firstLineId);
        _db.DetachAll();

        var listed = Assert.Single(await _service.ListAsync(set.Id));

        Assert.Equal(["末行", "首行"], listed.Lines.Select(l => l.Summary).ToArray());
        Assert.Equal([2, 99], listed.Lines.Select(l => l.LineNumber).ToArray());
    }

    [Theory]
    [InlineData(VoucherTemplateType.DailyExpense, "日常支出")]
    [InlineData(VoucherTemplateType.Purchase, "采购")]
    [InlineData(VoucherTemplateType.Sales, "销售")]
    [InlineData(VoucherTemplateType.Other, "其他")]
    public async Task List_ExposesChineseTypeText(VoucherTemplateType type, string typeText)
    {
        var (set, parent) = AddParentWithChildren();
        var request = new SaveVoucherTemplateRequest
        {
            Name = "类型文案",
            Type = (int)type,
            Lines = [new SaveVoucherTemplateLineRequest { Summary = "购入材料", AccountId = parent.Id, IsDebit = true }],
        };
        await _service.CreateAsync(set.Id, request);

        var dto = Assert.Single(await _service.ListAsync(set.Id));

        Assert.Equal((int)type, dto.Type);
        Assert.Equal(typeText, dto.TypeText);
    }

    [Fact]
    public async Task List_IsScopedToAccountSet()
    {
        var (set, parent) = AddParentWithChildren();
        var other = _db.AddAccountSet("另一个账套", "4-2-2-2");
        var otherAccount = _db.AddAccount(other, "1403", "原材料");
        _db.Context.SaveChanges();
        await _service.CreateAsync(set.Id, Request("只在本账套", ("购入材料", parent.Id, true)));
        await _service.CreateAsync(other.Id, Request("只在本账套", ("购入材料", otherAccount.Id, true)));

        Assert.Equal(["只在本账套"], (await _service.ListAsync(set.Id)).Select(t => t.Name).ToArray());
        var otherLine = Assert.Single((await _service.ListAsync(other.Id)).SelectMany(t => t.Lines));
        Assert.Equal(otherAccount.Id, otherLine.AccountId);
    }

    [Fact]
    public async Task Update_NotFound_ReturnsNull()
    {
        var (set, parent) = AddParentWithChildren();

        Assert.Null(await _service.UpdateAsync(set.Id, Guid.NewGuid(), Request(parent.Id)));
    }

    [Fact]
    public async Task Update_NameTakenByAnotherTemplate_Throws()
    {
        var (set, parent) = AddParentWithChildren();
        await _service.CreateAsync(set.Id, Request("甲模板", ("购入材料", parent.Id, true)));
        var other = await _service.CreateAsync(set.Id, Request("乙模板", ("支付运费", parent.Id, false)));

        var ex = await Assert.ThrowsAsync<VoucherException>(
            () => _service.UpdateAsync(set.Id, other.Id, Request("甲模板", ("支付运费", parent.Id, false))));

        Assert.Equal("凭证模板「甲模板」已存在。", ex.Message);
    }

    [Fact]
    public async Task Update_KeepingItsOwnName_Succeeds()
    {
        var (set, parent) = AddParentWithChildren();
        var created = await _service.CreateAsync(set.Id, Request("原名", ("购入材料", parent.Id, true)));

        var updated = await _service.UpdateAsync(set.Id, created.Id,
            Request("原名", ("购入材料", parent.Id, true), ("入库", parent.Id, false)));

        Assert.NotNull(updated);
        Assert.Equal("原名", updated.Name);
        Assert.Equal(2, updated.Lines.Count);
    }

    [Fact]
    public async Task Update_ReplacesLinesCompletely()
    {
        var (set, parent) = AddParentWithChildren();
        var created = await _service.CreateAsync(set.Id,
            Request("整替行", ("旧摘要一", parent.Id, true), ("旧摘要二", parent.Id, false)));

        var updated = await _service.UpdateAsync(set.Id, created.Id,
            Request("整替行", ("新摘要", parent.Id, false)));

        Assert.NotNull(updated);
        var line = Assert.Single(updated.Lines);
        Assert.Equal("新摘要", line.Summary);
        Assert.Equal(1, line.LineNumber);
        Assert.Equal("贷", line.DirectionText);
        Assert.False(line.IsDebit);

        _db.DetachAll();
        // 旧行必须真的从库里删掉，否则套模板时会多出不存在的历史分录
        Assert.Equal(1, await _db.Context.VoucherTemplateLines.CountAsync(l => l.TemplateId == created.Id));
    }

    [Fact]
    public async Task Update_ToDisabledAccount_Throws()
    {
        var (set, parent) = AddParentWithChildren();
        var created = await _service.CreateAsync(set.Id, Request("停用改", ("购入材料", parent.Id, true)));
        var disabled = _db.AddAccount(set, "6602", "管理费用");
        disabled.Disable();
        _db.Context.SaveChanges();

        var ex = await Assert.ThrowsAsync<VoucherException>(
            () => _service.UpdateAsync(set.Id, created.Id, Request("停用改", ("计提费用", disabled.Id, true))));

        Assert.Contains("已停用", ex.Message);
    }

    [Fact]
    public async Task Update_ChangesType()
    {
        var (set, parent) = AddParentWithChildren();
        var created = await _service.CreateAsync(set.Id, Request("改类型", ("购入材料", parent.Id, true)));

        var updated = await _service.UpdateAsync(set.Id, created.Id, new SaveVoucherTemplateRequest
        {
            Name = "改类型",
            Type = (int)VoucherTemplateType.Sales,
            Lines = [new SaveVoucherTemplateLineRequest { Summary = "购入材料", AccountId = parent.Id, IsDebit = true }],
        });

        Assert.NotNull(updated);
        Assert.Equal((int)VoucherTemplateType.Sales, updated.Type);
        Assert.Equal("销售", updated.TypeText);
    }

    [Fact]
    public async Task Delete_NotFound_ReturnsFalse()
    {
        var (set, _) = AddParentWithChildren();

        Assert.False(await _service.DeleteAsync(set.Id, Guid.NewGuid()));
    }

    [Fact]
    public async Task Delete_FromAnotherBook_ReturnsFalseAndKeepsTemplate()
    {
        var (set, parent) = AddParentWithChildren();
        var other = _db.AddAccountSet("另一个账套", "4-2-2-2");
        var created = await _service.CreateAsync(set.Id, Request("跨账套删", ("购入材料", parent.Id, true)));

        Assert.False(await _service.DeleteAsync(other.Id, created.Id));
        Assert.Single(await _service.ListAsync(set.Id));
    }

    [Fact]
    public async Task Delete_RemovesTemplateAndItsLines()
    {
        var (set, parent) = AddParentWithChildren();
        var created = await _service.CreateAsync(set.Id,
            Request("连带删行", ("购入材料", parent.Id, true), ("入库", parent.Id, false)));

        Assert.True(await _service.DeleteAsync(set.Id, created.Id));

        Assert.Empty(await _service.ListAsync(set.Id));
        _db.DetachAll();
        Assert.Equal(0, await _db.Context.VoucherTemplateLines.CountAsync(l => l.TemplateId == created.Id));
    }

    [Fact]
    public async Task Import_ConsecutiveRowsWithSameName_BecomeOneTemplate()
    {
        var (set, parent) = AddParentWithChildren();

        var result = await _service.ImportAsync(set.Id,
        [
            ImportRow(2, "采购入库", "1403", "借", "采购", "购入材料"),
            ImportRow(3, "采购入库", "1403", "贷", "采购", "应付账款"),
        ]);

        Assert.Equal(1, result.Imported);
        Assert.Equal(0, result.Skipped);
        Assert.Empty(result.Failures);
        var dto = Assert.Single(await _service.ListAsync(set.Id));
        Assert.Equal("采购", dto.TypeText);
        Assert.Equal(["购入材料", "应付账款"], dto.Lines.Select(l => l.Summary).ToArray());
        Assert.Equal([true, false], dto.Lines.Select(l => l.IsDebit).ToArray());
    }

    [Fact]
    public async Task Import_NameReappearsAfterAnotherTemplate_IsSkippedAsDuplicate()
    {
        var (set, parent) = AddParentWithChildren();

        var result = await _service.ImportAsync(set.Id,
        [
            ImportRow(2, "甲", "1403", "借", "其他", "购入材料"),
            ImportRow(3, "乙", "1403", "借", "其他", "购入材料"),
            ImportRow(4, "甲", "1403", "贷", "其他", "购入材料"),
        ]);

        Assert.Equal(2, result.Imported);
        Assert.Equal(1, result.Skipped);
        Assert.Equal(["乙", "甲"], (await _service.ListAsync(set.Id)).Select(t => t.Name).ToArray());
    }

    [Fact]
    public async Task Import_BlankNameRow_FailsThatRowWithoutBreakingTheGroup()
    {
        var (set, parent) = AddParentWithChildren();

        var result = await _service.ImportAsync(set.Id,
        [
            ImportRow(2, "甲", "1403", "借", null, "购入材料"),
            ImportRow(3, "  ", "1403", "贷", null, "入库"),
            ImportRow(4, "甲", "1403", "贷", null, "结转"),
        ]);

        var failure = Assert.Single(result.Failures);
        Assert.Equal(3, failure.Row);
        Assert.Equal("模板名称不能为空。", failure.Reason);
        // 空名行只是被剔除，前后同名行仍属于同一模板
        Assert.Equal(1, result.Imported);
        Assert.Equal(["购入材料", "结转"], Assert.Single(await _service.ListAsync(set.Id)).Lines.Select(l => l.Summary).ToArray());
    }

    [Fact]
    public async Task Import_UnknownAccountCode_RejectsWholeTemplateAndPointsAtBadRow()
    {
        var (set, parent) = AddParentWithChildren();

        var result = await _service.ImportAsync(set.Id,
        [
            ImportRow(2, "甲", "1403", "借", null, "购入材料"),
            ImportRow(3, "甲", "9999", "贷", null, "应付款"),
        ]);

        Assert.Equal(0, result.Imported);
        var failure = Assert.Single(result.Failures);
        Assert.Equal(3, failure.Row);
        Assert.Equal("模板「甲」的科目编码「9999」不存在或已停用。", failure.Reason);
        Assert.Empty(await _service.ListAsync(set.Id));
    }

    [Fact]
    public async Task Import_DisabledAccountCode_RejectsTemplate()
    {
        var (set, _) = AddParentWithChildren();
        var disabled = _db.AddAccount(set, "6602", "管理费用");
        disabled.Disable();
        _db.Context.SaveChanges();

        var result = await _service.ImportAsync(set.Id, [ImportRow(2, "计提", "6602", "借")]);

        Assert.Equal(0, result.Imported);
        Assert.Equal("模板「计提」的科目编码「6602」不存在或已停用。", Assert.Single(result.Failures).Reason);
    }

    [Fact]
    public async Task Import_ExistingTemplateName_IsSkippedNotDuplicated()
    {
        var (set, parent) = AddParentWithChildren();
        await _service.CreateAsync(set.Id, Request("已存在", ("购入材料", parent.Id, true)));

        var result = await _service.ImportAsync(set.Id, [ImportRow(2, "已存在", "1403", "借")]);

        Assert.Equal(0, result.Imported);
        Assert.Equal(1, result.Skipped);
        Assert.Empty(result.Failures);
        Assert.Single(await _service.ListAsync(set.Id));
    }

    [Fact]
    public async Task Import_OnlyExactCreditTextMapsToCredit()
    {
        var (set, parent) = AddParentWithChildren();

        var result = await _service.ImportAsync(set.Id,
        [
            ImportRow(2, "方向口径", "1403", "贷", null, "确认为贷"),
            ImportRow(3, "方向口径", "1403", " 贷 ", null, "带空格仍为贷"),
            ImportRow(4, "方向口径", "1403", "借", null, "借方"),
            ImportRow(5, "方向口径", "1403", null, null, "缺列默认借"),
            ImportRow(6, "方向口径", "1403", "credit", null, "无法识别默认借"),
        ]);

        Assert.Equal(1, result.Imported);
        var lines = Assert.Single(await _service.ListAsync(set.Id)).Lines;
        Assert.Equal(
            ["确认为贷", "带空格仍为贷", "借方", "缺列默认借", "无法识别默认借"],
            lines.Select(l => l.Summary).ToArray());
        Assert.Equal([false, false, true, true, true], lines.Select(l => l.IsDebit).ToArray());
        Assert.Equal(["贷", "贷", "借", "借", "借"], lines.Select(l => l.DirectionText).ToArray());
    }

    [Fact]
    public async Task Import_UnknownTypeText_FallsBackToDailyExpense()
    {
        var (set, parent) = AddParentWithChildren();

        await _service.ImportAsync(set.Id, [ImportRow(2, "类型兜底", "1403", "借", "工资")]);

        Assert.Equal("日常支出", Assert.Single(await _service.ListAsync(set.Id)).TypeText);
    }

    [Fact]
    public async Task Import_BlankSummary_FailsTemplateWithChineseReason()
    {
        var (set, parent) = AddParentWithChildren();

        var result = await _service.ImportAsync(set.Id, [ImportRow(2, "空摘要", "1403", "借", null, "")]);

        Assert.Equal(0, result.Imported);
        var failure = Assert.Single(result.Failures);
        Assert.Contains("摘要不能为空", failure.Reason);
        Assert.Equal(2, failure.Row);
    }

    [Fact]
    public async Task Import_MissingSummaryColumn_DefaultsToTemplateLineText()
    {
        var (set, parent) = AddParentWithChildren();

        var result = await _service.ImportAsync(set.Id, [ImportRow(2, "无摘要列", "1403", "借", null, null)]);

        Assert.Equal(1, result.Imported);
        Assert.Equal("模板分录", Assert.Single(Assert.Single(await _service.ListAsync(set.Id)).Lines).Summary);
    }

    [Fact]
    public async Task Import_ForUnknownAccountSet_Throws()
    {
        var ex = await Assert.ThrowsAsync<VoucherException>(
            () => _service.ImportAsync(Guid.NewGuid(), [ImportRow(2, "甲", "1403", "借")]));

        Assert.Equal("指定的账套不存在。", ex.Message);
    }

    [Fact]
    public async Task Import_AccountCodeIsTrimmedBeforeLookup()
    {
        var (set, parent) = AddParentWithChildren();
        var child = parent.AddChild("140303", "丙材料");
        _db.Context.SaveChanges();
        Assert.NotEqual(parent.Id, child.Id);

        var result = await _service.ImportAsync(set.Id,
        [
            ImportRow(2, "子科目", " 140303 ", "借"),
        ]);

        Assert.Equal(1, result.Imported);
        var line = Assert.Single(Assert.Single(await _service.ListAsync(set.Id)).Lines);
        Assert.Equal("140303", line.AccountCode);
        Assert.Equal(child.Id, line.AccountId);
    }

    [Fact]
    public async Task Create_PersistsKeywordsDirectionAndLineValueSource()
    {
        var (set, parent) = AddParentWithChildren();
        var request = new SaveVoucherTemplateRequest
        {
            Name = "销售商品或服务",
            Type = (int)VoucherTemplateType.Sales,
            Summary = "销售收入",
            Direction = (int)TemplateDirection.Sales,
            SummaryKeywords = "销售,收入",
            GoodsKeywords = "游戏光盘",
            PartnerKeywords = "光盘店",
            TypeKeywords = "增值税",
            Priority = 20,
            IsEnabled = true,
            Lines =
            [
                new SaveVoucherTemplateLineRequest { Summary = "销售商品", AccountId = parent.Id, IsDebit = true, ValueSource = (int)TemplateValueSource.InvoiceTotal, Ratio = 100m },
                new SaveVoucherTemplateLineRequest { Summary = "确认收入", AccountId = parent.Id, IsDebit = false, ValueSource = (int)TemplateValueSource.InvoiceAmount, Ratio = 100m },
            ],
        };

        var dto = await _service.CreateAsync(set.Id, request);

        Assert.Equal("销售收入", dto.Summary);
        Assert.Equal((int)TemplateDirection.Sales, dto.Direction);
        Assert.Equal("仅销项", dto.DirectionText);
        Assert.Equal("销售,收入", dto.SummaryKeywords);
        Assert.Equal("游戏光盘", dto.GoodsKeywords);
        Assert.Equal(20, dto.Priority);
        Assert.True(dto.IsEnabled);
        Assert.Equal(["价税合计", "发票金额"], dto.Lines.Select(l => l.ValueSourceText).ToArray());

        _db.DetachAll();
        var listed = Assert.Single(await _service.ListAsync(set.Id));
        Assert.Equal([4, 2], listed.Lines.Select(l => l.ValueSource).ToArray());
    }

    [Fact]
    public async Task SetEnabled_TogglesParticipation()
    {
        var (set, parent) = AddParentWithChildren();
        var created = await _service.CreateAsync(set.Id, Request("停用模板", ("购入材料", parent.Id, true)));
        Assert.True(created.IsEnabled);

        var disabled = await _service.SetEnabledAsync(set.Id, created.Id, false);

        Assert.NotNull(disabled);
        Assert.False(disabled.IsEnabled);
    }

    private static readonly string[] ImportColumns = ["模板名称", "模板类型", "摘要", "科目编码", "方向"];

    [Fact]
    public async Task Export_OneRowPerLineWithHeadersTheImporterReads()
    {
        var (set, parent) = AddParentWithChildren();
        await _service.CreateAsync(set.Id, Request("差旅报销", ("支付差旅费", parent.Id, true), ("冲暂支", parent.Id, false)));
        await _service.CreateAsync(set.Id, Request("采购入库", ("购入材料", parent.Id, true)));

        var rows = ReadSheet(await _service.ExportAsync(set.Id));

        // 首行列名就是导入侧的表头映射，改任意一列都会让用户手里的旧模板对不上号
        Assert.Equal(ImportColumns, rows[0]);
        Assert.Equal(
            [("差旅报销", "日常支出", "支付差旅费", "1403", "借"),
             ("差旅报销", "日常支出", "冲暂支", "1403", "贷"),
             ("采购入库", "日常支出", "购入材料", "1403", "借")],
            rows.Skip(1).Select(r => (r[0], r[1], r[2], r[3], r[4])).ToArray());
    }

    [Fact]
    public async Task Export_EmptyBook_StillProducesHeaders()
    {
        var (set, _) = AddParentWithChildren();

        var rows = ReadSheet(await _service.ExportAsync(set.Id));

        // 空账套也不能丢表头：否则用户下载到无列名的文件，导入侧直接报「文件缺少表头行」
        Assert.Equal(ImportColumns, rows[0]);
        Assert.All(rows.Skip(1), row => Assert.All(row, cell => Assert.Equal(string.Empty, cell)));
    }

    [Fact]
    public void BuildImportTemplate_HasSameHeadersAsExport()
    {
        var rows = ReadSheet(_service.BuildImportTemplate());

        Assert.Equal(ImportColumns, rows[0]);
        Assert.All(rows.Skip(1), row => Assert.All(row, cell => Assert.Equal(string.Empty, cell)));
    }

    private static List<string[]> ReadSheet(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        return stream.Query(excelType: ExcelType.XLSX)
            .Cast<IDictionary<string, object>>()
            .Select(row => row.Values.Select(v => v?.ToString() ?? string.Empty).ToArray())
            .ToList();
    }
}
