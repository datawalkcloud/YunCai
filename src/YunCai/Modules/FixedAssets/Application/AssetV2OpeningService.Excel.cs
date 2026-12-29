using System.Globalization;
using Microsoft.EntityFrameworkCore;
using MiniExcelLibs;
using NPOI.SS.UserModel;
using NPOI.SS.Util;
using NPOI.XSSF.UserModel;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Assist.Domain;
using YunCai.Modules.FixedAssets.Domain;

namespace YunCai.Modules.FixedAssets.Application
{
    /// <summary>
    /// 资产期初 Excel 部分：模板下载、草稿导出（主表 + 折旧分摊表）、上传解析与预检。
    /// 列定义由 <see cref="OpeningImportHeaders"/> 单点维护，导出与回导共用同一套表头。
    /// </summary>
    public sealed partial class AssetV2OpeningService
    {
        private const string OpeningSheetName = "期初资产";
        private const string AllocationSheetName = "折旧分摊";

        private static readonly string[] OpeningImportHeaders =
        [
            "资产编号", "资产名称", "类别编码", "开始使用日期", "原值", "期初累计折旧", "减值准备",
            "当年已提", "预计总月数", "预计总工作量", "已用工作量", "净残值率(%)", "已提月数", "折旧方法",
            "折旧对应科目编码", "使用部门", "使用部门ID", "项目ID", "存放地点", "责任人", "使用人",
            "规格型号", "增加方式", "供应商", "供应商ID", "备注",
        ];

        private static readonly string[] AllocationImportHeaders =
        [
            "资产编号", "行号", "折旧对应科目编码", "比例(%)", "部门ID", "项目ID",
        ];

        private const string TemplateHintSheet = "填写说明";
        private const string TemplateRefSheet = "基础资料";
        private const string TemplateOptionSheet = "选项";
        private const int TemplateDataRows = 500;

        /// <summary>模板中标注 * 的必填表头（导入时会把列名末尾的 * 去掉再匹配）。</summary>
        private static readonly HashSet<string> OpeningRequiredHeaders =
        [
            "资产编号", "资产名称", "类别编码", "开始使用日期", "原值", "折旧对应科目编码",
        ];

        private static readonly string[] OpeningMethodTexts = ["平均年限法", "工作量法", "双倍余额递减法", "年数总和法"];

        private static readonly string[] OpeningAcquisitionTexts = ["购入", "自行建造", "投资者投入", "接受捐赠", "其他"];

