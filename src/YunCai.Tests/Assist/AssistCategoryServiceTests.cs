using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Assist.Application;
using YunCai.Modules.Assist.Domain;
using YunCai.Tests.Support;
using Xunit;
using AccountSet = YunCai.Modules.AccountSets.Domain.AccountSet;

namespace YunCai.Tests.Assist;

/// <summary>
/// 辅助核算类别元数据（账套级）：内置类别懒播种、自定义类别编号、列配置与删除前置校验。
/// 这些规则决定了「自定义辅助核算」能否安全挂到科目与凭证上——编号一旦被复用、列 key 一旦重复，
/// 档案的扩展属性（按 key 存于 extra_attributes）就会互相覆盖，且历史凭证取数会串行。
/// </summary>
public sealed class AssistCategoryServiceTests : IDisposable
{
    private readonly SqliteTestContext _db = new();
    private readonly AccountSet _accountSet;
    private readonly AssistCategoryService _service;

    public AssistCategoryServiceTests()
    {
        _accountSet = _db.AddAccountSet("测试账套");
        _service = new AssistCategoryService(_db.Context);
    }

    public void Dispose() => _db.Dispose();

    private Task<IReadOnlyList<AssistCategoryDto>> ListAsync() =>
        _service.GetListAsync(_accountSet.Id);

    private static CreateAssistCategoryRequest CreateReq(string name, bool hierarchical = false) =>
        new() { Name = name, Hierarchical = hierarchical };

    /// <summary>把类别当前的预设列原样提交回去（整体保存接口语义：未提交的预设列会被停用）。</summary>
    private static List<AssistColumnSaveItem> PresetColumnsOf(AssistCategoryDto category) =>
        category.Columns.Where(c => c.IsPreset)
            .Select(c => new AssistColumnSaveItem { Id = c.Id, Label = c.Label, IsEnabled = c.IsEnabled, SortOrder = c.SortOrder })
            .ToList();

    private static AssistColumnSaveItem Existing(AssistCategoryDto category, string key)
    {
        var column = category.Columns.Single(c => c.Key == key);
        return new AssistColumnSaveItem { Id = column.Id, Label = column.Label, IsEnabled = column.IsEnabled, SortOrder = column.SortOrder };
    }

    private static AssistColumnSaveItem Added(string label, int sortOrder) =>
        new() { Id = null, Label = label, IsEnabled = true, SortOrder = sortOrder };

    private IReadOnlyList<AssistColumnDto> CustomColumns(AssistCategoryDto category) =>
        category.Columns.Where(c => !c.IsPreset).ToList();

    [Fact]
    public async Task GetList_FirstCall_SeedsBuiltInsOnceWithPresetColumns()
    {
        // 内置类别是懒播种的：首次读取建 7 类，之后重复读取不得再插一遍（否则档案、科目挂接会出现翻倍类别）。
        var first = await ListAsync();
        var again = await ListAsync();

        Assert.Equal(7, first.Count);
        Assert.Equal(first.Select(c => c.Type), again.Select(c => c.Type));
        Assert.All(again, c => Assert.True(c.BuiltIn));
        // 每个类别预置「编码/名称/联系资料/备注」四列，档案页据此渲染表头。
        Assert.All(again, c => Assert.Equal(4, c.Columns.Count));
        Assert.All(again, c => Assert.All(c.Columns, col => Assert.True(col.IsPreset)));
    }

    [Fact]
    public async Task CreateCustom_TypesStartAtEight_AndDoNotOccupyBuiltInRange()
    {
        // 专用报表（现金流/部门/项目利润表）按内置编号 1–7 取数，自定义类别必须从 8 起顺延。
        var first = await _service.CreateCustomAsync(_accountSet.Id, CreateReq("车牌号"), default);
        var second = await _service.CreateCustomAsync(_accountSet.Id, CreateReq("仓库"), default);

        Assert.Equal(8, first.Type);
        Assert.Equal(9, second.Type);
        Assert.False(first.BuiltIn);
        Assert.Equal(9, (await ListAsync()).Count);
    }

