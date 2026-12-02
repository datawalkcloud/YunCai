using YunCai.Modules.AccountSets.Application;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.AccountSets;

/// <summary>
/// 凭证字设置页（<c>settings/voucher-word</c>）的后端。依据其自身约定：
/// 每个账套有且仅有一个默认凭证字（设默认自动取消其他）；凭证字表每次改动都回写账套的逗号串，
/// 因为制单下拉与凭证取号（按 账套 + 凭证字 取最大号）都以该串为准；默认凭证字不可删除，
/// 也不能被改到「谁都不是默认」。
/// </summary>
public sealed class VoucherWordServiceTests : IDisposable
{
    private readonly SqliteTestContext _db = new();
    private readonly AccountSet _accountSet;
    private readonly VoucherWordService _service;

    public VoucherWordServiceTests()
    {
        _accountSet = _db.AddAccountSet("测试账套");
        _service = new VoucherWordService(
            new AccountSetRepository(_db.Context),
            new VoucherWordRepository(_db.Context));
    }

    public void Dispose() => _db.Dispose();

    private Task<VoucherWordDto> CreateAsync(string word, string printTitle, bool isDefault = false) =>
        _service.CreateAsync(_accountSet.Id, new SaveVoucherWordRequest { Word = word, PrintTitle = printTitle, IsDefault = isDefault });

    private async Task<int> DefaultCountAsync() =>
        (await _service.ListAsync(_accountSet.Id)).Count(w => w.IsDefault);

    /* ---------------- 补种与排序 ---------------- */

    [Fact]
    public async Task List_FirstVisit_SeedsFromAccountSetWordsWithHabitualPrintTitles()
    {
        var words = await _service.ListAsync(_accountSet.Id);

        // 账套默认串是「记,收,付,转」：补种时第一条为默认，打印标题沿用习惯叫法而不是简单拼「X凭证」。
        // 列表顺序是「默认置顶 + 凭证字拼音序」，与回写到账套上的逗号串同一口径。
        Assert.Equal(["记", "付", "收", "转"], words.Select(w => w.Word).ToArray());
        Assert.Equal(["记账凭证", "付款凭证", "收款凭证", "转账凭证"], words.Select(w => w.PrintTitle).ToArray());
        Assert.Equal(["记"], words.Where(w => w.IsDefault).Select(w => w.Word).ToArray());
    }

    [Fact]
    public async Task List_IsIdempotent_AndDoesNotReseedAfterUserEdits()
    {
        await _service.ListAsync(_accountSet.Id);
        var deleted = (await _service.ListAsync(_accountSet.Id)).Single(w => w.Word == "转");
        Assert.True(await _service.DeleteAsync(_accountSet.Id, deleted.Id));

        var words = await _service.ListAsync(_accountSet.Id);

        // 补种条件是「表里一条都没有」：删到只剩三条不能再被补回，否则设置页删不掉凭证字。
        Assert.Equal(["记", "付", "收"], words.Select(w => w.Word).ToArray());
    }

    [Fact]
    public async Task List_DefaultSortsFirstAndWritesBackCommaString()
    {
        await _service.ListAsync(_accountSet.Id);
        var pay = (await _service.ListAsync(_accountSet.Id)).Single(w => w.Word == "付");

        await _service.UpdateAsync(_accountSet.Id, pay.Id,
            new SaveVoucherWordRequest { Word = "付", PrintTitle = "付款凭证", IsDefault = true }, default);
        _db.DetachAll();

        var words = await _service.ListAsync(_accountSet.Id);
        Assert.Equal("付", words[0].Word);
        // 制单下拉读的是账套上的串，默认字必须排在最前，否则两边显示顺序不一致。
        // 其余按码位序（收 U+6536 < 记 U+8BB0 < 转 U+8F6C），不随宿主中文拼音序漂移。
        Assert.Equal("付,收,记,转", _accountSet.VoucherWords);
    }

    [Fact]
    public async Task List_FollowsCustomizedAccountSetWords()
    {
        // 建账时自定义过凭证字（如只启用「收/付」）→ 补种要按账套自己的串，不能强塞默认四套。
        _accountSet.SetVoucherWords("收,记");
        await _db.Context.SaveChangesAsync();
        _db.DetachAll();

        var words = await _service.ListAsync(_accountSet.Id);

        Assert.Equal(["收", "记"], words.Select(w => w.Word).ToArray());
        Assert.Equal("收", words.Single(w => w.IsDefault).Word);
        Assert.Equal("收款凭证", words.Single(w => w.Word == "收").PrintTitle);
    }

