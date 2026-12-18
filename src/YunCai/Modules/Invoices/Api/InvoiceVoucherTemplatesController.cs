using YunCai.Modules.Invoices.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace YunCai.Modules.Invoices.Api
{
    /// <summary>
    /// 发票凭证模板接口：把「发票内容 → 生成凭证的三档科目」做成可复用的关键字规则，
    /// 供发票生成凭证时自动预选 / 覆盖默认科目。模板归属账套，账套内名称唯一。
    /// </summary>
    [ApiController]
    [Route("accountsets/{accountSetId:guid}/invoice-voucher-templates")]
    [Authorize]
    public class InvoiceVoucherTemplatesController : ControllerBase
    {
        private readonly InvoiceVoucherTemplateService _templateService;

        public InvoiceVoucherTemplatesController(InvoiceVoucherTemplateService templateService)
        {
            _templateService = templateService;
        }

        /// <summary>获取指定账套的全部凭证模板（按优先级、名称排列）。</summary>
        [HttpGet]
        public async Task<ActionResult<IReadOnlyList<InvoiceVoucherTemplateDto>>> GetAll(Guid accountSetId, CancellationToken cancellationToken)
        {
            try
            {
                return Ok(await _templateService.ListAsync(accountSetId, cancellationToken));
            }
            catch (InvoiceException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>新建凭证模板。账套内名称不可重复。</summary>
        [HttpPost]
        public async Task<ActionResult<InvoiceVoucherTemplateDto>> Create(Guid accountSetId, [FromBody] CreateInvoiceVoucherTemplateRequest request, CancellationToken cancellationToken)
        {
            try
            {
                return Ok(await _templateService.CreateAsync(accountSetId, request, cancellationToken));
            }
            catch (InvoiceException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>修改凭证模板。</summary>
        [HttpPut("{id:guid}")]
        public async Task<ActionResult<InvoiceVoucherTemplateDto>> Update(Guid accountSetId, Guid id, [FromBody] UpdateInvoiceVoucherTemplateRequest request, CancellationToken cancellationToken)
        {
            try
            {
                var template = await _templateService.UpdateAsync(accountSetId, id, request, cancellationToken);
                return template is null ? NotFound() : Ok(template);
            }
            catch (InvoiceException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>启用 / 停用模板（停用后不参与匹配，配置保留）。</summary>
        [HttpPatch("{id:guid}/enabled")]
        public async Task<ActionResult<InvoiceVoucherTemplateDto>> SetEnabled(Guid accountSetId, Guid id, [FromBody] SetInvoiceVoucherTemplateEnabledRequest request, CancellationToken cancellationToken)
        {
            try
            {
                var template = await _templateService.SetEnabledAsync(accountSetId, id, request.Enabled, cancellationToken);
                return template is null ? NotFound() : Ok(template);
            }
            catch (InvoiceException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>删除模板。</summary>
        [HttpDelete("{id:guid}")]
        public async Task<IActionResult> Delete(Guid accountSetId, Guid id, CancellationToken cancellationToken)
        {
            var deleted = await _templateService.DeleteAsync(accountSetId, id, cancellationToken);
            return deleted ? NoContent() : NotFound();
        }
    }
}
