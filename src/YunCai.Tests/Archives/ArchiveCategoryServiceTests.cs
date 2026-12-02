using Microsoft.EntityFrameworkCore;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Accounting.Application;
using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.Assist.Infrastructure;
using YunCai.Modules.Archives.Application;
using YunCai.Modules.Archives.Domain;
using YunCai.Modules.Archives.Infrastructure;
using YunCai.Modules.Vouchers.Application;
using YunCai.Modules.Vouchers.Infrastructure;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Archives;

/// <summary>
/// 电子档案分类树测试：内置节点懒播种且不可改名 / 删除、同级判重（异级同名允许）、
/// 名称不得含路径分隔符、重命名要把该子树下的档案路径一并改写、有子节点或已挂档案不可删除。
/// </summary>
public sealed class ArchiveCategoryServiceTests : IDisposable
{
    private readonly SqliteTestContext _db = new();
    private readonly AccountSet _accountSet;
    private readonly ArchiveCategoryService _service;
    private readonly ArchiveRepository _archives;

    public ArchiveCategoryServiceTests()
    {
        _accountSet = _db.AddAccountSet("分类账套");
        _archives = new ArchiveRepository(_db.Context);
        _service = new ArchiveCategoryService(
            new AccountSetRepository(_db.Context),
            new ArchiveCategoryRepository(_db.Context),
            _archives);
    }

    public void Dispose() => _db.Dispose();

    private async Task<ArchiveCategoryDto> RootAsync() =>
        (await _service.GetListAsync(_accountSet.Id)).Single(c => c.Name == ArchiveCategoryService.AllFilesName);

    private async Task<ArchiveCategoryDto> AddAsync(string name, Guid? parentId = null) =>
        await _service.CreateAsync(_accountSet.Id, new SaveArchiveCategoryRequest { Name = name, ParentId = parentId });

    private async Task<ArchiveItemDto> AddArchiveAsync(string category)
    {
        var service = new ArchiveService(
            new AccountSetRepository(_db.Context),
            _archives,
            new VoucherService(
                new AccountSetRepository(_db.Context),
                new AccountRepository(_db.Context),
                new AssistItemRepository(_db.Context),
                new VoucherRepository(_db.Context),
                new AccountAssistGuard()));
        return await service.CreateAsync(_accountSet.Id, new SaveArchiveRequest
        {
            FileName = "扫描件.pdf",
            Category = category,
            DocType = "发票",
            Uploader = "管理员",
        });
    }

    [Fact]
    public async Task GetList_SeedsBuiltInTreeOnceAndIsIdempotent()
    {
        var first = await _service.GetListAsync(_accountSet.Id);

        Assert.Equal(1 + ArchiveCategoryService.BuiltInFolders.Length + 1, first.Count);
        Assert.All(first, c => Assert.True(c.IsSystem));
        var root = first.Single(c => c.Name == ArchiveCategoryService.AllFilesName);
        Assert.Null(root.ParentId);
        Assert.Equal(ArchiveCategoryService.BuiltInFolders,
            first.Where(c => c.ParentId == root.Id).OrderBy(c => c.SortOrder).Select(c => c.Name).ToArray());
        var backup = first.Single(c => c.Name == ArchiveCategoryService.BackupName);
        Assert.Null(backup.ParentId);

        var again = await _service.GetListAsync(_accountSet.Id);
        Assert.Equal(first.Count, again.Count);
    }

    [Fact]
    public async Task Create_UnderBuiltInNode_SucceedsWithIncrementedSortOrder()
    {
        var root = await RootAsync();

        var a = await AddAsync("合同", root.Id);
        var b = await AddAsync("制度", root.Id);

        Assert.False(a.IsSystem);
        // 内置根节点从 0 起编号，自建子节点接在同级最大值之后，前端按该序渲染目录
        Assert.True(b.SortOrder > a.SortOrder);
    }

    [Fact]
    public async Task Create_SameNameUnderSameParent_CaseSensitiveTrimmedComparison_Rejected()
    {
        var root = await RootAsync();
        await AddAsync("合同", root.Id);

        var ex = await Assert.ThrowsAsync<ArchiveException>(() => AddAsync(" 合同 ", root.Id));

        Assert.Equal("同级下已存在同名分类。", ex.Message);
    }

