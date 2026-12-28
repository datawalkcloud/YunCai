using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YunCai.Modules.AccountSets.Api;
using YunCai.Modules.Tax.Application;

namespace YunCai.Modules.Tax.Api;

[ApiController]
[Authorize]
[Route("accountsets/{accountSetId:guid}/tax-browser-snapshots")]
public sealed class TaxBrowserSnapshotsController(TaxBrowserSnapshotService snapshots) : ControllerBase
{
    [HttpGet("{dataset}")]
    [RequirePermission("tax.view")]
    public async Task<ActionResult<IReadOnlyList<TaxBrowserSnapshotResult>>> List(
        Guid accountSetId, string dataset, [FromQuery] string scopes, CancellationToken cancellationToken)
        => Ok(await snapshots.ListAsync(accountSetId, dataset, scopes.Split(','), cancellationToken));

    [HttpPut("{dataset}")]
    [RequirePermission("tax.edit")]
    [RequestSizeLimit(2_097_152)]
    public async Task<ActionResult<IReadOnlyList<TaxBrowserSnapshotResult>>> Save(
        Guid accountSetId, string dataset, TaxBrowserSnapshotSaveRequest request, CancellationToken cancellationToken)
        => Ok(await snapshots.SaveAsync(accountSetId, dataset, request.TaxpayerNumber, request.Snapshots, cancellationToken));
}

public sealed record TaxBrowserSnapshotSaveRequest(string TaxpayerNumber, TaxBrowserSnapshotInput[] Snapshots);
