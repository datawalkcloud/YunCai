using YunCai.Modules.Accounting.Domain;
using Xunit;

namespace YunCai.Tests.Accounting;

/// <summary>
/// 记账默认科目解析回归：各会计准则预设里同一角色（如「销项税额」）的编码并不一致，
/// 只认默认编码会把税额错记到别的科目（例如把销项税额记到 222100105 减免税款）。
/// 解析必须先按角色名命中末级启用科目，税额角色在名称无法确认时宁可报错也不按编码猜测。
/// </summary>
public sealed class BookingAccountResolverTests
{
    private static readonly Guid SetId = Guid.NewGuid();

    /// <summary>用若干末级科目搭一个账套（解析只关心编码/名称/末级/启用，层级与方向不影响结果）。</summary>
    private static BookingAccountResolver Build(params (string code, string name)[] leaves)
    {
        var accounts = leaves
            .Select(l => Account.CreateRoot(SetId, l.code, l.name, AccountCategory.Liability, BalanceDirection.Credit))
            .ToList();
        return new BookingAccountResolver(new FakeAccountRepository(accounts));
    }

    [Fact]
    public async Task TaxRole_ResolvesByName_WhenDefaultCodePointsToAnotherAccount()
    {
        // 该账套里 222100105 实为「减免税款」，销项税额在 222100107——正是实测错记的场景。
        var resolver = Build(("222100105", "减免税款"), ("222100107", "销项税额"));

        var account = await resolver.ResolveAsync(SetId, explicitId: null, "222100105", "销项税额");

        Assert.Equal("销项税额", account.Name);
        Assert.Equal("222100107", account.Code);
    }

    [Fact]
    public async Task TaxRole_Throws_WhenDefaultCodeIsAnotherAccountAndNoNameMatch()
    {
        // 账套里没有「销项税额」时，绝不能把税额退回编码 222100105（减免税款），必须报错让用户手选。
        var resolver = Build(("222100105", "减免税款"));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => resolver.ResolveAsync(SetId, explicitId: null, "222100105", "销项税额"));
        Assert.Contains("销项税额", ex.Message);
    }

    [Fact]
    public async Task TaxRole_KeepsCodeMatch_WhenCodeAlreadyMatchesRoleName()
    {
        // 企业会计准则下 222100105 就是「销项税额」，行为不变。
        var resolver = Build(("222100105", "销项税额"), ("222100104", "减免税款"));

        var account = await resolver.ResolveAsync(SetId, explicitId: null, "222100105", "销项税额");

        Assert.Equal("222100105", account.Code);
    }

    [Fact]
    public async Task TaxRole_PicksStandardCode_WhenDuplicateNamesIncludeAStandardCode()
    {
        // 同名多档时，优先落在各准则的标准编码上。
        var resolver = Build(("222100105", "销项税额"), ("222100999", "销项税额"));

        var account = await resolver.ResolveAsync(SetId, explicitId: null, "222100105", "销项税额");

        Assert.Equal("222100105", account.Code);
    }

    [Fact]
    public async Task NonTaxRole_FallsBackToCode_WhenRoleNameAmbiguous()
    {
        // 往来等非税额角色命中多个同名末级时不猜测，回落到默认编码。
        var resolver = Build(("112200101", "应收账款"), ("112200102", "应收账款"));

        var account = await resolver.ResolveAsync(SetId, explicitId: null, "112200101", "应收账款");

        Assert.Equal("112200101", account.Code);
    }

    [Fact]
    public async Task ExplicitId_Wins_OverRoleNameResolution()
    {
        var accounts = new List<Account>
        {
            Account.CreateRoot(SetId, "222100105", "减免税款", AccountCategory.Liability, BalanceDirection.Credit),
            Account.CreateRoot(SetId, "222100107", "销项税额", AccountCategory.Liability, BalanceDirection.Credit),
        };
        var resolver = new BookingAccountResolver(new FakeAccountRepository(accounts));
        var explicitAccount = accounts.First(a => a.Code == "222100105");

        var account = await resolver.ResolveAsync(SetId, explicitAccount.Id, "222100107", "销项税额");

        Assert.Equal(explicitAccount.Id, account.Id);
    }

    private sealed class FakeAccountRepository : IAccountRepository
    {
        private readonly List<Account> _accounts;

        public FakeAccountRepository(List<Account> accounts) => _accounts = accounts;

        public Task<Account?> GetByIdAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult(_accounts.FirstOrDefault(a => a.Id == id));

        public Task<Account?> GetByIdWithSettingsAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
            => GetByIdAsync(accountSetId, id, cancellationToken);

        public Task<Account?> GetByCodeAsync(Guid accountSetId, string code, CancellationToken cancellationToken = default)
            => Task.FromResult(_accounts.FirstOrDefault(a => a.Code == code));

        public Task<IReadOnlyList<Account>> GetAllAsync(Guid accountSetId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Account>>(_accounts);

        public Task<IReadOnlyList<Account>> GetAllWithSettingsAsync(Guid accountSetId, CancellationToken cancellationToken = default)
            => GetAllAsync(accountSetId, cancellationToken);

        public Task<IReadOnlyList<Account>> GetAllForDisplayAsync(Guid accountSetId, CancellationToken cancellationToken = default)
            => GetAllAsync(accountSetId, cancellationToken);

        public Task<IReadOnlyList<Account>> GetChildrenAsync(Guid accountSetId, Guid? parentId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Account>>(_accounts.Where(a => a.ParentId == parentId).ToList());

        public Task<bool> ExistsByCodeAsync(Guid accountSetId, string code, CancellationToken cancellationToken = default)
            => Task.FromResult(_accounts.Any(a => a.Code == code));

        public Task<bool> HasChildrenAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult(_accounts.Any(a => a.ParentId == id));

        public Task AddAsync(Account account, CancellationToken cancellationToken = default)
        {
            _accounts.Add(account);
            return Task.CompletedTask;
        }

        public void Remove(Account account) => _accounts.Remove(account);

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);

        public Task LockOpeningAsync(Guid accountSetId, CancellationToken ct)
            => Task.CompletedTask;
        public Task<bool> HasProtectedOpeningChangesAsync(Guid accountSetId, CancellationToken ct)
            => Task.FromResult(false);
        public Task<T> ExecuteInTransactionAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken = default) => action();
    }
}