    /* ---------------- 新建 ---------------- */

    [Fact]
    public async Task Create_DuplicateWordAfterTrim_IsRejectedWithChineseMessage()
    {
        await CreateAsync("记", "记账凭证");

        var ex = await Assert.ThrowsAsync<SettingsException>(() => CreateAsync(" 记 ", "记账凭证"));

        Assert.Equal("凭证字「记」已存在。", ex.Message);
    }

    [Theory]
    [InlineData("", "凭证字不能为空。")]
    [InlineData("记,收", "凭证字不能包含逗号、顿号或空格。")]
    [InlineData("记、收", "凭证字不能包含逗号、顿号或空格。")]
    [InlineData("记 收", "凭证字不能包含逗号、顿号或空格。")]
    [InlineData("一二三四五六七八九", "凭证字不能超过 8 个字符。")]
    public async Task Create_InvalidWord_IsRejectedBeforeTouchingAccountSet(string word, string expected)
    {
        await CreateAsync("记", "记账凭证");
        _db.DetachAll();
        var before = _accountSet.VoucherWords;

        var ex = await Assert.ThrowsAsync<SettingsException>(() => CreateAsync(word, "记账凭证"));

        Assert.Equal(expected, ex.Message);
        Assert.Equal(before, _accountSet.VoucherWords);
        var wordsAfterFailure = await _service.ListAsync(_accountSet.Id);
        Assert.Single(wordsAfterFailure);
    }

    [Fact]
    public async Task Create_AsDefault_ClearsThePreviousOne()
    {
        await _service.ListAsync(_accountSet.Id);
        Assert.Equal(1, await DefaultCountAsync());

        await CreateAsync("银", "银行凭证", isDefault: true);
        _db.DetachAll();

        // 默认凭证字必须唯一：两个默认会让新建凭证时的取号与下拉不确定。
        var words = await _service.ListAsync(_accountSet.Id);
        Assert.Single(words, w => w.IsDefault);
        Assert.Equal("银", words.Single(w => w.IsDefault).Word);
        Assert.Equal("银", words[0].Word);
        Assert.Equal(1, await DefaultCountAsync());
    }

    [Fact]
    public async Task Create_BlankPrintTitle_IsRejected()
    {
        var ex = await Assert.ThrowsAsync<SettingsException>(() => CreateAsync("记", "   "));

        Assert.Equal("打印标题不能为空。", ex.Message);
    }

    /* ---------------- 修改 ---------------- */

    [Fact]
    public async Task Update_MissingWord_ReturnsNull()
    {
        await _service.ListAsync(_accountSet.Id);

        Assert.Null(await _service.UpdateAsync(_accountSet.Id, Guid.NewGuid(),
            new SaveVoucherWordRequest { Word = "记", PrintTitle = "记账凭证", IsDefault = true }, default));
    }

    [Fact]
    public async Task Update_RemovingTheOnlyDefault_IsRejected()
    {
        await _service.ListAsync(_accountSet.Id);
        var only = (await _service.ListAsync(_accountSet.Id)).Single(w => w.IsDefault);

        var ex = await Assert.ThrowsAsync<SettingsException>(() => _service.UpdateAsync(_accountSet.Id, only.Id,
            new SaveVoucherWordRequest { Word = only.Word, PrintTitle = only.PrintTitle, IsDefault = false }, default));

        Assert.Equal("至少需要保留一个默认凭证字，请先将其他凭证字设为默认。", ex.Message);
    }

    [Fact]
    public async Task Update_DemotingDefault_IsAllowedOnceAnotherTakesOver()
    {
        await _service.ListAsync(_accountSet.Id);
        var pay = (await _service.ListAsync(_accountSet.Id)).Single(w => w.Word == "付");
        await _service.UpdateAsync(_accountSet.Id, pay.Id,
            new SaveVoucherWordRequest { Word = "付", PrintTitle = "付款凭证", IsDefault = true }, default);
        _db.DetachAll();
        var rec = (await _service.ListAsync(_accountSet.Id)).Single(w => w.Word == "记");

        await _service.UpdateAsync(_accountSet.Id, rec.Id,
            new SaveVoucherWordRequest { Word = "记", PrintTitle = "记账凭证", IsDefault = false }, default);

        _db.DetachAll();
        var words = await _service.ListAsync(_accountSet.Id);
        Assert.Equal(["付", "收", "转"], words.Where(w => w.Word != "记").Select(w => w.Word).ToArray());
        Assert.False(words.Single(w => w.Word == "记").IsDefault);
        Assert.Equal(1, await DefaultCountAsync());
    }