    [Fact]
    public async Task CreateCustom_DuplicateName_IgnoringSurroundingSpaces_IsRejected()
    {
        await _service.CreateCustomAsync(_accountSet.Id, CreateReq("车牌号"), default);

        var ex = await Assert.ThrowsAsync<AssistanceException>(() =>
            _service.CreateCustomAsync(_accountSet.Id, CreateReq("  车牌号  "), default));

        Assert.Contains("同名", ex.Message);
    }

    [Fact]
    public async Task CreateCustom_IsNotEnabledUntilAccountSetOptsIn()
    {
        // 新建类别默认未启用：账套没勾选前，制单页不应出现该维度。
        var created = await _service.CreateCustomAsync(_accountSet.Id, CreateReq("车牌号"), default);
        Assert.False(created.IsEnabled);

        _accountSet.SetEnabledAssistTypes([AssistType.Customer, (AssistType)created.Type]);
        await _db.Context.SaveChangesAsync();

        var listed = (await ListAsync()).Single(c => c.Type == created.Type);
        Assert.True(listed.IsEnabled);
        Assert.True((await ListAsync()).Single(c => c.Type == (int)AssistType.Customer).IsEnabled);
    }

    [Fact]
    public async Task CreateCustom_IsScopedToItsOwnAccountSet()
    {
        await _service.CreateCustomAsync(_accountSet.Id, CreateReq("车牌号"), default);
        var other = _db.AddAccountSet("另一个账套");

        var otherCategories = await _service.GetListAsync(other.Id);

        Assert.DoesNotContain(otherCategories, c => c.Name == "车牌号");
        Assert.Equal(7, otherCategories.Count);
    }

    [Fact]
    public async Task SaveColumns_NewCustomColumns_GetUniqueKeys_AfterDeletingOne()
    {
        // 自定义列的值按 key 存进 assist_items.extra_attributes：同一类别内 key 重复会让两列共用一份值，
        // 停用/删除其中一列都会连带改坏另一列的数据。删掉一个自定义列后新增，编号不得回退复用现存 key。
        var created = await _service.CreateCustomAsync(_accountSet.Id, CreateReq("车牌号"), default);

        await _service.SaveColumnsAsync(_accountSet.Id, created.Type, new SaveAssistColumnsRequest
        {
            Columns = PresetColumnsOf(created).Concat([Added("归属人", 5), Added("保险到期日", 6)]).ToList(),
        }, default);

        var withTwo = (await ListAsync()).Single(c => c.Type == created.Type);
        Assert.Equal(["custom_1", "custom_2"], CustomColumns(withTwo).Select(c => c.Key));

        // 提交时丢掉 custom_1（保留 custom_2），再追加一列 → 若按「现存自定义列数」推号会重新算出 custom_2。
        await _service.SaveColumnsAsync(_accountSet.Id, created.Type, new SaveAssistColumnsRequest
        {
            Columns = PresetColumnsOf(withTwo).Concat([Existing(withTwo, "custom_2"), Added("年检日期", 7)]).ToList(),
        }, default);

        var afterReuse = (await ListAsync()).Single(c => c.Type == created.Type);
        var keys = CustomColumns(afterReuse).Select(c => c.Key).ToList();

        Assert.Equal(2, keys.Count);
        Assert.Equal(keys.Distinct().Count(), keys.Count);
        Assert.DoesNotContain("custom_1", keys);
    }

    [Fact]
    public async Task SaveColumns_OmittedPresetColumn_IsDisabledNotRemoved()
    {
        var created = await _service.CreateCustomAsync(_accountSet.Id, CreateReq("车牌号"), default);
        var remark = created.Columns.Single(c => c.Key == "remark");

        await _service.SaveColumnsAsync(_accountSet.Id, created.Type, new SaveAssistColumnsRequest
        {
            Columns = created.Columns.Where(c => c.Key != "remark")
                .Select(c => new AssistColumnSaveItem { Id = c.Id, Label = c.Label, IsEnabled = c.IsEnabled, SortOrder = c.SortOrder })
                .ToList(),
        }, default);

        var listed = (await ListAsync()).Single(c => c.Type == created.Type);
        // 编码/名称这类内置列是档案结构的固有组成，界面关掉只是不显示，删掉会让历史档案丢列。
        var kept = Assert.Single(listed.Columns, c => c.Key == "remark");
        Assert.False(kept.IsEnabled);
        Assert.Equal(4, listed.Columns.Count(c => c.IsPreset));
        Assert.Equal(remark.Label, kept.Label);
    }

