namespace YunCai.Modules.Vouchers.Application
{
    /// <summary>
    /// 从导入文件解析出的一行原始凭证分录数据。字段与外部平台导出的「凭证列表」列一一对应，
    /// 尚未做科目映射与聚合，均为原始文本/数值。
    /// </summary>
    public sealed class ImportedVoucherRow
    {
        /// <summary>数据所在行号（从 1 开始，供错误提示定位；不含表头）。</summary>
        public int RowNumber { get; init; }

        /// <summary>凭证日期。</summary>
        public DateOnly Date { get; init; }

        /// <summary>凭证号原文，如“记-1”。</summary>
        public string VoucherNo { get; init; } = string.Empty;

        /// <summary>凭证内分录行号（源文件“行号”列，通常自 1 递增）。</summary>
        public int LineNumber { get; init; }

        /// <summary>摘要。</summary>
        public string Summary { get; init; } = string.Empty;

        /// <summary>科目编码。</summary>
        public string AccountCode { get; init; } = string.Empty;

        /// <summary>科目名称。</summary>
        public string AccountName { get; init; } = string.Empty;

        /// <summary>借方本币金额（原样，允许为负）。</summary>
        public decimal Debit { get; init; }

        /// <summary>贷方本币金额（原样，允许为负）。</summary>
        public decimal Credit { get; init; }

        /// <summary>数量（数量核算科目使用；旧模板缺列时为 0）。</summary>
        public decimal Quantity { get; init; }

        /// <summary>单价（数量核算科目使用；旧模板缺列时为 0）。</summary>
        public decimal UnitPrice { get; init; }

        /// <summary>辅助核算原文，形如「类别编号:档案编码」以分号连接多项；旧模板缺列时为空。</summary>
        public string AssistText { get; init; } = string.Empty;

        /// <summary>制单人。</summary>
        public string? Preparer { get; init; }

        /// <summary>审核人（可能为空）。</summary>
        public string? Reviewer { get; init; }

        /// <summary>附件数。</summary>
        public int AttachmentCount { get; init; }
    }

    /// <summary>
    /// 辅助核算列的编解码：导出把分录的「辅助类别编号 + 档案编码」序列化为一段文本，
    /// 导入再按目标账套还原。多项以 <see cref="ItemSeparator"/> 连接，类别与编码以 <see cref="TypeCodeSeparator"/> 分隔，
    /// 形如「1:KH001;2:BM-05」。档案编码可能含分隔符以外的任意字符，故解析只按首个分隔符切分。
    /// </summary>
    internal static class VoucherAssistCodec
    {
        /// <summary>多个辅助取值之间的分隔符。</summary>
        public const char ItemSeparator = ';';

        /// <summary>类别编号与档案编码之间的分隔符。</summary>
        public const char TypeCodeSeparator = ':';

        /// <summary>把一项辅助取值编码为「类别编号:档案编码」。</summary>
        public static string EncodeItem(int typeNumber, string code) => $"{typeNumber}{TypeCodeSeparator}{code.Replace("%", "%25").Replace(";", "%3B")}";

        /// <summary>把一段辅助核算原文拆成「类别编号文本 + 档案编码」序列；空白项自动忽略。</summary>
        public static IEnumerable<(string TypeText, string Code)> Split(string? assistText)
        {
            if (string.IsNullOrWhiteSpace(assistText))
            {
                yield break;
            }

            foreach (var raw in assistText.Split(ItemSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var sep = raw.IndexOf(TypeCodeSeparator);
                if (sep <= 0 || sep == raw.Length - 1)
                {
                    // 缺类别编号或缺档案编码，视为无效片段（交由上层判为未知而拒绝）。
                    yield return (raw, string.Empty);
                    continue;
                }

                yield return (raw[..sep].Trim(), raw[(sep + 1)..].Trim().Replace("%3B", ";").Replace("%25", "%"));
            }
        }
    }
}
