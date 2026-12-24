using System.Globalization;
using YunCai.Modules.AccountSets.Api;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Invoices.Application;
using YunCai.Modules.Invoices.Domain;
using YunCai.Modules.Invoices.Infrastructure;
using YunCai.SharedKernel.Infrastructure.Pdf;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NPOI.SS.UserModel;
using YunCai.Shared.Infrastructure.Excel;

namespace YunCai.Modules.Invoices.Api
{
    /// <summary>
    /// 发票接口：进销项发票池（列表 / 新建 / 修改 / 删除 / 认证 / 状态流转），
    /// 附列表合计与「发票资金一览表」。
    /// </summary>
    [ApiController]
    [Route("accountsets/{accountSetId:guid}/invoices")]
    [Authorize]
    public class InvoicesController : ControllerBase
    {
        private readonly InvoiceService _invoiceService;
        private readonly InvoiceAttachmentService _attachmentService;
        private readonly RecognitionService _recognitionService;
        private readonly IAccountSetRepository _accountSetRepository;

        public InvoicesController(
            InvoiceService invoiceService,
            InvoiceAttachmentService attachmentService,
            RecognitionService recognitionService,
            IAccountSetRepository accountSetRepository)
        {
            _invoiceService = invoiceService;
            _attachmentService = attachmentService;
            _recognitionService = recognitionService;
            _accountSetRepository = accountSetRepository;
        }