        /// <summary>
        /// 下载期初导入模板（.xlsx）：主表 + 折旧分摊表，带必填红色表头 *、下拉选项（类别/科目/部门/供应商/折旧方法/增加方式）
        /// 以及「填写说明」「基础资料」参考页。下拉数据源放在隐藏的「选项」页，规避内联列表 255 字符上限。
        /// </summary>
        public async Task<byte[]> BuildOpeningTemplateAsync(Guid accountSetId, CancellationToken ct = default)
        {
            var categories = await _store.Query<FixedAssetCategory>().AsNoTracking()
                .Where(c => c.AccountSetId == accountSetId)
                .OrderBy(c => c.Code)
                .Select(c => new ImportTarget(c.Id, c.Code, c.Name, null)).ToListAsync(ct);
            var departments = await _store.Query<AssistItem>().AsNoTracking()
                .Where(i => i.AccountSetId == accountSetId && i.Type == AssistType.Department && i.IsEnabled && i.IsLeaf)
                .OrderBy(i => i.Code)
                .Select(i => new ImportTarget(i.Id, i.Code, i.Name, null)).ToListAsync(ct);
            var vendors = await _store.Query<AssistItem>().AsNoTracking()
                .Where(i => i.AccountSetId == accountSetId && i.Type == AssistType.Vendor && i.IsEnabled && i.IsLeaf)
                .OrderBy(i => i.Code)
                .Select(i => new ImportTarget(i.Id, i.Code, i.Name, null)).ToListAsync(ct);
            var accounts = await _store.Query<Account>().AsNoTracking()
                .Where(a => a.AccountSetId == accountSetId && a.IsLeaf && a.IsEnabled)
                .OrderBy(a => a.Code)
                .Select(a => new ImportTarget(a.Id, a.Code, a.Name, null)).ToListAsync(ct);

            using var workbook = new XSSFWorkbook();
            var data = workbook.CreateSheet(OpeningSheetName);
            var header = data.CreateRow(0);
            for (var i = 0; i < OpeningImportHeaders.Length; i++)
            {
                var name = OpeningImportHeaders[i];
                var required = OpeningRequiredHeaders.Contains(name);
                var cell = header.CreateCell(i);
                cell.SetCellValue(required ? $"{name}*" : name);
                cell.CellStyle = BuildHeaderStyle(workbook, required);
                data.SetColumnWidth(i, (name is "资产名称" or "规格型号" or "备注" or "折旧对应科目编码" ? 22 : 16) * 256);
            }

            for (var r = 1; r <= TemplateDataRows; r++)
            {
                data.CreateRow(r);
            }

            var allocation = workbook.CreateSheet(AllocationSheetName);
            var allocationHeader = allocation.CreateRow(0);
            for (var i = 0; i < AllocationImportHeaders.Length; i++)
            {
                var name = AllocationImportHeaders[i];
                var required = name is "资产编号" or "折旧对应科目编码" or "比例(%)";
                var cell = allocationHeader.CreateCell(i);
                cell.SetCellValue(required ? $"{name}*" : name);
                cell.CellStyle = BuildHeaderStyle(workbook, required);
                allocation.SetColumnWidth(i, (name is "折旧对应科目编码" ? 22 : 16) * 256);
            }

            var optionSheet = workbook.CreateSheet(TemplateOptionSheet);
            var optionCol = 0;
            void AddDropDown(string headerName, string title, string prompt, IEnumerable<string> values)
            {
                var colIndex = Array.IndexOf(OpeningImportHeaders, headerName);
                if (colIndex < 0)
                {
                    return;
                }

                var distinct = values.Where(v => !string.IsNullOrWhiteSpace(v)).Distinct(StringComparer.Ordinal).ToList();
                if (distinct.Count == 0)
                {
                    return;
                }

                for (var r = 0; r < distinct.Count; r++)
                {
                    // 同一行逐列写时须复用已有行，避免 CreateRow 清掉前一列。
                    var row = optionSheet.GetRow(r) ?? optionSheet.CreateRow(r);
                    row.CreateCell(optionCol).SetCellValue(distinct[r]);
                }

                var letter = ColumnLetter(optionCol);
                var helper = data.GetDataValidationHelper();
                var constraint = helper.CreateFormulaListConstraint(
                    $"'{TemplateOptionSheet}'!${letter}$1:${letter}${distinct.Count}");
                var range = new CellRangeAddressList(1, TemplateDataRows, colIndex, colIndex);
                var validation = helper.CreateValidation(constraint, range);
                validation.ErrorStyle = 0;
                validation.ShowErrorBox = false; // 允许自由输入编码 / 名称，不硬拦截非下拉值
                // XSSF 语义反转：SuppressDropDownArrow=true 才显示下拉箭头。
                validation.SuppressDropDownArrow = true;
                validation.ShowPromptBox = true;
                validation.CreatePromptBox(title, prompt);
                data.AddValidationData(validation);
                optionCol++;
            }

            AddDropDown("类别编码", "资产类别", "下拉选择类别编码，也可输入类别名称", categories.Select(c => c.Code));
            AddDropDown("折旧方法", "折旧方法", "留空默认平均年限法，可下拉选择", OpeningMethodTexts);
            AddDropDown("增加方式", "增加方式", "留空表示不填，可下拉选择", OpeningAcquisitionTexts);
            AddDropDown("折旧对应科目编码", "折旧对应科目", "下拉选择末级科目编码；使用「折旧分摊」表时本列留空",
                accounts.Select(a => a.Code));
            AddDropDown("使用部门", "使用部门", "下拉选择部门名称，也可直接输入部门编码", departments.Select(d => d.Name));
            AddDropDown("供应商", "供应商", "下拉选择供应商名称，也可直接输入供应商编码", vendors.Select(v => v.Name));
            workbook.SetSheetHidden(workbook.GetSheetIndex(TemplateOptionSheet), SheetVisibility.Hidden);

            var notes = workbook.CreateSheet(TemplateHintSheet);
            var noteHeader = notes.CreateRow(0);
            foreach (var (title, index) in new[] { ("列名", 0), ("是否必填", 1), ("填写说明", 2) })
            {
                var cell = noteHeader.CreateCell(index);
                cell.SetCellValue(title);
                cell.CellStyle = BuildHeaderStyle(workbook, true);
            }

            var descriptions = new (string Field, string Requirement, string Note)[]
            {
                ("资产编号", "必填", "同一账套内唯一，如 A-001。"),
                ("资产名称", "必填", "资产名称。"),
                ("类别编码", "必填", "可选择下拉中的类别编码，也可填类别名称。"),
                ("开始使用日期", "必填", "格式 yyyy-MM-dd，必须早于资产启用月。"),
                ("原值", "必填", "大于 0 的金额。"),
                ("期初累计折旧", "选填", "截至启用月上月底的累计折旧/摊销，留空按 0。"),
                ("减值准备", "选填", "截至启用月上月底的减值准备，留空按 0。"),
                ("当年已提", "条件必填", "启用月不是 1 月时必填（确无计提填 0）；1 月可留空。"),
                ("预计总月数", "选填", "留空沿用资产类别默认；建议填写，留空会在导入预检标「待补」。"),
                ("预计总工作量", "条件必填", "折旧方法为工作量法时必填。"),
                ("已用工作量", "选填", "工作量法下留空按 0。"),
                ("净残值率(%)", "选填", "留空沿用类别默认；填 5 或 5% 均表示 5%。"),
                ("已提月数", "选填", "留空按 0。"),
                ("折旧方法", "选填", "留空默认平均年限法，可下拉选择。"),
                ("折旧对应科目编码", "必填", "下拉选择末级科目编码；若在「折旧分摊」工作表配置多科目分摊，则主表本列留空。"),
                ("使用部门", "选填", "下拉选择部门名称，也可输入部门编码。"),
                ("使用部门ID", "选填", "系统导出的标识列，手工填写一般留空。"),
                ("项目ID", "选填", "项目辅助核算档案标识，一般留空。"),
                ("存放地点", "选填", ""),
                ("责任人", "选填", ""),
                ("使用人", "选填", ""),
                ("规格型号", "选填", ""),
                ("增加方式", "选填", "下拉选择：购入 / 自行建造 / 投资者投入 / 接受捐赠 / 其他。"),
                ("供应商", "选填", "下拉选择供应商名称，也可输入供应商编码。"),
                ("供应商ID", "选填", "系统导出的标识列，手工填写一般留空。"),
                ("备注", "选填", "最多 500 字。"),
            };
            for (var i = 0; i < descriptions.Length; i++)
            {
                var row = notes.CreateRow(i + 1);
                row.CreateCell(0).SetCellValue(descriptions[i].Field);
                row.CreateCell(1).SetCellValue(descriptions[i].Requirement);
                row.CreateCell(2).SetCellValue(descriptions[i].Note);
            }

            var legend = notes.CreateRow(descriptions.Length + 2);
            legend.CreateCell(0).SetCellValue("说明：表头红色带 * 的列为必填；带下拉箭头的列可从隐藏「选项」页选择，也可直接输入编码或名称；「基础资料」页可查看本账套可选编码与名称。");

            notes.SetColumnWidth(0, 24 * 256);
            notes.SetColumnWidth(1, 12 * 256);
            notes.SetColumnWidth(2, 70 * 256);

            var reference = workbook.CreateSheet(TemplateRefSheet);
            var refHeader = reference.CreateRow(0);
            foreach (var (title, index) in new[] { ("类型", 0), ("编码", 1), ("名称", 2) })
            {
                var cell = refHeader.CreateCell(index);
                cell.SetCellValue(title);
                cell.CellStyle = BuildHeaderStyle(workbook, true);
            }

            var refRow = 1;
            void AddReferenceRows(string type, IEnumerable<ImportTarget> items)
            {
                foreach (var item in items)
                {
                    var row = reference.CreateRow(refRow++);
                    row.CreateCell(0).SetCellValue(type);
                    row.CreateCell(1).SetCellValue(item.Code);
                    row.CreateCell(2).SetCellValue(item.Name);
                }
            }

            AddReferenceRows("资产类别", categories);
            AddReferenceRows("折旧对应科目", accounts);
            AddReferenceRows("使用部门", departments);
            AddReferenceRows("供应商", vendors);
            reference.SetColumnWidth(0, 16 * 256);
            reference.SetColumnWidth(1, 16 * 256);
            reference.SetColumnWidth(2, 28 * 256);

            using var stream = new MemoryStream();
            workbook.Write(stream, leaveOpen: false);
            return stream.ToArray();
        }