    [Fact]
    public async Task Update_RenamingOntoAnotherWord_IsRejected()
    {
        await _service.ListAsync(_accountSet.Id);
        var pay = (await _service.ListAsync(_accountSet.Id)).Single(w => w.Word == "付");

        var ex = await Assert.ThrowsAsync<SettingsException>(() => _service.UpdateAsync(_accountSet.Id, pay.Id,
            new SaveVoucherWordRequest { Word = "收", PrintTitle = "收款凭证", IsDefault = false }, default));

        Assert.Equal("凭证字「收」已存在。", ex.Message);
    }

    [Fact]
    public async Task Update_KeepingOwnWord_IsNotTreatedAsConflict()
    {
        await _service.ListAsync(_accountSet.Id);
        var pay = (await _service.ListAsync(_accountSet.Id)).Single(w => w.Word == "付");

        var updated = await _service.UpdateAsync(_accountSet.Id, pay.Id,
            new SaveVoucherWordRequest { Word = "付", PrintTitle = "银行付款凭证", IsDefault = false }, default);

        Assert.Equal("银行付款凭证", updated!.PrintTitle);
    }

    /* ---------------- 删除 ---------------- */

    [Fact]
    public async Task Delete_DefaultWord_IsRejected()
    {
        await _service.ListAsync(_accountSet.Id);
        var only = (await _service.ListAsync(_accountSet.Id)).Single(w => w.IsDefault);

        var ex = await Assert.ThrowsAsync<SettingsException>(() => _service.DeleteAsync(_accountSet.Id, only.Id));

        Assert.Equal("默认凭证字不可删除，请先将其他凭证字设为默认。", ex.Message);
        Assert.Contains("记", _accountSet.VoucherWords);
    }

    [Fact]
    public async Task Delete_NonDefault_RemovesFromAccountSetCommaString()
    {
        await _service.ListAsync(_accountSet.Id);
        var transfer = (await _service.ListAsync(_accountSet.Id)).Single(w => w.Word == "转");

        Assert.True(await _service.DeleteAsync(_accountSet.Id, transfer.Id));

        _db.DetachAll();
        // 账套串里留着「转」会让制单下拉继续给出一个已不存在的凭证字。
        Assert.Equal("记,付,收", _accountSet.VoucherWords);
        Assert.DoesNotContain("转", (await _service.ListAsync(_accountSet.Id)).Select(w => w.Word).ToArray());
    }

    [Fact]
    public async Task Delete_MissingWord_ReturnsFalse()
    {
        Assert.False(await _service.DeleteAsync(_accountSet.Id, Guid.NewGuid()));
    }

    /* ---------------- 边界 ---------------- */

    [Fact]
    public async Task AnyAction_OnMissingAccountSet_IsRejected()
    {
        await Assert.ThrowsAsync<SettingsException>(() => _service.ListAsync(Guid.Empty));
        await Assert.ThrowsAsync<SettingsException>(() =>
            _service.CreateAsync(Guid.NewGuid(), new SaveVoucherWordRequest { Word = "记", PrintTitle = "记账凭证" }, default));
    }

    [Fact]
    public async Task WordsAreScopedToTheirOwnAccountSet()
    {
        await CreateAsync("记", "记账凭证");
        var other = _db.AddAccountSet("另一个账套");

        var otherWords = await _service.ListAsync(other.Id);

        // 另一个账套按自己的串补种，且「记」的重复判定不得跨账套生效。
        Assert.Equal(["记", "付", "收", "转"], otherWords.Select(w => w.Word).ToArray());
        await _service.CreateAsync(other.Id, new SaveVoucherWordRequest { Word = "银", PrintTitle = "银行凭证" }, default);
        _db.DetachAll();
        Assert.DoesNotContain((await _service.ListAsync(_accountSet.Id)), w => w.Word == "银");
    }
}