        /// <summary>按方向查询发票列表（含明细行；1 销项 / 2 进项）。</summary>
        [HttpGet]
        public async Task<ActionResult<IReadOnlyList<InvoiceDto>>> GetRange(
            Guid accountSetId,
            [FromQuery] int direction,
            [FromQuery] DateOnly? startDate,
            [FromQuery] DateOnly? endDate,
            [FromQuery] int? status,
            CancellationToken cancellationToken)
        {
            try
            {
                return Ok(await _invoiceService.GetRangeAsync(
                    accountSetId,
                    (InvoiceDirection)direction,
                    startDate,
                    endDate,
                    status is { } s ? (InvoiceStatus)s : null,
                    cancellationToken));
            }
            catch (InvoiceException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>列表合计（金额 / 税额 / 价税合计）。</summary>
        [HttpGet("summary")]
        public async Task<ActionResult<InvoiceSummaryDto>> GetSummary(
            Guid accountSetId,
            [FromQuery] int direction,
            [FromQuery] DateOnly? startDate,
            [FromQuery] DateOnly? endDate,
            [FromQuery] int? status,
            CancellationToken cancellationToken)
        {
            return Ok(await _invoiceService.GetSummaryAsync(
                accountSetId,
                (InvoiceDirection)direction,
                startDate,
                endDate,
                status is { } s ? (InvoiceStatus)s : null,
                cancellationToken));
        }

        /// <summary>发票资金一览表（销项开票 vs 资金收款，按往来单位核对）。</summary>
        [HttpGet("fund-overview")]
        public async Task<ActionResult<IReadOnlyList<InvoiceFundOverviewRowDto>>> GetFundOverview(
            Guid accountSetId,
            [FromQuery] DateOnly? startDate,
            [FromQuery] DateOnly? endDate,
            CancellationToken cancellationToken)
        {
            try
            {
                return Ok(await _invoiceService.GetFundOverviewAsync(accountSetId, startDate, endDate, cancellationToken));
            }
            catch (InvoiceException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>导出发票（.xlsx，按商品明细行展开）。</summary>
        [HttpGet("export")]
        public async Task<IActionResult> Export(
            Guid accountSetId,
            [FromQuery] int direction,
            [FromQuery] DateOnly? startDate,
            [FromQuery] DateOnly? endDate,
            [FromQuery] int? status,
            [FromQuery] string? period,
            CancellationToken cancellationToken)
        {
            try
            {
                var bytes = await _invoiceService.ExportAsync(
                    accountSetId,
                    (InvoiceDirection)direction,
                    startDate,
                    endDate,
                    status is { } s ? (InvoiceStatus)s : null,
                    cancellationToken);
                var fileName = InvoiceExportBuilder.BuildFileName((InvoiceDirection)direction, period);
                return File(bytes, InvoiceExportBuilder.ContentType, fileName);
            }
            catch (InvoiceException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>导出「发票资金一览表」（.xlsx）。</summary>
        [HttpGet("fund-overview/export")]
        public async Task<IActionResult> ExportFundOverview(
            Guid accountSetId,
            [FromQuery] DateOnly? startDate,
            [FromQuery] DateOnly? endDate,
            [FromQuery] string? period,
            CancellationToken cancellationToken)
        {
            try
            {
                var bytes = await _invoiceService.ExportFundOverviewAsync(accountSetId, startDate, endDate, cancellationToken);
                var fileName = string.IsNullOrWhiteSpace(period)
                    ? "发票资金一览表.xlsx"
                    : $"发票资金一览表_{period}.xlsx";
                return File(bytes, InvoiceExportBuilder.ContentType, fileName);
            }
            catch (InvoiceException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>
        /// 打印发票清单为 PDF：列与合计均按销项 / 进项列表页的表格 1:1 复刻，
        /// 参数与 <see cref="Export"/> 同名同口径（<c>period</c> 只用于文件名后缀，形如 2026-10）。
        /// </summary>
        [HttpGet("pdf")]
        public async Task<IActionResult> Pdf(
            Guid accountSetId,
            [FromQuery] int direction,
            [FromQuery] DateOnly? startDate,
            [FromQuery] DateOnly? endDate,
            [FromQuery] int? status,
            [FromQuery] string? period,
            CancellationToken cancellationToken)
        {
            if (!TryDirection(direction, out var dir))
            {
                return BadRequest(new { message = "发票方向只能是 1（销项）或 2（进项）。" });
            }

            var statusFilter = status is { } raw ? (InvoiceStatus?)raw : null;
            try
            {
                var accountSet = await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken)
                                 ?? throw new InvoiceException("指定的账套不存在。");
                var context = new InvoicePdfProjector.PrintContext(accountSet.Name, accountSet.CompanyName);
                var invoices = await _invoiceService.GetRangeAsync(accountSetId, dir, startDate, endDate, statusFilter, cancellationToken);
                var summary = await _invoiceService.GetSummaryAsync(accountSetId, dir, startDate, endDate, statusFilter, cancellationToken);
                var sheet = InvoicePdfProjector.List(invoices, summary, dir, context, startDate, endDate);
                return File(
                    PrintSheetPdfBuilder.Build(sheet),
                    PrintSheetPdfBuilder.ContentType,
                    PrintSheetPdfBuilder.BuildFileName(sheet.Title, accountSet.Name, period));
            }
            catch (InvoiceException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>新建发票（1 销项 / 2 进项，发票号同方向唯一）。</summary>
        [HttpPost]
        public async Task<ActionResult<InvoiceDto>> Create(Guid accountSetId, [FromQuery] int direction, [FromBody] SaveInvoiceRequest request, CancellationToken cancellationToken)
        {
            if (!TryDirection(direction, out var dir))
            {
                return BadRequest(new { message = "发票方向只能是 1（销项）或 2（进项）。" });
            }

            try
            {
                return Ok(await _invoiceService.CreateAsync(accountSetId, dir, request, cancellationToken));
            }
            catch (InvoiceException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>修改发票。</summary>
        [HttpPut("{id:guid}")]
        public async Task<ActionResult<InvoiceDto>> Update(Guid accountSetId, Guid id, [FromBody] SaveInvoiceRequest request, CancellationToken cancellationToken)
        {
            try
            {
                var invoice = await _invoiceService.UpdateAsync(accountSetId, id, request, cancellationToken);
                return invoice is null ? NotFound() : Ok(invoice);
            }
            catch (InvoiceException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>补票冲销建议：真实发票与未开票收入按同客户 + 同属期 + 同金额配对，供前端提示确认。</summary>
        [HttpGet("offset-suggestions")]
        public async Task<ActionResult<IReadOnlyList<InvoiceOffsetSuggestionDto>>> OffsetSuggestions(
            Guid accountSetId,
            [FromQuery] DateOnly? startDate,
            [FromQuery] DateOnly? endDate,
            CancellationToken cancellationToken)
        {
            try
            {
                return Ok(await _invoiceService.GetOffsetSuggestionsAsync(accountSetId, startDate, endDate, cancellationToken));
            }
            catch (InvoiceException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>执行补票冲销：把选中的未开票收入标记为已被某张真实发票承接，不再单独出凭证。</summary>
        [HttpPost("offset")]
        public async Task<ActionResult<BulkInvoiceResultDto>> Offset(Guid accountSetId, [FromBody] OffsetInvoiceRequest request, CancellationToken cancellationToken)
        {
            try
            {
                return Ok(await _invoiceService.OffsetAsync(accountSetId, request, cancellationToken));
            }
            catch (InvoiceException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>删除发票。</summary>
        [HttpDelete("{id:guid}")]
        public async Task<IActionResult> Delete(Guid accountSetId, Guid id, CancellationToken cancellationToken)
        {
            var deleted = await _invoiceService.DeleteAsync(accountSetId, id, cancellationToken);
            return deleted ? NoContent() : NotFound();
        }

        /// <summary>列出某张发票的附件。</summary>
        [HttpGet("{id:guid}/attachments")]
        public async Task<ActionResult<IReadOnlyList<InvoiceAttachmentDto>>> ListAttachments(
            Guid accountSetId, Guid id, CancellationToken cancellationToken)
        {
            try
            {
                return Ok(await _attachmentService.ListAsync(accountSetId, id, cancellationToken));
            }
            catch (InvoiceException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>上传发票附件（发票留存单据影像），单文件上限 20 MB。</summary>
        [HttpPost("{id:guid}/attachments")]
        [RequestSizeLimit(InvoiceAttachmentService.MaxAttachmentBytes + 64 * 1024)]
        public async Task<ActionResult<InvoiceAttachmentDto>> UploadAttachment(
            Guid accountSetId, Guid id, IFormFile? file, CancellationToken cancellationToken)
        {
            if (file is null || file.Length == 0)
            {
                return BadRequest(new { message = "请选择要上传的附件。" });
            }

            if (file.Length > InvoiceAttachmentService.MaxAttachmentBytes)
            {
                return BadRequest(new { message = "附件过大，请上传不超过 20MB 的文件。" });
            }

            try
            {
                // 直接按声明长度分配单块缓冲读满，避免 MemoryStream 增长 + ToArray 的二次拷贝（峰值从数倍文件大小降到一份）。
                var content = new byte[file.Length];
                await using (var stream = file.OpenReadStream())
                {
                    await stream.ReadExactlyAsync(content, cancellationToken);
                }

                var dto = await _attachmentService.UploadAsync(
                    accountSetId, id, file.FileName, file.ContentType, content, cancellationToken);
                return Ok(dto);
            }
            catch (InvoiceException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>下载（预览）某个发票附件。</summary>
        [HttpGet("{id:guid}/attachments/{attachmentId:guid}/file")]
        public async Task<IActionResult> DownloadAttachment(
            Guid accountSetId, Guid id, Guid attachmentId, [FromQuery] bool download = false, CancellationToken cancellationToken = default)
        {
            try
            {
                var found = await _attachmentService.DownloadAsync(accountSetId, id, attachmentId, cancellationToken);
                if (found is null)
                {
                    return NotFound();
                }

                var (attachment, content) = found.Value;
                // 预览时不加 attachment 头，避免浏览器直接下载；?download=true 时强制下载。
                // 以流式响应写出（enableRangeProcessing 支持图片/PDF 分段预览）；流由 FileResult 负责释放。
                if (download)
                {
                    return File(content, attachment.ContentType, attachment.FileName);
                }

                Response.Headers.ContentDisposition = $"inline; filename*=UTF-8''{Uri.EscapeDataString(attachment.FileName)}";
                return File(content, attachment.ContentType, enableRangeProcessing: true);
            }
            catch (InvoiceException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>删除某个发票附件。</summary>
        [HttpDelete("{id:guid}/attachments/{attachmentId:guid}")]
        public async Task<IActionResult> DeleteAttachment(Guid accountSetId, Guid id, Guid attachmentId, CancellationToken cancellationToken)
        {
            try
            {
                return await _attachmentService.DeleteAsync(accountSetId, id, attachmentId, cancellationToken)
                    ? NoContent()
                    : NotFound();
            }
            catch (InvoiceException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>导入发票（支持 .xlsx 与税局导出的 .xls，按发票号码聚合明细行）。</summary>
        [HttpPost("import")]
        [RequestSizeLimit(20 * 1024 * 1024)]
        public async Task<ActionResult<InvoiceImportResult>> Import(
            Guid accountSetId,
            [FromQuery] int direction,
            IFormFile? file,
            CancellationToken cancellationToken)
        {
            if (file is null || file.Length == 0)
            {
                return BadRequest(new { message = "请选择要导入的文件。" });
            }

            if (!TryDirection(direction, out var dir))
            {
                return BadRequest(new { message = "发票方向只能是 1（销项）或 2（进项）。" });
            }

            try
            {
                await using var stream = file.OpenReadStream();
                var rows = ReadImportRows(stream);
                return Ok(await _invoiceService.ImportAsync(
                    accountSetId,
                    dir,
                    rows,
                    cancellationToken));
            }
            catch (InvoiceException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (Exception ex) when (ex is IOException
                                          or NPOI.OpenXml4Net.Exceptions.InvalidFormatException
                                          or ICSharpCode.SharpZipLib.Zip.ZipException)
            {
                return BadRequest(new { message = "文件读取失败，请确认是 .xlsx 格式的导入模板。" });
            }
        }

        /// <summary>下载发票导入模板（仅含表头，列与导出一致）。</summary>
        [HttpGet("import-template")]
        public async Task<IActionResult> DownloadImportTemplate(
            Guid accountSetId,
            [FromQuery] int direction,
            CancellationToken cancellationToken)
        {
            var bytes = await _invoiceService.ExportAsync(
                accountSetId,
                (InvoiceDirection)direction,
                DateOnly.MaxValue,
                DateOnly.MaxValue,
                null,
                cancellationToken);
            var fileName = (InvoiceDirection)direction == InvoiceDirection.Sales
                ? "销项发票导入模板.xlsx"
                : "进项发票导入模板.xlsx";
            return File(bytes, InvoiceExportBuilder.ContentType, fileName);
        }

        // ─── 文件识别导入 ─────────────────────────────────────────────────

        /// <summary>批量票号查重：返回当前账套该方向下已存在的发票号码。</summary>
        [HttpPost("recognition/check")]
        [RequirePermission("invoices.import")]
        public async Task<ActionResult<RecognitionCheckResponse>> RecognitionCheck(
            Guid accountSetId,
            [FromBody] RecognitionCheckRequest request,
            CancellationToken cancellationToken)
        {
            try
            {
                return Ok(await _recognitionService.CheckAsync(accountSetId, request, cancellationToken));
            }
            catch (InvoiceException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>识别确认导入：逐票校验、防重并创建发票，不触发认证 / 抵扣 / 生成凭证。</summary>
        [HttpPost("recognition/confirm")]
        [RequirePermission("invoices.import")]
        [RequestSizeLimit(2 * 1024 * 1024)]
        public async Task<ActionResult<RecognitionConfirmResponse>> RecognitionConfirm(
            Guid accountSetId,
            [FromBody] RecognitionConfirmRequest request,
            CancellationToken cancellationToken)
        {
            try
            {
                return Ok(await _recognitionService.ConfirmAsync(accountSetId, request, cancellationToken));
            }
            catch (InvoiceException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>批量删除发票；不存在的计入跳过。</summary>
        [HttpPost("bulk-delete")]
        public async Task<ActionResult<BulkInvoiceResultDto>> BulkDelete(
            Guid accountSetId,
            [FromBody] BulkInvoiceIdsRequest request,
            CancellationToken cancellationToken)
        {
            return Ok(await _invoiceService.DeleteManyAsync(accountSetId, request.Ids ?? [], cancellationToken));
        }

        /// <summary>批量变更入账状态（仅进项：1 正常入账 ↔ 3 暂不入账；非法目标整批拒绝，销项/已制证计入跳过）。</summary>
        [HttpPost("bulk-status")]
        public async Task<ActionResult<BulkInvoiceResultDto>> BulkChangeStatus(
            Guid accountSetId,
            [FromBody] BulkInvoiceStatusRequest request,
            CancellationToken cancellationToken)
        {
            try
            {
                return Ok(await _invoiceService.ChangeStatusManyAsync(
                    accountSetId,
                    request.Ids ?? [],
                    (InvoiceStatus)request.Status,
                    cancellationToken));
            }
            catch (InvoiceException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>批量认证进项发票；销项发票与不存在的计入跳过。</summary>
        [HttpPost("bulk-authenticate")]
        public async Task<ActionResult<BulkInvoiceResultDto>> BulkAuthenticate(
            Guid accountSetId,
            [FromBody] BulkAuthenticateRequest request,
            CancellationToken cancellationToken)
        {
            return Ok(await _invoiceService.AuthenticateManyAsync(
                accountSetId,
                request.Ids ?? [],
                request.AuthDate,
                request.TaxPeriod,
                cancellationToken));
        }

        /// <summary>进项发票认证（登记认证日期与税款所属期）。</summary>
        [HttpPost("{id:guid}/authenticate")]
        public async Task<ActionResult<InvoiceDto>> Authenticate(Guid accountSetId, Guid id, [FromBody] AuthenticateInvoiceRequest request, CancellationToken cancellationToken)
        {
            try
            {
                var invoice = await _invoiceService.AuthenticateAsync(accountSetId, id, request, cancellationToken);
                return invoice is null ? NotFound() : Ok(invoice);
            }
            catch (InvoiceException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>
        /// 由发票生成凭证：销项 借 对方科目 价税合计 / 贷 收入科目 金额、贷 销项税额科目 税额；
        /// 进项 借 商品科目 金额、借 进项税额科目 税额 / 贷 对方科目 价税合计。
        /// 三个科目均可省略，省略时按方向取默认科目（销项 1122/5001/222100105，进项 2202/1405/222100101）。
        /// 生成后发票转为「已入账」并回填关联凭证。
        /// </summary>
        [HttpPost("{id:guid}/voucher")]
        public async Task<ActionResult<InvoiceVoucherResultDto>> GenerateVoucher(
            Guid accountSetId,
            Guid id,
            [FromBody] GenerateInvoiceVoucherRequest request,
            CancellationToken cancellationToken)
        {
            // 制单人取自当前登录用户的显示名（JWT 的 displayName 声明）。
            var preparer = User.FindFirst("displayName")?.Value
                           ?? User.FindFirst("unique_name")?.Value
                           ?? "未知";
            try
            {
                return Ok(await _invoiceService.GenerateVoucherAsync(accountSetId, id, preparer, request, cancellationToken));
            }
            catch (InvoiceException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>
        /// 生成凭证前的智能试算（只读）：逐张发票返回可出票性、命中的模板与解析后的真实三档科目，
        /// 并返回科目下拉与预览标识（提交批量生成时校验建议未过期）。
        /// </summary>
        [HttpPost("voucher-preview")]
        public async Task<ActionResult<InvoiceVoucherPreviewResultDto>> PreviewVouchers(
            Guid accountSetId,
            [FromBody] GenerateInvoiceVouchersRequest request,
            CancellationToken cancellationToken)
        {
            try
            {
                return Ok(await _invoiceService.PreviewVouchersAsync(
                    accountSetId, request.Ids ?? [], cancellationToken));
            }
            catch (InvoiceException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>
        /// 删除发票关联的凭证：凭证反过账后移入回收站，发票恢复为「未入账」，可重新生成凭证。
        /// 凭证所属期间已结账时拒绝。
        /// </summary>
        [HttpDelete("{id:guid}/voucher")]
        public async Task<ActionResult<InvoiceDto>> DeleteVoucher(Guid accountSetId, Guid id, CancellationToken cancellationToken)
        {
            try
            {
                var invoice = await _invoiceService.DetachVoucherAsync(accountSetId, id, cancellationToken);
                return invoice is null ? NotFound() : Ok(invoice);
            }
            catch (InvoiceException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>
        /// 批量生成发票凭证：带预览标识时按智能预览逐张科目出票，否则按统一科目 / 模板 / 默认科目逐张出票。
        /// 已入账 / 暂不入账的计入跳过，单条失败不影响其余，返回成功张数、失败明细与生成的凭证字号。
        /// </summary>
        [HttpPost("vouchers")]
        public async Task<ActionResult<InvoiceVoucherBatchResultDto>> GenerateVouchers(
            Guid accountSetId,
            [FromBody] GenerateInvoiceVouchersRequest request,
            CancellationToken cancellationToken)
        {
            var preparer = User.FindFirst("displayName")?.Value
                           ?? User.FindFirst("unique_name")?.Value
                           ?? "未知";
            try
            {
                return Ok(await _invoiceService.GenerateVouchersAsync(
                    accountSetId,
                    request.Ids ?? [],
                    preparer,
                    request,
                    cancellationToken));
            }
            catch (InvoiceException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>变更入账状态（仅进项：1 正常入账 ↔ 3 暂不入账；已生成凭证、销项与非法目标拒绝）。</summary>
        [HttpPost("{id:guid}/status")]
        public async Task<ActionResult<InvoiceDto>> ChangeStatus(Guid accountSetId, Guid id, [FromBody] ChangeInvoiceStatusRequest request, CancellationToken cancellationToken)
        {
            try
            {
                var invoice = await _invoiceService.ChangeStatusAsync(accountSetId, id, request, cancellationToken);
                return invoice is null ? NotFound() : Ok(invoice);
            }
            catch (InvoiceException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>
        /// 按表头定位各列后逐行读取。表头顺序不限，列名兼容本系统模板与税局/开票软件导出的两种写法
        /// （如「不含税金额」与「金额/合计金额」、「税率(%)」与带「%」的文本「税率」）。
        /// 多行商品共用同一发票号码时，由服务层按号码聚合为一张发票。
        /// </summary>
        private static List<InvoiceImportRow> ReadImportRows(Stream stream)
        {
            // WorkbookFactory 依文件头自动识别旧版 .xls（BIFF，税局导出常见）与新版 .xlsx（OOXML）。
            IWorkbook workbook;
            try
            {
                workbook = WorkbookFactory.Create(stream);
            }
            catch (Exception ex)
            {
                throw new InvoiceException($"无法识别的表格文件，请上传由平台或税局导出的 .xls/.xlsx 发票文件。（{ex.Message}）");
            }

            using (workbook)
            {
                // 税局导出的第一个工作表即「发票明细」，含票头 + 商品明细两类列。
                var sheet = workbook.NumberOfSheets > 0 ? workbook.GetSheetAt(0) : null;
                if (sheet is null)
                {
                    throw new InvoiceException("文件中没有工作表。");
                }

                // 表头锚点：含「发票号码」，并至少含开票日期 / 往来单位名称之一，避免把标题行当表头。
                var headerRowIndex = XlsImportHeaderLocator.FindRow(sheet,
                [
                    ["发票号码"],
                    ["开票日期", "录入日期", "供应商名称", "客户名称"],
                ]);
                if (headerRowIndex is null)
                {
                    throw new InvoiceException("模板不正确：未找到含「发票号码」的表头行，请确认使用平台或税局导出的发票格式。");
                }

                // 表头文本 → 该名称出现的所有列索引（同名多列时按候选优先级择一取值，兼容票头/明细重复列）。
                var index = new Dictionary<string, List<int>>(StringComparer.Ordinal);
                var headerRow = sheet.GetRow(headerRowIndex.Value)!;
                for (var i = headerRow.FirstCellNum; i < headerRow.LastCellNum; i++)
                {
                    var text = CellText(headerRow.GetCell(i));
                    if (string.IsNullOrEmpty(text))
                    {
                        continue;
                    }

                    if (!index.TryGetValue(text, out var list))
                    {
                        list = [];
                        index[text] = list;
                    }

                    list.Add(i);
                }

                // 「合并表头」模板中「税率」出现两次（票头级 + 行级），优先取「商品名称」之后的列（行级）。
                if (index.TryGetValue("商品名称", out var goodsPositions) && goodsPositions.Count > 0
                    && index.TryGetValue("税率", out var ratePositions) && ratePositions.Count > 1)
                {
                    var goodsCol = goodsPositions[0];
                    ratePositions.Sort((a, b) => (a > goodsCol ? 0 : 1).CompareTo(b > goodsCol ? 0 : 1));
                }

                var rows = new List<InvoiceImportRow>();
                for (var r = headerRowIndex.Value + 1; r <= sheet.LastRowNum; r++)
                {
                    var row = sheet.GetRow(r);
                    if (row is null)
                    {
                        continue;
                    }

                    var invoiceNo = Text(row, "发票号码");
                    var goodsName = Text(row, "商品名称");

                    // 整行为空、或列表尾部的「合计/小计」汇总行，都不是可导入的明细数据。
                    if ((invoiceNo is null && goodsName is null) || IsSummaryRow(goodsName))
                    {
                        continue;
                    }

                    rows.Add(new InvoiceImportRow
                    {
                        InvoiceType = Text(row, "发票种类"),
                        InputDate = ReadDate(row, "录入日期"),
                        IssueDate = ReadDate(row, "开票日期"),
                        InvoiceCode = Text(row, "发票代码"),
                        InvoiceNo = invoiceNo,
                        PartnerName = Text(row, "客户名称", "供应商名称"),
                        PartnerTaxNo = Text(row, "纳税人识别号", "统一社会信用代码"),
                        BizType = Text(row, "业务类型"),
                        Remark = Text(row, "备注"),
                        GoodsName = goodsName,
                        Amount = ReadDecimal(row, "不含税金额", "金额", "合计金额") ?? 0m,
                        TaxRate = ReadTaxRate(row, "税率(%)", "税率") ?? 0m,
                        TaxAmount = ReadDecimal(row, "税额", "合计税额"),
                        TaxItem = Text(row, "征税项目", "进项类型"),
                        TaxMethodText = Text(row, "计税方法"),
                        StampTaxItem = Text(row, "印花税税目"),
                        StampTaxSubitem = Text(row, "印花税子目"),
                        Spec = Text(row, "规格型号"),
                        Unit = Text(row, "单位"),
                        Quantity = ReadDecimal(row, "数量"),
                        AuthDate = ReadDate(row, "认证日期"),
                        TaxPeriod = (int?)ReadDecimal(row, "税款所属期"),
                    });
                }

                if (rows.Count == 0)
                {
                    throw new InvoiceException("文件中没有可导入的数据行。");
                }

                // 按候选列名优先级取值：先命中的非空单元格即返回（一列多名取第一个非空）。
                string? Text(IRow row, params string[] columns)
            {
                foreach (var column in columns)
                {
                    if (!index.TryGetValue(column, out var positions))
                    {
                        continue;
                    }

                    foreach (var position in positions)
                    {
                        var value = CellText(row.GetCell(position));
                        if (!string.IsNullOrEmpty(value))
                        {
                            return value;
                        }
                    }
                }

                return null;
            }

            // 读日期列：既兼容文本日期，也兼容 Excel 日期型单元格的序列值。
            DateOnly? ReadDate(IRow row, params string[] columns)
            {
                foreach (var position in Positions(columns))
                {
                    var cell = row.GetCell(position);
                    if (cell is null)
                    {
                        continue;
                    }

                    if ((cell.CellType == CellType.Numeric
                         || (cell.CellType == CellType.Formula && cell.CachedFormulaResultType == CellType.Numeric))
                        && DateUtil.IsCellDateFormatted(cell)
                        && cell.DateCellValue is { } dt)
                    {
                        return DateOnly.FromDateTime(dt);
                    }

                    if (ParseDate(CellText(cell)) is { } parsed)
                    {
                        return parsed;
                    }
                }

                return null;
            }

            // 读数值列（去千分位），解析失败返回 null。
            decimal? ReadDecimal(IRow row, params string[] columns)
                => decimal.TryParse(FirstText(row, columns), NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : null;

            // 读税率列：容错去掉「%」后缀（税局导出常把税率写成 9%），得到百分数数值。
            decimal? ReadTaxRate(IRow row, params string[] columns)
                => decimal.TryParse(FirstText(row, columns)?.TrimEnd('%', '％'), NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : null;

            string? FirstText(IRow row, string[] columns)
            {
                foreach (var position in Positions(columns))
                {
                    var value = CellText(row.GetCell(position));
                    if (!string.IsNullOrEmpty(value))
                    {
                        return value;
                    }
                }

                return null;
            }

            // 候选列名对应的所有物理列，按候选优先级展开。
            IEnumerable<int> Positions(string[] columns)
            {
                foreach (var column in columns)
                {
                    if (index.TryGetValue(column, out var positions))
                    {
                        foreach (var position in positions)
                        {
                            yield return position;
                        }
                    }
                }
            }

                return rows;
            }
        }

        /// <summary>列表尾部的汇总行（合计/小计/总计），不是明细数据。</summary>
        private static bool IsSummaryRow(string? goodsName)
            => goodsName is "合计" or "小计" or "总计" or "本页合计" or "本日合计";

        /// <summary>
        /// 统一读取单元格文本：日期型格式化为 yyyy-MM-dd，数值型去尾零，其余去空白。
        /// 兼顾公式缓存值，避免把日期序列号（如 42274）当成数字文本。
        /// </summary>
        private static string? CellText(ICell? cell)
        {
            if (cell is null)
            {
                return null;
            }

            var type = cell.CellType == CellType.Formula ? cell.CachedFormulaResultType : cell.CellType;
            return type switch
            {
                CellType.String => cell.StringCellValue?.Trim(),
                CellType.Boolean => cell.BooleanCellValue ? "true" : "false",
                CellType.Numeric => DateUtil.IsCellDateFormatted(cell)
                    ? cell.DateCellValue?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                    : cell.NumericCellValue.ToString("0.##", CultureInfo.InvariantCulture),
                _ => null,
            };
        }

        private static DateOnly? ParseDate(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            // 兼容 yyyy-MM-dd 与 Excel 序列化后的 yyyy/M/d。
            var normalized = text.Replace("/", "-");
            return DateOnly.TryParseExact(normalized, "yyyy-M-d", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                   || DateOnly.TryParse(normalized, CultureInfo.InvariantCulture, out d)
                ? d
                : null;
        }

        /// <summary>
        /// ?direction= 缺失或写错时裸转枚举会得到 0，落库后既不是销项也不是进项，
        /// 列表按方向查询永远看不到它，生成凭证还会静默按进项模板走（借贷方向相反）。
        /// </summary>
        private static bool TryDirection(int raw, out InvoiceDirection direction)
        {
            direction = (InvoiceDirection)raw;
            return direction is InvoiceDirection.Sales or InvoiceDirection.Purchase;
        }
    }
}
