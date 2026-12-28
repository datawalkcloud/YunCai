using YunCai.Modules.Auditing.Application;
using YunCai.Modules.Vouchers.Application;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Vouchers.Infrastructure;
using YunCai.SharedKernel.Infrastructure.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace YunCai.Modules.Vouchers.Api
{
    [ApiController]
    [Route("accountsets/{accountSetId:guid}/[controller]")]
    [Authorize]
    public class VouchersController : ControllerBase
    {
        // 上传文件大小上限：10 MB，足以覆盖常见的凭证导出量。
        private const long MaxUploadBytes = 10 * 1024 * 1024;

        private readonly VoucherImportService _importService;
        private readonly VoucherService _voucherService;
        private readonly VoucherAttachmentService _attachmentService;
        private readonly IAccountSetRepository _accountSetRepository;
        private readonly ILogger<VouchersController> _logger;
        private readonly OperationLogService _operationLogService;

        public VouchersController(
            VoucherImportService importService,
            VoucherService voucherService,
            VoucherAttachmentService attachmentService,
            IAccountSetRepository accountSetRepository,
            ILogger<VouchersController> logger,
            OperationLogService operationLogService)
        {
            _importService = importService;
            _voucherService = voucherService;
            _attachmentService = attachmentService;
            _accountSetRepository = accountSetRepository;
            _logger = logger;
            _operationLogService = operationLogService;
        }

        /// <summary>
        /// 获取指定账套的凭证列表。支持期间、凭证字、制单人、辅助核算、摘要、备注、
        /// 科目（含下级）、借贷方向、金额区间、凭证号区间等筛选，以及按凭证号/日期升降序排序。
        /// deleted=true 时返回回收站中的凭证。
        /// </summary>
        [HttpGet]
        public async Task<ActionResult<IReadOnlyList<VoucherListItemDto>>> GetAll(
            Guid accountSetId,
            [FromQuery] DateOnly? startDate,
            [FromQuery] DateOnly? endDate,
            [FromQuery] string? word,
            [FromQuery] string? preparer,
            [FromQuery] bool? hasAssists,
            [FromQuery] string? summary,
            [FromQuery] string? remark,
            [FromQuery] Guid? accountId,
            [FromQuery] bool? direction,
            [FromQuery] decimal? amountFrom,
            [FromQuery] decimal? amountTo,
            [FromQuery] int? numberFrom,
            [FromQuery] int? numberTo,
            [FromQuery] string? sortBy,
            [FromQuery] bool sortDesc = false,
            [FromQuery] bool deleted = false,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var query = new VoucherQuery
                {
                    StartDate = startDate,
                    EndDate = endDate,
                    Word = word,
                    Preparer = preparer,
                    HasAssists = hasAssists,
                    SummaryContains = summary,
                    RemarkContains = remark,
                    AccountId = accountId,
                    Direction = direction,
                    AmountFrom = amountFrom,
                    AmountTo = amountTo,
                    NumberFrom = numberFrom,
                    NumberTo = numberTo,
                    SortBy = sortBy,
                    SortDesc = sortDesc,
                    Deleted = deleted,
                };
                return Ok(await _voucherService.ListAsync(accountSetId, query, cancellationToken));
            }
            catch (VoucherException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>按标识获取单张凭证详情（含分录及科目编码/名称）。</summary>
        [HttpGet("{id:guid}")]
        public async Task<ActionResult<VoucherDetailDto>> GetById(Guid accountSetId, Guid id, CancellationToken cancellationToken)
        {
            var voucher = await _voucherService.GetAsync(accountSetId, id, cancellationToken);
            return voucher is null ? NotFound() : Ok(voucher);
        }

        /// <summary>写一条凭证模块的操作日志（审计失败不影响主流程）。</summary>
        private Task LogAsync(Guid accountSetId, string type, string log, CancellationToken cancellationToken)
        {
            var userId = User.FindFirst("sub")?.Value ?? User.FindFirst("nameid")?.Value ?? string.Empty;
            var userName = User.FindFirst("displayName")?.Value ?? User.FindFirst("unique_name")?.Value ?? "未知";
            return _operationLogService.RecordAsync(accountSetId, userId, userName, type, "凭证", log, cancellationToken);
        }

        /// <summary>制单：新建一张凭证并直接过账入账。凭证号省略（为 0）时按凭证字自动续号。</summary>
        [HttpPost]
        public async Task<ActionResult<VoucherDetailDto>> Create(Guid accountSetId, [FromBody] CreateVoucherRequest request, CancellationToken cancellationToken)
        {
            // 制单人取自当前登录用户的显示名（JWT 的 displayName 声明）。
            var preparer = User.FindFirst("displayName")?.Value
                           ?? User.FindFirst("unique_name")?.Value
                           ?? "未知";
            try
            {
                var voucher = await _voucherService.CreateAsync(accountSetId, preparer, request, cancellationToken);
                await LogAsync(accountSetId, "新增", $"新增凭证 {voucher.VoucherNo}", cancellationToken);
                return CreatedAtAction(nameof(GetById), new { accountSetId, id = voucher.Id }, voucher);
            }
            catch (VoucherException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>编辑凭证（仅反过账退回的暂存可改），保存后重新过账。</summary>
        [HttpPut("{id:guid}")]
        public async Task<ActionResult<VoucherDetailDto>> Update(Guid accountSetId, Guid id, [FromBody] UpdateVoucherRequest request, CancellationToken cancellationToken)
        {
            try
            {
                var voucher = await _voucherService.UpdateAsync(accountSetId, id, request, cancellationToken);
                if (voucher is not null)
                {
                    await LogAsync(accountSetId, "修改", $"修改凭证 {voucher.VoucherNo}", cancellationToken);
                }

                return voucher is null ? NotFound() : Ok(voucher);
            }
            catch (VoucherException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>删除凭证（含其全部分录）。正常凭证不允许删除。</summary>
        [HttpDelete("{id:guid}")]
        [RequireStepUp]
        public async Task<IActionResult> Delete(Guid accountSetId, Guid id, CancellationToken cancellationToken)
        {
            try
            {
                var existing = await _voucherService.GetAsync(accountSetId, id, cancellationToken);
                var deleted = await _voucherService.DeleteAsync(accountSetId, id, cancellationToken);
                if (deleted && existing is not null)
                {
                    await LogAsync(accountSetId, "删除", $"删除凭证 {existing.VoucherNo}", cancellationToken);
                }

                return deleted ? NoContent() : NotFound();
            }
            catch (VoucherException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>反过账凭证：正常 → 暂存（撤销登记入账），结账期间内禁止。</summary>
        [HttpPost("{id:guid}/unpost")]
        public async Task<ActionResult<VoucherDetailDto>> Unpost(Guid accountSetId, Guid id, CancellationToken cancellationToken)
        {
            try
            {
                var voucher = await _voucherService.UnpostAsync(accountSetId, id, cancellationToken);
                if (voucher is not null)
                {
                    await LogAsync(accountSetId, "反过账", $"反过账凭证 {voucher.VoucherNo}", cancellationToken);
                }

                return voucher is null ? NotFound() : Ok(voucher);
            }
            catch (VoucherException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>
        /// 导出账套全部凭证（.xlsx）。每条分录一行，列与凭证导入解析列同构，文件可回传导入。
        /// </summary>
        [HttpGet("export")]
        public async Task<IActionResult> Export(Guid accountSetId, CancellationToken cancellationToken)
        {
            try
            {
                var rows = await _voucherService.ExportRowsAsync(accountSetId, cancellationToken);
                var accountSet = await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken);
                var bytes = VoucherExportBuilder.Build(rows);
                var fileName = VoucherExportBuilder.BuildFileName(accountSet?.Name ?? string.Empty);
                return File(bytes, VoucherExportBuilder.ContentType, fileName);
            }
            catch (VoucherException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }


        /// <summary>
        /// 单张凭证 PDF（服务端用 PaperSharp 渲染）。版式与前端「凭证打印」一致，用于下载/归档。
        /// </summary>
        [HttpGet("{id:guid}/pdf")]
        public async Task<IActionResult> Pdf(
            Guid accountSetId,
            Guid id,
            [FromQuery] string paper = "A4x2",
            [FromQuery] string orientation = "portrait",
            [FromQuery] string valign = "top",
            [FromQuery] int rows = 5,
            [FromQuery] int fontSize = 10,
            [FromQuery] bool mergePrint = false,
            [FromQuery] bool showAccountCode = true,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var voucher = await _voucherService.GetAsync(accountSetId, id, cancellationToken);
                if (voucher is null) return NotFound(new { message = "凭证不存在或已删除。" });

                var options = new VoucherPdfOptions
                {
                    Paper = paper,
                    Orientation = orientation,
                    Valign = valign,
                    Rows = rows,
                    FontSize = fontSize,
                    MergePrint = mergePrint,
                    ShowAccountCode = showAccountCode,
                    PrintedAt = DateTimeOffset.Now,
                };

                var accountSet = await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken);
                var bytes = VoucherPdfBuilder.Build([voucher], options);
                return File(bytes, VoucherPdfBuilder.ContentType, VoucherPdfBuilder.BuildFileName(accountSet?.Name ?? string.Empty, voucher));
            }
            catch (VoucherException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>
        /// 按选中清单或查询条件批量导出凭证 PDF（服务端用 PaperSharp 渲染，多张凭证按版式分页）。
        /// </summary>
        [HttpPost("pdf")]
        public async Task<IActionResult> PdfBatch(
            Guid accountSetId, [FromBody] VoucherPdfRequest request, CancellationToken cancellationToken)
        {
            try
            {
                var vouchers = await LoadVouchersForPdfAsync(accountSetId, request, cancellationToken);
                if (vouchers.Count == 0) return BadRequest(new { message = "没有可打印的凭证。" });

                var accountSet = await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken);
                var bytes = VoucherPdfBuilder.Build(vouchers, ToPdfOptions(request));
                var single = vouchers.Count == 1 ? vouchers[0] : null;
                return File(bytes, VoucherPdfBuilder.ContentType, VoucherPdfBuilder.BuildFileName(accountSet?.Name ?? string.Empty, single));
            }
            catch (VoucherException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>
        /// 按选中 id 或查询条件取出待打印的凭证明细。
        /// 无论列表页当前按何种方向排序，装订顺序一律锁定为「日期→字号→凭证号」升序，避免凭证倒序打印。
        /// </summary>
        private async Task<List<VoucherDetailDto>> LoadVouchersForPdfAsync(
            Guid accountSetId, VoucherPdfRequest request, CancellationToken cancellationToken)
        {
            var result = new List<VoucherDetailDto>();
            if (request.Ids is { Count: > 0 })
            {
                foreach (var id in request.Ids)
                {
                    var detail = await _voucherService.GetAsync(accountSetId, id, cancellationToken);
                    if (detail is not null) result.Add(detail);
                }

                return BindingOrder(result);
            }

            var list = await _voucherService.ListAsync(accountSetId, request.Query ?? new VoucherQuery(), cancellationToken);
            foreach (var item in list)
            {
                var detail = await _voucherService.GetAsync(accountSetId, item.Id, cancellationToken);
                if (detail is not null) result.Add(detail);
            }

            return BindingOrder(result);
        }

        /// <summary>装订顺序：按日期、凭证字、凭证号升序，与列表排序方向解耦。</summary>
        private static List<VoucherDetailDto> BindingOrder(List<VoucherDetailDto> vouchers) =>
            [.. vouchers
                .OrderBy(v => v.Date)
                .ThenBy(v => v.Word, StringComparer.Ordinal)
                .ThenBy(v => v.Number)];

        private static VoucherPdfOptions ToPdfOptions(VoucherPdfRequest request) => new()
        {
            Paper = request.Paper,
            Orientation = request.Orientation,
            Valign = request.Valign,
            Rows = request.Rows,
            FontSize = request.FontSize,
            MarginLeft = request.MarginLeft,
            MarginRight = request.MarginRight,
            MarginTop = request.MarginTop,
            MarginBottom = request.MarginBottom,
            SignPreparer = request.SignPreparer,
            PreparerText = request.PreparerText,
            SignReviewer = request.SignReviewer,
            ReviewerText = request.ReviewerText,
            SignManager = request.SignManager,
            ManagerText = request.ManagerText,
            SignBookkeeper = request.SignBookkeeper,
            BookkeeperText = request.BookkeeperText,
            SignCashier = request.SignCashier,
            CashierText = request.CashierText,
            SignTime = request.SignTime,
            ShowAccountCode = request.ShowAccountCode,
            ZeroAttachment = request.ZeroAttachment,
            MergePrint = request.MergePrint,
            PrintedAt = DateTimeOffset.Now,
        };

        /// <summary>
        /// 导入外部平台导出的记账凭证文件（.xls / .xlsx）。按凭证号聚合分录、自动补建缺失科目，
        /// 借贷金额原样保留（含负数），返回导入统计与告警信息。
        /// </summary>
        [HttpPost("import")]
        [RequestSizeLimit(MaxUploadBytes)]
        public async Task<ActionResult<VoucherImportResult>> Import(
            Guid accountSetId, IFormFile? file, [FromForm] VoucherImportConflict? conflict = null, CancellationToken cancellationToken = default)
        {
            var conflictMode = conflict ?? VoucherImportConflict.Skip;
            if (file is null || file.Length == 0)
            {
                return BadRequest(new { message = "请选择要导入的凭证文件。" });
            }

            if (file.Length > MaxUploadBytes)
            {
                return BadRequest(new { message = "文件过大，请上传不超过 10MB 的凭证文件。" });
            }

            try
            {
                await using var stream = file.OpenReadStream();
                var result = await _importService.ImportAsync(accountSetId, stream, conflictMode, cancellationToken);
                if (result.ImportedVouchers > 0 || result.OverwrittenVouchers > 0)
                {
                    var detail = result.OverwrittenVouchers > 0
                        ? $"导入凭证 {result.ImportedVouchers} 张（覆盖 {result.OverwrittenVouchers} 张）"
                        : $"导入凭证 {result.ImportedVouchers} 张";
                    await LogAsync(accountSetId, "导入", detail, cancellationToken);
                }

                return Ok(result);
            }
            catch (VoucherImportException ex)
            {
                // 可预期的业务错误（格式不符、内容缺失等），返回友好提示。
                return BadRequest(new { message = ex.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "导入凭证文件「{FileName}」时发生未预期的错误。", file.FileName);
                return StatusCode(500, new { message = "导入凭证时发生错误，请稍后重试。" });
            }
        }
        /// <summary>账套内出现过的分录摘要（去重，最近使用优先），供摘要输入框做候选提示。</summary>
        [HttpGet("summaries")]
        public async Task<ActionResult<IReadOnlyList<string>>> GetSummaryHistory(
            Guid accountSetId, [FromQuery] int limit = 80, CancellationToken cancellationToken = default)
        {
            try
            {
                return Ok(await _voucherService.ListSummaryHistoryAsync(accountSetId, limit, cancellationToken));
            }
            catch (VoucherException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>
        /// 按条件或选中清单导出凭证（Excel）。前端「导出 → 选中凭证 / 当前查询凭证 / 所有凭证」三条路径共用此端点。
        /// </summary>
        [HttpPost("export")]
        public async Task<IActionResult> ExportSelected(
            Guid accountSetId, [FromBody] ExportVouchersRequest request, CancellationToken cancellationToken)
        {
            try
            {
                var rows = await _voucherService.ExportRowsAsync(
                    accountSetId, request.Query ?? new VoucherQuery(), request.Ids, cancellationToken);
                var accountSet = await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken);
                var bytes = VoucherExportBuilder.Build(rows);
                var fileName = VoucherExportBuilder.BuildFileName(accountSet?.Name ?? string.Empty);
                return File(bytes, VoucherExportBuilder.ContentType, fileName);
            }
            catch (VoucherException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>复制一张凭证：生成同凭证字下的新凭证并直接入账。</summary>
        [HttpPost("{id:guid}/copy")]
        public async Task<ActionResult<VoucherDetailDto>> Copy(
            Guid accountSetId, Guid id, [FromQuery] DateOnly? date, CancellationToken cancellationToken)
        {
            try
            {
                var preparer = User.FindFirst("displayName")?.Value
                               ?? User.FindFirst("unique_name")?.Value
                               ?? "未知";
                var source = await _voucherService.GetAsync(accountSetId, id, cancellationToken);
                var copy = await _voucherService.CopyAsync(accountSetId, id, preparer, date, cancellationToken);
                await LogAsync(
                    accountSetId,
                    "复制",
                    source is null ? $"复制生成凭证 {copy.VoucherNo}" : $"复制凭证 {source.VoucherNo} 生成 {copy.VoucherNo}",
                    cancellationToken);
                return Ok(copy);
            }
            catch (VoucherException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>红冲一张凭证：生成金额取反的凭证并直接入账，摘要带「冲销…」前缀。</summary>
        [HttpPost("{id:guid}/reverse")]
        public async Task<ActionResult<VoucherDetailDto>> Reverse(
            Guid accountSetId, Guid id, [FromQuery] DateOnly? date, CancellationToken cancellationToken)
        {
            try
            {
                var preparer = User.FindFirst("displayName")?.Value
                               ?? User.FindFirst("unique_name")?.Value
                               ?? "未知";
                var source = await _voucherService.GetAsync(accountSetId, id, cancellationToken);
                var reversed = await _voucherService.ReverseAsync(accountSetId, id, preparer, date, cancellationToken);
                await LogAsync(
                    accountSetId,
                    "红冲",
                    source is null ? $"红冲生成凭证 {reversed.VoucherNo}" : $"红冲凭证 {source.VoucherNo} 生成 {reversed.VoucherNo}",
                    cancellationToken);
                return Ok(reversed);
            }
            catch (VoucherException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>从回收站还原一张凭证。</summary>
        [HttpPost("{id:guid}/restore")]
        public async Task<ActionResult<VoucherDetailDto>> Restore(Guid accountSetId, Guid id, CancellationToken cancellationToken)
        {
            try
            {
                var restored = await _voucherService.RestoreAsync(accountSetId, id, cancellationToken);
                if (restored is not null)
                {
                    await LogAsync(accountSetId, "还原", $"从回收站还原凭证 {restored.VoucherNo}", cancellationToken);
                }

                return restored is null ? NotFound() : Ok(restored);
            }
            catch (VoucherException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>从回收站彻底删除一张凭证（不可恢复）。</summary>
        [HttpDelete("{id:guid}/purge")]
        [RequireStepUp]
        public async Task<IActionResult> Purge(Guid accountSetId, Guid id, CancellationToken cancellationToken)
        {
            try
            {
                var existing = await _voucherService.GetAsync(accountSetId, id, cancellationToken);
                var purged = await _voucherService.PurgeAsync(accountSetId, id, cancellationToken);
                if (purged && existing is not null)
                {
                    await LogAsync(accountSetId, "删除", $"从回收站彻底删除凭证 {existing.VoucherNo}", cancellationToken);
                }

                return purged ? NoContent() : NotFound();
            }
            catch (VoucherException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>清空回收站。</summary>
        [HttpDelete("recycle-bin")]
        [RequireStepUp]
        public async Task<ActionResult<object>> ClearRecycleBin(Guid accountSetId, CancellationToken cancellationToken)
        {
            try
            {
                var removed = await _voucherService.ClearRecycleBinAsync(accountSetId, cancellationToken);
                if (removed > 0)
                {
                    await LogAsync(accountSetId, "删除", $"清空回收站，彻底删除 {removed} 张凭证", cancellationToken);
                }

                return Ok(new { removed });
            }
            catch (VoucherException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>整理凭证：按凭证号或凭证日期重新顺次编号，返回实际变更的凭证张数。</summary>
        [HttpPost("renumber")]
        public async Task<ActionResult<object>> Renumber(
            Guid accountSetId, [FromBody] RenumberVouchersRequest request, CancellationToken cancellationToken)
        {
            try
            {
                var changed = await _voucherService.RenumberAsync(
                    accountSetId, request.Word, request.PeriodStart, request.PeriodEnd, request.ByDate, cancellationToken);
                if (changed > 0)
                {
                    var basis = request.ByDate ? "按凭证日期" : "按凭证号";
                    await LogAsync(accountSetId, "整理", $"整理凭证号（{basis}），变更 {changed} 张", cancellationToken);
                }

                return Ok(new { changed });
            }
            catch (VoucherException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>合并暂存凭证：把所选凭证并入凭证号最小的一张，其余删除。</summary>
        [HttpPost("merge")]
        [RequireStepUp]
        public async Task<ActionResult<VoucherDetailDto>> Merge(
            Guid accountSetId, [FromBody] MergeVouchersRequest request, CancellationToken cancellationToken)
        {
            try
            {
                var merged = await _voucherService.MergeAsync(accountSetId, request, cancellationToken);
                await LogAsync(
                    accountSetId,
                    "合并",
                    $"合并 {request.Ids.Distinct().Count()} 张暂存凭证为 {merged.VoucherNo}",
                    cancellationToken);
                return Ok(merged);
            }
            catch (VoucherException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>批量修改暂存凭证：摘要与指定科目的辅助核算。</summary>
        [HttpPost("batch-update")]
        public async Task<ActionResult<object>> BatchUpdate(
            Guid accountSetId, [FromBody] BatchUpdateVouchersRequest request, CancellationToken cancellationToken)
        {
            try
            {
                var updated = await _voucherService.BatchUpdateAsync(accountSetId, request, cancellationToken);
                var fields = new List<string>();
                if (!string.IsNullOrWhiteSpace(request.Summary)) fields.Add("摘要");
                if (request.Assist is not null) fields.Add("辅助核算");
                await LogAsync(
                    accountSetId,
                    "修改",
                    $"批量修改 {updated} 张暂存凭证的{string.Join("、", fields)}",
                    cancellationToken);
                return Ok(new { updated });
            }
            catch (VoucherException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>列出某张凭证的附件。</summary>
        [HttpGet("{id:guid}/attachments")]
        public async Task<ActionResult<IReadOnlyList<VoucherAttachmentDto>>> ListAttachments(
            Guid accountSetId, Guid id, CancellationToken cancellationToken)
        {
            try
            {
                return Ok(await _attachmentService.ListAsync(accountSetId, id, cancellationToken));
            }
            catch (VoucherException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>上传凭证附件（原始单据影像），单文件上限 10 MB。</summary>
        [HttpPost("{id:guid}/attachments")]
        [RequestSizeLimit(MaxUploadBytes)]
        public async Task<ActionResult<VoucherAttachmentDto>> UploadAttachment(
            Guid accountSetId, Guid id, IFormFile? file, CancellationToken cancellationToken)
        {
            if (file is null || file.Length == 0)
            {
                return BadRequest(new { message = "请选择要上传的附件。" });
            }

            if (file.Length > VoucherAttachmentService.MaxAttachmentBytes)
            {
                return BadRequest(new { message = "附件过大，请上传不超过 10MB 的文件。" });
            }

            try
            {
                await using var stream = file.OpenReadStream();
                using var buffer = new MemoryStream();
                await stream.CopyToAsync(buffer, cancellationToken);
                var dto = await _attachmentService.UploadAsync(
                    accountSetId, id, file.FileName, file.ContentType, buffer.ToArray(), cancellationToken);
                return Ok(dto);
            }
            catch (VoucherException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>下载（预览）某个附件。</summary>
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
                if (download)
                {
                    return File(content, attachment.ContentType, attachment.FileName);
                }

                Response.Headers.ContentDisposition = $"inline; filename*=UTF-8''{Uri.EscapeDataString(attachment.FileName)}";
                return File(content, attachment.ContentType);
            }
            catch (VoucherException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>删除某个附件。</summary>
        [HttpDelete("{id:guid}/attachments/{attachmentId:guid}")]
        public async Task<IActionResult> DeleteAttachment(Guid accountSetId, Guid id, Guid attachmentId, CancellationToken cancellationToken)
        {
            try
            {
                return await _attachmentService.DeleteAsync(accountSetId, id, attachmentId, cancellationToken)
                    ? NoContent()
                    : NotFound();
            }
            catch (VoucherException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }
    }
}
