namespace YunCai.Modules.Assist.Domain
{
    /// <summary>
    /// 辅助核算类别的列定义。内置列（preset）映射 assist_items 的固有字段：
    /// code / name / contact / remark；自定义列的值存 assist_items.extra_attributes。
    /// </summary>
    public class AssistColumn
    {
        /// <summary>列标识最大长度。</summary>
        public const int MaxKeyLength = 50;

        /// <summary>列标题最大长度。</summary>
        public const int MaxLabelLength = 50;

        // EF Core 物化实体所需的无参构造函数。
        private AssistColumn()
        {
        }

        public AssistColumn(Guid id, Guid categoryId, string key, string label, bool isPreset, bool isEnabled, int sortOrder)
        {
            Id = id;
            CategoryId = categoryId;
            Key = key;
            Label = label;
            IsPreset = isPreset;
            IsEnabled = isEnabled;
            SortOrder = sortOrder;
        }

        /// <summary>列标识。</summary>
        public Guid Id { get; private set; }

        /// <summary>所属类别。</summary>
        public Guid CategoryId { get; private set; }

        /// <summary>列键：内置列为 code/name/contact/remark，自定义列为 custom_1 等。</summary>
        public string Key { get; private set; } = null!;

        /// <summary>列标题，可编辑。</summary>
        public string Label { get; private set; } = null!;

        /// <summary>是否内置列。内置列不可删除，只能停用。</summary>
        public bool IsPreset { get; private set; }

        /// <summary>是否在档案列表中显示。</summary>
        public bool IsEnabled { get; private set; }

        /// <summary>展示顺序。</summary>
        public int SortOrder { get; private set; }

        /// <summary>重命名列标题。</summary>
        public void Rename(string label)
        {
            if (string.IsNullOrWhiteSpace(label)) throw new ArgumentException("列标题不能为空。");
            if (label.Trim().Length > MaxLabelLength) throw new ArgumentException($"列标题不能超过 {MaxLabelLength} 个字符。");
            Label = label.Trim();
        }

        /// <summary>设置列是否启用。</summary>
        public void SetEnabled(bool enabled) => IsEnabled = enabled;

        /// <summary>设置展示顺序。</summary>
        public void SetSortOrder(int sortOrder) => SortOrder = sortOrder;
    }
}
