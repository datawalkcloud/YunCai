using System.Globalization;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Assist.Application;
using YunCai.Modules.Assist.Domain;
using NPOI.SS.UserModel;
using NPOI.SS.Util;
using NPOI.XSSF.UserModel;

namespace YunCai.Modules.Accounting.Application
{
    /// <summary>辅助期初导入解析出的一条待新增组合（本币）：维度档案 + 期初金额。</summary>
    public sealed class AssistImportRowDto
    {
        /// <summary>Excel 行号（从 1 开始，含表头），供前端定位失败行。</summary>
        public int Row { get; init; }

        public IReadOnlyList<AssistRefDto> Assists { get; init; } = Array.Empty<AssistRefDto>();

        /// <summary>期初余额（按科目余额方向为正，与手动录入同口径）。</summary>
        public decimal Amount { get; init; }
    }

    /// <summary>辅助期初导入失败行。</summary>
    public sealed class AssistImportFailureDto
    {
        public int Row { get; init; }

        public string Reason { get; init; } = string.Empty;
    }

    /// <summary>辅助期初导入结果：可新增的组合 + 失败明细（不落库，交由前端并入草稿后统一保存）。</summary>
    public sealed class AssistImportResultDto
    {
        public IReadOnlyList<AssistImportRowDto> Items { get; init; } = Array.Empty<AssistImportRowDto>();

        public IReadOnlyList<AssistImportFailureDto> Failures { get; init; } = Array.Empty<AssistImportFailureDto>();
    }

    /// <summary>
    /// 单个辅助核算科目的期初明细 Excel 导入：模板列按该科目已配置的辅助维度自动生成，
    /// 导入时按「编码 / 名称」把每行解析为档案组合与期初金额。本服务只做解析与校验，不直接写库，
    /// 结果交回前端并入草稿，沿用既有「整批权威替换 + 乐观版本」的保存链路，避免绕过并发保护。
    /// </summary>
    public sealed class OpeningAssistImportService
    {
        private const string DataSheet = "辅助期初";
        private const string RefSheet = "可选档案";
        private const string SourceSheet = "下拉数据";
        private const string AmountHeader = "期初余额";
        private const int DataRows = 200;
        private static readonly char[] InvalidFileNameChars = Path.GetInvalidFileNameChars();

        private readonly IAccountRepository _accountRepository;
        private readonly IAssistItemRepository _assistItems;
        private readonly AssistCategoryService _categoryService;

        public OpeningAssistImportService(
            IAccountRepository accountRepository,
            IAssistItemRepository assistItems,
            AssistCategoryService categoryService)
        {
            _accountRepository = accountRepository;
            _assistItems = assistItems;
            _categoryService = categoryService;
        }

        /// <summary>按当前科目的辅助维度生成导入模板：数据页 + 下拉数据源（隐藏）+「可选档案」参考页。</summary>
        public async Task<byte[]> BuildTemplateAsync(Guid accountSetId, Guid accountId, CancellationToken cancellationToken = default)
        {
            var (_, dims, itemsByType) = await LoadContextAsync(accountSetId, accountId, cancellationToken);

            using var workbook = new XSSFWorkbook();
            var data = workbook.CreateSheet(DataSheet);
            var header = data.CreateRow(0);
            for (var i = 0; i < dims.Count; i++)
            {
                var cell = header.CreateCell(i);
                cell.SetCellValue(dims[i].IsRequired ? $"{dims[i].Label}*" : dims[i].Label);
                BoldHeader(workbook, cell);
            }

            var amountCell = header.CreateCell(dims.Count);
            amountCell.SetCellValue(AmountHeader);
            BoldHeader(workbook, amountCell);

            // 预留若干空白行，方便直接填写。
            for (var r = 1; r <= DataRows; r++)
            {
                data.CreateRow(r);
            }

            for (var c = 0; c <= dims.Count; c++)
            {
                data.SetColumnWidth(c, 20 * 256);
            }

            // 隐藏的下拉数据源页：每个辅助维度一列，列出可选档案编码；数据页对应列引用它做下拉。
            // 用区域引用而非内联列表，规避 Excel 内联列表 255 字符上限，上千档案也能用。
            var source = workbook.CreateSheet(SourceSheet);
            var helper = data.GetDataValidationHelper();
            for (var i = 0; i < dims.Count; i++)
            {
                var values = itemsByType[dims[i].Type].Select(x => x.Name).ToList();
                if (values.Count == 0)
                {
                    continue;
                }

                var colLetter = ColLetter(i);
                for (var r = 0; r < values.Count; r++)
                {
                    // XSSF 的 CreateRow 对已存在行会清空重建，逐列写会抹掉前一列，必须 GetRow ?? CreateRow。
                    var row = source.GetRow(r) ?? source.CreateRow(r);
                    row.CreateCell(i).SetCellValue(values[r]);
                }

                var constraint = helper.CreateFormulaListConstraint($"'{SourceSheet}'!${colLetter}$1:${colLetter}${values.Count}");
                var range = new CellRangeAddressList(1, DataRows, i, i);
                var validation = helper.CreateValidation(constraint, range);
                validation.ErrorStyle = 0;
                validation.ShowErrorBox = false; // 允许自由输入（如按编码），不硬拦截非下拉值
                // XSSF 语义反转：SuppressDropDownArrow=true 才会显示单元格下拉箭头（POI/NPOI 已知坑）。
                validation.SuppressDropDownArrow = true;
                validation.ShowPromptBox = true;
                validation.CreatePromptBox(dims[i].Label, "可从下拉选择名称，也可直接输入编码");
                data.AddValidationData(validation);
            }

            workbook.SetSheetHidden(workbook.GetSheetIndex(SourceSheet), SheetVisibility.Hidden);

            var reference = workbook.CreateSheet(RefSheet);
            var refHeader = reference.CreateRow(0);
            foreach (var (title, index) in new[] { ("辅助类别", 0), ("编码", 1), ("名称", 2) })
            {
                var cell = refHeader.CreateCell(index);
                cell.SetCellValue(title);
                BoldHeader(workbook, cell);
            }

            var rowIndex = 1;
            foreach (var dim in dims)
            {
                foreach (var item in itemsByType[dim.Type])
                {
                    var row = reference.CreateRow(rowIndex++);
                    row.CreateCell(0).SetCellValue(dim.Label);
                    row.CreateCell(1).SetCellValue(item.Code);
                    row.CreateCell(2).SetCellValue(item.Name);
                }
            }

            for (var c = 0; c < 3; c++)
            {
                reference.SetColumnWidth(c, 20 * 256);
            }

            using var stream = new MemoryStream();
            workbook.Write(stream, leaveOpen: false);
            return stream.ToArray();
        }

