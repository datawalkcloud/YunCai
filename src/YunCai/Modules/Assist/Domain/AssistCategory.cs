namespace YunCai.Modules.Assist.Domain
{
    /// <summary>
    /// 辅助核算类别元数据（账套级）。内置类别沿用枚举值 1–7，由账套首次使用时懒播种；
    /// 自定义类别从 8 起分配，可改名、配置列、挂到科目并在制单时选用。
    /// </summary>
    public class AssistCategory
    {
        /// <summary>类别名最大长度。</summary>
        public const int MaxNameLength = 50;

        private readonly List<AssistColumn> _columns = new();

        // EF Core 物化实体所需的无参构造函数。
        private AssistCategory()
        {
        }

        private AssistCategory(Guid id, Guid accountSetId, int type, string name, bool builtIn, bool hierarchical, int sortOrder)
        {
            Id = id;
            AccountSetId = accountSetId;
            Type = type;
            Name = name;
            BuiltIn = builtIn;
            Hierarchical = hierarchical;
            SortOrder = sortOrder;
        }

        /// <summary>类别标识。</summary>
        public Guid Id { get; private set; }

        /// <summary>所属账套。类别按账套隔离。</summary>
        public Guid AccountSetId { get; private set; }

        /// <summary>类别编号：内置 1–7 与 AssistType 枚举一致，自定义从 8 起。一经创建不可变。</summary>
        public int Type { get; private set; }

        /// <summary>类别显示名，可编辑。</summary>
        public string Name { get; private set; } = null!;

        /// <summary>是否内置类别。内置类别名可改，但不可删除，且现金流/部门/项目等专用报表仍绑定其编号。</summary>
        public bool BuiltIn { get; private set; }

        /// <summary>是否支持层级档案。内置类别沿用 AssistTypeText.SupportsHierarchy，自定义类别由创建时指定。</summary>
        public bool Hierarchical { get; private set; }

        /// <summary>类别展示顺序。</summary>
        public int SortOrder { get; private set; }

        /// <summary>列定义集合，按 SortOrder 展示。</summary>
        public IReadOnlyCollection<AssistColumn> Columns => _columns;

        /// <summary>创建内置类别（懒播种用）。</summary>
        public static AssistCategory CreateBuiltIn(Guid accountSetId, int type, string name, bool hierarchical, int sortOrder)
            => new(Guid.NewGuid(), accountSetId, type, name, true, hierarchical, sortOrder);

        /// <summary>创建自定义类别。</summary>
        public static AssistCategory CreateCustom(Guid accountSetId, int type, string name, bool hierarchical, int sortOrder)
            => new(Guid.NewGuid(), accountSetId, type, name, false, hierarchical, sortOrder);

        /// <summary>重命名类别。</summary>
        public void Rename(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("类别名称不能为空。");
            if (name.Trim().Length > MaxNameLength) throw new ArgumentException($"类别名称不能超过 {MaxNameLength} 个字符。");
            Name = name.Trim();
        }

        /// <summary>设置是否支持层级（仅允许在没有档案时由应用层调用）。</summary>
        public void SetHierarchical(bool hierarchical) => Hierarchical = hierarchical;

        /// <summary>设置展示顺序。</summary>
        public void SetSortOrder(int sortOrder) => SortOrder = sortOrder;

        /// <summary>新增列定义。</summary>
        public AssistColumn AddColumn(string key, string label, bool isPreset, bool isEnabled, int sortOrder)
        {
            var column = new AssistColumn(Guid.NewGuid(), Id, key, label, isPreset, isEnabled, sortOrder);
            _columns.Add(column);
            return column;
        }

        /// <summary>删除自定义列（内置列不可删除）。</summary>
        public void RemoveColumn(AssistColumn column)
        {
            if (column.IsPreset) throw new ArgumentException("内置列不可删除，只能停用。");
            _columns.Remove(column);
        }

        /// <summary>按传入顺序重排列定义；未列出的列排在末尾。</summary>
        public void ReorderColumns(IReadOnlyList<Guid> orderedIds)
        {
            var index = 0;
            foreach (var id in orderedIds)
            {
                var column = _columns.FirstOrDefault(c => c.Id == id);
                if (column is not null) column.SetSortOrder(index++);
            }
            foreach (var column in _columns.Where(c => !orderedIds.Contains(c.Id)))
            {
                column.SetSortOrder(index++);
            }
        }
    }
}
