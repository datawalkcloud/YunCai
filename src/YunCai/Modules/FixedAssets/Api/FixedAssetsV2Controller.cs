using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;
using YunCai.Modules.AccountSets.Api;
using YunCai.Modules.AccountSets.Application;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.FixedAssets.Application;
using YunCai.Modules.FixedAssets.Domain;
using YunCai.Modules.FixedAssets.Infrastructure;

namespace YunCai.Modules.FixedAssets.Api
{
    /// <summary>
    /// 资产管理重构 v2 接口：工作台、期初向导、业务单据、期间计提、制证与对账。
    /// 写命令通过 Idempotency-Key 幂等，业务校验错误统一返回 Problem Details 并附 code / rowErrors。
    /// 每个动作显式声明 200 响应类型，保证 OpenAPI 与生成客户端不把响应体当成 void 丢弃。
    /// </summary>
    [ApiController]
    [Route("accountsets/{accountSetId:guid}/fixedassets/v2")]
    [Authorize]
    public sealed class FixedAssetsV2Controller : ControllerBase
    {
        private readonly AssetV2OpeningService _openings;
        private readonly AssetV2DocumentService _documents;
        private readonly AssetV2PeriodService _periods;
        private readonly AssetV2InventoryService _inventories;
        private readonly AssetV2ReportService _reports;
        private readonly AssetV2AcquisitionService _acquisitions;
        private readonly IAssetV2Store _store;
        private readonly IAccountSetMemberRepository _members;

        public FixedAssetsV2Controller(
            AssetV2OpeningService openings,
            AssetV2DocumentService documents,
            AssetV2PeriodService periods,
            AssetV2InventoryService inventories,
            AssetV2ReportService reports,
            AssetV2AcquisitionService acquisitions,
            IAssetV2Store store,
            IAccountSetMemberRepository members)
        {
            _openings = openings;
            _documents = documents;
            _periods = periods;
            _inventories = inventories;
            _reports = reports;
            _acquisitions = acquisitions;
            _store = store;
            _members = members;
        }

        private Guid ActorId
        {
            get
            {
                var raw = User.FindFirstValue(JwtRegisteredClaimNames.Sub);
                return Guid.TryParse(raw, out var id) ? id : Guid.Empty;
            }
        }

        private string? IdempotencyKey =>
            Request.Headers.TryGetValue("Idempotency-Key", out var value)
                ? value.FirstOrDefault()
                : null;

        // —— 工作台 ——