        /// <summary>动态模板文件名：带上科目编码与名称，去掉文件名非法字符。</summary>
        public static string BuildFileName(string accountCode, string accountName)
        {
            var raw = $"辅助期初导入模板_{accountCode}_{accountName}.xlsx";
            var safe = string.Concat(raw.Select(ch => InvalidFileNameChars.Contains(ch) ? '_' : ch));
            return safe.Length > 120 ? safe[..120] : safe;
        }

        private static string ColLetter(int index)
        {
            var s = string.Empty;
            for (var i = index; i >= 0; i = i / 26 - 1)
            {
                s = (char)('A' + i % 26) + s;
            }

            return s;
        }

        /// <summary>解析上传的辅助期初 Excel，返回可新增的组合与失败明细（不落库）。</summary>
        public async Task<AssistImportResultDto> ParseAsync(Guid accountSetId, Guid accountId, Stream stream, CancellationToken cancellationToken = default)
        {
            var (account, dims, itemsByType) = await LoadContextAsync(accountSetId, accountId, cancellationToken);

            // 维度档案匹配表：优先名称，其次编码；纯数字编码额外建一张按数值去前导零的索引（Excel 常把 0001 读成 1）。
            var matchers = dims.ToDictionary(
                d => d.Type,
                d => new ItemMatcher(itemsByType[d.Type]));

            // 本币已有组合，导入时视为重复并拒绝，避免与「只做新增」的弹窗语义冲突。
            var existingCombos = account.OpeningAssistLines
                .Where(l => l.CurrencyId == OpeningAssistCombo.LocalCurrencyId)
                .Select(l => l.ComboKey)
                .ToHashSet(StringComparer.Ordinal);

            using var workbook = new XSSFWorkbook(stream);
            var sheet = workbook.GetSheet(DataSheet) ?? workbook.GetSheetAt(0)
                        ?? throw new OpeningBalanceException("文件中没有工作表。");

            var headerRowIndex = FindHeaderRow(sheet, dims);
            if (headerRowIndex < 0)
            {
                throw new OpeningBalanceException($"模板不正确：未找到包含「{AmountHeader}」与各辅助类别的表头行。");
            }

            var header = sheet.GetRow(headerRowIndex)!;
            var columns = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var i = 0; i < header.LastCellNum; i++)
            {
                var text = Normalize(CellText(header.GetCell(i)));
                if (text.Length > 0 && !columns.ContainsKey(text))
                {
                    columns[text] = i;
                }
            }

            var amountColumn = FindHeader(columns, AmountHeader);
            if (amountColumn is null)
            {
                throw new OpeningBalanceException($"模板不正确：缺少「{AmountHeader}」列。");
            }

