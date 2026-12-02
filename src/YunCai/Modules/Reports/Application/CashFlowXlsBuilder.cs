using NPOI.HSSF.UserModel;
using NPOI.SS.UserModel;
using NPOI.SS.Util;

namespace YunCai.Modules.Reports.Application
{
    /// <summary>
    /// 现金流量表 .xls 导出（版式对齐主流代账软件导出文件）：
    /// 标题行合并居中（16pt）、表格编号行全宽右对齐（10pt）、编制单位/期间/单位抬头（10pt），
    /// 表头 13pt 细边框居中，表体 9pt 细边框；行次格式 <c>0;-0;</c>、金额格式 <c>#,##0.00;[Red]-#,##0.00;</c>——
    /// 零值显示空白、负数自动红字；段标题行行次与金额留白。列宽 12000/2000/6000/6000。
    /// </summary>
    public static class CashFlowXlsBuilder
    {
        public const string ContentType = "application/vnd.ms-excel";

        private const int ColumnCount = 4;
        private const int HeaderRowIndex = 3;
        private const int FirstBodyRowIndex = 4;

        public static byte[] Build(CashFlowXlsModel model)
        {
            var workbook = new HSSFWorkbook();
            var sheet = workbook.CreateSheet("标准现金流量表");
            var styles = new Styles(workbook);

            sheet.SetColumnWidth(0, 12000);
            sheet.SetColumnWidth(1, 2000);
            sheet.SetColumnWidth(2, 6000);
            sheet.SetColumnWidth(3, 6000);

            WriteTitle(sheet, styles, model);
            WriteHeader(sheet, styles, model);
            var rowIndex = WriteBody(sheet, styles, FirstBodyRowIndex, model.MainRows);
            if (model.SupplementRows.Count > 0)
            {
                WriteBody(sheet, styles, rowIndex + 1, model.SupplementRows);
            }

            sheet.PrintSetup.Landscape = false;
            sheet.FitToPage = true;
            sheet.PrintSetup.FitWidth = 1;
            sheet.PrintSetup.FitHeight = 0;

            using var stream = new MemoryStream();
            workbook.Write(stream, true);
            return stream.ToArray();
        }

        private static void WriteTitle(ISheet sheet, Styles styles, CashFlowXlsModel model)
        {
            var titleRow = sheet.CreateRow(0);
            titleRow.HeightInPoints = 26;
            var title = titleRow.CreateCell(0);
            title.SetCellValue("现金流量表");
            title.CellStyle = styles.Title;
            sheet.AddMergedRegion(new CellRangeAddress(0, 0, 0, ColumnCount - 1));

            var templateRow = sheet.CreateRow(1);
            templateRow.HeightInPoints = 16;
            var template = templateRow.CreateCell(0);
            template.SetCellValue(model.TemplateTitle);
            template.CellStyle = styles.Template;
            sheet.AddMergedRegion(new CellRangeAddress(1, 1, 0, ColumnCount - 1));

            var metaRow = sheet.CreateRow(2);
            metaRow.HeightInPoints = 16;
            var company = metaRow.CreateCell(0);
            company.SetCellValue($"编制单位：{model.CompanyName}");
            company.CellStyle = styles.MetaLeft;

            var period = metaRow.CreateCell(1);
            period.SetCellValue(model.PeriodText);
            period.CellStyle = styles.MetaLeft;
            sheet.AddMergedRegion(new CellRangeAddress(2, 2, 1, 2));

            var unit = metaRow.CreateCell(3);
            unit.SetCellValue("单位：元");
            unit.CellStyle = styles.MetaRight;
        }

        private static void WriteHeader(ISheet sheet, Styles styles, CashFlowXlsModel model)
        {
            var row = sheet.CreateRow(HeaderRowIndex);
            row.HeightInPoints = 20;
            string[] headers = ["项目", "行次", "本年累计金额", model.CurrentColumnTitle];
            for (var column = 0; column < ColumnCount; column++)
            {
                var cell = row.CreateCell(column);
                cell.SetCellValue(headers[column]);
                cell.CellStyle = styles.Header;
            }
        }