        private static ICellStyle BuildHeaderStyle(IWorkbook workbook, bool required)
        {
            var style = workbook.CreateCellStyle();
            var font = workbook.CreateFont();
            font.IsBold = true;
            if (required)
            {
                font.Color = IndexedColors.Red.Index;
                style.FillForegroundColor = IndexedColors.LightYellow.Index;
                style.FillPattern = FillPattern.SolidForeground;
            }

            style.SetFont(font);
            return style;
        }

        private static string ColumnLetter(int index)
        {
            var s = string.Empty;
            for (var i = index; i >= 0; i = i / 26 - 1)
            {
                s = (char)('A' + i % 26) + s;
            }

            return s;
        }

        /// <summary>导出当前草稿卡片（或指定批次）为 .xlsx，列与导入模板一致，可改完原样回导。</summary>
        public async Task<byte[]> ExportOpeningCardsAsync(
            Guid accountSetId, Guid? batchId, CancellationToken ct = default)
        {
            FaOpeningBatch? batch;
            if (batchId.HasValue)
            {
                batch = await _store.FindAsync<FaOpeningBatch>(accountSetId, batchId.Value, ct)
                        ?? throw new FaV2Exception("期初批次不存在。", "ASSET_OPENING_NOT_FOUND", 404);
            }
            else
            {
                batch = await _store.Query<FaOpeningBatch>().AsNoTracking()
                    .Where(b => b.AccountSetId == accountSetId && b.State == FaOpeningBatchState.Draft)
                    .OrderByDescending(b => b.BatchNo).FirstOrDefaultAsync(ct);
            }

            var cards = batch is null ? [] : await LoadDraftCardsAsync(accountSetId, batch.Id, ct);
            var departments = await _store.Query<AssistItem>().AsNoTracking()
                .Where(i => i.AccountSetId == accountSetId && i.Type == AssistType.Department)
                .ToDictionaryAsync(i => i.Id, i => i.Name, ct);
            var vendorIds = cards.Select(c => c.VendorAssistItemId).OfType<Guid>().Distinct().ToList();
            var vendors = vendorIds.Count == 0
                ? new Dictionary<Guid, string>()
                : await _store.Query<AssistItem>().AsNoTracking()
                    .Where(i => i.AccountSetId == accountSetId && vendorIds.Contains(i.Id))
                    .ToDictionaryAsync(i => i.Id, i => i.Name, ct);
            var categoryIds = cards.Select(c => c.CategoryId).Distinct().ToList();
            var debitIds = cards
                .SelectMany(c => new[] { c.DebitAccountId }
                    .Concat((c.Allocations ?? []).Select(a => (Guid?)a.DebitAccountId)))
                .Where(id => id.HasValue).Select(id => id!.Value).Distinct().ToList();
            var categories = await _store.Query<FixedAssetCategory>().AsNoTracking()
                .Where(c => c.AccountSetId == accountSetId && categoryIds.Contains(c.Id))
                .Select(c => new ImportTarget(c.Id, c.Code, c.Name, null)).ToListAsync(ct);
            var accounts = await _store.Query<Account>().AsNoTracking()
                .Where(a => a.AccountSetId == accountSetId && debitIds.Contains(a.Id))
                .Select(a => new ImportTarget(a.Id, a.Code, a.Name, null)).ToListAsync(ct);
            var categoryById = categories.ToDictionary(c => c.Id);
            var accountById = accounts.ToDictionary(a => a.Id);

            var mainRows = cards.Select(card =>
            {
                categoryById.TryGetValue(card.CategoryId, out var cat);
                var hasAllocations = card.Allocations is { Count: > 0 };
                var debit = !hasAllocations && card.DebitAccountId is { } did
                    ? accountById.GetValueOrDefault(did)
                    : null;
                return new Dictionary<string, object?>
                {
                    ["资产编号"] = card.Code,
                    ["资产名称"] = card.Name,
                    ["类别编码"] = cat?.Code ?? card.CategoryId.ToString(),
                    ["开始使用日期"] = card.StartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    ["原值"] = card.OriginValue,
                    ["期初累计折旧"] = card.Accumulated,
                    ["减值准备"] = card.Impairment,
                    ["当年已提"] = card.YtdCharge,
                    ["预计总月数"] = card.TotalMonths,
                    ["预计总工作量"] = card.TotalQty,
                    ["已用工作量"] = card.UsedQty,
                    ["净残值率(%)"] = card.ResidualRate,
                    ["已提月数"] = card.UsedMonths,
                    ["折旧方法"] = card.Method,
                    // 有分摊方案时借方科目以分摊行为准，主表留空避免两处口径冲突。
                    ["折旧对应科目编码"] = hasAllocations ? string.Empty : debit?.Code ?? card.DebitAccountId?.ToString() ?? string.Empty,
                    ["使用部门"] = card.DeptId.HasValue ? departments.GetValueOrDefault(card.DeptId.Value) : null,
                    ["使用部门ID"] = card.DeptId?.ToString() ?? string.Empty,
                    ["项目ID"] = card.ProjectId?.ToString() ?? string.Empty,
                    ["存放地点"] = card.Location ?? string.Empty,
                    ["责任人"] = card.Manager ?? string.Empty,
                    ["使用人"] = card.Occupant ?? string.Empty,
                    ["规格型号"] = card.Model ?? string.Empty,
                    ["增加方式"] = AcquisitionMethodText(card.AcquisitionMethod),
                    ["供应商"] = card.VendorAssistItemId.HasValue ? vendors.GetValueOrDefault(card.VendorAssistItemId.Value) : null,
                    ["供应商ID"] = card.VendorAssistItemId?.ToString() ?? string.Empty,
                    ["备注"] = card.Remark ?? string.Empty,
                };
            }).ToList();

            var allocationRows = cards
                .SelectMany(card => (card.Allocations ?? []).Select((a, i) => new Dictionary<string, object?>
                {
                    ["资产编号"] = card.Code,
                    ["行号"] = i + 1,
                    ["折旧对应科目编码"] = accountById.TryGetValue(a.DebitAccountId, out var acc)
                        ? acc.Code
                        : a.DebitAccountId.ToString(),
                    ["比例(%)"] = a.Percent,
                    ["部门ID"] = a.DeptId?.ToString() ?? string.Empty,
                    ["项目ID"] = a.ProjectId?.ToString() ?? string.Empty,
                }))
                .ToList();

            return BuildOpeningWorkbook(OpeningImportHeaders, mainRows, allocationRows);
        }

