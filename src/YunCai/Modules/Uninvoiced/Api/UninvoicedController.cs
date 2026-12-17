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

        public UninvoicedController(UninvoicedService service)
        {
            _service = service;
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
    }

    /// <summary>批量删除请求。</summary>
    public sealed class BulkDeleteUninvoicedRequest
    {
        public IReadOnlyList<Guid> Ids { get; init; } = [];
    }
}
