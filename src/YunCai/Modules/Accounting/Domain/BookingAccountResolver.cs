namespace YunCai.Modules.Accounting.Domain
{
    /// <summary>
    /// 记账科目解析：调用方显式指定科目时按标识取，未指定时优先按角色名命中账套内唯一末级启用科目、命中不到再回落到预设编码。
    /// 由「单据生成凭证」这条链路共用（发票入账、无票业务入账），以免各处默认编码与提示口径漂移。
    /// </summary>
    public sealed class BookingAccountResolver
    {
        private readonly IAccountRepository _accounts;

        /// <summary>
        /// 税额科目的标准编码候选（企业会计准则 / 小企业会计准则等）。
        /// 仅用于同名多档时的择优和错误提示，绝不替代科目名称做角色判定，
        /// 避免「按编码命中减免税款」这类跨准则错账。
        /// </summary>
        private static readonly Dictionary<string, string[]> TaxRoleCodes = new()
        {
            ["销项税额"] = ["222100105", "22210107"],
            ["进项税额"] = ["222100101", "22210101"],
        };

        public BookingAccountResolver(IAccountRepository accounts)
        {
            _accounts = accounts;
        }

        /// <summary>
        /// 解析出一笔分录要用的科目。
        /// 显式指定时必须存在；未指定时优先按角色名（如「销项税额」）命中账套内唯一的末级启用科目，
        /// 命中不到再回落到默认编码——各会计准则预设的同一角色编码并不一致
        /// （企业会计准则销项税额为 222100105，其余准则为 22210107，且 222100105 在部分账套里其实是减免税款），
        /// 只认编码会把税额错记到别的科目。非末级与已停用科目一律拒绝记账（默认科目在部分账套里被拆成往来明细，不能替用户猜测下级）。
        /// </summary>
        /// <exception cref="InvalidOperationException">科目不存在、不是末级科目或已停用。</exception>
        public async Task<Account> ResolveAsync(
            Guid accountSetId,
            Guid? explicitId,
            string defaultCode,
            string roleName,
            CancellationToken cancellationToken = default)
        {
            var all = await _accounts.GetAllAsync(accountSetId, cancellationToken);
            var (account, error) = TryResolve(all, explicitId, defaultCode, roleName);
            if (account is null)
            {
                throw new InvalidOperationException(error);
            }

            return account;
        }

        /// <summary>
        /// 在已加载的科目集合内解析科目，与 <see cref="ResolveAsync"/> 共用同一套规则与提示；
        /// 失败时返回中文原因而不抛异常，供「生成凭证预览」逐张给出可操作提示。
        /// </summary>
        public (Account? Account, string? Error) TryResolve(
            IReadOnlyCollection<Account> allAccounts,
            Guid? explicitId,
            string defaultCode,
            string roleName)
        {
            Account? account;
            if (explicitId is { } id)
            {
                account = allAccounts.FirstOrDefault(a => a.Id == id);
            }
            else
            {
                // 先按角色名精确命中账套内唯一的末级启用科目，避免不同准则下默认编码指向错误科目；
                // 往来等非税额角色命中多个时回落到默认编码，税额角色绝不按编码猜测。
                var byName = allAccounts
                    .Where(a => a.IsLeaf && a.IsEnabled &&
                                string.Equals(a.Name, roleName, StringComparison.Ordinal))
                    .Take(2)
                    .ToList();

                account = byName.Count == 1 ? byName[0] : null;
                if (account is null && byName.Count > 1 && TaxRoleCodes.TryGetValue(roleName, out var preferredCodes))
                {
                    // 税额科目同名多档：只在各准则标准编码中择优，绝不退回可能指向「减免税款」的默认编码。
                    var preferred = byName.Where(a => preferredCodes.Contains(a.Code)).ToList();
                    if (preferred.Count == 1)
                    {
                        account = preferred[0];
                    }
                    else
                    {
                        return (null,
                            $"存在多个「{roleName}」科目（{string.Join("、", byName.Select(a => a.Code))}），请在生成凭证时手动指定。");
                    }
                }
                if (account is null && TaxRoleCodes.ContainsKey(roleName))
                {
                    // 税额科目只有按名称确认后才可用；固定编码在别的账套可能指向「减免税款」等错误科目。
                    return (null,
                        $"未找到「{roleName}」科目，请在生成凭证时手动指定（各准则参考编码：{string.Join("、", TaxRoleCodes[roleName])}）。");
                }

                account ??= allAccounts.FirstOrDefault(a =>
                    string.Equals(a.Code, defaultCode, StringComparison.Ordinal));
            }

            if (account is null)
            {
                return (null, explicitId is null
                    ? $"未找到{roleName}科目（编码 {defaultCode}），请在生成凭证时手动指定科目。"
                    : $"指定的{roleName}科目不存在。");
            }

            if (!account.IsLeaf)
            {
                return (null,
                    $"科目「{account.Code} {account.Name}」不是末级科目，不能用于记账，请在生成凭证时手动指定其下级末级科目。");
            }

            if (!account.IsEnabled)
            {
                return (null, $"科目「{account.Code} {account.Name}」已停用，不能用于记账。");
            }

            return (account, null);
        }
    }
}
