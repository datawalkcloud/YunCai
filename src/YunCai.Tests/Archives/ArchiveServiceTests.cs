using Microsoft.EntityFrameworkCore;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Accounting.Application;
using YunCai.Modules.Accounting.Domain;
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
/// 电子档案服务测试：Base64 解码失败与空间额度、元数据修改不动文件内容、
/// 批量审核 / 纸质 / 关联凭证只计命中条数、归档后从未归档列表消失且重复归档不覆盖首次归档人、
/// 下载按账套隔离，以及由档案生成凭证的附件数与摘要回落口径。
/// </summary>
public sealed class ArchiveServiceTests : IDisposable
{
    private readonly SqliteTestContext _db = new();
    private readonly AccountSet _accountSet;
    private readonly ArchiveRepository _archives;
    private readonly ArchiveService _service;
    private readonly Account _expenseAccount;
    private readonly Account _bankAccount;

    public ArchiveServiceTests()
    {
        _accountSet = _db.AddAccountSet("档案账套");
        _expenseAccount = _db.AddAccount(_accountSet, "660201", "管理费用-办公费");
        _bankAccount = _db.AddAccount(_accountSet, "100201", "银行存款");
        _archives = new ArchiveRepository(_db.Context);
        _service = new ArchiveService(
            new AccountSetRepository(_db.Context),
            _archives,
            new VoucherService(
                new AccountSetRepository(_db.Context),
                new AccountRepository(_db.Context),
                new AssistItemRepository(_db.Context),
                new VoucherRepository(_db.Context),
                new AccountAssistGuard()));
    }

    public void Dispose() => _db.Dispose();

    private static SaveArchiveRequest Request(
        string fileName = "回单.pdf",
        string category = "所有文件>回单",
        string docType = "银行回单",
        string? fileBase64 = null,
        string uploader = "管理员",
        string? matter = "支付办公用品") => new()
    {
        FileName = fileName,
        Category = category,
        DocType = docType,
        FileBase64 = fileBase64,
        Uploader = uploader,
        Matter = matter,
        RelatedDoc = "银行日记账",
        RelatedNo = "BK-1",
        Source = "财务系统",
    };

    private static string Base64Of(int bytes) => Convert.ToBase64String(new byte[bytes]);

    private async Task<ArchiveItemDto> CreateAsync(SaveArchiveRequest? request = null) => await _service.CreateAsync(_accountSet.Id, request ?? Request());

    [Fact]
    public async Task Create_WithoutFileContent_RegistersMetadataOnly()
    {
        var dto = await CreateAsync();

        Assert.Equal("回单.pdf", dto.FileName);
        Assert.Equal(0L, dto.FileSize);
        Assert.Equal("未审核", dto.StatusText);
        Assert.False(dto.IsArchived);
        Assert.False(dto.IsPaper);
        Assert.Null(dto.ArchivedBy);
        Assert.Single(await _service.GetListAsync(_accountSet.Id), item => item.Id == dto.Id);
        Assert.Empty(await _service.GetArchivedListAsync(_accountSet.Id));
    }

    [Fact]
    public async Task Create_WithFileContent_RecordsSizeAndAllowsDownload()
    {
        var dto = await CreateAsync(Request(fileBase64: Base64Of(2048)));

        Assert.Equal(2048L, dto.FileSize);
        var download = await _service.DownloadAsync(_accountSet.Id, dto.Id);
        Assert.NotNull(download);
        Assert.Equal("回单.pdf", download!.Value.FileName);
        Assert.Equal(2048, download.Value.Content.Length);
        Assert.Equal(2048L, (await _service.GetUsageAsync(_accountSet.Id)).UsedBytes);
    }

    [Fact]
    public async Task Create_InvalidBase64_ThrowsChineseHint()
    {
        var ex = await Assert.ThrowsAsync<ArchiveException>(
            () => CreateAsync(Request(fileBase64: "这不是base64!")));

        Assert.Equal("文件内容不是合法的 Base64 数据。", ex.Message);
        Assert.Empty(await _service.GetListAsync(_accountSet.Id));
    }

    [Fact]
    public async Task Create_BeyondFreeQuotaForAccountSet_IsRejected()
    {
        // 单文件都没超 10 MB，但同一账套累计到 12 MB 就必须拦下，否则免费版额度形同虚设
        await CreateAsync(Request(fileName: "a.pdf", fileBase64: Base64Of(6 * 1024 * 1024)));

        var ex = await Assert.ThrowsAsync<ArchiveException>(
            () => CreateAsync(Request(fileName: "b.pdf", fileBase64: Base64Of(6 * 1024 * 1024))));

        Assert.Contains("归档空间不足", ex.Message);
        Assert.Equal("a.pdf", Assert.Single(await _service.GetListAsync(_accountSet.Id)).FileName);
    }

