using YunCai.Modules.AccountSets.Api;
using YunCai.Modules.Uninvoiced.Application;
using YunCai.Modules.Uninvoiced.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace YunCai.Modules.Uninvoiced.Api
{
    /// <summary>
    /// 无票业务接口：不依赖发票的收入确认与成本费用列支
    /// （列表 / 合计 / 新建 / 修改 / 删除 / 状态流转 / 生成凭证）。
    /// </summary>
    [ApiController]
    [Route("accountsets/{accountSetId:guid}/uninvoiced")]
    [Authorize]
    public class UninvoicedController : ControllerBase
    {
        private readonly UninvoicedService _service;
        private readonly UninvoicedAttachmentService _attachmentService;

        public UninvoicedController(UninvoicedService service, UninvoicedAttachmentService attachmentService)
        {
            _service = service;
            _attachmentService = attachmentService;
        }

        /// <summary>查询单据列表（含明细行；方向 1 收入 / 2 成本费用，省略为全部）。</summary>
        [HttpGet]
        public async Task<ActionResult<IReadOnlyList<UninvoicedDocDto>>> GetRange(
            Guid accountSetId,
            [FromQuery] int? direction,
            [FromQuery] DateOnly? startDate,
            [FromQuery] DateOnly? endDate,
            [FromQuery] int? status,
            CancellationToken cancellationToken)
        {
            try
            {
                return Ok(await _service.GetRangeAsync(
                    accountSetId,
                    direction is { } d ? (UninvoicedDirection)d : null,
                    startDate,
                    endDate,
                    status is { } s ? (UninvoicedStatus)s : null,
                    cancellationToken));
            }
            catch (UninvoicedException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>单据合计与按所属期归集。</summary>
        [HttpGet("summary")]
        public async Task<ActionResult<UninvoicedSummaryDto>> GetSummary(
            Guid accountSetId,
            [FromQuery] int? direction,
            [FromQuery] DateOnly? startDate,
            [FromQuery] DateOnly? endDate,
            [FromQuery] int? status,
            CancellationToken cancellationToken)
        {
            try
            {
                return Ok(await _service.GetSummaryAsync(
                    accountSetId,
                    direction is { } d ? (UninvoicedDirection)d : null,
                    startDate,
                    endDate,
                    status is { } s ? (UninvoicedStatus)s : null,
                    cancellationToken));
            }
            catch (UninvoicedException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>按标识获取单据。</summary>
        [HttpGet("{id:guid}")]
        public async Task<ActionResult<UninvoicedDocDto>> Get(Guid accountSetId, Guid id, CancellationToken cancellationToken)
        {
            var doc = await _service.GetAsync(accountSetId, id, cancellationToken);
            return doc is null ? NotFound() : Ok(doc);
        }

        /// <summary>新建单据。</summary>
        [HttpPost]
        public async Task<ActionResult<UninvoicedDocDto>> Create(
            Guid accountSetId,
            [FromBody] SaveUninvoicedDocRequest request,
            CancellationToken cancellationToken)
        {
            try
            {
                return Ok(await _service.CreateAsync(accountSetId, request, cancellationToken));
            }
            catch (UninvoicedException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>修改单据。</summary>
        [HttpPut("{id:guid}")]
        public async Task<ActionResult<UninvoicedDocDto>> Update(
            Guid accountSetId,
            Guid id,
            [FromBody] SaveUninvoicedDocRequest request,
            CancellationToken cancellationToken)
        {
            try
            {
                var doc = await _service.UpdateAsync(accountSetId, id, request, cancellationToken);
                return doc is null ? NotFound() : Ok(doc);
            }
            catch (UninvoicedException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>删除单据。</summary>
        [HttpDelete("{id:guid}")]
        public async Task<IActionResult> Delete(Guid accountSetId, Guid id, CancellationToken cancellationToken)
        {
            try
            {
                return await _service.DeleteAsync(accountSetId, id, cancellationToken) ? NoContent() : NotFound();
            }
            catch (UninvoicedException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>批量删除单据。</summary>
        [HttpPost("delete")]
        [RequirePermission("uninvoiced.delete")]
        public async Task<ActionResult<BulkUninvoicedResultDto>> DeleteMany(
            Guid accountSetId,
            [FromBody] BulkDeleteUninvoicedRequest request,
            CancellationToken cancellationToken)
        {
            return Ok(await _service.DeleteManyAsync(accountSetId, request.Ids ?? [], cancellationToken));
        }

        /// <summary>变更入账状态（1 未入账 / 3 暂不入账）。</summary>
        [HttpPost("{id:guid}/status")]
        public async Task<ActionResult<UninvoicedDocDto>> ChangeStatus(
            Guid accountSetId,
            Guid id,
            [FromBody] ChangeUninvoicedStatusRequest request,
            CancellationToken cancellationToken)
        {
            try
            {
                var doc = await _service.ChangeStatusAsync(accountSetId, id, request, cancellationToken);
                return doc is null ? NotFound() : Ok(doc);
            }
            catch (UninvoicedException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>
        /// 由单据生成凭证并直接入账：收入端 借 对方科目 价税合计 / 贷 收入科目 金额、贷 销项税额科目 税额；
        /// 成本费用端 借 科目 金额 / 贷 对方科目 价税合计。
        /// 科目可省略，省略时按编码取默认科目（收入端 1122/5001/222100105，成本费用端 2202/1405）。
        /// </summary>
        [HttpPost("{id:guid}/voucher")]
        public async Task<ActionResult<UninvoicedVoucherResultDto>> GenerateVoucher(
            Guid accountSetId,
            Guid id,
            [FromBody] GenerateUninvoicedVoucherRequest request,
            CancellationToken cancellationToken)
        {
            // 制单人取自当前登录用户的显示名（JWT 的 displayName 声明）。
            var preparer = User.FindFirst("displayName")?.Value
                           ?? User.FindFirst("unique_name")?.Value
                           ?? "未知";
            try
            {
                return Ok(await _service.GenerateVoucherAsync(accountSetId, id, preparer, request, cancellationToken));
            }
            catch (UninvoicedException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>批量生成凭证：逐条出票，已入账 / 暂不入账的计入跳过，单条失败不影响其余。</summary>
        [HttpPost("vouchers")]
        public async Task<ActionResult<UninvoicedVoucherBatchResultDto>> GenerateVouchers(
            Guid accountSetId,
            [FromBody] GenerateUninvoicedVouchersRequest request,
            CancellationToken cancellationToken)
        {
            var preparer = User.FindFirst("displayName")?.Value
                           ?? User.FindFirst("unique_name")?.Value
                           ?? "未知";
            return Ok(await _service.GenerateVouchersAsync(
                accountSetId,
                request.Ids ?? [],
                preparer,
                request.Options ?? new GenerateUninvoicedVoucherRequest(),
                cancellationToken));
        }

        /// <summary>列出某张无票单据的附件。</summary>
        [HttpGet("{id:guid}/attachments")]
        public async Task<ActionResult<IReadOnlyList<UninvoicedAttachmentDto>>> ListAttachments(
            Guid accountSetId, Guid id, CancellationToken cancellationToken)
        {
            try
            {
                return Ok(await _attachmentService.ListAsync(accountSetId, id, cancellationToken));
            }
            catch (UninvoicedException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>上传无票单据附件（记账依据影像），单文件上限 20 MB。</summary>
        [HttpPost("{id:guid}/attachments")]
        [RequestSizeLimit(UninvoicedAttachmentService.MaxAttachmentBytes + 64 * 1024)]
        public async Task<ActionResult<UninvoicedAttachmentDto>> UploadAttachment(
            Guid accountSetId, Guid id, IFormFile? file, CancellationToken cancellationToken)
        {
            if (file is null || file.Length == 0)
            {
                return BadRequest(new { message = "请选择要上传的附件。" });
            }

            if (file.Length > UninvoicedAttachmentService.MaxAttachmentBytes)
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
            catch (UninvoicedException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>下载（预览）某个无票单据附件。</summary>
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
            catch (UninvoicedException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>删除某个无票单据附件。</summary>
        [HttpDelete("{id:guid}/attachments/{attachmentId:guid}")]
        public async Task<IActionResult> DeleteAttachment(Guid accountSetId, Guid id, Guid attachmentId, CancellationToken cancellationToken)
        {
            try
            {
                return await _attachmentService.DeleteAsync(accountSetId, id, attachmentId, cancellationToken)
                    ? NoContent()
                    : NotFound();
            }
            catch (UninvoicedException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }
    }

    /// <summary>批量删除请求。</summary>
    public sealed class BulkDeleteUninvoicedRequest
    {
        public IReadOnlyList<Guid> Ids { get; init; } = [];
    }
}