            var dimColumns = new Dictionary<int, int?>();
            foreach (var dim in dims)
            {
                dimColumns[dim.Type] = FindHeader(columns, dim.Label);
                if (dim.IsRequired && dimColumns[dim.Type] is null)
                {
                    throw new OpeningBalanceException($"模板不正确：缺少必填辅助类别「{dim.Label}」列。");
                }
            }

            var items = new List<AssistImportRowDto>();
            var failures = new List<AssistImportFailureDto>();
            var seen = new HashSet<string>(StringComparer.Ordinal);

            for (var r = headerRowIndex + 1; r <= sheet.LastRowNum; r++)
            {
                var row = sheet.GetRow(r);
                if (row is null)
                {
                    continue;
                }

                var refs = new List<AssistRef>();
                string? error = null;
                var anyValue = false;
                foreach (var dim in dims)
                {
                    var column = dimColumns[dim.Type];
                    var raw = column is null ? string.Empty : Normalize(CellText(row.GetCell(column.Value)));
                    if (raw.Length == 0)
                    {
                        if (dim.IsRequired)
                        {
                            error = $"缺少必填辅助类别「{dim.Label}」";
                            break;
                        }

                        continue;
                    }

                    anyValue = true;
                    var itemId = matchers[dim.Type].Resolve(raw);
                    if (itemId is null)
                    {
                        error = $"「{dim.Label}」档案「{raw}」不存在、已停用或名称重复（重复请用编码）";
                        break;
                    }

                    refs.Add(new AssistRef((AssistType)dim.Type, itemId.Value));
                }

                var amount = Number(row.GetCell(amountColumn.Value));
                if (error is not null)
                {
                    if (anyValue || amount != 0m)
                    {
                        failures.Add(new AssistImportFailureDto { Row = r + 1, Reason = error });
                    }

                    continue;
                }

                if (!anyValue)
                {
                    continue; // 整行空白，忽略。
                }

                var comboKey = OpeningAssistCombo.Normalize(refs);
                if (comboKey.Length == 0)
                {
                    continue;
                }

                if (existingCombos.Contains(comboKey))
                {
                    failures.Add(new AssistImportFailureDto { Row = r + 1, Reason = "该辅助组合已存在，如需改金额请在期初表直接编辑" });
                    continue;
                }

                if (!seen.Add(comboKey))
                {
                    failures.Add(new AssistImportFailureDto { Row = r + 1, Reason = "文件内存在重复的辅助组合" });
                    continue;
                }

                items.Add(new AssistImportRowDto
                {
                    Row = r + 1,
                    Assists = refs.Select(x => new AssistRefDto { Type = (int)x.Type, ItemId = x.ItemId }).ToList(),
                    Amount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero),
                });
            }

            if (items.Count == 0 && failures.Count == 0)
            {
                throw new OpeningBalanceException("文件中没有可导入的数据行。");
            }

