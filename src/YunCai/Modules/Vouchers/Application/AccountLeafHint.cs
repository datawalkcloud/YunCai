using YunCai.Modules.Accounting.Domain;

namespace YunCai.Modules.Vouchers.Application
{
    /// <summary>
    /// 「不是末级科目」类报错的可操作提示：列出该科目下启用的末级后代供改选；
    /// 没有任何末级后代时提示先增设明细科目。凭证与凭证模板的末级校验共用。
    /// </summary>
    public static class AccountLeafHint
    {
        /// <summary>生成改选建议（不含句号，由调用方拼进完整报错）。</summary>
        public static string For(Account account, IEnumerable<Account> allAccounts)
        {
            var byParent = allAccounts
                .Where(a => a.ParentId is not null)
                .GroupBy(a => a.ParentId!.Value)
                .ToDictionary(g => g.Key, g => g.ToList());

            var leaves = new List<Account>();
            CollectLeaves(account, byParent, leaves);
            leaves.Sort((x, y) => string.CompareOrdinal(x.Code, y.Code));

            return leaves.Count == 0
                ? "请先在科目设置中为其增设下级明细科目"
                : $"请改用其下级末级科目：{string.Join("、", leaves.Select(l => $"{l.Code} {l.Name}"))}";
        }

        /// <summary>沿父子关系收集指定科目下所有启用的末级后代（含自身已是末级的情况返回空）。</summary>
        private static void CollectLeaves(
            Account current,
            IReadOnlyDictionary<Guid, List<Account>> byParent,
            List<Account> leaves)
        {
            if (!byParent.TryGetValue(current.Id, out var children))
            {
                return;
            }

            foreach (var child in children)
            {
                if (!child.IsEnabled)
                {
                    continue;
                }

                if (child.IsLeaf)
                {
                    leaves.Add(child);
                }
                else
                {
                    CollectLeaves(child, byParent, leaves);
                }
            }
        }
    }
}
