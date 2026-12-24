using System.Globalization;
using System.Text;
using YunCai.Modules.Assist.Domain;

namespace YunCai.Modules.Accounting.Domain
{
    /// <summary>
    /// 辅助期初「档案组合」的稳定标识工具：把一个科目下由若干 <see cref="AssistRef"/> 构成的组合，
    /// 归一为可持久化、可作唯一键、可跨进程稳定的字符串。
    ///
    /// 约定（见《设计-辅助核算期初》第 4 节）：唯一键为「账套、末级科目、按维度排序的完整档案组合、币别」。
    /// 因此组合键只表达档案维度部分，按 <c>(类型, 档案 ID)</c> 升序排列，保证同一组合在任何录入顺序下键一致；
    /// 空组合（未录入辅助核算）用空串表示，本币（非外币行）在持久化层用 <see cref="LocalCurrencyId"/> 作稳定哨兵。
    /// </summary>
    public static class OpeningAssistCombo
    {
        /// <summary>本币（非外币核算行）在币别维度上的稳定哨兵标识；不指向任何真实币别档案。</summary>
        public static readonly Guid LocalCurrencyId = Guid.Empty;

        private const char RefSeparator = ';';
        private const char FieldSeparator = ':';

        /// <summary>
        /// 将一组档案引用归一为组合键。忽略 <see cref="ItemId"/> 为空白的引用（视为该维度未选），
        /// 按类型、档案 ID 升序去重后拼接；空组合返回空串。
        /// </summary>
        public static string Normalize(IEnumerable<AssistRef> refs)
        {
            if (refs is null)
            {
                return string.Empty;
            }

            var ordered = refs
                .Where(r => r.ItemId != Guid.Empty)
                .Distinct()
                .OrderBy(r => (int)r.Type)
                .ThenBy(r => r.ItemId.ToString("N"), StringComparer.Ordinal)
                .ToList();

            if (ordered.Count == 0)
            {
                return string.Empty;
            }

            var sb = new StringBuilder(ordered.Count * 40);
            foreach (var r in ordered)
            {
                if (sb.Length > 0)
                {
                    sb.Append(RefSeparator);
                }

                sb.Append(((int)r.Type).ToString(CultureInfo.InvariantCulture));
                sb.Append(FieldSeparator);
                sb.Append(r.ItemId.ToString("N"));
            }

            return sb.ToString();
        }

        /// <summary>把组合键解析回档案引用列表；空串返回空列表。格式非法时抛 <see cref="FormatException"/>。</summary>
        public static List<AssistRef> Parse(string comboKey)
        {
            var result = new List<AssistRef>();
            if (string.IsNullOrEmpty(comboKey))
            {
                return result;
            }

            foreach (var token in comboKey.Split(RefSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                var idx = token.IndexOf(FieldSeparator);
                if (idx <= 0 || idx == token.Length - 1)
                {
                    throw new FormatException($"辅助期初组合键格式非法：「{token}」。");
                }

                var type = (AssistType)int.Parse(token.AsSpan(0, idx), CultureInfo.InvariantCulture);
                var itemId = Guid.Parse(token.AsSpan(idx + 1));
                result.Add(new AssistRef(type, itemId));
            }

            return result;
        }

        /// <summary>该组合键是否为「未录入辅助核算」的空组合。</summary>
        public static bool IsEmpty(string comboKey) => string.IsNullOrEmpty(comboKey);
    }
}