        [HttpGet("workbench")]
        [RequirePermission("assets.view")]
        [ProducesResponseType(typeof(FaV2WorkbenchDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetWorkbench(Guid accountSetId, [FromQuery] int period, CancellationToken ct)
            => await ExecuteAsync(() => _openings.GetWorkbenchAsync(accountSetId, period, ct));

        [HttpGet("cards")]
        [RequirePermission("assets.view")]
        [ProducesResponseType(typeof(FaV2CardListDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetCards(Guid accountSetId, [FromQuery] int period, [FromQuery] string? keyword,
            [FromQuery] string? dept, [FromQuery] int? attr, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default)
            => await ExecuteAsync(() => _periods.GetCardsAsync(accountSetId, period, keyword, dept, attr, page, pageSize, ct));

        [HttpGet("cards/{cardId:guid}")]
        [RequirePermission("assets.view")]
        [ProducesResponseType(typeof(FaV2CardDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetCard(Guid accountSetId, Guid cardId, [FromQuery] int period, CancellationToken ct)
            => await ExecuteAsync(() => _periods.GetCardAsync(accountSetId, cardId, period, ct));

        /// <summary>日常新增（购入建卡）：单事务原子建卡 + 已生效购入单据 + 需制证流水。幂等经 Idempotency-Key。</summary>
        [HttpPost("cards")]
        [RequirePermission("assets.edit")]
        [ProducesResponseType(typeof(FaV2AcquiredAssetDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> AcquireCard(Guid accountSetId, [FromBody] FaV2AcquireAssetRequest request, CancellationToken ct)
        {
            var denied = await DemandAllAsync(accountSetId, ct, "assets.edit", "accounts.view");
            if (denied is not null) return denied;
            return await ExecuteAsync(() => _acquisitions.AcquireAsync(accountSetId, request, ActorId, IdempotencyKey, ct));
        }

        // —— 期初向导 ——

        [HttpGet("openings/preview")]
        [RequirePermission("assets.configure")]
        [ProducesResponseType(typeof(FaV2OpeningPreviewDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetOpeningPreview(Guid accountSetId, [FromQuery] int? startPeriod, CancellationToken ct)
        {
            var denied = await DemandAllAsync(accountSetId, ct, "assets.configure", "accounts.view");
            if (denied is not null) return denied;
            return await ExecuteAsync(() => _openings.GetOpeningPreviewAsync(accountSetId,
                new FaV2OpeningPreviewRequest(startPeriod), ct));
        }

        /// <summary>带自定义科目映射的只读期初预览：返回按当前映射重算的逐项差额，不落库。</summary>
        [HttpPost("openings/preview")]
        [RequirePermission("assets.configure")]
        [ProducesResponseType(typeof(FaV2OpeningPreviewDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> PreviewOpeningWithMappings(Guid accountSetId,
            [FromBody] FaV2OpeningPreviewRequest request, CancellationToken ct)
        {
            var denied = await DemandAllAsync(accountSetId, ct, "assets.configure", "accounts.view");
            if (denied is not null) return denied;
            return await ExecuteAsync(() => _openings.GetOpeningPreviewAsync(accountSetId, request, ct));
        }

        [HttpPost("openings/import-preview")]
        [RequirePermission("assets.import")]
        [ProducesResponseType(typeof(FaV2ImportPreviewDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> ImportOpeningPreview(Guid accountSetId, [FromBody] FaV2ImportPreviewRequest request, CancellationToken ct)
        {
            var denied = await DemandAllAsync(accountSetId, ct, "assets.configure", "accounts.view", "assets.import");
            if (denied is not null) return denied;
            return await ExecuteAsync(() => _openings.ImportPreviewAsync(accountSetId, request, ct));
        }

        /// <summary>下载期初导入 Excel 模板（表头与导出/回导共用）。</summary>
        [HttpGet("openings/template")]
        [RequirePermission("assets.import")]
        public async Task<IActionResult> DownloadOpeningTemplate(Guid accountSetId, CancellationToken ct)
        {
            var denied = await DemandAllAsync(accountSetId, ct, "assets.configure", "accounts.view", "assets.import");
            if (denied is not null) return denied;
            var bytes = await _openings.BuildOpeningTemplateAsync(accountSetId, ct);
            return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "资产初始化导入模板.xlsx");
        }

        /// <summary>导出当前草稿卡片为 Excel，可用作批量修改的回导文件。</summary>
        [HttpGet("openings/export")]
        [RequirePermission("assets.view")]
        public async Task<IActionResult> ExportOpeningCards(Guid accountSetId, [FromQuery] Guid? batchId, CancellationToken ct)
        {
            var denied = await DemandAllAsync(accountSetId, ct, "assets.configure", "accounts.view", "assets.export");
            if (denied is not null) return denied;
            var bytes = await _openings.ExportOpeningCardsAsync(accountSetId, batchId, ct);
            return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "资产期初卡片.xlsx");
        }

        /// <summary>上传期初 Excel 做导入预检（只分类、不写库），确认后由前端并入草稿统一保存。</summary>
        [HttpPost("openings/import")]
        [RequirePermission("assets.import")]
        [RequestSizeLimit(10 * 1024 * 1024)]
        [ProducesResponseType(typeof(FaV2ImportPreviewDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> ImportOpeningFile(Guid accountSetId, IFormFile? file,
            [FromQuery] Guid? batchId, [FromQuery] long? expectedRevision,
            [FromQuery] int? startPeriod, CancellationToken ct)
        {
            var denied = await DemandAllAsync(accountSetId, ct, "assets.configure", "accounts.view", "assets.import");
            if (denied is not null) return denied;
            if (file is null || file.Length == 0)
            {
                return BadRequest(new { message = "请选择要导入的 Excel 文件。" });
            }

            if (file.Length > 10 * 1024 * 1024)
            {
                return BadRequest(new { message = "文件过大，请控制在 10MB 以内。" });
            }

            await using var stream = file.OpenReadStream();
            return await ExecuteAsync(() => _openings.ImportFilePreviewAsync(accountSetId, stream,
                batchId, expectedRevision, startPeriod ?? 0, ct));
        }

        [HttpPut("openings/draft")]
        [RequirePermission("assets.configure")]
        [ProducesResponseType(typeof(FaV2OpeningDraftDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> SaveOpeningDraft(Guid accountSetId, [FromBody] FaV2SaveOpeningDraftRequest request, CancellationToken ct)
        {
            var denied = await DemandAllAsync(accountSetId, ct, "assets.configure", "accounts.view");
            if (denied is not null) return denied;
            if (request.Cards.Any(c => c.ExcelRow > 0))
            {
                var deniedImport = await DemandAllAsync(accountSetId, ct, "assets.import");
                if (deniedImport is not null) return deniedImport;
            }

            return await ExecuteAsync(() => _openings.SaveOpeningDraftAsync(accountSetId, request, ActorId, IdempotencyKey, ct));
        }

        [HttpPost("openings/validate")]
        [RequirePermission("assets.configure")]
        [ProducesResponseType(typeof(FaV2OpeningValidateDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> ValidateOpening(Guid accountSetId, [FromBody] FaV2OpeningValidateRequest request, CancellationToken ct)
        {
            var denied = await DemandAllAsync(accountSetId, ct, "assets.configure", "accounts.view");
            if (denied is not null) return denied;
            return await ExecuteAsync(() => _openings.ValidateAsync(accountSetId, request, ct));
        }

        [HttpPost("openings/gl-preview")]
        [RequirePermission("assets.configure")]
        [ProducesResponseType(typeof(FaV2GlPreviewDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> GlPreview(Guid accountSetId, [FromQuery] Guid batchId, [FromQuery] long revision, CancellationToken ct)
        {
            var denied = await DemandAllAsync(accountSetId, ct, "assets.configure", "accounts.view");
            if (denied is not null) return denied;
            return await ExecuteAsync(() => _openings.GlPreviewAsync(accountSetId, batchId, revision, ActorId, ct));
        }

        [HttpPost("openings/gl-apply")]
        [RequirePermission("assets.configure")]
        [ProducesResponseType(typeof(FaV2GlApplyDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> GlApply(Guid accountSetId, [FromBody] FaV2GlApplyRequest request, CancellationToken ct)
        {
            var denied = await DemandAllAsync(accountSetId, ct, "assets.configure", "accounts.view", "accounts.edit");
            if (denied is not null) return denied;
            return await ExecuteAsync(() => _openings.GlApplyAsync(accountSetId, request, ActorId, IdempotencyKey, ct));
        }

        [HttpPost("openings/activate")]
        [RequirePermission("assets.configure")]
        [ProducesResponseType(typeof(FaV2OpeningActivateDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> ActivateOpening(Guid accountSetId, [FromBody] FaV2OpeningActivateRequest request, CancellationToken ct)
        {
            var denied = await DemandAllAsync(accountSetId, ct, "assets.configure", "accounts.view");
            if (denied is not null) return denied;
            return await ExecuteAsync(() => _openings.ActivateAsync(accountSetId, request, ActorId, IdempotencyKey, ct));
        }

        [HttpPost("openings/reopen")]
        [RequirePermission("assets.reverse")]
        [ProducesResponseType(typeof(FaV2MessageDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> ReopenOpening(Guid accountSetId, [FromBody] FaV2OpeningReopenRequest request, CancellationToken ct)
        {
            var denied = await DemandAllAsync(accountSetId, ct, "assets.reverse", "accounts.view");
            if (denied is not null) return denied;
            return await ExecuteAsync(async () =>
            {
                await _openings.ReopenAsync(accountSetId, request, ActorId, ct);
                return new FaV2MessageDto("已撤销资产启用，总账期初保持不变。");
            });
        }

        // —— 业务单据 ——

        [HttpGet("documents")]
        [RequirePermission("assets.view")]
        [ProducesResponseType(typeof(FaV2DocumentListDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetDocuments(Guid accountSetId, [FromQuery] int? period, [FromQuery] int? kind, [FromQuery] int pageSize = 50, CancellationToken ct = default)
            => await ExecuteAsync(async () =>
            {
                var query = _store.Query<FaDocument>().AsNoTracking()
                    .Where(d => d.AccountSetId == accountSetId);
                if (period.HasValue) query = query.Where(d => d.Period == period.Value);
                if (kind.HasValue) query = query.Where(d => (int)d.Kind == kind.Value);
                var items = await query.OrderByDescending(d => d.CreatedAt).Take(Math.Clamp(pageSize, 1, 200))
                    .Select(d => new FaV2DocumentDto(d.Id, d.DocNo, (int)d.Kind, (int)d.Status, d.Period, 0, 0m))
                    .ToListAsync(ct);

                // 行数与影响金额在数据库端按单据聚合下推，避免拉全量明细到内存再分组。
                var ids = items.Select(d => d.Id).ToList();
                var stats = await _store.Query<FaDocumentLine>().AsNoTracking()
                    .Where(l => l.AccountSetId == accountSetId && ids.Contains(l.DocumentId))
                    .GroupBy(l => l.DocumentId)
                    .Select(g => new { DocumentId = g.Key, LineCount = g.Count(), Impact = g.Sum(x => x.CostDelta) })
                    .ToDictionaryAsync(x => x.DocumentId, ct);

                var result = items.Select(d => stats.TryGetValue(d.Id, out var s)
                    ? d with { LineCount = s.LineCount, ImpactAmount = s.Impact }
                    : d).ToList();
                return new FaV2DocumentListDto(result, result.Count);
            });

        [HttpPost("documents")]
        [RequirePermission("assets.edit")]
        [ProducesResponseType(typeof(FaV2DocumentDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> CreateDocument(Guid accountSetId, [FromBody] FaV2CreateDocumentRequest request, CancellationToken ct)
        {
            if ((FaDocumentKind)request.Kind == FaDocumentKind.ValueAdjust)
            {
                var denied = await DemandAllAsync(accountSetId, ct, "assets.adjust");
                if (denied is not null) return denied;
            }

            return await ExecuteAsync(() => _documents.CreateDocumentAsync(accountSetId, request, ActorId, IdempotencyKey, ct));
        }

        [HttpPost("documents/{documentId:guid}/apply")]
        [RequirePermission("assets.edit")]
        [ProducesResponseType(typeof(FaV2DocumentDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> ApplyDocument(Guid accountSetId, Guid documentId, [FromQuery] long? expectedRevision, CancellationToken ct)
            => await ExecuteAsync(() => _documents.ApplyDocumentAsync(accountSetId, documentId, expectedRevision, ActorId, ct));

        [HttpPost("documents/{documentId:guid}/withdraw")]
        [RequirePermission("assets.edit")]
        [ProducesResponseType(typeof(FaV2MessageDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> WithdrawDocument(Guid accountSetId, Guid documentId, CancellationToken ct)
            => await ExecuteAsync(async () =>
            {
                await _documents.WithdrawDocumentAsync(accountSetId, documentId, ActorId, ct);
                return new FaV2MessageDto("单据已撤回为草稿。");
            });

        [HttpPost("documents/{documentId:guid}/reverse")]
        [RequirePermission("assets.reverse")]
        [ProducesResponseType(typeof(FaV2MessageDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> ReverseDocument(Guid accountSetId, Guid documentId, [FromBody] FaV2ReverseReasonRequest request, CancellationToken ct)
            => await ExecuteAsync(async () =>
            {
                await _documents.ReverseDocumentAsync(accountSetId, documentId, request.Reason, ActorId, ct);
                return new FaV2MessageDto("单据已冲销。");
            });

        // —— 期间计提与封存 ——

        [HttpPut("periods/{period:int}/workloads")]
        [RequirePermission("assets.edit")]
        [ProducesResponseType(typeof(FaV2WorkloadsDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> SaveWorkloads(Guid accountSetId, int period, [FromBody] FaV2SaveWorkloadsRequest request, CancellationToken ct)
            => await ExecuteAsync(() => _periods.SaveWorkloadsAsync(accountSetId, request with { Period = period }, ActorId, ct));

        [HttpGet("periods/{period:int}")]
        [RequirePermission("assets.view")]
        [ProducesResponseType(typeof(FaV2PeriodStateDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetPeriodState(Guid accountSetId, int period, CancellationToken ct)
            => await ExecuteAsync(() => _periods.GetPeriodStateAsync(accountSetId, period, ct));

        [HttpGet("periods/{period:int}/preview")]
        [RequirePermission("assets.view")]
        [ProducesResponseType(typeof(FaV2PeriodPreviewDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> PreviewPeriod(Guid accountSetId, int period, CancellationToken ct)
            => await ExecuteAsync(() => _periods.PreviewPeriodAsync(accountSetId, period, ct));

        [HttpPost("periods/{period:int}/confirm")]
        [RequirePermission("assets.calculate")]
        [ProducesResponseType(typeof(FaV2PeriodConfirmDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> ConfirmPeriod(Guid accountSetId, int period, [FromBody] FaV2PeriodConfirmRequest request, CancellationToken ct)
            => await ExecuteAsync(() => _periods.ConfirmPeriodAsync(accountSetId, request with { Period = period }, ActorId, IdempotencyKey, ct));

        [HttpPost("periods/{period:int}/undo")]
        [RequirePermission("assets.reverse")]
        [ProducesResponseType(typeof(FaV2MessageDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> UndoPeriod(Guid accountSetId, int period, [FromBody] FaV2PeriodUndoRequest request, CancellationToken ct)
            => await ExecuteAsync(async () =>
            {
                await _periods.UndoPeriodAsync(accountSetId, request with { Period = period }, ActorId, ct);
                return new FaV2MessageDto("计提批次已撤销，期间恢复开放。");
            });

        [HttpPost("periods/{period:int}/seal")]
        [RequirePermission("assets.seal")]
        [ProducesResponseType(typeof(FaV2MessageDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> SealPeriod(Guid accountSetId, int period, [FromBody] FaV2PeriodSealRequest? request, CancellationToken ct)
            => await ExecuteAsync(async () =>
            {
                await _periods.SealPeriodAsync(accountSetId, new FaV2PeriodSealRequest(period, request?.Reason), ActorId, ct);
                return new FaV2MessageDto("期间已封存。");
            });

        [HttpPost("periods/{period:int}/unseal")]
        [RequirePermission("assets.unseal")]
        [ProducesResponseType(typeof(FaV2MessageDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> UnsealPeriod(Guid accountSetId, int period, CancellationToken ct)
            => await ExecuteAsync(async () =>
            {
                await _periods.UnsealPeriodAsync(accountSetId, period, ActorId, ct);
                return new FaV2MessageDto("期间已解封。");
            });

        [HttpGet("periods/{period:int}/reconciliation")]
        [RequirePermission("assets.view")]
        [ProducesResponseType(typeof(FaV2ReconciliationDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetReconciliation(Guid accountSetId, int period, CancellationToken ct)
            => await ExecuteAsync(() => _periods.GetReconciliationAsync(accountSetId, period, ct));

        // —— 制证 ——

        [HttpGet("postings/preview")]
        [RequirePermission("assets.view")]
        [ProducesResponseType(typeof(FaV2PostingPreviewDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> PreviewPostings(Guid accountSetId, [FromQuery] int period, CancellationToken ct)
        {
            var denied = await DemandAllAsync(accountSetId, ct, "assets.view", "vouchers.view");
            if (denied is not null) return denied;
            return await ExecuteAsync(() => _periods.PreviewPostingsAsync(accountSetId, period, ct));
        }

        [HttpPost("postings/generate")]
        [RequirePermission("assets.post")]
        [ProducesResponseType(typeof(FaV2GeneratePostingDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> GeneratePostings(Guid accountSetId, [FromBody] FaV2GeneratePostingRequest request, CancellationToken ct)
        {
            var denied = await DemandAllAsync(accountSetId, ct, "assets.post", "vouchers.edit");
            if (denied is not null) return denied;
            return await ExecuteAsync(() => _periods.GeneratePostingsAsync(accountSetId, request, ActorId, IdempotencyKey, ct));
        }

        [HttpPost("postings/{postingId:guid}/reverse")]
        [RequirePermission("assets.reverse")]
        [ProducesResponseType(typeof(FaV2MessageDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> ReversePosting(Guid accountSetId, Guid postingId, CancellationToken ct)
        {
            var denied = await DemandAllAsync(accountSetId, ct, "assets.reverse", "vouchers.unpost", "vouchers.delete");
            if (denied is not null) return denied;
            return await ExecuteAsync(async () =>
            {
                await _periods.ReversePostingAsync(accountSetId, postingId, ActorId, ct);
                return new FaV2MessageDto("凭证关联已撤销。");
            });
        }

        // —— 盘点 ——

        [HttpGet("inventories")]
        [RequirePermission("assets.view")]
        [ProducesResponseType(typeof(FaV2InventoryListDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetInventories(Guid accountSetId, [FromQuery] int? period, [FromQuery] int? status,
            [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default)
            => await ExecuteAsync(() => _inventories.ListAsync(accountSetId, period, status, page, pageSize, ct));

        [HttpPost("inventories")]
        [RequirePermission("assets.count")]
        [ProducesResponseType(typeof(FaV2InventoryDetailDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> CreateInventory(Guid accountSetId, [FromBody] FaV2InventoryCreateRequest request,
            CancellationToken ct)
            => await ExecuteAsync(() => _inventories.CreateAsync(accountSetId, request, ActorId, ct));

        [HttpGet("inventories/{inventoryId:guid}")]
        [RequirePermission("assets.view")]
        [ProducesResponseType(typeof(FaV2InventoryDetailDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetInventory(Guid accountSetId, Guid inventoryId, CancellationToken ct)
            => await ExecuteAsync(() => _inventories.GetAsync(accountSetId, inventoryId, ct));

        [HttpPost("inventories/{inventoryId:guid}/lines")]
        [RequirePermission("assets.count")]
        [ProducesResponseType(typeof(FaV2InventoryLineDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> AddInventoryGainLine(Guid accountSetId, Guid inventoryId,
            [FromBody] FaV2InventoryGainLineRequest request, CancellationToken ct)
            => await ExecuteAsync(() => _inventories.AddGainLineAsync(accountSetId, inventoryId, request, ct));

        [HttpPut("inventories/{inventoryId:guid}/lines/{lineId:guid}")]
        [RequirePermission("assets.count")]
        [ProducesResponseType(typeof(FaV2InventoryLineDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> RecordInventoryLine(Guid accountSetId, Guid inventoryId, Guid lineId,
            [FromBody] FaV2InventoryRecordLineRequest request, CancellationToken ct)
            => await ExecuteAsync(() => _inventories.RecordLineAsync(accountSetId, inventoryId, lineId, request, ct));

        [HttpPost("inventories/{inventoryId:guid}/review")]
        [RequirePermission("assets.review")]
        [ProducesResponseType(typeof(FaV2InventoryDetailDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> ReviewInventory(Guid accountSetId, Guid inventoryId,
            [FromBody] FaV2InventoryReviewRequest request, CancellationToken ct)
            => await ExecuteAsync(() => _inventories.ReviewAsync(accountSetId, inventoryId, request, ActorId, ct));

        [HttpPost("inventories/{inventoryId:guid}/resolve")]
        [RequirePermission("assets.review")]
        [ProducesResponseType(typeof(FaV2InventoryResolveDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> ResolveInventoryLine(Guid accountSetId, Guid inventoryId,
            [FromBody] FaV2InventoryResolveRequest request, CancellationToken ct)
        {
            if (request.LineId == Guid.Empty)
            {
                return Problem(title: "必须指定盘点明细行。", statusCode: 400, type: null,
                    extensions: new Dictionary<string, object?> { ["code"] = "ASSET_INVENTORY_LINE_REQUIRED" });
            }

            if (!string.Equals(request.Handling, "confirm", StringComparison.OrdinalIgnoreCase))
            {
                var denied = await DemandAllAsync(accountSetId, ct, "assets.review", "assets.edit");
                if (denied is not null) return denied;
            }

            return await ExecuteAsync(() => _inventories.ResolveAsync(accountSetId, inventoryId,
                request.LineId, request, ActorId, ct));
        }

        [HttpPost("inventories/{inventoryId:guid}/complete")]
        [RequirePermission("assets.review")]
        [ProducesResponseType(typeof(FaV2InventoryDetailDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> CompleteInventory(Guid accountSetId, Guid inventoryId, CancellationToken ct)
            => await ExecuteAsync(() => _inventories.CompleteAsync(accountSetId, inventoryId, ActorId, ct));

        // —— 报表下钻 ——

        [HttpGet("reports/{kind}")]
        [RequirePermission("assets.view")]
        [ProducesResponseType(typeof(FaV2ReportDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetReport(Guid accountSetId, string kind,
            [FromQuery] int fromPeriod, [FromQuery] int toPeriod,
            [FromQuery] string? dept, [FromQuery] Guid? accountId, CancellationToken ct)
            => await ExecuteAsync(() => _reports.GetReportAsync(accountSetId, kind, fromPeriod, toPeriod, dept, accountId, ct));

        // —— 辅助 ——

        private async Task<IActionResult?> DemandAllAsync(Guid accountSetId, CancellationToken ct, params string[] keys)
        {
            var userId = User.FindFirstValue(JwtRegisteredClaimNames.Sub);
            var access = await _members.GetAccessAsync(accountSetId, userId ?? string.Empty,
                User.FindFirstValue("phone"), ct);
            if (access is null)
            {
                return StatusCode(403, new { message = "无权访问该账套。" });
            }

            var effective = RolePermissionCatalog.ExpandDependencies(access.Permissions).ToHashSet(StringComparer.Ordinal);
            if (keys.All(effective.Contains))
            {
                return null;
            }

            var missing = keys.Where(k => !effective.Contains(k)).Select(k =>
            {
                var parts = k.Split('.', 2);
                var module = RolePermissionCatalog.Modules.FirstOrDefault(m => m.Key == parts[0]);
                return module is null ? k : $"{module.Name}·{module.Actions.FirstOrDefault(a => a.Key == parts[1])?.Name ?? parts[1]}";
            });
            return StatusCode(403, new { message = $"该操作需要同时具备权限：{string.Join("、", missing)}。" });
        }

        private async Task<IActionResult> ExecuteAsync<T>(Func<Task<T>> action)
        {
            try
            {
                return Ok(await action());
            }
            catch (FaV2Exception ex)
            {
                return Problem(
                    title: ex.Message,
                    statusCode: ex.Status,
                    type: null,
                    extensions: new Dictionary<string, object?>
                    {
                        ["code"] = ex.Code,
                        ["period"] = ex.Period,
                        ["rowErrors"] = ex.RowErrors,
                        ["blockingIds"] = ex.BlockingIds,
                    });
            }
            catch (InvalidOperationException ex)
            {
                return Problem(title: ex.Message, statusCode: 400, type: null,
                    extensions: new Dictionary<string, object?> { ["code"] = "ASSET_V2_BUSINESS" });
            }
            catch (ArgumentException ex)
            {
                return Problem(title: ex.Message, statusCode: 400, type: null,
                    extensions: new Dictionary<string, object?> { ["code"] = "ASSET_V2_BUSINESS" });
            }
        }
    }

    /// <summary>冲销 / 撤销类动作的原因请求。</summary>
    public sealed record FaV2ReverseReasonRequest(string Reason);

    /// <summary>只回执消息的写操作结果。</summary>
    public sealed record FaV2MessageDto(string Message);

    /// <summary>单据分页列表。</summary>
    public sealed record FaV2DocumentListDto(IReadOnlyList<FaV2DocumentDto> Items, int Total);
}