    [Fact]
    public async Task SaveColumns_OmittedCustomColumn_IsRemoved()
    {
        var created = await _service.CreateCustomAsync(_accountSet.Id, CreateReq("车牌号"), default);
        await _service.SaveColumnsAsync(_accountSet.Id, created.Type, new SaveAssistColumnsRequest
        {
            Columns = PresetColumnsOf(created).Concat([Added("归属人", 5), Added("保险到期日", 6)]).ToList(),
        }, default);
        var withTwo = (await ListAsync()).Single(c => c.Type == created.Type);

        await _service.SaveColumnsAsync(_accountSet.Id, created.Type, new SaveAssistColumnsRequest
        {
            Columns = PresetColumnsOf(withTwo).Concat([Existing(withTwo, "custom_1")]).ToList(),
        }, default);

        var listed = (await ListAsync()).Single(c => c.Type == created.Type);
        Assert.Equal(["custom_1"], CustomColumns(listed).Select(c => c.Key));
    }

    [Fact]
    public async Task SaveColumns_SubmittedOrderDrivesDisplayOrder()
    {
        var created = await _service.CreateCustomAsync(_accountSet.Id, CreateReq("车牌号"), default);
        var reversed = created.Columns.Reverse().ToList();

        await _service.SaveColumnsAsync(_accountSet.Id, created.Type, new SaveAssistColumnsRequest
        {
            Columns = reversed.Select((c, i) => new AssistColumnSaveItem { Id = c.Id, Label = c.Label, IsEnabled = c.IsEnabled, SortOrder = i }).ToList(),
        }, default);

        var listed = (await ListAsync()).Single(c => c.Type == created.Type);
        Assert.Equal(reversed.Select(c => c.Key), listed.Columns.Select(c => c.Key));
    }

    [Fact]
    public async Task Delete_BuiltInCategory_IsRejectedEvenAfterRename()
    {
        // 内置类别改名不影响编号绑定，删除始终拒绝：现金流项目、部门/项目利润表都按编号 1–7 取数。
        await _service.RenameAsync(_accountSet.Id, (int)AssistType.Customer, new UpdateAssistCategoryRequest { Name = "甲方单位" }, default);

        var ex = await Assert.ThrowsAsync<AssistanceException>(() => _service.DeleteAsync(_accountSet.Id, (int)AssistType.Customer, default));

        Assert.Equal("内置类别不可删除。", ex.Message);
        Assert.Equal("甲方单位", (await ListAsync()).Single(c => c.Type == (int)AssistType.Customer).Name);
    }

    [Fact]
    public async Task Delete_WithItems_IsRejectedUntilItemsRemoved()
    {
        var created = await _service.CreateCustomAsync(_accountSet.Id, CreateReq("车牌号"), default);
        _db.Context.AssistItems.Add(AssistItem.Create(_accountSet.Id, (AssistType)created.Type, "01", "浙A12345"));
        await _db.Context.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<AssistanceException>(() => _service.DeleteAsync(_accountSet.Id, created.Type, default));
        Assert.Contains("已有档案", ex.Message);

        Assert.Equal(created.Type, (await ListAsync()).Single(c => c.Name == "车牌号").Type);
    }

    [Fact]
    public async Task Delete_ReferencedByAccount_IsRejected()
    {
        var created = await _service.CreateCustomAsync(_accountSet.Id, CreateReq("车牌号"), default);
        var account = _db.AddAccount(_accountSet, "1602", "运输工具");
        account.SetAssistTypes([((AssistType)created.Type, false)]);
        await _db.Context.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<AssistanceException>(() => _service.DeleteAsync(_accountSet.Id, created.Type, default));

        Assert.Contains("科目挂接", ex.Message);
        _accountSet.SetEnabledAssistTypes([]);
        Assert.Contains(account.AssistTypes, a => (int)a.Type == created.Type);
    }