    [Fact]
    public async Task Create_SameNameUnderDifferentParent_Allowed()
    {
        var root = await RootAsync();
        var parent = await AddAsync("2026", root.Id);

        var child = await AddAsync("2026", parent.Id);

        Assert.Equal(parent.Id, child.ParentId);
    }

    [Fact]
    public async Task Create_UnknownParent_Throws()
    {
        await RootAsync();

        var ex = await Assert.ThrowsAsync<ArchiveException>(() => AddAsync("孤儿", Guid.NewGuid()));

        Assert.Equal("上级分类不存在。", ex.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Create_BlankName_Throws(string name)
    {
        var root = await RootAsync();

        var ex = await Assert.ThrowsAsync<ArchiveException>(() => AddAsync(name, root.Id));

        Assert.Equal("分类名称不能为空。", ex.Message);
    }

    [Theory]
    [InlineData("合同>附件")]
    [InlineData("合同/附件")]
    [InlineData("合同\\附件")]
    public async Task Create_NameWithSeparator_Throws(string name)
    {
        var root = await RootAsync();

        var ex = await Assert.ThrowsAsync<ArchiveException>(() => AddAsync(name, root.Id));

        // 名称进的是档案 Category 路径，混入分隔符会让按子树过滤与重命名同步全部失效
        Assert.Equal("分类名称不能包含路径分隔符。", ex.Message);
    }

    [Fact]
    public async Task Create_ForUnknownAccountSet_Throws()
    {
        var ex = await Assert.ThrowsAsync<ArchiveException>(() => _service.CreateAsync(
            Guid.NewGuid(), new SaveArchiveCategoryRequest { Name = "甲" }));

        Assert.Equal("指定的账套不存在。", ex.Message);
    }

    [Fact]
    public async Task Rename_BuiltInNode_IsRejected()
    {
        var root = await RootAsync();

        var ex = await Assert.ThrowsAsync<ArchiveException>(() =>
            _service.RenameAsync(_accountSet.Id, root.Id, new SaveArchiveCategoryRequest { Name = "改个名" }));

        Assert.Equal("内置分类不能重命名。", ex.Message);
    }

    [Fact]
    public async Task Rename_NonExistent_ReturnsNull()
    {
        await RootAsync();

        Assert.Null(await _service.RenameAsync(_accountSet.Id, Guid.NewGuid(), new SaveArchiveCategoryRequest { Name = "甲" }));
    }

    [Fact]
    public async Task Rename_SiblingNameTaken_ThrowsAndOwnNameIsAllowed()
    {
        var root = await RootAsync();
        await AddAsync("合同", root.Id);
        var other = await AddAsync("制度", root.Id);

        var conflict = await Assert.ThrowsAsync<ArchiveException>(() =>
            _service.RenameAsync(_accountSet.Id, other.Id, new SaveArchiveCategoryRequest { Name = "合同" }));
        Assert.Equal("同级下已存在同名分类。", conflict.Message);

        var same = await _service.RenameAsync(_accountSet.Id, other.Id, new SaveArchiveCategoryRequest { Name = " 制度 " });
        Assert.Equal("制度", same!.Name);
    }

    [Fact]
    public async Task Rename_RewritesArchivesUnderTheWholeSubtree()
    {
        var root = await RootAsync();
        var parent = await AddAsync("合同", root.Id);
        var child = await AddAsync("2026", parent.Id);
        var direct = await AddArchiveAsync($"所有文件>合同");
        var nested = await AddArchiveAsync($"所有文件>合同>{child.Name}");
        var unrelated = await AddArchiveAsync("所有文件>回单");

        await _service.RenameAsync(_accountSet.Id, parent.Id, new SaveArchiveCategoryRequest { Name = "合同归档" });

        var paths = (await _db.Context.ArchiveItems.ToListAsync()).ToDictionary(i => i.Id, i => i.Category);
        Assert.Equal("所有文件>合同归档", paths[direct.Id]);
        // 孙级节点下的档案也要跟着改，否则目录树与文件失联
        Assert.Equal("所有文件>合同归档>2026", paths[nested.Id]);
        Assert.Equal("所有文件>回单", paths[unrelated.Id]);
    }

    [Fact]
    public async Task Rename_RootLevelCustomNode_OnlyRewritesItsOwnPath()
    {
        var parent = await AddAsync("外部资料");
        var child = await AddAsync("扫描件", parent.Id);
        await AddArchiveAsync($"外部资料>扫描件");

        await _service.RenameAsync(_accountSet.Id, parent.Id, new SaveArchiveCategoryRequest { Name = "第三方" });

        Assert.Equal("第三方>扫描件", (await _db.Context.ArchiveItems.SingleAsync()).Category);
        Assert.Equal(child.Id, (await _service.GetListAsync(_accountSet.Id)).Single(c => c.Name == "扫描件").Id);
    }

    [Fact]
    public async Task Delete_BuiltInNode_IsRejected()
    {
        var root = await RootAsync();

        var ex = await Assert.ThrowsAsync<ArchiveException>(() => _service.DeleteAsync(_accountSet.Id, root.Id));

        Assert.Equal("内置分类不能删除。", ex.Message);
    }

    [Fact]
    public async Task Delete_NonExistent_ReturnsFalse()
    {
        await RootAsync();

        Assert.False(await _service.DeleteAsync(_accountSet.Id, Guid.NewGuid()));
    }

    [Fact]
    public async Task Delete_WithChildren_IsRejectedUntilChildrenGone()
    {
        var root = await RootAsync();
        var parent = await AddAsync("合同", root.Id);
        await AddAsync("2026", parent.Id);

        var ex = await Assert.ThrowsAsync<ArchiveException>(() => _service.DeleteAsync(_accountSet.Id, parent.Id));

        Assert.Equal("请先删除该分类下的子分类。", ex.Message);
        Assert.Contains(await _service.GetListAsync(_accountSet.Id), c => c.Id == parent.Id);
    }

    [Fact]
    public async Task Delete_WithArchivesInItsOwnPath_IsRejected()
    {
        var root = await RootAsync();
        var parent = await AddAsync("合同", root.Id);
        var child = await AddAsync("2026", parent.Id);
        await AddArchiveAsync("所有文件>合同");

        // 有子节点时先报「先删子分类」，文案不能跳级
        var blockedByChild = await Assert.ThrowsAsync<ArchiveException>(() => _service.DeleteAsync(_accountSet.Id, parent.Id));
        Assert.Equal("请先删除该分类下的子分类。", blockedByChild.Message);

        // 子节点里没档案，可以先删掉它，父节点随即改报「分类下已有档案」
        Assert.True(await _service.DeleteAsync(_accountSet.Id, child.Id));
        var blockedByArchive = await Assert.ThrowsAsync<ArchiveException>(() => _service.DeleteAsync(_accountSet.Id, parent.Id));
        Assert.Equal("该分类下已有档案，不能删除。", blockedByArchive.Message);
    }

    [Fact]
    public async Task Delete_LegacyArchiveStoredByLeafName_StillBlocks()
    {
        // 历史档案的 Category 可能只存了叶子名（没有路径），删除判重必须把它算进来
        var parent = await AddAsync("合同");
        await AddArchiveAsync("合同");

        var ex = await Assert.ThrowsAsync<ArchiveException>(() => _service.DeleteAsync(_accountSet.Id, parent.Id));

        Assert.Equal("该分类下已有档案，不能删除。", ex.Message);
    }

    [Fact]
    public async Task Delete_IdleCustomNode_Succeeds()
    {
        var root = await RootAsync();
        var node = await AddAsync("临时", root.Id);

        Assert.True(await _service.DeleteAsync(_accountSet.Id, node.Id));

        Assert.DoesNotContain(await _service.GetListAsync(_accountSet.Id), c => c.Id == node.Id);
    }

    [Fact]
    public async Task CategoriesAreScopedToAccountSet()
    {
        var other = _db.AddAccountSet("另一个账套");
        var root = await RootAsync();
        await AddAsync("合同", root.Id);

        var otherList = await _service.GetListAsync(other.Id);

        // 另一个账套自己播种，看不到本账套的自建节点
        Assert.DoesNotContain(otherList, c => c.Name == "合同");
        Assert.Equal(ArchiveCategoryService.BuiltInFolders.Length + 2, otherList.Count);
    }
}