        /// <summary>解析上传的 .xlsx 期初卡片文件并走同一套导入预检（不落库）。</summary>
        public async Task<FaV2ImportPreviewDto> ImportFilePreviewAsync(
            Guid accountSetId, Stream stream, Guid? batchId, long? expectedRevision, int startPeriod, CancellationToken ct = default)
        {
            var invalid = new List<FaV2ImportRowResultDto>();
            var rows = await ParseOpeningWorkbookAsync(accountSetId, stream, invalid, ct);
            var preview = await ImportPreviewAsync(accountSetId,
                new FaV2ImportPreviewRequest(batchId, expectedRevision, startPeriod, rows), ct);
            return preview with
            {
                Rows = preview.Rows.Concat(invalid).OrderBy(r => r.Row).ToList(),
                Errors = preview.Errors.Concat(invalid.SelectMany(r => r.Errors)).ToList(),
            };
        }

        private static byte[] BuildOpeningWorkbook(
            string[] headers,
            List<Dictionary<string, object?>> rows,
            List<Dictionary<string, object?>> allocationRows)
        {
            if (rows.Count == 0)
            {
                rows.Add(headers.ToDictionary(h => h, _ => (object?)null));
            }

            if (allocationRows.Count == 0)
            {
                allocationRows.Add(AllocationImportHeaders.ToDictionary(h => h, _ => (object?)null));
            }

            using var stream = new MemoryStream();
            MiniExcel.SaveAs(stream, new Dictionary<string, object>
            {
                [OpeningSheetName] = rows,
                [AllocationSheetName] = allocationRows,
            }, excelType: ExcelType.XLSX);
            return stream.ToArray();
        }

