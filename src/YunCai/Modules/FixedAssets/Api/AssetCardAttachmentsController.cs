using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YunCai.Modules.AccountSets.Api;
using YunCai.Modules.FixedAssets.Application;
using YunCai.Modules.FixedAssets.Domain;

namespace YunCai.Modules.FixedAssets.Api
{
    [ApiController]
    [Authorize]
    [Route("accountsets/{accountSetId:guid}/fixedassets/cards/{assetId:guid}/attachments")]
    public sealed class AssetCardAttachmentsController(AssetCardAttachmentService attachments) : ControllerBase
    {
        [HttpGet]
        [RequirePermission("assets.view")]
        public async Task<ActionResult<IReadOnlyList<AssetCardAttachmentDto>>> List(Guid accountSetId, Guid assetId, CancellationToken ct)
        {
            try { return Ok(await attachments.ListAsync(accountSetId, assetId, ct)); }
            catch (FaV2Exception ex) { return Problem(title: ex.Message, statusCode: ex.Status); }
        }

        [HttpPost]
        [RequirePermission("assets.edit")]
        [RequestSizeLimit(AssetCardAttachment.MaxBytes + 64 * 1024)]
        public async Task<ActionResult<AssetCardAttachmentDto>> Upload(
            Guid accountSetId, Guid assetId, IFormFile? file, CancellationToken ct)
        {
            if (file is null || file.Length is 0 or > AssetCardAttachment.MaxBytes)
                return BadRequest(new { message = "请上传有内容且不超过 10 MB 的文件。" });
            try
            {
                using var buffer = new MemoryStream((int)file.Length);
                await file.CopyToAsync(buffer, ct);
                return Ok(await attachments.AddAsync(accountSetId, assetId, file.FileName, buffer.ToArray(), ct));
            }
            catch (FaV2Exception ex) { return Problem(title: ex.Message, statusCode: ex.Status); }
        }

        [HttpGet("{attachmentId:guid}")]
        [RequirePermission("assets.view")]
        public async Task<IActionResult> Download(Guid accountSetId, Guid assetId, Guid attachmentId, CancellationToken ct)
        {
            var attachment = await attachments.ReadAsync(accountSetId, assetId, attachmentId, ct);
            if (attachment is null) return NotFound();
            Response.Headers.XContentTypeOptions = "nosniff";
            return File(attachment.Content, "application/octet-stream", attachment.FileName);
        }

        [HttpDelete("{attachmentId:guid}")]
        [RequirePermission("assets.edit")]
        public async Task<IActionResult> Delete(Guid accountSetId, Guid assetId, Guid attachmentId, CancellationToken ct)
            => await attachments.DeleteAsync(accountSetId, assetId, attachmentId, ct) ? NoContent() : NotFound();
    }
}
