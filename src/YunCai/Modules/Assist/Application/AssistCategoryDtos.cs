namespace YunCai.Modules.Assist.Application
{
    /// <summary>辅助核算类别 DTO：名称、内置标记、层级规则、启用状态、档案数与列定义。</summary>
    public sealed class AssistCategoryDto
    {
        /// <summary>类别编号：内置 1–7，自定义从 8 起。</summary>
        public int Type { get; init; }

        /// <summary>类别显示名（可编辑）。</summary>
        public string Name { get; init; } = null!;

        /// <summary>兼容旧字段：与 Name 相同。</summary>
        public string TypeText { get; init; } = null!;

        /// <summary>是否内置类别（内置不可删除，且绑定专用报表）。</summary>
        public bool BuiltIn { get; init; }

        /// <summary>是否支持层级档案。</summary>
        public bool Hierarchical { get; init; }

        /// <summary>本账套是否启用该类别。</summary>
        public bool IsEnabled { get; init; }

        /// <summary>该类别下档案数量。</summary>
        public int ItemCount { get; init; }

        /// <summary>列定义，按 SortOrder 排列。</summary>
        public IReadOnlyList<AssistColumnDto> Columns { get; init; } = Array.Empty<AssistColumnDto>();
    }

    /// <summary>辅助核算类别的列定义 DTO。</summary>
    public sealed class AssistColumnDto
    {
        public Guid Id { get; init; }
        public string Key { get; init; } = null!;
        public string Label { get; init; } = null!;
        public bool IsPreset { get; init; }
        public bool IsEnabled { get; init; }
        public int SortOrder { get; init; }
    }

    /// <summary>新增自定义辅助核算类别请求。</summary>
    public sealed class CreateAssistCategoryRequest
    {
        /// <summary>类别名称。</summary>
        public string Name { get; init; } = null!;

        /// <summary>是否支持层级档案。</summary>
        public bool Hierarchical { get; init; }
    }

    /// <summary>修改辅助核算类别请求；未提供的字段保持原值。</summary>
    public sealed class UpdateAssistCategoryRequest
    {
        public string? Name { get; init; }
        public bool? Hierarchical { get; init; }
    }

    /// <summary>整体保存类别的列配置：已有的带 Id，新增的 Id 为空。</summary>
    public sealed class SaveAssistColumnsRequest
    {
        public IReadOnlyList<AssistColumnSaveItem> Columns { get; init; } = Array.Empty<AssistColumnSaveItem>();
    }

    /// <summary>列配置保存项。</summary>
    public sealed class AssistColumnSaveItem
    {
        /// <summary>已有列的标识；新增列不传。</summary>
        public Guid? Id { get; init; }

        /// <summary>列标题。</summary>
        public string Label { get; init; } = null!;

        /// <summary>是否显示。</summary>
        public bool IsEnabled { get; init; } = true;

        /// <summary>展示顺序。</summary>
        public int SortOrder { get; init; }
    }
}
