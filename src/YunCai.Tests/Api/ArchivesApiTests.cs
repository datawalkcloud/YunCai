using System.Net;
using System.Net.Http.Json;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Api;

/// <summary>
/// 电子档案接口测试：锁定 HTTP 层才有的行为——下载走原始字节与文件名、空间额度按删除释放、
/// 归档/制单人取登录态里的显示名、分类改名后档案路径跟着改写，以及业务校验一律 400 中文文案不外泄堆栈。
/// </summary>
public sealed class ArchivesApiTests : IDisposable
{
    private const string Controller = "Archives";
    private readonly ApiHarness _harness = new();

    public void Dispose() => _harness.Dispose();

    private static string Path(Guid id) => ApiHarness.ResourcePath(id, Controller);

    /// <summary>一段可校验的正文（不能全用零字节，否则 base64 往返写坏也测不出来）。</summary>
    private static readonly byte[] Body = "回单正文-第1页-￥113.00"u8.ToArray();

    private static string BodyBase64 => Convert.ToBase64String(Body);

    private async Task<ArchiveStub> CreateArchiveAsync(Guid set, string fileName, string category = "所有文件>发票", string? fileBase64 = null)
    {
        var response = await _harness.Client.PostAsJsonAsync(Path(set), new
        {
            fileName,
            category,
            docType = "银行回单",
            fileBase64 = fileBase64 ?? BodyBase64,
            matter = "采购付款",
            uploader = "张三",
            source = "银行回单",
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ArchiveStub>())!;
    }

    private async Task<List<ArchiveStub>> GetListAsync(Guid set, string route = "")
    {
        var response = await _harness.Client.GetAsync($"{Path(set)}{route}");
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<List<ArchiveStub>>())!;
    }

    [Fact]
    public async Task Download_ReturnsTheOriginalBytesAndFileName()
    {
        var set = await _harness.CreateAccountSetAsync("档案下载");
        var archive = await CreateArchiveAsync(set, "工商银行回单1102.pdf");

        var response = await _harness.Client.GetAsync($"{Path(set)}/{archive.Id}/download");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        // 上传走 Base64、下载必须还原成原始字节，中间任何一次编码/截断都会在这里露出来
        Assert.Equal(Body, bytes);
        var disposition = response.Content.Headers.ContentDisposition!;
        // 中文文件名只落在 RFC 5987 的 filename* 上（filename 是 ASCII 兜底，会被打成下划线），
        // 一旦下载改成不带文件名的 File()，浏览器就退化成 URL 段名，这里会先红
        Assert.Equal("工商银行回单1102.pdf", Uri.UnescapeDataString(disposition.FileNameStar!.Trim('"')));
    }