        private async Task<List<FaV2OpeningCardInput>> ParseOpeningWorkbookAsync(
            Guid accountSetId, Stream stream, List<FaV2ImportRowResultDto> invalid, CancellationToken ct)
        {
            var categories = await _store.Query<FixedAssetCategory>().AsNoTracking()
                .Where(c => c.AccountSetId == accountSetId)
                .Select(c => new ImportTarget(c.Id, c.Code, c.Name, null)).ToListAsync(ct);
            var chart = await _store.Query<Account>().AsNoTracking()
                .Where(a => a.AccountSetId == accountSetId)
                .Select(a => new { a.Id, a.ParentId, a.Code, a.Name, a.IsLeaf, a.IsEnabled })
                .ToDictionaryAsync(a => a.Id, ct);
            var accounts = new List<ImportTarget>();
            foreach (var leaf in chart.Values.Where(a => a.IsLeaf && a.IsEnabled))
            {
                var path = leaf.Name;
                var parent = leaf.ParentId;
                var seen = new HashSet<Guid>();
                while (parent is Guid id && seen.Add(id) && chart.TryGetValue(id, out var node))
                {
                    path = node.Name + "/" + path;
                    parent = node.ParentId;
                }
                accounts.Add(new(leaf.Id, leaf.Code, leaf.Name, path));
            }
            var departments = await _store.Query<AssistItem>().AsNoTracking()
                .Where(i => i.AccountSetId == accountSetId && i.Type == AssistType.Department && i.IsEnabled)
                .Select(i => new ImportTarget(i.Id, i.Code, i.Name, null)).ToListAsync(ct);
            var vendors = await _store.Query<AssistItem>().AsNoTracking()
                .Where(i => i.AccountSetId == accountSetId && i.Type == AssistType.Vendor && i.IsEnabled)
                .Select(i => new ImportTarget(i.Id, i.Code, i.Name, null)).ToListAsync(ct);

            var sheetNames = ReadSheetNames(stream);
            var mainSheet = sheetNames.FirstOrDefault(n => n.Contains(OpeningSheetName, StringComparison.Ordinal))
                            ?? sheetNames.FirstOrDefault();
            if (mainSheet is null)
            {
                throw new FaV2Exception("文件没有可读取的工作表，请下载导入模板后填写。", "ASSET_OPENING_FILE_INVALID");
            }

            var mainRows = ReadSheetRows(stream, mainSheet);
            if (mainRows.Count == 0)
            {
                return [];
            }

            if (!mainRows[0].ContainsKey("资产编号") && !mainRows[0].ContainsKey("资产名称"))
            {
                throw new FaV2Exception($"「{mainSheet}」工作表缺少「资产编号」等必需表头，请使用最新导入模板。",
                    "ASSET_OPENING_HEADER_INVALID");
            }

            var allocationSheet = sheetNames.FirstOrDefault(n => n.Contains("分摊", StringComparison.Ordinal));
            var allocationRows = allocationSheet is null ? [] : ReadSheetRows(stream, allocationSheet);
            if (allocationRows.Count > 0
                && !allocationRows[0].ContainsKey("资产编号"))
            {
                throw new FaV2Exception($"「{allocationSheet}」工作表缺少「资产编号」等必需表头，请使用最新导入模板。",
                    "ASSET_OPENING_HEADER_INVALID");
            }

            // 分摊行先按资产编号归集，主表解析完再回填，保证同一份文件的编号口径一致。
            var pendingAllocations = new Dictionary<string, List<(int RowNo, string AccountText, string LineText, string PercentText, string DeptText, string ProjectText)>>(
                StringComparer.OrdinalIgnoreCase);
            var pendingRow = 1;
            foreach (var row in allocationRows)
            {
                pendingRow++;
                var code = Text(row, "资产编号", "资产编码");
                var percentText = Text(row, "比例(%)", "比例", "分摊比例(%)", "分摊比例");
                var accountText = Text(row, "折旧对应科目编码", "折旧对应科目", "借方对应科目", "折旧（摊销）对应科目全称", "折旧（摊销）对应科目名", "折旧对应科目全称", "折旧对应科目名");
                if (code.Length == 0 && percentText.Length == 0 && accountText.Length == 0)
                {
                    continue;
                }

                if (code.Length == 0)
                {
                    throw RowError(pendingRow, "资产编号", "分摊行缺少资产编号，无法与主表对应。", null);
                }

                if (!pendingAllocations.TryGetValue(code, out var list))
                {
                    list = [];
                    pendingAllocations[code] = list;
                }

                list.Add((pendingRow, accountText, Text(row, "行号"), percentText,
                    Text(row, "部门ID", "使用部门ID"), Text(row, "项目ID")));
            }

            var result = new List<FaV2OpeningCardInput>();
            var rowNo = 1;
            foreach (var row in mainRows)
            {
                rowNo++;
                var code = Text(row, "资产编号", "资产编码");
                var name = Text(row, "资产名称");
                var categoryText = Text(row, "类别编码", "资产类别编码", "资产类别");
                var accountText = Text(row, "折旧对应科目编码", "折旧对应科目", "折旧（摊销）对应科目编码", "借方对应科目", "折旧（摊销）对应科目全称", "折旧（摊销）对应科目名", "折旧对应科目全称", "折旧对应科目名");
                var hasAny = code.Length > 0 || name.Length > 0 || Text(row, "原值").Length > 0;
                if (!hasAny)
                {
                    continue;
                }

                try
                {
                    var debitAccountId = accountText.Length == 0
                        ? (Guid?)null
                        : ResolveAccount(accountText, accounts, rowNo).Id;

                    result.Add(new FaV2OpeningCardInput(
                        code,
                        name,
                        ResolveCategory(categoryText, categories, rowNo).Id,
                        ParseDate(row, rowNo),
                        ParseDecimalRequired(row, rowNo, "原值") ?? 0m,
                        ParseDecimalRequired(row, rowNo, "期初累计折旧", "累计折旧") ?? 0m,
                        ParseDecimalRequired(row, rowNo, "减值准备") ?? 0m,
                        // 当年已提留空表示缺失（区别于 0），由预检标待补、核对时要求补填。
                        ParseDecimalRequired(row, rowNo, "当年已提"),
                        ParseInt(row, rowNo, "已提月数", "已计提月数") ?? 0,
                        ParseDecimalRequired(row, rowNo, "已用工作量") ?? 0m,
                        ParseInt(row, rowNo, "预计总月数", "总月数"),
                        ParseDecimalRequired(row, rowNo, "净残值率(%)", "净残值率"),
                        ParseMethod(row, rowNo),
                        debitAccountId,
                        ParseGuid(row, rowNo, "使用部门ID", "部门ID")
                            ?? (Text(row, "使用部门") is { Length: > 0 } dept
                                ? SingleMatch(departments, dept, rowNo, "使用部门", "部门").Id : null),
                        ParseGuid(row, rowNo, "项目ID"),
                        Nullify(Text(row, "存放地点")),
                        Nullify(Text(row, "责任人")),
                        Nullify(Text(row, "使用人")),
                        null,
                        ExcelRow: rowNo,
                        TotalQty: ParseDecimalRequired(row, rowNo, "预计总工作量", "总工作量"),
                        Allocations: null,
                        Model: Nullify(Text(row, "规格型号", "型号")),
                        AcquisitionMethod: ParseAcquisitionMethod(row, rowNo),
                        VendorAssistItemId: ParseGuid(row, rowNo, "供应商ID")
                            ?? (Text(row, "供应商") is { Length: > 0 } vendor
                                ? SingleMatch(vendors, vendor, rowNo, "供应商", "供应商").Id : null),
                        Remark: Nullify(Text(row, "备注"))));
                }
                catch (FaV2Exception ex) when (ex.RowErrors.Count > 0)
                {
                    invalid.Add(new(rowNo, code, "异常", ex.Message, ex.RowErrors));
                }
            }

            var indexByCode = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < result.Count; i++)
            {
                indexByCode[result[i].Code] = i;
            }

