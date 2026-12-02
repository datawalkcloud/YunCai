using System.Globalization;
using YunCai.Modules.Accounting.Application;
using YunCai.Shared.Infrastructure.Excel;
using NPOI.SS.UserModel;

namespace YunCai.Modules.Accounting.Infrastructure
{
    /// <summary>
    /// 基于 NPOI 的科目导入读取器，解析「科目导入模板」首个工作表。
    /// NPOI 的 <see cref="WorkbookFactory"/> 可自动识别 .xls 与 .xlsx，兼容两种格式。
    /// 表头在前若干行内自动定位（兼容前面带标题行的外部科目表导出）；
    /// 外部账套软件（主流代账软件等）的表头用词与本系统模板不同，按 <see cref="ColumnAliases"/>
    /// 的别名对上即可，多余的列（辅助核算类别、是否现金科目、是否平行科目）忽略。
    /// </summary>
    public sealed class XlsxAccountImportReader : IAccountImportReader
    {
        // 规范列名，与导出的模板列保持一致。
        private const string ColCode = "科目编码";
        private const string ColName = "科目名称";
        private const string ColCategory = "类别";
        private const string ColDirection = "余额方向";
        private const string ColParentCode = "上级科目编码";
        private const string ColMnemonic = "助记码";
        private const string ColEnabled = "是否启用";

        /// <summary>规范列名 → 可接受的表头写法，第一个即本系统模板的列名。</summary>
        private static readonly (string Column, string[] Names)[] ColumnAliases =
        [
            (ColCode, [ColCode, "编码", "科目代码", "科目编号"]),
            (ColName, [ColName, "名称", "科目全名"]),
            (ColCategory, [ColCategory, "科目类别"]),
            (ColDirection, [ColDirection, "方向", "借贷方向"]),
            (ColParentCode, [ColParentCode, "上级编码", "父级科目编码"]),
            (ColMnemonic, [ColMnemonic, "科目简码"]),
            (ColEnabled, [ColEnabled, "状态"]),
        ];

        /// <summary>表头定位锚点：科目编码 + 科目名称（含别名），避免把标题行当表头。</summary>
        private static readonly string[][] HeaderAnchors =
        [
            ColumnAliases[0].Names,
            ColumnAliases[1].Names,
        ];

        /// <summary>科目表附带的汇总行，不是可导入的科目。</summary>
        private static readonly HashSet<string> NonDataNames = new(StringComparer.Ordinal)
        {
            "合计", "小计", "总计", "本页合计",
        };

        public IReadOnlyList<ImportedAccountRow> Read(Stream stream)
        {
            IWorkbook workbook;
            try
            {
                workbook = WorkbookFactory.Create(stream);
            }
            catch (Exception ex)
            {
                throw new AccountImportException($"无法识别的表格文件，请上传由系统导出的 .xlsx 科目导入模板。（{ex.Message}）");
            }

            var sheet = workbook.NumberOfSheets > 0 ? workbook.GetSheetAt(0) : null;
            if (sheet is null)
                throw new AccountImportException("文件中未找到任何工作表。");

            // 表头定位失败时退回首行，让缺列校验给出带别名提示的精确错误，而不是笼统的「缺表头」。
            var headerRowIndex = XlsImportHeaderLocator.FindRow(sheet, HeaderAnchors)
                ?? (sheet.GetRow(sheet.FirstRowNum) is null ? null : sheet.FirstRowNum);
            if (headerRowIndex is null)
            {
                throw new AccountImportException(
                    $"文件缺少表头行（需同时含「{ColCode}」「{ColName}」列），请使用本系统模板或主流代账软件等软件导出的科目表。");
            }

            // 以表头名称建立「列名 → 列索引」映射。
            var headerNames = new Dictionary<string, int>(StringComparer.Ordinal);
            var headerRow = sheet.GetRow(headerRowIndex.Value)!;
            for (var c = headerRow.FirstCellNum; c < headerRow.LastCellNum; c++)
            {
                var name = GetCellString(headerRow.GetCell(c));
                if (!string.IsNullOrEmpty(name) && !headerNames.ContainsKey(name))
                    headerNames[name] = c;
            }

            // 规范列名解析成实际列位：本系统模板的列名优先，其次按别名匹配外部导出的写法。
            var columnIndex = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var (column, names) in ColumnAliases)
            {
                foreach (var alias in names)
                {
                    if (headerNames.TryGetValue(alias, out var index))
                    {
                        columnIndex[column] = index;
                        break;
                    }
                }
            }