        private static int WriteBody(ISheet sheet, Styles styles, int startRowIndex, IReadOnlyList<CashFlowXlsRow> rows)
        {
            for (var index = 0; index < rows.Count; index++)
            {
                var rowIndex = startRowIndex + index;
                var row = sheet.CreateRow(rowIndex);
                row.HeightInPoints = 15;
                var source = rows[index];

                var label = row.CreateCell(0);
                // 主流代账软件口径：段内明细行项目文字带 4 空格缩进；「四、净增加额」「加：期初」「五、期末」等收尾行与段标题顶格。
                var indent = !source.IsSection
                             && !source.Label.StartsWith("加：", StringComparison.Ordinal)
                             && !IsNumberedClosingRow(source.Label);
                label.SetCellValue(indent ? "    " + source.Label : source.Label);
                label.CellStyle = source.Strong ? styles.LabelStrong : styles.Label;

                var line = row.CreateCell(1);
                if (source.Line is { } number)
                {
                    line.SetCellValue(number);
                }

                line.CellStyle = styles.Line;

                WriteAmount(row.CreateCell(2), source.YearToDate, styles);
                WriteAmount(row.CreateCell(3), source.Current, styles);
            }

            return startRowIndex + rows.Count - 1;
        }

        private static void WriteAmount(ICell cell, decimal? value, Styles styles)
        {
            if (value is { } amount)
            {
                cell.SetCellValue((double)amount);
            }

            cell.CellStyle = styles.Amount;
        }

        /// <summary>「四、现金净增加额」这类带序号的收尾行不缩进（段标题由 IsSection 排除）。</summary>
        private static bool IsNumberedClosingRow(string label)
        {
            var dash = label.IndexOf('、');
            return dash is > 0 and <= 2
                   && dash <= label.Length
                   && label[..dash] is "一" or "二" or "三" or "四" or "五" or "六";
        }

        private sealed class Styles
        {
            public Styles(IWorkbook workbook)
            {
                Title = CreateBase(workbook, 16, bold: false);
                Template = CreateBase(workbook, 10, bold: false);
                Template.Alignment = HorizontalAlignment.Right;

                MetaLeft = CreateBase(workbook, 10, bold: false);
                MetaLeft.Alignment = HorizontalAlignment.Left;

                var metaRight = CreateBase(workbook, 10, bold: false);
                metaRight.Alignment = HorizontalAlignment.Right;
                MetaRight = metaRight;

                Header = CreateBordered(workbook, 13, bold: false, HorizontalAlignment.Center);

                Label = CreateBordered(workbook, 9, bold: false, HorizontalAlignment.Left);
                LabelStrong = CreateBordered(workbook, 9, bold: true, HorizontalAlignment.Left);

                Line = CreateBordered(workbook, 9, bold: false, HorizontalAlignment.Center);
                Line.DataFormat = workbook.CreateDataFormat().GetFormat("0;-0;");

                var amount = CreateBordered(workbook, 9, bold: false, HorizontalAlignment.Right);
                amount.DataFormat = workbook.CreateDataFormat().GetFormat("#,##0.00;[Red]-#,##0.00;");
                Amount = amount;
            }

            public ICellStyle Title { get; }
            public ICellStyle Template { get; }
            public ICellStyle MetaLeft { get; }
            public ICellStyle MetaRight { get; }
            public ICellStyle Header { get; }
            public ICellStyle Label { get; }
            public ICellStyle LabelStrong { get; }
            public ICellStyle Line { get; }
            public ICellStyle Amount { get; }

            private static ICellStyle CreateBase(IWorkbook workbook, short fontSize, bool bold)
            {
                var style = workbook.CreateCellStyle();
                var font = workbook.CreateFont();
                font.FontHeightInPoints = fontSize;
                font.IsBold = bold;
                style.SetFont(font);
                style.Alignment = HorizontalAlignment.Center;
                style.VerticalAlignment = VerticalAlignment.Center;
                return style;
            }

            private static ICellStyle CreateBordered(
                IWorkbook workbook, short fontSize, bool bold, HorizontalAlignment alignment)
            {
                var style = CreateBase(workbook, fontSize, bold);
                style.Alignment = alignment;
                style.BorderTop = BorderStyle.Thin;
                style.BorderBottom = BorderStyle.Thin;
                style.BorderLeft = BorderStyle.Thin;
                style.BorderRight = BorderStyle.Thin;
                return style;
            }
        }
    }
}