            foreach (var (code, pending) in pendingAllocations)
            {
                if (!indexByCode.TryGetValue(code, out var cardIndex))
                {
                    throw RowError(pending[0].RowNo, "资产编号",
                        $"分摊行的资产编号「{code}」在主表中不存在。", code);
                }

                var card = result[cardIndex];
                var cardRow = card.ExcelRow;
                if (card.DebitAccountId is not null)
                {
                    throw RowError(cardRow, "折旧对应科目编码",
                        "该资产已填写折旧分摊表，主表折旧对应科目须留空。", null);
                }

                var lines = new List<FaV2OpeningAllocationInput>();
                var seenLineNos = new HashSet<int>();
                var total = 0m;
                foreach (var (allocRow, accountText, lineText, percentText, deptText, projectText) in pending)
                {
                    if (accountText.Length == 0)
                    {
                        throw RowError(allocRow, "折旧对应科目编码", "分摊行必须指定折旧对应科目。", null);
                    }

                    var pct = ParseDecimalText(percentText, allocRow, "比例(%)")
                              ?? throw RowError(allocRow, "比例(%)", "分摊比例不能为空。", percentText);
                    if (pct <= 0m || pct > 100m)
                    {
                        throw RowError(allocRow, "比例(%)", "分摊比例须为 0–100 之间的数字。", percentText);
                    }

                    var lineNo = ParseIntText(lineText, allocRow, "行号");
                    if (lineNo is { } no && !seenLineNos.Add(no))
                    {
                        throw RowError(allocRow, "行号", $"同一资产的分摊行号重复：{no}。", lineText);
                    }

                    total += pct;
                    lines.Add(new FaV2OpeningAllocationInput(ResolveAccount(accountText, accounts, allocRow).Id, pct,
                        ParseGuidText(deptText, allocRow, "部门ID"),
                        ParseGuidText(projectText, allocRow, "项目ID")));
                }

                if (total != 100m)
                {
                    throw RowError(cardRow, "比例(%)",
                        $"资产「{code}」的分摊比例合计为 {total.ToString("0.####", CultureInfo.InvariantCulture)}%，须等于 100%。", null);
                }

                result[cardIndex] = card with { DebitAccountId = null, Allocations = lines };
            }

            return result;
        }

