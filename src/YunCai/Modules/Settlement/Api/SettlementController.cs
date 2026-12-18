using YunCai.Modules.Assist.Domain;
using YunCai.Modules.Auditing.Application;
using YunCai.Modules.Settlement.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace YunCai.Modules.Settlement.Api
{
    /// <summary>
    /// 往来核销接口：列出往来单位的应收 / 应付未核销分录，创建与删除核销单。
    /// 核销仅建立「收款 / 付款」与「应收 / 应付来源分录」的对应台账，不改动凭证。
    /// </summary>
    [ApiController]
    [Route("accountsets/{accountSetId:guid}/settlements")]
    [Authorize]
    public class SettlementController : ControllerBase
    {
        private readonly SettlementService _service;
        private readonly OperationLogService _operationLogService;

        public SettlementController(SettlementService service, OperationLogService operationLogService)
        {
            _service = service;
            _operationLogService = operationLogService;
        }

        private Task LogAsync(Guid accountSetId, string type, string log, CancellationToken cancellationToken)
        {
            var userId = User.FindFirst("sub")?.Value ?? User.FindFirst("nameid")?.Value ?? string.Empty;
            var userName = User.FindFirst("displayName")?.Value ?? User.FindFirst("unique_name")?.Value ?? "未知";
            return _operationLogService.RecordAsync(accountSetId, userId, userName, type, "往来核销", log, cancellationToken);
        }

        /// <summary>某维度下各往来单位的未核销余额汇总（assistType：1 客户 / 2 供应商）。</summary>
        [HttpGet("counterparties")]
        public async Task<ActionResult<IReadOnlyList<CounterpartyDto>>> ListCounterparties(
            Guid accountSetId, [FromQuery] AssistType assistType, CancellationToken cancellationToken)
        {
            try
            {
                return Ok(await _service.ListCounterpartiesAsync(accountSetId, assistType, cancellationToken));
            }
            catch (SettlementException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>某往来单位的未核销来源分录清单。</summary>
        [HttpGet("outstanding")]
        public async Task<ActionResult<OutstandingListDto>> GetOutstanding(
            Guid accountSetId, [FromQuery] AssistType assistType, [FromQuery] Guid assistItemId, CancellationToken cancellationToken)
        {
            try
            {
                return Ok(await _service.GetOutstandingAsync(accountSetId, assistType, assistItemId, cancellationToken));
            }
            catch (SettlementException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>核销单列表。</summary>
        [HttpGet]
        public async Task<ActionResult<IReadOnlyList<SettlementRecordDto>>> List(Guid accountSetId, CancellationToken cancellationToken)
        {
            try
            {
                return Ok(await _service.ListAsync(accountSetId, cancellationToken));
            }
            catch (SettlementException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>新建核销单。</summary>
        [HttpPost]
        public async Task<ActionResult<SettlementRecordDto>> Create(
            Guid accountSetId, [FromBody] SaveSettlementRequest request, CancellationToken cancellationToken)
        {
            try
            {
                var record = await _service.CreateAsync(accountSetId, request, cancellationToken);
                await LogAsync(accountSetId, "核销", $"往来核销 {record.Memo}（{record.TotalAmount:0.00} 元）", cancellationToken);
                return Ok(record);
            }
            catch (SettlementException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>删除核销单。</summary>
        [HttpDelete("{settlementId:guid}")]
        public async Task<IActionResult> Delete(Guid accountSetId, Guid settlementId, CancellationToken cancellationToken)
        {
            try
            {
                var deleted = await _service.DeleteAsync(accountSetId, settlementId, cancellationToken);
                return deleted ? NoContent() : NotFound();
            }
            catch (SettlementException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }
    }
}