    [Fact]
    public async Task Delete_UnusedCustomCategory_Succeeds()
    {
        var created = await _service.CreateCustomAsync(_accountSet.Id, CreateReq("车牌号"), default);

        await _service.DeleteAsync(_accountSet.Id, created.Type, default);

        Assert.Equal(7, (await ListAsync()).Count);
    }

    [Fact]
    public async Task Rename_HierarchicalFlagAppliesOnlyToCustomCategories()
    {
        // 内置类别的层级规则由枚举决定（部门/项目可分级，客户等按原设计），放开会让档案编码前缀校验整体错位。
        var custom = await _service.CreateCustomAsync(_accountSet.Id, CreateReq("车牌号", hierarchical: false), default);

        await _service.RenameAsync(_accountSet.Id, (int)AssistType.Department, new UpdateAssistCategoryRequest { Hierarchical = false }, default);
        await _service.RenameAsync(_accountSet.Id, custom.Type, new UpdateAssistCategoryRequest { Hierarchical = true }, default);

        Assert.True((await ListAsync()).Single(c => c.Type == (int)AssistType.Department).Hierarchical);
        Assert.True((await ListAsync()).Single(c => c.Type == custom.Type).Hierarchical);
    }

    [Fact]
    public async Task Rename_ToNameOwnedByAnotherCategory_IsRejected()
    {
        await _service.CreateCustomAsync(_accountSet.Id, CreateReq("车牌号"), default);

        var ex = await Assert.ThrowsAsync<AssistanceException>(() =>
            _service.RenameAsync(_accountSet.Id, (int)AssistType.Customer, new UpdateAssistCategoryRequest { Name = "车牌号" }, default));

        Assert.Contains("同名", ex.Message);
    }

    [Fact]
    public async Task GetNameAndHierarchy_FallBackToBuiltInTextForUnknownType()
    {
        // 历史凭证里可能留着已被删掉或从未播种的编号，取不到类别时必须回落到枚举文案而不是抛异常。
        var created = await _service.CreateCustomAsync(_accountSet.Id, CreateReq("车牌号"), default);
        Assert.Equal("车牌号", await _service.GetNameAsync(_accountSet.Id, created.Type, default));
        Assert.Equal("客户", await _service.GetNameAsync(_accountSet.Id, (int)AssistType.Customer, default));

        await _service.DeleteAsync(_accountSet.Id, created.Type, default);
        Assert.Equal("部门", await _service.GetNameAsync(_accountSet.Id, (int)AssistType.Department, default));
        Assert.True(await _service.IsHierarchicalAsync(_accountSet.Id, (int)AssistType.Department, default));
    }

    [Fact]
    public async Task GetList_ItemCountFollowsCategoryTypeNotName()
    {
        // 档案按编号归属：内置「职员」改名成别的，档案数仍应挂在同一类别上。
        await _service.RenameAsync(_accountSet.Id, (int)AssistType.Employee, new UpdateAssistCategoryRequest { Name = "员工" }, default);
        _db.Context.AssistItems.Add(AssistItem.Create(_accountSet.Id, AssistType.Employee, "001", "张三"));
        _db.Context.AssistItems.Add(AssistItem.Create(_accountSet.Id, AssistType.Employee, "002", "李四"));
        _db.Context.AssistItems.Add(AssistItem.Create(_accountSet.Id, AssistType.Customer, "K01", "某客户"));
        await _db.Context.SaveChangesAsync();

        var listed = await ListAsync();

        Assert.Equal(2, listed.Single(c => c.Type == (int)AssistType.Employee).ItemCount);
        Assert.Equal("员工", listed.Single(c => c.Type == (int)AssistType.Employee).Name);
        Assert.Equal(1, listed.Single(c => c.Type == (int)AssistType.Customer).ItemCount);
        Assert.Equal(0, listed.Single(c => c.Type == (int)AssistType.Vendor).ItemCount);
    }
}
