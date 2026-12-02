using NPOI.SS.UserModel;

namespace YunCai.Shared.Infrastructure.Excel
{
    /// <summary>
    /// Excel 导入读取器的共享表头定位工具。
    /// 导入模板是第一行表头，但账页类导出常在前面带标题行、账户/期间说明，
    /// 真正的字段表头在第 2~3 行。各读取器统一用锚点列名在前若干行内定位表头，
    /// 不再把第一行想当然当成表头。
    /// </summary>
    public static class XlsImportHeaderLocator
    {
        /// <summary>默认在前 20 行内探测表头。</summary>
        public const int DefaultProbeRows = 20;

        /// <summary>
        /// 在前 <paramref name="maxProbeRows"/> 行内定位字段表头行：要求该行同时满足
        /// 所有锚点组（每个组内任一列名命中即算满足，用于兼容同一含义的不同写法）。
        /// 返回表头所在行号；找不到返回 null。
        /// </summary>
        public static int? FindRow(ISheet sheet, string[][] anchorGroups, int maxProbeRows = DefaultProbeRows)
        {
            if (anchorGroups.Length == 0)
            {
                return null;
            }

            var lastProbeRow = sheet.FirstRowNum + maxProbeRows - 1;
            if (lastProbeRow > sheet.LastRowNum)
            {
                lastProbeRow = sheet.LastRowNum;
            }

            for (var r = sheet.FirstRowNum; r <= lastProbeRow; r++)
            {
                var row = sheet.GetRow(r);
                if (row is null)
                {
                    continue;
                }

                var names = new HashSet<string>(StringComparer.Ordinal);
                for (var c = row.FirstCellNum; c < row.LastCellNum; c++)
                {
                    var name = CellText(row.GetCell(c));
                    if (!string.IsNullOrEmpty(name))
                    {
                        names.Add(name);
                    }
                }

                if (anchorGroups.All(group => group.Any(names.Contains)))
                {
                    return r;
                }
            }

            return null;
        }

        /// <summary>读取单元格文本（含公式缓存值），与各导入读取器的取值口径一致。</summary>
        private static string CellText(ICell? cell)
        {
            if (cell is null)
            {
                return string.Empty;
            }

            return cell.CellType switch
            {
                CellType.String => cell.StringCellValue?.Trim() ?? string.Empty,
                CellType.Boolean => cell.BooleanCellValue ? "true" : "false",
                _ => string.Empty,
            };
        }
    }
}
