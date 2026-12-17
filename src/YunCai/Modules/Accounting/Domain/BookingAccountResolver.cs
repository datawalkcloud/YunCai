namespace YunCai.Modules.Accounting.Domain
{
    /// <summary>
    /// 记账科目解析：调用方显式指定科目时按标识取，未指定时按预设科目编码取系统默认科目。
    /// 由「单据生成凭证」这条链路共用（发票入账、无票业务入账），以免各处默认编码与提示口径漂移。
    /// </summary>
    public sealed class BookingAccountResolver
    {
        private readonly IAccountRepository _accounts;

        public BookingAccountResolver(IAccountRepository accounts)
        {
            _accounts = accounts;
        }

        /// <summary>
        /// 解析出一笔分录要用的科目。
        /// 显式指定时必须存在；默认编码取不到时给出可操作提示；
        /// 非末级与已停用科目一律拒绝记账（默认科目在部分账套里被拆成往来明细，不能替用户猜测下级）。
        /// </summary>
        /// <exception cref="InvalidOperationException">科目不存在、不是末级科目或已停用。</exception>
        public async Task<Account> ResolveAsync(
            Guid accountSetId,
            Guid? explicitId,
            string defaultCode,
            string roleName,
            CancellationToken cancellationToken = default)
        {
            var account = explicitId is { } id
                ? await _accounts.GetByIdAsync(accountSetId, id, cancellationToken)
                : await _accounts.GetByCodeAsync(accountSetId, defaultCode, cancellationToken);

            if (account is null)
            {
                throw new InvalidOperationException(
                    explicitId is null
                        ? $"未找到{roleName}科目（编码 {defaultCode}），请在生成凭证时手动指定科目。"
                        : $"指定的{roleName}科目不存在。");
            }

            if (!account.IsLeaf)
            {
                throw new InvalidOperationException(
                    $"科目「{account.Code} {account.Name}」不是末级科目，不能用于记账，请在生成凭证时手动指定其下级末级科目。");
            }

            if (!account.IsEnabled)
            {
                throw new InvalidOperationException($"科目「{account.Code} {account.Name}」已停用，不能用于记账。");
            }

            return account;
        }
    }
}