        private sealed record ImportTarget(Guid Id, string Code, string Name, string? Path);

        private static FaV2Exception RowError(int rowNo, string column, string message, string? raw)
            => new($"第 {rowNo} 行（{column}）：{message}", "ASSET_OPENING_IMPORT_INVALID", 400,
                rowErrors: [new FaV2RowError(rowNo, column, message, raw)]);

        private static string? Nullify(string text) => text.Length == 0 ? null : text;

        private static IEnumerable<string> ReadSheetNames(Stream stream)
        {
            Rewind(stream);
            try
            {
                return MiniExcel.GetSheetNames(stream);
            }
            catch (Exception ex) when (ex is not FaV2Exception)
            {
                throw new FaV2Exception("上传文件不是有效的 .xlsx 资产期初模板，请重新导出或下载模板后填写。",
                    "ASSET_OPENING_FILE_INVALID");
            }
        }

        private static List<Dictionary<string, object?>> ReadSheetRows(Stream stream, string sheetName)
        {
            Rewind(stream);
            var rows = new List<Dictionary<string, object?>>();
            try
            {
                foreach (var item in MiniExcel.Query(stream, useHeaderRow: true, sheetName: sheetName,
                             excelType: ExcelType.XLSX))
                {
                    if (item is not IDictionary<string, object?> row)
                    {
                        continue;
                    }

                    var normalized = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                    foreach (var kv in row)
                    {
                        // 模板表头用末尾 * 标必填，读取时去掉 * 再按列名匹配，导出/回导两种表头都能识别。
                        normalized[kv.Key?.Trim().TrimEnd('*').Trim() ?? string.Empty] = kv.Value;
                    }

                    rows.Add(normalized);
                }
            }
            catch (Exception ex) when (ex is not FaV2Exception)
            {
                throw new FaV2Exception($"读取工作表「{sheetName}」失败，请使用最新 .xlsx 导入模板。",
                    "ASSET_OPENING_FILE_INVALID");
            }

            return rows;
        }

        private static void Rewind(Stream stream)
        {
            if (!stream.CanSeek)
            {
                throw new FaV2Exception("上传的文件流不支持定位，请重新上传 .xlsx 文件。", "ASSET_OPENING_FILE_INVALID");
            }

            stream.Position = 0;
        }

        private static string Text(IReadOnlyDictionary<string, object?> row, params string[] names)
        {
            foreach (var name in names)
            {
                if (!row.TryGetValue(name, out var value) || value is null)
                {
                    continue;
                }

                var text = value is DateTime dt
                    ? dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                    : Convert.ToString(value, CultureInfo.InvariantCulture)?.Trim();
                if (!string.IsNullOrEmpty(text))
                {
                    return text;
                }
            }

            return string.Empty;
        }

        private static decimal? ParseDecimalText(string text, int rowNo, string column)
        {
            var trimmed = text.Replace(",", string.Empty).Replace("%", string.Empty).Trim();
            if (trimmed.Length == 0)
            {
                return null;
            }

            return decimal.TryParse(trimmed, NumberStyles.Any, CultureInfo.InvariantCulture, out var value)
                ? value
                : throw RowError(rowNo, column, "必须是数字。", text);
        }

        private static decimal? ParseDecimalRequired(
            IReadOnlyDictionary<string, object?> row, int rowNo, params string[] names)
            => ParseDecimalText(Text(row, names), rowNo, names[0]);

        private static int? ParseIntText(string text, int rowNo, string column)
        {
            var trimmed = text.Replace(",", string.Empty).Trim();
            if (trimmed.Length == 0)
            {
                return null;
            }

            if (decimal.TryParse(trimmed, NumberStyles.Any, CultureInfo.InvariantCulture, out var value)
                && value == Math.Truncate(value))
            {
                return (int)value;
            }

            throw RowError(rowNo, column, "必须是整数。", text);
        }

        private static int? ParseInt(IReadOnlyDictionary<string, object?> row, int rowNo, params string[] names)
            => ParseIntText(Text(row, names), rowNo, names[0]);

        private static Guid? ParseGuidText(string text, int rowNo, string column)
        {
            var trimmed = text.Trim();
            if (trimmed.Length == 0)
            {
                return null;
            }

            return Guid.TryParse(trimmed, out var id)
                ? id
                : throw RowError(rowNo, column, "必须是有效的标识符（GUID）。", text);
        }

        private static Guid? ParseGuid(IReadOnlyDictionary<string, object?> row, int rowNo, params string[] names)
            => ParseGuidText(Text(row, names), rowNo, names[0]);

