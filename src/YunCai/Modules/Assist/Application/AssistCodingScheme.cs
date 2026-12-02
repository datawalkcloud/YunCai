using System.Globalization;
using YunCai.Modules.Assist.Domain;

namespace YunCai.Modules.Assist.Application
{
    /// <summary>
    /// 辅助核算档案的编码方案。层级型类别按「上级编码 + 每级 2 位」逐级延伸，顶级 2 位、二级 4 位；
    /// 无层级类别用 4 位流水号（0001、0002…）。
    /// 内置类别沿用 <see cref="AssistTypeText.SupportsHierarchy"/>；自定义类别由调用方传入类别元数据里的层级标记。
    /// 位数只在本类里定义，避免散落到各服务硬编码。
    /// </summary>
    public static class AssistCodingScheme
    {
        /// <summary>层级型类别每级编码位数。</summary>
        public const int HierarchyLevelLength = 2;

        /// <summary>无层级类别的流水号位数。</summary>
        public const int SequenceCodeLength = 4;

        /// <summary>内置类别是否按层级编码（自定义类别请用带 bool 参数的重载）。</summary>
        public static bool IsHierarchical(AssistType type) => AssistTypeText.SupportsHierarchy(type);

        /// <summary>第 level 级（从 1 开始）档案编码应有的总长度。</summary>
        public static int CodeLengthFor(bool hierarchical, int level)
        {
            if (!hierarchical) return SequenceCodeLength;
            if (level < 1) throw new ArgumentOutOfRangeException(nameof(level), "档案级次必须从 1 开始。");
            return level * HierarchyLevelLength;
        }

        /// <summary>内置类别的编码长度。</summary>
        public static int CodeLengthFor(AssistType type, int level) => CodeLengthFor(IsHierarchical(type), level);

        /// <summary>本级新增档案时编码片段的长度。</summary>
        public static int SegmentLengthFor(bool hierarchical) => hierarchical ? HierarchyLevelLength : SequenceCodeLength;

        /// <summary>内置类别的编码片段长度。</summary>
        public static int SegmentLengthFor(AssistType type) => SegmentLengthFor(IsHierarchical(type));

        /// <summary>
        /// 给出下一个建议编码。层级型在上级编码后追加一段流水，无层级型直接返回 4 位流水号。
        /// takenCodes 为该类别已有的全部档案编码，用于取同级的最大流水号；非纯数字的自定义编码会被跳过。
        /// </summary>
        public static string NextCode(bool hierarchical, string? parentCode, IEnumerable<string> takenCodes)
        {
            ArgumentNullException.ThrowIfNull(takenCodes);

            var prefix = hierarchical ? parentCode ?? string.Empty : string.Empty;
            var length = SegmentLengthFor(hierarchical);

            var maxNumber = 0;
            foreach (var code in takenCodes)
            {
                if (code.Length != prefix.Length + length
                    || !code.StartsWith(prefix, StringComparison.Ordinal))
                {
                    continue;
                }

                var segment = code.Substring(prefix.Length, length);
                if (int.TryParse(segment, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                    && number > maxNumber)
                {
                    maxNumber = number;
                }
            }

            var next = (maxNumber + 1).ToString(CultureInfo.InvariantCulture);
            return prefix + next.PadLeft(length, '0');
        }

        /// <summary>内置类别的建议编码。</summary>
        public static string NextCode(AssistType type, string? parentCode, IEnumerable<string> takenCodes)
            => NextCode(IsHierarchical(type), parentCode, takenCodes);
    }
}