            return new AssistImportResultDto { Items = items, Failures = failures };
        }

        private async Task<(Account Account, List<(int Type, bool IsRequired, string Label)> Dims, Dictionary<int, List<AssistItem>> Items)>
            LoadContextAsync(Guid accountSetId, Guid accountId, CancellationToken cancellationToken)
        {
            var account = await _accountRepository.GetByIdWithSettingsAsync(accountSetId, accountId, cancellationToken)
                          ?? throw new OpeningBalanceException("指定的科目不存在。");
            if (!account.IsAssistAccounted)
            {
                throw new OpeningBalanceException($"科目「{account.Code} {account.Name}」未开启辅助核算。");
            }

            var names = await _categoryService.GetNamesAsync(accountSetId, cancellationToken);
            var dims = account.AssistTypes
                .OrderBy(t => (int)t.Type)
                .Select(t => (Type: (int)t.Type, IsRequired: t.IsRequired,
                    Label: names.TryGetValue((int)t.Type, out var n) && !string.IsNullOrWhiteSpace(n)
                        ? n.Trim()
                        : AssistTypeText.Of(t.Type)))
                .ToList();

            var items = new Dictionary<int, List<AssistItem>>();
            foreach (var dim in dims)
            {
                var all = await _assistItems.GetByTypeAsync(accountSetId, (AssistType)dim.Type, cancellationToken);
                items[dim.Type] = all.Where(i => i.IsEnabled).OrderBy(i => i.Code, StringComparer.Ordinal).ToList();
            }

            return (account, dims, items);
        }

        private static void BoldHeader(IWorkbook workbook, ICell cell)
        {
            var style = workbook.CreateCellStyle();
            var font = workbook.CreateFont();
            font.IsBold = true;
            style.SetFont(font);
            cell.CellStyle = style;
        }

        /// <summary>表头可能不在第一行（用户加了标题），向下最多找 5 行含「期初余额」且含任一辅助类别列的行。</summary>
        private static int FindHeaderRow(ISheet sheet, List<(int Type, bool IsRequired, string Label)> dims)
        {
            for (var r = 0; r <= Math.Min(sheet.LastRowNum, 5); r++)
            {
                var row = sheet.GetRow(r);
                if (row is null)
                {
                    continue;
                }

                var texts = new HashSet<string>(StringComparer.Ordinal);
                for (var c = 0; c < row.LastCellNum; c++)
                {
                    var t = Normalize(CellText(row.GetCell(c)));
                    if (t.Length > 0)
                    {
                        texts.Add(t);
                    }
                }

                var hasAmount = texts.Contains(AmountHeader);
                var hasDim = dims.Any(d => texts.Contains(d.Label) || texts.Contains($"{d.Label}*"));
                if (hasAmount && hasDim)
                {
                    return r;
                }
            }

            return -1;
        }

        private static int? FindHeader(Dictionary<string, int> columns, string label)
        {
            if (columns.TryGetValue(label, out var exact))
            {
                return exact;
            }

            // 兼容「现金流*」这类带必填星号或带后缀的表头。
            foreach (var (name, index) in columns)
            {
                if (name == $"{label}*" || name.StartsWith(label, StringComparison.Ordinal))
                {
                    return index;
                }
            }

            return null;
        }

        private static string CellText(ICell? cell) => cell switch
        {
            null => string.Empty,
            { CellType: CellType.Numeric } => cell.NumericCellValue.ToString("0.############", CultureInfo.InvariantCulture),
            { CellType: CellType.Formula } => cell.CellFormula,
            _ => cell.StringCellValue ?? cell.ToString() ?? string.Empty,
        };

        private static string Normalize(string? text)
            => (text ?? string.Empty).Replace(" ", string.Empty).Replace("\u3000", string.Empty).Trim();

        private static decimal Number(ICell? cell)
        {
            if (cell is null)
            {
                return 0m;
            }

            if (cell.CellType is CellType.Numeric or CellType.Formula)
            {
                try
                {
                    return (decimal)cell.NumericCellValue;
                }
                catch
                {
                    return 0m;
                }
            }

            var text = (cell.ToString() ?? string.Empty).Replace(",", string.Empty).Replace("，", string.Empty).Trim();
            return decimal.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out var value) ? value : 0m;
        }

        /// <summary>单个辅助类别下的档案匹配器：名称精确 → 编码精确 → 纯数字编码按数值（去前导零）。</summary>
        private sealed class ItemMatcher
        {
            private readonly Dictionary<string, Guid> _byName;
            private readonly Dictionary<string, Guid> _byCode;
            private readonly Dictionary<string, Guid> _byNumericCode;
            private readonly HashSet<string> _ambiguousNames;

            public ItemMatcher(IReadOnlyList<AssistItem> items)
            {
                _byName = new Dictionary<string, Guid>(StringComparer.Ordinal);
                _byCode = new Dictionary<string, Guid>(StringComparer.Ordinal);
                _byNumericCode = new Dictionary<string, Guid>(StringComparer.Ordinal);
                _ambiguousNames = new HashSet<string>(StringComparer.Ordinal);

                foreach (var item in items)
                {
                    Add(_byName, _ambiguousNames, Norm(item.Name), item.Id);
                    Add(_byCode, null, Norm(item.Code), item.Id);
                    if (IsPureDigits(item.Code) && long.TryParse(item.Code, NumberStyles.None, CultureInfo.InvariantCulture, out var numeric))
                    {
                        _byNumericCode[numeric.ToString(CultureInfo.InvariantCulture)] = item.Id;
                    }
                }
            }

            public Guid? Resolve(string normalizedValue)
            {
                if (_byName.TryGetValue(normalizedValue, out var byName))
                {
                    return byName;
                }

                if (_byCode.TryGetValue(normalizedValue, out var byCode))
                {
                    return byCode;
                }

                if (_byNumericCode.TryGetValue(normalizedValue, out var byNumeric))
                {
                    return byNumeric;
                }

                return null;
            }

            private static void Add(Dictionary<string, Guid> map, HashSet<string>? ambiguous, string key, Guid id)
            {
                if (key.Length == 0)
                {
                    return;
                }

                if (map.ContainsKey(key))
                {
                    if (map[key] != id)
                    {
                        ambiguous?.Add(key);
                        map.Remove(key); // 同名冲突：不作为精确匹配，避免误挂。
                    }

                    return;
                }

                map[key] = id;
            }

            private static string Norm(string? text) => (text ?? string.Empty).Replace(" ", string.Empty).Replace("\u3000", string.Empty).Trim();

            private static bool IsPureDigits(string? code)
                => !string.IsNullOrEmpty(code) && code.All(char.IsDigit);
        }
    }
}