        private static DateOnly ParseDate(IReadOnlyDictionary<string, object?> row, int rowNo)
        {
            if (row.TryGetValue("开始使用日期", out var value) || row.TryGetValue("达到预定可使用日期", out value))
            {
                switch (value)
                {
                    case DateTime dt:
                        return DateOnly.FromDateTime(dt);
                    case double oa:
                        return DateOnly.FromDateTime(DateTime.FromOADate(oa));
                }

                var text = Convert.ToString(value, CultureInfo.InvariantCulture)?.Trim() ?? string.Empty;
                if (text.Length > 0)
                {
                    return DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
                        ? DateOnly.FromDateTime(parsed)
                        : throw RowError(rowNo, "开始使用日期", "日期无效，请使用 yyyy-MM-dd。", text);
                }
            }

            return default;
        }

        /// <summary>增加方式导出文本（与卡片录入下拉一致）；空值导出为空串。</summary>
        private static string AcquisitionMethodText(int? method) => method switch
        {
            1 => "购入",
            2 => "自行建造",
            3 => "投资者投入",
            4 => "接受捐赠",
            5 => "其他",
            _ => string.Empty,
        };

        private static int? ParseAcquisitionMethod(IReadOnlyDictionary<string, object?> row, int rowNo)
        {
            var text = Text(row, "增加方式", "取得方式");
            if (text.Length == 0)
            {
                return null;
            }

            if (int.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed))
            {
                return parsed is >= 1 and <= 5
                    ? parsed
                    : throw RowError(rowNo, "增加方式", "增加方式代码仅支持 1–5。", text);
            }

            if (text.Contains("购入", StringComparison.Ordinal) || text.Contains("外购", StringComparison.Ordinal)) return 1;
            if (text.Contains("建造", StringComparison.Ordinal)) return 2;
            if (text.Contains("投入", StringComparison.Ordinal)) return 3;
            if (text.Contains("捐赠", StringComparison.Ordinal)) return 4;
            if (text.Contains("其他", StringComparison.Ordinal) || text.Contains("其它", StringComparison.Ordinal)) return 5;
            throw RowError(rowNo, "增加方式", "无法识别增加方式，请填 1–5 或「购入/自行建造/投资者投入/接受捐赠/其他」。", text);
        }

        private static int ParseMethod(IReadOnlyDictionary<string, object?> row, int rowNo)
        {
            var text = Text(row, "折旧方法");
            if (text.Length == 0)
            {
                return 1;
            }

            if (int.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed))
            {
                return parsed is >= 1 and <= 4
                    ? parsed
                    : throw RowError(rowNo, "折旧方法", "折旧方法代码仅支持 1–4。", text);
            }

            if (text.Contains("工作量", StringComparison.Ordinal)) return 2;
            if (text.Contains("双倍", StringComparison.Ordinal)) return 3;
            if (text.Contains("年数总和", StringComparison.Ordinal)) return 4;
            if (text.Contains("平均", StringComparison.Ordinal) || text.Contains("直线", StringComparison.Ordinal)) return 1;
            throw RowError(rowNo, "折旧方法", "无法识别折旧方法，请填 1–4 或「年限平均/工作量/双倍余额递减/年数总和」。", text);
        }

        private static ImportTarget ResolveCategory(string text, IReadOnlyList<ImportTarget> items, int rowNo)
        {
            if (text.Length == 0)
            {
                throw RowError(rowNo, "类别编码", "资产类别编码或名称不能为空。", text);
            }

            if (Guid.TryParse(text, out var id))
            {
                return items.FirstOrDefault(c => c.Id == id)
                       ?? throw RowError(rowNo, "类别编码", "资产类别不属于当前账套。", text);
            }

            return SingleMatch(items, text, rowNo, "类别编码", "资产类别");
        }

        private static ImportTarget ResolveAccount(string text, IReadOnlyList<ImportTarget> items, int rowNo)
        {
            if (Guid.TryParse(text, out var id))
            {
                return items.FirstOrDefault(a => a.Id == id)
                       ?? throw RowError(rowNo, "折旧对应科目编码", "科目不属于当前账套或不是末级科目。", text);
            }

            return SingleMatch(items, text, rowNo, "折旧对应科目编码", "科目");
        }

        private static ImportTarget SingleMatch(
            IReadOnlyList<ImportTarget> items, string text, int rowNo, string column, string label)
        {
            var byCode = items.Where(i => string.Equals(i.Code, text, StringComparison.OrdinalIgnoreCase)).ToList();
            var path = text.Replace("／", "/").Replace(" > ", "/").Replace("—", "/");
            var paths = items.Where(i => string.Equals(i.Path, path, StringComparison.OrdinalIgnoreCase)).ToList();
            var hits = byCode.Count > 0
                ? byCode
                : paths.Count > 0 ? paths : items.Where(i => string.Equals(i.Name, text, StringComparison.OrdinalIgnoreCase)).ToList();
            if (hits.Count == 1)
            {
                return hits[0];
            }

            if (hits.Count == 0)
            {
                throw RowError(rowNo, column, $"{label}「{text}」在本账套不存在，请按编码或名称唯一匹配。", text);
            }

            throw RowError(rowNo, column, $"{label}「{text}」在本账套匹配到 {hits.Count} 条，请改用科目/类别编码。", text);
        }
    }
}