    [Fact]
    public async Task Usage_ReportsFreeTierTotal()
    {
        await CreateAsync(Request(fileBase64: Base64Of(1024)));

        var usage = await _service.GetUsageAsync(_accountSet.Id);

        Assert.Equal(1024L, usage.UsedBytes);
        Assert.Equal(ArchiveItem.MaxFileBytes, usage.TotalBytes);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Create_BlankFileName_Throws(string fileName)
    {
        var ex = await Assert.ThrowsAsync<ArchiveException>(() => CreateAsync(Request(fileName: fileName)));

        Assert.Equal("文件名称不能为空。", ex.Message);
    }

    [Fact]
    public async Task Create_BlankUploader_Throws()
    {
        var ex = await Assert.ThrowsAsync<ArchiveException>(() => CreateAsync(Request(uploader: "  ")));

        Assert.Equal("上传人不能为空。", ex.Message);
    }

    [Fact]
    public async Task Create_TrimsFileNameAndKeepsOptionalBlanksAsNull()
    {
        var dto = await CreateAsync(Request(fileName: "  回单.pdf  "));

        Assert.Equal("回单.pdf", dto.FileName);
        Assert.Null(dto.CheckStatus);
    }

    [Fact]
    public async Task Create_ForUnknownAccountSet_Throws()
    {
        var ex = await Assert.ThrowsAsync<ArchiveException>(() => _service.CreateAsync(Guid.NewGuid(), Request()));

        Assert.Equal("指定的账套不存在。", ex.Message);
    }

    [Fact]
    public async Task Update_ChangesMetadataButKeepsStoredFile()
    {
        var created = await CreateAsync(Request(fileBase64: Base64Of(1024)));

        var updated = await _service.UpdateAsync(_accountSet.Id, created.Id,
            Request(fileName: "改名.pdf", matter: "改成别的事项"));

        Assert.NotNull(updated);
        Assert.Equal("改名.pdf", updated!.FileName);
        Assert.Equal("改成别的事项", updated.Matter);
        Assert.Equal(1024L, updated.FileSize);
        Assert.Equal(1024, (await _service.DownloadAsync(_accountSet.Id, created.Id))!.Value.Content.Length);
    }

    [Fact]
    public async Task Update_NonExistent_ReturnsNull()
    {
        Assert.Null(await _service.UpdateAsync(_accountSet.Id, Guid.NewGuid(), Request()));
    }

    [Fact]
    public async Task Update_BlankFileName_ThrowsWithoutPersisting()
    {
        var created = await CreateAsync();

        var ex = await Assert.ThrowsAsync<ArchiveException>(
            () => _service.UpdateAsync(_accountSet.Id, created.Id, Request(fileName: "  ")));

        Assert.Equal("文件名称不能为空。", ex.Message);
        Assert.Equal("回单.pdf", Assert.Single(await _service.GetListAsync(_accountSet.Id)).FileName);
    }

    [Fact]
    public async Task Delete_NonExistent_ReturnsFalseAndFreesSpaceWhenReal()
    {
        Assert.False(await _service.DeleteAsync(_accountSet.Id, Guid.NewGuid()));

        var created = await CreateAsync(Request(fileBase64: Base64Of(4096)));
        Assert.True(await _service.DeleteAsync(_accountSet.Id, created.Id));

        Assert.Empty(await _service.GetListAsync(_accountSet.Id));
        Assert.Equal(0L, (await _service.GetUsageAsync(_accountSet.Id)).UsedBytes);
    }

    [Fact]
    public async Task SetAudited_MixedIds_CountsOnlyExistingAndFlipsStatusText()
    {
        var a = await CreateAsync(Request(fileName: "a.pdf"));
        var b = await CreateAsync(Request(fileName: "b.pdf"));

        var affected = await _service.SetAuditedAsync(_accountSet.Id, new AuditArchiveRequest
        {
            Ids = [a.Id, b.Id, Guid.NewGuid()],
            Audited = true,
        });

        Assert.Equal(2, affected);
        var listed = await _service.GetListAsync(_accountSet.Id);
        Assert.All(listed, item => Assert.Equal("已审核", item.StatusText));

        await _service.SetAuditedAsync(_accountSet.Id, new AuditArchiveRequest { Ids = [a.Id], Audited = false });
        var afterUndo = await _service.GetListAsync(_accountSet.Id);
        Assert.Equal("未审核", afterUndo.Single(i => i.Id == a.Id).StatusText);
        Assert.Equal("已审核", afterUndo.Single(i => i.Id == b.Id).StatusText);
    }

    [Fact]
    public async Task SetPaper_TogglesFlagOnSelectedRowsOnly()
    {
        var a = await CreateAsync(Request(fileName: "a.pdf"));
        var b = await CreateAsync(Request(fileName: "b.pdf"));

        var affected = await _service.SetPaperAsync(_accountSet.Id, new PaperArchiveRequest { Ids = [a.Id], IsPaper = true });

        Assert.Equal(1, affected);
        var listed = await _service.GetListAsync(_accountSet.Id);
        Assert.True(listed.Single(i => i.Id == a.Id).IsPaper);
        Assert.False(listed.Single(i => i.Id == b.Id).IsPaper);
    }

    [Fact]
    public async Task LinkVoucher_BlankText_UnlinksInsteadOfStoringEmpty()
    {
        var created = await CreateAsync(Request());
        await _service.LinkVoucherAsync(_accountSet.Id, new LinkVoucherRequest { Ids = [created.Id], VoucherText = "2026年2月 记-1" });
        Assert.Equal("2026年2月 记-1", Assert.Single(await _service.GetListAsync(_accountSet.Id)).VoucherText);

        var affected = await _service.LinkVoucherAsync(_accountSet.Id, new LinkVoucherRequest { Ids = [created.Id], VoucherText = "   " });

        Assert.Equal(1, affected);
        Assert.Null(Assert.Single(await _service.GetListAsync(_accountSet.Id)).VoucherText);
    }

    [Fact]
    public async Task Archive_MovesItemOutOfPendingListAndKeepsFirstArchiver()
    {
        var created = await CreateAsync();

        var affected = await _service.ArchiveAsync(_accountSet.Id, new ArchiveIdsRequest { Ids = [created.Id, Guid.NewGuid()] }, "  张三  ");

        Assert.Equal(1, affected);
        Assert.Empty(await _service.GetListAsync(_accountSet.Id));
        var archived = Assert.Single(await _service.GetArchivedListAsync(_accountSet.Id));
        Assert.Equal("张三", archived.ArchivedBy);
        Assert.NotNull(archived.ArchivedAt);

        // 重复归档不刷新归档人：否则审计上看不出首次归档者
        await _service.ArchiveAsync(_accountSet.Id, new ArchiveIdsRequest { Ids = [created.Id] }, "李四");
        Assert.Equal("张三", Assert.Single(await _service.GetArchivedListAsync(_accountSet.Id)).ArchivedBy);
    }

    [Fact]
    public async Task Download_MissingItemOrEmptyContent_ReturnsNull()
    {
        Assert.Null(await _service.DownloadAsync(_accountSet.Id, Guid.NewGuid()));
        var metadataOnly = await CreateAsync();

        Assert.Null(await _service.DownloadAsync(_accountSet.Id, metadataOnly.Id));
    }

    [Fact]
    public async Task ArchivesAreScopedToAccountSet()
    {
        var mine = await CreateAsync(Request(fileBase64: Base64Of(20)));
        var other = _db.AddAccountSet("另一个账套");
        var otherService = new ArchiveService(
            new AccountSetRepository(_db.Context),
            new ArchiveRepository(_db.Context),
            new VoucherService(
                new AccountSetRepository(_db.Context),
                new AccountRepository(_db.Context),
                new AssistItemRepository(_db.Context),
                new VoucherRepository(_db.Context),
                new AccountAssistGuard()));
        await otherService.CreateAsync(other.Id, Request(fileName: "别人的.pdf", fileBase64: Base64Of(10)));

        Assert.Single(await _service.GetListAsync(_accountSet.Id));
        Assert.Single(await otherService.GetListAsync(other.Id));
        Assert.Equal(20L, (await _service.GetUsageAsync(_accountSet.Id)).UsedBytes);
        Assert.Equal(10L, (await otherService.GetUsageAsync(other.Id)).UsedBytes);
        // 拿 A 账套的档案 id 走 B 账套路径读不到任何东西
        Assert.Null(await otherService.DownloadAsync(other.Id, mine.Id));
        Assert.False(await otherService.DeleteAsync(other.Id, mine.Id));
    }

    [Fact]
    public async Task GenerateVoucher_EmptySelection_ThrowsBeforeTouchingVouchers()
    {
        var ex = await Assert.ThrowsAsync<ArchiveException>(() => _service.GenerateVoucherAsync(
            _accountSet.Id,
            new GenerateVoucherFromArchivesRequest { Ids = [], Date = new DateOnly(2026, 2, 10), Amount = 100m, DebitAccountId = _expenseAccount.Id, CreditAccountId = _bankAccount.Id },
            "管理员"));

        Assert.Equal("请先勾选要生成凭证的档案。", ex.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task GenerateVoucher_NonPositiveAmount_Throws(decimal amount)
    {
        var created = await CreateAsync();

        var ex = await Assert.ThrowsAsync<ArchiveException>(() => _service.GenerateVoucherAsync(
            _accountSet.Id,
            new GenerateVoucherFromArchivesRequest { Ids = [created.Id], Date = new DateOnly(2026, 2, 10), Amount = amount, DebitAccountId = _expenseAccount.Id, CreditAccountId = _bankAccount.Id },
            "管理员"));

        Assert.Equal("凭证金额需大于 0。", ex.Message);
    }

    [Fact]
    public async Task GenerateVoucher_SameAccountBothSides_Throws()
    {
        var created = await CreateAsync();

        var ex = await Assert.ThrowsAsync<ArchiveException>(() => _service.GenerateVoucherAsync(
            _accountSet.Id,
            new GenerateVoucherFromArchivesRequest { Ids = [created.Id], Date = new DateOnly(2026, 2, 10), Amount = 100m, DebitAccountId = _expenseAccount.Id, CreditAccountId = _expenseAccount.Id },
            "管理员"));

        Assert.Equal("借方与贷方科目不能相同。", ex.Message);
    }

    [Fact]
    public async Task GenerateVoucher_NoneOfTheIdsExist_Throws()
    {
        var ex = await Assert.ThrowsAsync<ArchiveException>(() => _service.GenerateVoucherAsync(
            _accountSet.Id,
            new GenerateVoucherFromArchivesRequest { Ids = [Guid.NewGuid()], Date = new DateOnly(2026, 2, 10), Amount = 100m, DebitAccountId = _expenseAccount.Id, CreditAccountId = _bankAccount.Id },
            "管理员"));

        Assert.Equal("选中的档案不存在。", ex.Message);
    }

    [Fact]
    public async Task GenerateVoucher_MergesSelectedArchivesIntoOneEntryPairAndWritesBackVoucherText()
    {
        var a = await CreateAsync(Request(fileName: "a.pdf", matter: "采购办公用品"));
        var b = await CreateAsync(Request(fileName: "b.pdf", matter: "采购办公用品"));

        var voucherText = await _service.GenerateVoucherAsync(
            _accountSet.Id,
            new GenerateVoucherFromArchivesRequest
            {
                Ids = [a.Id, b.Id],
                Date = new DateOnly(2026, 2, 10),
                Amount = 500m,
                DebitAccountId = _expenseAccount.Id,
                CreditAccountId = _bankAccount.Id,
            },
            "管理员");

        Assert.Equal("记-1", voucherText);
        var voucher = await _db.Context.Vouchers.Include(v => v.Entries).SingleAsync();
        Assert.Equal(2, voucher.AttachmentCount);
        Assert.Equal(2, voucher.Entries.Count);
        Assert.Contains(voucher.Entries, e => e.AccountId == _expenseAccount.Id && e.Debit == 500m);
        Assert.Contains(voucher.Entries, e => e.AccountId == _bankAccount.Id && e.Credit == 500m);
        // 摘要未指定时取档案事项
        Assert.All(voucher.Entries, e => Assert.Equal("采购办公用品", e.Summary));
        Assert.Equal("由电子档案生成（2 份）", voucher.Remark);
        Assert.All(await _service.GetListAsync(_accountSet.Id), item => Assert.Equal("记-1", item.VoucherText));
    }

    [Fact]
    public async Task GenerateVoucher_WithoutMatter_FallsBackToFileNameAsSummary()
    {
        var created = await CreateAsync(Request(fileName: "无事项的.pdf", matter: "   "));

        await _service.GenerateVoucherAsync(
            _accountSet.Id,
            new GenerateVoucherFromArchivesRequest
            {
                Ids = [created.Id],
                Date = new DateOnly(2026, 2, 10),
                Amount = 100m,
                DebitAccountId = _expenseAccount.Id,
                CreditAccountId = _bankAccount.Id,
            },
            "管理员");

        var voucher = await _db.Context.Vouchers.Include(v => v.Entries).SingleAsync();
        Assert.Equal("无事项的.pdf", voucher.Entries[0].Summary);
    }
}
