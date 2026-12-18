using System.Globalization;
using YunCai.Modules.Invoices.Application;
using YunCai.Modules.Invoices.Domain;
using NPOI.SS.UserModel;
using NPOI.XSSF.UserModel;

namespace YunCai.Modules.Invoices.Infrastructure
{
    /// <summary>
    /// 发票导出生成器：按「合并表头」模板格式输出 .xlsx（与税局/代账系统导出一致）。
    /// 每张发票按商品明细行展开（同发票号重复票头字段），保证税率/金额信息无损。
    /// 使用 NPOI 以兼容「税率」重复列名（票头级 + 行级各一列）。
    /// </summary>
    public static class InvoiceExportBuilder
    {
        /// <summary>.xlsx 对应的 MIME 类型。</summary>
        public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

        // 导出列 = (表头名, 取值委托)；委托入参 (发票, 明细行)，返回 decimal 写数值格、其余写文本格。
        // 表头字段对同一发票的每条明细行重复；明细行字段逐行取值。
        // 销项 / 进项差异：① 往来单位「客户名称 / 供应商名称」② 进项在「发票状态」后插「认证日期 / 税款所属期」
        // ③ 行级销项「征税项目」/ 进项「进项类型」（均取 TaxItem 值）。
        private static (string Header, Func<InvoiceDto, InvoiceLineDto, object?> Get)[] BuildColumns(bool isSales)
        {
            var cols = new List<(string, Func<InvoiceDto, InvoiceLineDto, object?>)>
            {
                ("发票种类", (i, _) => i.InvoiceType),
                ("录入日期", (i, _) => i.InputDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                ("开票日期", (i, _) => i.IssueDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                ("发票代码", (i, _) => i.InvoiceCode ?? string.Empty),
                ("发票号码", (i, _) => i.InvoiceNo),
                ("发票状态", (_, _) => "正常"),
            };

            if (!isSales)
            {
                cols.Add(("认证日期", (i, _) => i.AuthDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty));
                cols.Add(("税款所属期", (i, _) => i.TaxPeriod?.ToString(CultureInfo.InvariantCulture) ?? string.Empty));
            }

            cols.AddRange([
                (isSales ? "客户名称" : "供应商名称", (i, _) => i.PartnerName),
                ("项目", (_, _) => string.Empty),
                ("部门", (_, _) => string.Empty),
                ("职员", (_, _) => string.Empty),
                ("纳税人识别号", (i, _) => i.PartnerTaxNo ?? string.Empty),
                ("地址及电话", (_, _) => string.Empty),
                ("开户行及账号", (_, _) => string.Empty),
                ("业务类型", (i, _) => i.BizType ?? string.Empty),
                ("合计金额", (i, _) => i.TotalAmount),
                ("税率", (i, l) => FormatRate(i.Lines is { Count: > 0 } ? i.Lines[0].TaxRate : l.TaxRate)), // 票头级税率取首行
                ("合计税额", (i, _) => i.TotalTax),
                ("价税合计", (i, _) => i.TotalWithTax),
                ("记账期间", (i, _) => i.IssueDate.ToString("yyyyMM", CultureInfo.InvariantCulture)),
                ("关联凭证", (i, _) => i.VoucherText ?? string.Empty),
                ("备注", (i, _) => i.Remark ?? string.Empty),
                ("商品名称", (_, l) => l.GoodsName),
                ("规格型号", (_, l) => l.Spec ?? string.Empty),
                ("单位", (_, l) => l.Unit ?? string.Empty),
                ("数量", (_, l) => l.Quantity?.ToString("0.########", CultureInfo.InvariantCulture) ?? string.Empty),
                ("金额", (_, l) => l.Amount),
                ("税率", (_, l) => FormatRate(l.TaxRate)), // 行级税率
                ("税额", (_, l) => l.TaxAmount),
                (isSales ? "征税项目" : "进项类型", (_, l) => l.TaxItem ?? string.Empty),
                ("计税方法", (_, l) => l.TaxMethod is { } m ? (m == 1 ? "简易计税方法-简易" : "一般计税方法-一般") : string.Empty),
                ("印花税税目", (_, l) => l.StampTaxItem ?? string.Empty),
                ("印花税子目", (_, l) => l.StampTaxSubitem ?? string.Empty),
            ]);

            return cols.ToArray();
        }

        /// <summary>
        /// 生成发票导出文件，按税局「发票明细（合并表头）」模板格式（销项 / 进项分别对齐各自模板列序）。
        /// </summary>
        public static byte[] Build(IReadOnlyList<InvoiceDto> invoices, InvoiceDirection direction)
        {
            var isSales = direction == InvoiceDirection.Sales;
            var columns = BuildColumns(isSales);

            var workbook = new XSSFWorkbook();
            var sheet = workbook.CreateSheet("发票明细（合并表头）");
            var headerRow = sheet.CreateRow(0);
            for (var c = 0; c < columns.Length; c++)
            {
                headerRow.CreateCell(c).SetCellValue(columns[c].Header);
            }

            var rowIdx = 1;
            foreach (var invoice in invoices)
            {
                // 无明细行的发票（老数据）也须导出：用表头占位保证不丢发票。
                var lines = invoice.Lines is { Count: > 0 } lines2
                    ? lines2
                    : [new InvoiceLineDto { GoodsName = string.Empty, Amount = invoice.TotalAmount, TaxRate = 0m, TaxAmount = invoice.TotalTax }];

                foreach (var line in lines)
                {
                    var row = sheet.CreateRow(rowIdx++);
                    for (var c = 0; c < columns.Length; c++)
                    {
                        WriteCell(row, c, columns[c].Get(invoice, line));
                    }
                }
            }

            // 无数据时保留空行。
            if (rowIdx == 1)
            {
                sheet.CreateRow(rowIdx);
            }

            using var stream = new MemoryStream();
            workbook.Write(stream, true);
            return stream.ToArray();
        }

        /// <summary>生成「发票资金一览表」导出（按往来单位的票款对账）。</summary>
        public static byte[] BuildFundOverview(IReadOnlyList<InvoiceFundOverviewRowDto> rows)
        {
            var workbook = new XSSFWorkbook();
            var sheet = workbook.CreateSheet("发票资金一览表");
            var headers = new[] { "往来单位", "销项发票金额（含税）", "收款金额", "未开票金额（含税）", "未收款金额" };
            var headerRow = sheet.CreateRow(0);
            for (var c = 0; c < headers.Length; c++)
            {
                headerRow.CreateCell(c).SetCellValue(headers[c]);
            }

            var rowIdx = 1;
            foreach (var r in rows)
            {
                var row = sheet.CreateRow(rowIdx++);
                row.CreateCell(0).SetCellValue(r.PartnerName);
                row.CreateCell(1).SetCellValue((double)r.SalesWithTax);
                row.CreateCell(2).SetCellValue((double)r.Received);
                row.CreateCell(3).SetCellValue((double)r.NotInvoiced);
                row.CreateCell(4).SetCellValue((double)r.NotReceived);
            }

            if (rowIdx == 1)
            {
                sheet.CreateRow(rowIdx);
            }

            using var stream = new MemoryStream();
            workbook.Write(stream, true);
            return stream.ToArray();
        }

        /// <summary>生成导出文件名，形如「销项发票_20261201-20261231.xlsx」。</summary>
        public static string BuildFileName(InvoiceDirection direction, string periodLabel)
        {
            var name = direction == InvoiceDirection.Sales ? "销项发票" : "进项发票";
            return string.IsNullOrWhiteSpace(periodLabel) ? $"{name}.xlsx" : $"{name}_{periodLabel}.xlsx";
        }

        private static string FormatRate(decimal rate)
            => rate == 0m ? "0%" : $"{rate.ToString("0.##", CultureInfo.InvariantCulture)}%";

        // 数值 → 数值格；其余（含 null）→ 文本格。
        private static void WriteCell(IRow row, int col, object? value)
        {
            var cell = row.CreateCell(col);
            switch (value)
            {
                case decimal d:
                    cell.SetCellValue((double)d);
                    break;
                case null:
                    cell.SetCellValue(string.Empty);
                    break;
                default:
                    cell.SetCellValue(value.ToString());
                    break;
            }
        }
    }
}
