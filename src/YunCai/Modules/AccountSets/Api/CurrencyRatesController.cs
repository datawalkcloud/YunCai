using YunCai.Modules.AccountSets.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace YunCai.Modules.AccountSets.Api
{
    /// <summary>币别期间汇率接口：列表 / 覆盖式保存 / 删除 / 按期间取汇率。</summary>
    [ApiController]
    [Route("accountsets/{accountSetId:guid}/currency-rates")]
    [Authorize]
    public class CurrencyRatesController : ControllerBase
    {
        private readonly CurrencyRateService _service;
        private readonly CurrencyRateFetchService _fetchService;

        public CurrencyRatesController(CurrencyRateService service, CurrencyRateFetchService fetchService)
        {
            _service = service;
            _fetchService = fetchService;
        }

        /// <summary>获取账套全部期间汇率。</summary>
        [HttpGet]
        public async Task<ActionResult<IReadOnlyList<CurrencyRateDto>>> GetAll(Guid accountSetId, CancellationToken cancellationToken)
        {
            try
            {
                return Ok(await _service.ListAsync(accountSetId, cancellationToken));
            }
            catch (SettingsException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>新建 / 覆盖「币别 + 期间」汇率。</summary>
        [HttpPost]
        public async Task<ActionResult<CurrencyRateDto>> Save(Guid accountSetId, [FromBody] SaveCurrencyRateRequest request, CancellationToken cancellationToken)
        {
            try
            {
                return Ok(await _service.SaveAsync(accountSetId, request, cancellationToken));
            }
            catch (SettingsException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>删除期间汇率记录。</summary>
        [HttpDelete("{id:guid}")]
        public async Task<IActionResult> Delete(Guid accountSetId, Guid id, CancellationToken cancellationToken)
        {
            try
            {
                var deleted = await _service.DeleteAsync(accountSetId, id, cancellationToken);
                return deleted ? NoContent() : NotFound();
            }
            catch (SettingsException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>取指定期间的央行中间价并覆盖写入汇率表。</summary>
        [HttpPost("fetch")]
        public async Task<ActionResult<FetchRatesResult>> Fetch(Guid accountSetId, [FromQuery] int period, CancellationToken cancellationToken)
        {
            try
            {
                return Ok(await _fetchService.FetchAsync(accountSetId, period, cancellationToken));
            }
            catch (SettingsException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or TaskCanceledException)
            {
                return StatusCode(StatusCodes.Status502BadGateway, new { message = "获取央行中间价失败，请稍后重试或改用手工录入汇率。" });
            }
        }

        /// <summary>按「币别 + 期间」取汇率：命中汇率表返回其值，否则回落币别档案默认汇率。</summary>
        [HttpGet("resolve")]
        public async Task<ActionResult<object>> Resolve(Guid accountSetId, [FromQuery] Guid currencyId, [FromQuery] int period, CancellationToken cancellationToken)
        {
            try
            {
                var resolved = await _service.ResolveAsync(accountSetId, currencyId, period, cancellationToken);
                if (resolved is null)
                {
                    return NotFound(new { message = "指定的币别不存在或不属于本账套。" });
                }

                return Ok(new { rate = resolved.Value.Rate, convertType = resolved.Value.ConvertType });
            }
            catch (SettingsException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }
    }
}