            foreach (var required in new[] { ColCode, ColName })
            {
                if (columnIndex.ContainsKey(required)) continue;

                var aliases = ColumnAliases.First(c => c.Column == required).Names;
                throw new AccountImportException(
                    $"表头缺少「{required}」列（也接受 {string.Join("、", aliases.Skip(1))}），请使用本系统模板或主流代账软件等软件导出的科目表。");
            }

            var rows = new List<ImportedAccountRow>();
            var dataRowIndex = 0;

            for (var r = headerRowIndex.Value + 1; r <= sheet.LastRowNum; r++)
            {
                var row = sheet.GetRow(r);
                if (row is null) continue;

                var code = GetString(row, columnIndex, ColCode);
                var name = GetString(row, columnIndex, ColName);

                // 编码与名称均为空的行视为空行；名称是合计/小计的汇总行不是可导入科目。
                if ((string.IsNullOrWhiteSpace(code) && string.IsNullOrWhiteSpace(name))
                    || NonDataNames.Contains(name.Trim()))
                    continue;

                dataRowIndex++;
                rows.Add(new ImportedAccountRow
                {
                    RowNumber = dataRowIndex,
                    Code = code,
                    Name = name,
                    Category = GetString(row, columnIndex, ColCategory),
                    Direction = GetString(row, columnIndex, ColDirection),
                    ParentCode = GetString(row, columnIndex, ColParentCode),
                    Mnemonic = GetString(row, columnIndex, ColMnemonic),
                    IsEnabled = ParseEnabled(GetString(row, columnIndex, ColEnabled)),
                });
            }

            if (rows.Count == 0)
                throw new AccountImportException("文件中未找到任何科目数据行。");

            return rows;
        }

        private static ICell? GetCell(IRow row, IReadOnlyDictionary<string, int> columnIndex, string column)
            => columnIndex.TryGetValue(column, out var idx) ? row.GetCell(idx) : null;

        private static string GetString(IRow row, IReadOnlyDictionary<string, int> columnIndex, string column)
            => GetCellString(GetCell(row, columnIndex, column));

        /// <summary>将单元格统一转为去空白的字符串，兼顾数值/日期/公式/布尔等类型。</summary>
        private static string GetCellString(ICell? cell)
        {
            if (cell is null) return string.Empty;

            switch (cell.CellType)
            {
                case CellType.String:
                    return cell.StringCellValue?.Trim() ?? string.Empty;
                case CellType.Numeric:
                    if (DateUtil.IsCellDateFormatted(cell))
                        return cell.DateCellValue?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty;
                    return cell.NumericCellValue.ToString(CultureInfo.InvariantCulture);
                case CellType.Boolean:
                    return cell.BooleanCellValue ? "是" : "否";
                case CellType.Formula:
                    return cell.CachedFormulaResultType switch
                    {
                        CellType.String => cell.StringCellValue?.Trim() ?? string.Empty,
                        CellType.Numeric => DateUtil.IsCellDateFormatted(cell)
                            ? cell.DateCellValue?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty
                            : cell.NumericCellValue.ToString(CultureInfo.InvariantCulture),
                        CellType.Boolean => cell.BooleanCellValue ? "是" : "否",
                        _ => string.Empty,
                    };
                default:
                    return string.Empty;
            }
        }

        /// <summary>解析「是否启用」列：空、是、启用、true、1 视为启用；其余视为停用。</summary>
        private static bool ParseEnabled(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return true;

            var t = text.Trim();
            if (t is "否" or "停用" or "禁用" or "0") return false;
            if (bool.TryParse(t, out var b)) return b;
            return t is not ("false" or "no" or "n" or "N" or "No" or "FALSE" or "False");
        }
    }
}