    [Fact]
    public async Task Download_ForMetadataOnlyArchive_Returns404InsteadOfEmptyFile()
    {
        var set = await _harness.CreateAccountSetAsync("档案空内容");
        var meta = await CreateArchiveAsync(set, "纸质原件登记.pdf", fileBase64: "");

        var response = await _harness.Client.GetAsync($"{Path(set)}/{meta.Id}/download");

        // 只登记元数据的档案没有内容可给，不能返回一个 0 字节文件让前端以为下载成功
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Download_FromAnotherAccountSet_Returns404()
    {
        var owner = await _harness.CreateAccountSetAsync("档案甲账套");
        var other = await _harness.CreateAccountSetAsync("档案乙账套");
        var archive = await CreateArchiveAsync(owner, "归属甲的附件.pdf");

        var response = await _harness.Client.GetAsync($"{Path(other)}/{archive.Id}/download");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Usage_ReportsQuotaAndTracksBytesAcrossDelete()
    {
        var set = await _harness.CreateAccountSetAsync("档案空间");
        var empty = await ReadUsageAsync(set);
        Assert.Equal(0L, empty.UsedBytes);
        Assert.Equal(10L * 1024 * 1024, empty.TotalBytes);

        var archive = await CreateArchiveAsync(set, "有内容的.pdf");
        var afterCreate = await ReadUsageAsync(set);
        Assert.Equal(Body.LongLength, afterCreate.UsedBytes);
        Assert.Equal(Body.LongLength, archive.FileSize);

        await _harness.Client.DeleteAsync($"{Path(set)}/{archive.Id}");

        // 删除要真的把字节还回去，否则额度只增不减，用户很快被自己删掉的档案挤爆
        var afterDelete = await ReadUsageAsync(set);
        Assert.Equal(0L, afterDelete.UsedBytes);
    }

    [Fact]
    public async Task Create_ExceedingFreeQuota_Returns400WithChineseReason()
    {
        var set = await _harness.CreateAccountSetAsync("档案超额");
        var sixMb = Convert.ToBase64String(new byte[6 * 1024 * 1024]);

        var first = await _harness.Client.PostAsJsonAsync(Path(set), new { fileName = "a.bin", category = "所有文件>发票", docType = "凭证附件", fileBase64 = sixMb, uploader = "张三" });
        first.EnsureSuccessStatusCode();

        var second = await _harness.Client.PostAsJsonAsync(Path(set), new { fileName = "b.bin", category = "所有文件>发票", docType = "凭证附件", fileBase64 = sixMb, uploader = "张三" });

        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
        Assert.Contains("归档空间不足", await second.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Create_BadBase64_Returns400WithoutLeakingStack()
    {
        var set = await _harness.CreateAccountSetAsync("档案坏编码");

        var response = await _harness.Client.PostAsJsonAsync(Path(set), new { fileName = "x.pdf", category = "所有文件>发票", docType = "凭证附件", fileBase64 = "这不是base64!!!", uploader = "张三" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        Assert.Contains("合法的 Base64", text);
        Assert.DoesNotContain("StackTrace", text);
    }

    [Fact]
    public async Task Create_BlankUploader_Returns400()
    {
        var set = await _harness.CreateAccountSetAsync("档案缺上传人");

        var response = await _harness.Client.PostAsJsonAsync(Path(set), new { fileName = "x.pdf", category = "所有文件>发票", docType = "凭证附件", uploader = "  " });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("上传人不能为空", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Archive_MovesRowOutOfPendingListAndRecordsLoginDisplayName()
    {
        var set = await _harness.CreateAccountSetAsync("档案归档");
        var archive = await CreateArchiveAsync(set, "已归档附件.pdf");

        var count = await _harness.Client.PostAsJsonAsync($"{Path(set)}/archive", new { ids = new[] { archive.Id, Guid.NewGuid() } });
        count.EnsureSuccessStatusCode();

        // 批量接口按命中数返回，混入的不存在 id 不能算成功
        Assert.Equal(1, await count.Content.ReadFromJsonAsync<int>());
        Assert.Empty(await GetListAsync(set));

        var archived = Assert.Single(await GetListAsync(set, "/archived"));
        Assert.Equal(ApiHarness.TokenDisplayName, archived.ArchivedBy);
    }

    [Fact]
    public async Task AuditAndPaperAndLinkVoucher_UpdateRowsAndReturnHitCounts()
    {
        var set = await _harness.CreateAccountSetAsync("档案批量操作");
        var a = await CreateArchiveAsync(set, "第一份.pdf");
        var b = await CreateArchiveAsync(set, "第二份.pdf");

        var audit = await _harness.Client.PostAsJsonAsync($"{Path(set)}/audit", new { ids = new[] { a.Id }, audited = true });
        audit.EnsureSuccessStatusCode();
        var paper = await _harness.Client.PostAsJsonAsync($"{Path(set)}/paper", new { ids = new[] { a.Id, b.Id }, isPaper = true });
        paper.EnsureSuccessStatusCode();
        var link = await _harness.Client.PostAsJsonAsync($"{Path(set)}/link-voucher", new { ids = new[] { b.Id }, voucherText = "2026年11月 记-9" });
        link.EnsureSuccessStatusCode();

        Assert.Equal(1, await audit.Content.ReadFromJsonAsync<int>());
        Assert.Equal(2, await paper.Content.ReadFromJsonAsync<int>());
        Assert.Equal(1, await link.Content.ReadFromJsonAsync<int>());

        var rows = await GetListAsync(set);
        var first = rows.Single(r => r.Id == a.Id);
        Assert.Equal("已审核", first.StatusText);
        Assert.True(first.IsPaper);
        Assert.Null(first.VoucherText);
        var second = rows.Single(r => r.Id == b.Id);
        Assert.Equal("2026年11月 记-9", second.VoucherText);
    }

    [Fact]
    public async Task Update_MissingArchive_Returns404()
    {
        var set = await _harness.CreateAccountSetAsync("档案改不到");

        var response = await _harness.Client.PutAsJsonAsync($"{Path(set)}/{Guid.NewGuid()}", new { fileName = "任意.pdf", category = "所有文件>发票", docType = "凭证附件", uploader = "张三" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Update_ChangesMetadataButKeepsStoredContent()
    {
        var set = await _harness.CreateAccountSetAsync("档案改元数据");
        var archive = await CreateArchiveAsync(set, "原名.pdf");

        var response = await _harness.Client.PutAsJsonAsync($"{Path(set)}/{archive.Id}", new
        {
            fileName = "改名后.pdf",
            category = "所有文件>回单",
            docType = "银行回单",
            matter = "改后的事项",
            uploader = "张三",
        });
        response.EnsureSuccessStatusCode();

        var row = Assert.Single(await GetListAsync(set));
        Assert.Equal("改名后.pdf", row.FileName);
        Assert.Equal("所有文件>回单", row.Category);
        Assert.Equal("改后的事项", row.Matter);
        // 元数据修改不带文件内容，原字节必须还在
        Assert.Equal(Body.LongLength, row.FileSize);
        var download = await _harness.Client.GetAsync($"{Path(set)}/{archive.Id}/download");
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
    }

    [Fact]
    public async Task Delete_Twice_SecondIs404()
    {
        var set = await _harness.CreateAccountSetAsync("档案重复删");
        var archive = await CreateArchiveAsync(set, "删一次.pdf");

        var first = await _harness.Client.DeleteAsync($"{Path(set)}/{archive.Id}");
        var second = await _harness.Client.DeleteAsync($"{Path(set)}/{archive.Id}");

        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, second.StatusCode);
    }

    [Fact]
    public async Task Categories_FirstReadSeedsTheBuiltInTree()
    {
        var set = await _harness.CreateAccountSetAsync("档案分类播种");

        var nodes = await GetCategoriesAsync(set);

        var allFiles = nodes.Single(c => c.Name == "所有文件");
        Assert.True(allFiles.IsSystem);
        Assert.Null(allFiles.ParentId);
        // 七个内置目录挂在「所有文件」下，「数据备份」是独立根节点，前端据此渲染左树
        Assert.Equal(
            ["凭证附件", "回单", "发票", "现金流水", "票据", "工资", "资产"],
            nodes.Where(c => c.ParentId == allFiles.Id).OrderBy(c => c.SortOrder).Select(c => c.Name).ToArray());
        var backup = nodes.Single(c => c.Name == "数据备份");
        Assert.Null(backup.ParentId);
        Assert.True(backup.IsSystem);
        Assert.Equal(9, nodes.Count);
    }

    [Fact]
    public async Task RenameCategory_RewritesEveryArchivePathUnderIt()
    {
        var set = await _harness.CreateAccountSetAsync("档案分类改名");
        var nodes = await GetCategoriesAsync(set);
        var allFiles = nodes.Single(c => c.Name == "所有文件");
        var created = await CreateCategoryAsync(set, allFiles.Id, "合同");
        await CreateCategoryAsync(set, created.Id, "2026");
        await CreateArchiveAsync(set, "采购合同.pdf", category: $"所有文件>{created.Name}>2026");

        var rename = await _harness.Client.PutAsJsonAsync($"{Path(set)}/categories/{created.Id}", new { name = "采购合同" });
        rename.EnsureSuccessStatusCode();

        var row = Assert.Single(await GetListAsync(set));
        Assert.Equal("所有文件>采购合同>2026", row.Category);
    }

    [Fact]
    public async Task CategoryEndpoints_RefuseToChangeOrDeleteBuiltInNodes()
    {
        var set = await _harness.CreateAccountSetAsync("档案内置分类");
        var nodes = await GetCategoriesAsync(set);
        var invoice = nodes.Single(c => c.Name == "发票");

        var rename = await _harness.Client.PutAsJsonAsync($"{Path(set)}/categories/{invoice.Id}", new { name = "改掉的发票" });
        var remove = await _harness.Client.DeleteAsync($"{Path(set)}/categories/{invoice.Id}");

        Assert.Equal(HttpStatusCode.BadRequest, rename.StatusCode);
        Assert.Contains("内置分类不能重命名", await rename.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, remove.StatusCode);
        Assert.Contains("内置分类不能删除", await remove.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task CreateCategory_DuplicateSiblingName_Returns400()
    {
        var set = await _harness.CreateAccountSetAsync("档案分类重名");
        var nodes = await GetCategoriesAsync(set);
        var allFiles = nodes.Single(c => c.Name == "所有文件");
        await CreateCategoryAsync(set, allFiles.Id, "合同");

        var response = await _harness.Client.PostAsJsonAsync($"{Path(set)}/categories", new { parentId = allFiles.Id, name = " 合同 " });

        // 判重前先 Trim，前端漏掉空格不能绕过去重
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("同名分类", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task CategoryActions_ForUnknownIds_Return404()
    {
        var set = await _harness.CreateAccountSetAsync("档案分类越界");

        var rename = await _harness.Client.PutAsJsonAsync($"{Path(set)}/categories/{Guid.NewGuid()}", new { name = "没人认领" });
        var remove = await _harness.Client.DeleteAsync($"{Path(set)}/categories/{Guid.NewGuid()}");
        var badParent = await _harness.Client.PostAsJsonAsync($"{Path(set)}/categories", new { parentId = Guid.NewGuid(), name = "挂空" });

        Assert.Equal(HttpStatusCode.NotFound, rename.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, remove.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badParent.StatusCode);
        Assert.Contains("上级分类不存在", await badParent.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task VoucherFromArchives_CreatesOneMergedVoucherAndWritesBackItsNumber()
    {
        var set = await _harness.CreateAccountSetAsync("档案生成凭证");
        var expense = _harness.AddRootAccount(set, "6602", "管理费用");
        var expenseDetail = _harness.AddChildAccount(expense, "660201", "办公费");
        var bank = _harness.AddRootAccount(set, "1002", "银行存款");
        var bankDetail = _harness.AddChildAccount(bank, "100201", "工行");
        var a = await CreateArchiveAsync(set, "发票1.pdf");
        var b = await CreateArchiveAsync(set, "发票2.pdf");

        var response = await _harness.Client.PostAsJsonAsync($"{Path(set)}/voucher-from", new
        {
            ids = new[] { a.Id, b.Id },
            date = "2026-11-05",
            word = "记",
            amount = 113.00,
            debitAccountId = expenseDetail,
            creditAccountId = bankDetail,
        });
        response.EnsureSuccessStatusCode();

        // 前端读的是 voucherText 这个字段名，改名会让页面拿到 undefined
        var body = await response.Content.ReadFromJsonAsync<VoucherTextStub>();
        Assert.Equal("记-1", body!.VoucherText);

        var vouchers = await _harness.Client.GetFromJsonAsync<List<VoucherStub>>($"/accountsets/{set}/Vouchers");
        var voucher = Assert.Single(vouchers!);
        Assert.Equal(2, voucher.AttachmentCount);
        Assert.Equal(ApiHarness.TokenDisplayName, voucher.Preparer);

        // 生成后两份档案都回写凭证字号，页面据此显示「已关联」
        Assert.All(await GetListAsync(set), row => Assert.Equal("记-1", row.VoucherText));
    }

    [Fact]
    public async Task VoucherFromArchives_InvalidRequest_Returns400NamingTheMissingField()
    {
        var set = await _harness.CreateAccountSetAsync("档案出票校验");
        var expense = _harness.AddRootAccount(set, "6602", "管理费用");
        var a = await CreateArchiveAsync(set, "发票.pdf");

        var noSelection = await _harness.Client.PostAsJsonAsync($"{Path(set)}/voucher-from", new { ids = Array.Empty<Guid>(), date = "2026-11-05", amount = 100, debitAccountId = expense, creditAccountId = expense });
        var zeroAmount = await _harness.Client.PostAsJsonAsync($"{Path(set)}/voucher-from", new { ids = new[] { a.Id }, date = "2026-11-05", amount = 0, debitAccountId = expense, creditAccountId = expense });
        var sameAccount = await _harness.Client.PostAsJsonAsync($"{Path(set)}/voucher-from", new { ids = new[] { a.Id }, date = "2026-11-05", amount = 100, debitAccountId = expense, creditAccountId = expense });

        Assert.Equal(HttpStatusCode.BadRequest, noSelection.StatusCode);
        Assert.Contains("请先勾选", await noSelection.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, zeroAmount.StatusCode);
        Assert.Contains("凭证金额需大于 0", await zeroAmount.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, sameAccount.StatusCode);
        Assert.Contains("借方与贷方科目不能相同", await sameAccount.Content.ReadAsStringAsync());

        var none = await _harness.Client.GetFromJsonAsync<List<VoucherStub>>($"/accountsets/{set}/Vouchers");
        Assert.Empty(none!);
    }

    private async Task<UsageStub> ReadUsageAsync(Guid set)
    {
        var response = await _harness.Client.GetAsync($"{Path(set)}/usage");
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<UsageStub>())!;
    }

    private async Task<CategoryStub> CreateCategoryAsync(Guid set, Guid parentId, string name)
    {
        var response = await _harness.Client.PostAsJsonAsync($"{Path(set)}/categories", new { parentId, name });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CategoryStub>())!;
    }

    private async Task<List<CategoryStub>> GetCategoriesAsync(Guid set)
    {
        var response = await _harness.Client.GetAsync($"{Path(set)}/categories");
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<List<CategoryStub>>())!;
    }

    private sealed record ArchiveStub(Guid Id, string FileName, string Category, long FileSize, string StatusText, string? VoucherText, string? Matter, bool IsPaper, bool IsArchived, string? ArchivedBy);

    private sealed record UsageStub(long UsedBytes, long TotalBytes);

    private sealed record CategoryStub(Guid Id, Guid? ParentId, string Name, int SortOrder, bool IsSystem);

    private sealed record VoucherTextStub(string VoucherText);

    private sealed record VoucherStub(Guid Id, string VoucherNo, int AttachmentCount, string Preparer);
}
