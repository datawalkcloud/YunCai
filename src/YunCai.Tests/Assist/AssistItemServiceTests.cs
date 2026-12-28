using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Assist.Application;
using YunCai.Modules.Assist.Domain;
using YunCai.Modules.Assist.Infrastructure;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Assist;

/// <summary>
/// 科目辅助核算设置采用「先清空、再写入」两次提交（唯一索引约束），必须包在同一事务里：
/// 第二次保存失败时数据库里旧配置必须原样保留，不留半清空状态。
/// </summary>
public sealed class AssistItemServiceTests : IDisposable
{
    private readonly SqliteTestContext _db = new();
    private readonly AccountSet _accountSet;
    private readonly Account _account;
    private readonly FailSecondSaveAccountRepository _accounts;

    public AssistItemServiceTests()
    {
        _accountSet = _db.AddAccountSet("测试账套");
        _accountSet.SetEnabledAssistTypes([AssistType.Customer, AssistType.Department]);
        _db.Context.SaveChanges();

        _account = _db.AddAccount(_accountSet, "1122", "应收账款");
        _account.SetAssistTypes([(AssistType.Customer, true)]);
        _db.Context.SaveChanges();

        var categories = new AssistCategoryService(_db.Context);
        categories.GetListAsync(_accountSet.Id).GetAwaiter().GetResult(); // 懒播种内置类别
        _db.DetachAll();

        _accounts = new FailSecondSaveAccountRepository(new AccountRepository(_db.Context));
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task SetAccountAssistTypes_SecondSaveFails_OldConfigRolledBack()
    {
        var service = new AssistItemService(
            new AccountSetRepository(_db.Context),
            _accounts,
            new AssistItemRepository(_db.Context),
            new AssistCategoryService(_db.Context));

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SetAccountAssistTypesAsync(
            _accountSet.Id,
            _account.Id,
            [new AccountAssistTypeRequest { Type = AssistType.Department, IsRequired = false }]));

        // 用新上下文读取持久化结果，绕开失败请求留在跟踪器里的半清空状态。
        var reloaded = await new AccountRepository(_db.NewContext())
            .GetByIdWithSettingsAsync(_accountSet.Id, _account.Id);
        var setting = Assert.Single(reloaded!.AssistTypes);
        Assert.Equal(AssistType.Customer, setting.Type);
        Assert.True(setting.IsRequired);
    }

    /// <summary>故障注入仓储：只在第二次 SaveChanges 抛错，其余调用原样转发。</summary>
    private sealed class FailSecondSaveAccountRepository : IAccountRepository
    {
        private readonly IAccountRepository _inner;
        private int _saveCount;

        public FailSecondSaveAccountRepository(IAccountRepository inner) => _inner = inner;

        public Task<Account?> GetByIdAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
            => _inner.GetByIdAsync(accountSetId, id, cancellationToken);

        public Task<Account?> GetByIdWithSettingsAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
            => _inner.GetByIdWithSettingsAsync(accountSetId, id, cancellationToken);

        public Task<Account?> GetByCodeAsync(Guid accountSetId, string code, CancellationToken cancellationToken = default)
            => _inner.GetByCodeAsync(accountSetId, code, cancellationToken);

        public Task<IReadOnlyList<Account>> GetAllAsync(Guid accountSetId, CancellationToken cancellationToken = default)
            => _inner.GetAllAsync(accountSetId, cancellationToken);

        public Task<IReadOnlyList<Account>> GetAllWithSettingsAsync(Guid accountSetId, CancellationToken cancellationToken = default)
            => _inner.GetAllWithSettingsAsync(accountSetId, cancellationToken);

        public Task<IReadOnlyList<Account>> GetAllForDisplayAsync(Guid accountSetId, CancellationToken cancellationToken = default)
            => _inner.GetAllForDisplayAsync(accountSetId, cancellationToken);

        public Task<IReadOnlyList<Account>> GetChildrenAsync(Guid accountSetId, Guid? parentId, CancellationToken cancellationToken = default)
            => _inner.GetChildrenAsync(accountSetId, parentId, cancellationToken);

        public Task<bool> ExistsByCodeAsync(Guid accountSetId, string code, CancellationToken cancellationToken = default)
            => _inner.ExistsByCodeAsync(accountSetId, code, cancellationToken);

        public Task<bool> HasChildrenAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
            => _inner.HasChildrenAsync(accountSetId, id, cancellationToken);

        public Task AddAsync(Account account, CancellationToken cancellationToken = default)
            => _inner.AddAsync(account, cancellationToken);

        public void Remove(Account account) => _inner.Remove(account);

        public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            if (++_saveCount == 2)
            {
                throw new InvalidOperationException("故障注入：第二次保存失败");
            }

            return await _inner.SaveChangesAsync(cancellationToken);
        }

        public Task LockOpeningAsync(Guid accountSetId, CancellationToken ct)
            => _inner.LockOpeningAsync(accountSetId, ct);
        public Task<bool> HasProtectedOpeningChangesAsync(Guid accountSetId, CancellationToken ct)
            => _inner.HasProtectedOpeningChangesAsync(accountSetId, ct);
        public Task<T> ExecuteInTransactionAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken = default)
            => _inner.ExecuteInTransactionAsync(action, cancellationToken);
    }
}
