using System.IO;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MiniExcelLibs;
using Microsoft.EntityFrameworkCore;
using NPOI.SS.UserModel;
using NPOI.XSSF.UserModel;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Assist.Domain;
using YunCai.Modules.FixedAssets.Domain;
using YunCai.Modules.Identity.Domain;
using YunCai.Modules.Identity.Infrastructure;
using YunCai.SharedKernel.Infrastructure.Data;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Api;

/// <summary>
/// 资产重构 v2 的 HTTP 端到端回归：期初只读取数与导入预检、草稿核对、启用与撤销、
/// 期间计提/撤销/封存、自动凭证生成与撤销、单据幂等与账套隔离、权限校验。
/// </summary>
public sealed class AssetV2ApiTests : IDisposable
{
    private readonly ApiTestFactory _factory = new();
    private readonly HttpClient _client;
    private readonly Guid _accountSetId;
    private readonly Guid _costAccountId;
    private readonly Guid _accumAccountId;
    private readonly Guid _impairAccountId;
    private readonly Guid _clearingAccountId;
    private readonly Guid _expenseAccountId;
    private readonly Guid _categoryId;
    private readonly int _startPeriod;

    public AssetV2ApiTests()
    {
        _client = _factory.CreateAuthenticatedClient();
        using var db = _factory.NewContext();
        var accountSet = db.AccountSets.Single(s => s.Name == "默认账套");
        _accountSetId = accountSet.Id;
        _startPeriod = accountSet.StartYear * 100 + accountSet.StartMonth;

        _costAccountId = AddAccount(db, _accountSetId, "160101", "固定资产", AccountCategory.Asset, BalanceDirection.Debit, 10000m);
        _accumAccountId = AddAccount(db, _accountSetId, "160201", "累计折旧", AccountCategory.Asset, BalanceDirection.Credit);
        _impairAccountId = AddAccount(db, _accountSetId, "160301", "固定资产减值准备", AccountCategory.Asset, BalanceDirection.Credit);
        _clearingAccountId = AddAccount(db, _accountSetId, "160601", "固定资产清理", AccountCategory.Asset, BalanceDirection.Debit);
        _expenseAccountId = AddAccount(db, _accountSetId, "660201", "折旧费", AccountCategory.ProfitAndLoss, BalanceDirection.Debit);
        AddAccount(db, _accountSetId, "400101", "实收资本", AccountCategory.Equity, BalanceDirection.Credit, 10000m);

        var category = FixedAssetCategory.Create(_accountSetId, "01", "电子设备",
            DepreciationMethod.StraightLine, FixedAssetAttr.Fixed, _costAccountId, 60, 0m);
        db.FixedAssetCategories.Add(category);
        db.SaveChanges();
        _categoryId = category.Id;
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    private static Guid AddAccount(
        AppDbContext db, Guid accountSetId, string code, string name, AccountCategory category,
        BalanceDirection direction, decimal opening = 0m)
    {
        var account = Account.CreateRoot(accountSetId, code, name, category, direction);
        if (opening != 0m) account.SetOpeningBalance(opening);
        db.Accounts.Add(account);
        db.SaveChanges();
        return account.Id;
    }

    private string Base => $"/accountsets/{_accountSetId}/fixedassets/v2";

    private static async Task<JsonElement> ReadOkAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK,
            $"HTTP {(int)response.StatusCode} {response.RequestMessage?.RequestUri}: {text}");
        using var doc = JsonDocument.Parse(text);
        return doc.RootElement.Clone();
    }

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client, HttpMethod method, string url, object? body = null, string? idempotencyKey = null)
    {
        var request = new HttpRequestMessage(method, url);
        if (body is not null) request.Content = JsonContent.Create(body);
        if (idempotencyKey is not null) request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
        return await client.SendAsync(request);
    }

    private object Card(string code, decimal origin = 10000m, string? startDate = null,
        decimal? ytdCharge = 0m, decimal accumulated = 0m, string? model = null,
        int? acquisitionMethod = null, Guid? vendorAssistItemId = null, string? remark = null) => new
    {
        code,
        name = "测试设备",
        categoryId = _categoryId.ToString(),
        startDate = startDate ?? $"{_startPeriod / 100 - 1}-12-01",
        originValue = origin,
        accumulated,
        impairment = 0m,
        ytdCharge,
        usedMonths = accumulated == origin ? 60 : 0,
        totalMonths = 60,
        residualRate = 0m,
        method = 1,
        debitAccountId = _expenseAccountId.ToString(),
        model,
        acquisitionMethod,
        vendorAssistItemId,
        remark,
    };

    private object[] Mapping() =>
    [
        new { accountId = _costAccountId.ToString(), role = 1, assistKey = "" },
        new { accountId = _accumAccountId.ToString(), role = 2, assistKey = "" },
        new { accountId = _impairAccountId.ToString(), role = 3, assistKey = "" },
    ];

    private async Task<(JsonElement Preview, Guid BatchId, long Revision, string SourceToken)> SaveOpeningDraftAsync(decimal accumulated = 0m)
    {
        var preview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/openings/preview"));
        var draft = await ReadOkAsync(await SendAsync(_client, HttpMethod.Put, $"{Base}/openings/draft", new
        {
            startPeriod = _startPeriod,
            expectedRevision = 0L,
            sourceToken = preview.GetProperty("sourceToken").GetString(),
            mappings = Mapping(),
            cards = new[] { Card("FA-V2-001", accumulated: accumulated) },
            noAssets = false,
        }, "test-draft-key"));
        return (preview, draft.GetProperty("batchId").GetGuid(), draft.GetProperty("revision").GetInt64(),
            preview.GetProperty("sourceToken").GetString()!);
    }

    private async Task<JsonElement> ActivateWithOneCardAsync(string key = "test-activate-key", decimal accumulated = 0m)
    {
        var (_, batchId, revision, sourceToken) = await SaveOpeningDraftAsync(accumulated);
        return await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/openings/activate", new
        {
            batchId, revision, sourceToken, noAssets = false,
        }, key));
    }

    [Fact]
    public async Task DailyAcquisition_ValidV2Request_CreatesCardAndPostingSourceOnce()
    {
        await ActivateWithOneCardAsync();
        Guid vendorId;
        using (var db = _factory.NewContext())
        {
            var vendor = AssistItem.Create(_accountSetId, AssistType.Vendor, "V001", "测试供应商");
            db.AssistItems.Add(vendor);
            db.SaveChanges();
            vendorId = vendor.Id;
        }
        var request = new
        {
            categoryId = _categoryId,
            name = "测试新设备",
            startDate = $"{_startPeriod / 100}-01-18",
            originValue = 2400m,
            counterAccountId = _clearingAccountId,
            accumAccountId = _accumAccountId,
            expenseAccountId = _expenseAccountId,
            disposalAccountId = _clearingAccountId,
            vendorAssistItemId = vendorId,
            acquisitionMethod = 1,
            remark = "验收入库",
        };
        var created = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/cards", request, "daily-acquisition"));
        var repeated = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/cards", request, "daily-acquisition"));
        var assetId = created.GetProperty("assetId").GetGuid();
        Assert.Equal(assetId, repeated.GetProperty("assetId").GetGuid());
        var card = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/cards/{assetId}?period={_startPeriod}"));
        Assert.Equal(2400m, card.GetProperty("originValue").GetDecimal());
        using (var db = _factory.NewContext())
        {
            var asset = db.FixedAssets.Single(item => item.Id == assetId);
            Assert.Equal(vendorId, asset.VendorAssistItemId);
            Assert.Equal("验收入库", asset.Remark);
            Assert.NotNull(asset.RecordedAt);
            Assert.Single(db.FaDocuments.Where(doc => doc.Kind == FaDocumentKind.Purchase));
            Assert.Empty(db.Vouchers);
        }
        var preview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/periods/{_startPeriod}/preview"));
        var line = preview.GetProperty("lines").EnumerateArray().Single(item => item.GetProperty("assetId").GetGuid() == assetId);
        Assert.Equal(2400m, line.GetProperty("closingCost").GetDecimal());
        Assert.Equal(0m, line.GetProperty("charge").GetDecimal());
        var disposal = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/documents", new
        {
            kind = 8,
            way = "处置",
            docDate = $"{_startPeriod / 100}-01-20",
            period = _startPeriod,
            reason = "测试处置默认科目",
            lines = new[] { new { assetId, costDelta = -2400m } },
        }, "daily-disposal-default"));
        using (var db = _factory.NewContext())
        {
            var disposalId = disposal.GetProperty("id").GetGuid();
            Assert.Equal(_clearingAccountId, db.FaDocumentLines.Single(row => row.DocumentId == disposalId).CounterAccountId);
        }
        await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/periods/{_startPeriod}/confirm", new
        {
            period = _startPeriod,
            inputRevision = preview.GetProperty("inputRevision").GetInt64(),
        }, "daily-calc"));
        var postings = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/postings/preview?period={_startPeriod}"));
        Assert.Contains(postings.GetProperty("sources").EnumerateArray(), source =>
            source.GetProperty("assetId").GetGuid() == assetId
            && source.GetProperty("accountId").GetGuid() == _clearingAccountId
            && source.GetProperty("side").GetInt32() == 2
            && source.GetProperty("amount").GetDecimal() == 2400m);
    }

    [Fact]
    public async Task DailyAcquisition_ChargeInCurrentPeriod_ChargesInStartMonth()
    {
        await ActivateWithOneCardAsync();
        // 固定资产显式选择「录入当期是否折旧 = 是」：2400 ÷ 60 = 40，录入当期即计提。
        var fixedRequest = new
        {
            categoryId = _categoryId,
            name = "当期计提设备",
            startDate = $"{_startPeriod / 100}-01-18",
            originValue = 2400m,
            counterAccountId = _clearingAccountId,
            accumAccountId = _accumAccountId,
            expenseAccountId = _expenseAccountId,
            disposalAccountId = _clearingAccountId,
            chargeInCurrentPeriod = true,
        };
        var created = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/cards", fixedRequest, "daily-acquisition-current"));
        var assetId = created.GetProperty("assetId").GetGuid();
        var preview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/periods/{_startPeriod}/preview"));
        var line = preview.GetProperty("lines").EnumerateArray().Single(item => item.GetProperty("assetId").GetGuid() == assetId);
        Assert.Equal(40m, line.GetProperty("charge").GetDecimal());

        // 未显式指定时按资产属性取默认：无形资产当期开始摊销。
        Guid intangibleCategoryId;
        using (var db = _factory.NewContext())
        {
            var category = FixedAssetCategory.Create(_accountSetId, "02", "软件著作权",
                DepreciationMethod.StraightLine, FixedAssetAttr.Intangible, _costAccountId, 24, 0m);
            db.FixedAssetCategories.Add(category);
            db.SaveChanges();
            intangibleCategoryId = category.Id;
        }
        var intangible = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/cards", new
        {
            categoryId = intangibleCategoryId,
            name = "测试软件",
            startDate = $"{_startPeriod / 100}-01-18",
            originValue = 1200m,
            counterAccountId = _clearingAccountId,
            costAccountId = _costAccountId,
            accumAccountId = _accumAccountId,
            expenseAccountId = _expenseAccountId,
        }, "daily-acquisition-intangible"));
        var intangibleId = intangible.GetProperty("assetId").GetGuid();
        var afterIntangible = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/periods/{_startPeriod}/preview"));
        var intangibleLine = afterIntangible.GetProperty("lines").EnumerateArray()
            .Single(item => item.GetProperty("assetId").GetGuid() == intangibleId);
        Assert.Equal(50m, intangibleLine.GetProperty("charge").GetDecimal());
    }

    [Fact]
    public async Task AssetAttachments_SameFileRetryAndWrongParent_ReturnOneFileAndIsolatedBytes()
    {
        await ActivateWithOneCardAsync();
        Guid assetId;
        using (var db = _factory.NewContext())
            assetId = db.FixedAssets.Single().Id;
        var root = $"/accountsets/{_accountSetId}/fixedassets/cards";
        var url = $"{root}/{assetId}/attachments";
        var bytes = new byte[] { 1, 5, 9 };

        async Task<JsonElement> UploadAsync()
        {
            using var request = new MultipartFormDataContent();
            request.Add(new ByteArrayContent(bytes), "file", "receipt.pdf");
            return await ReadOkAsync(await _client.PostAsync(url, request));
        }

        var uploaded = await UploadAsync();
        var repeated = await UploadAsync();
        var attachmentId = uploaded.GetProperty("id").GetGuid();
        Assert.Equal(attachmentId, repeated.GetProperty("id").GetGuid());
        var list = await ReadOkAsync(await _client.GetAsync(url));
        Assert.Equal(1, list.GetArrayLength());
        var wrongAsset = await _client.GetAsync($"{root}/{Guid.NewGuid()}/attachments/{attachmentId}");
        Assert.Equal(HttpStatusCode.NotFound, wrongAsset.StatusCode);
        var file = await _client.GetAsync($"{url}/{attachmentId}");
        Assert.Equal("attachment", file.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal(bytes, await file.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"{url}/{attachmentId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"{url}/{attachmentId}")).StatusCode);
    }

    [Fact]
    public async Task OpeningWizard_ReadOnlyDraftImport_ActivateAndReopen_NoVouchersGenerated()
    {
        var workbench = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/workbench?period={_startPeriod}"));
        Assert.False(workbench.GetProperty("openingConfirmed").GetBoolean());

        var preview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/openings/preview"));
        Assert.True(preview.GetProperty("canWriteGl").GetBoolean());
        Assert.False(string.IsNullOrWhiteSpace(preview.GetProperty("sourceToken").GetString()));

        // 导入预检只分类不写库：一条完整、一条缺必填。
        var import = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/openings/import-preview", new
        {
            batchId = (Guid?)null,
            expectedRevision = (long?)0,
            startPeriod = _startPeriod,
            rows = new object[]
            {
                Card("FA-IMP-001"),
                new { code = "FA-IMP-002", name = "缺资料", categoryId = _categoryId.ToString(),
                      startDate = $"{_startPeriod / 100 - 1}-12-01", originValue = 100m, accumulated = 0m,
                      totalMonths = (int?)null, debitAccountId = (string?)null },
            },
        }));
        Assert.Equal(1, import.GetProperty("added").GetInt32());
        Assert.Equal(1, import.GetProperty("incomplete").GetInt32());

        using (var db = _factory.NewContext())
        {
            Assert.Empty(db.FixedAssets);
            Assert.Empty(db.Vouchers);
        }

        var (_, batchId, revision, sourceToken) = await SaveOpeningDraftAsync();
        using (var db = _factory.NewContext())
        {
            Assert.Empty(db.FixedAssets);
            Assert.Empty(db.Vouchers);
            Assert.Equal(revision, db.FaOpeningBatches.Single(b => b.Id == batchId).Revision);
        }

        var validate = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/openings/validate", new
        {
            batchId, revision, sourceToken,
        }));
        Assert.True(validate.GetProperty("ready").GetBoolean());
        Assert.Equal(0m, validate.GetProperty("differenceTotal").GetDecimal());
        Assert.True(validate.GetProperty("firstMonthCharge").GetDecimal() > 0m);

        // 来源令牌过期必须 409。
        var stale = await SendAsync(_client, HttpMethod.Post, $"{Base}/openings/validate", new
        {
            batchId, revision, sourceToken = "stale-token",
        });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        var beforeActivate = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/openings/preview"));
        Assert.Equal(beforeActivate.GetProperty("sourceToken").GetString(), sourceToken);
        Assert.Equal(revision, beforeActivate.GetProperty("revision").GetInt64());
        var activate = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/openings/activate", new
        {
            batchId, revision, sourceToken, noAssets = false,
        }, "test-activate-key"));
        Assert.Equal(10000m, activate.GetProperty("costTotal").GetDecimal());

        using (var db = _factory.NewContext())
        {
            Assert.Single(db.FixedAssets);
            Assert.Single(db.FaOpenings);
            Assert.Single(db.FaBooks);
            Assert.Empty(db.Vouchers);
        }

        // 相同幂等键 + 相同载荷返回原回执。
        var replay = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/openings/activate", new
        {
            batchId, revision, sourceToken, noAssets = false,
        }, "test-activate-key"));
        Assert.Equal(activate.GetProperty("batchId").GetGuid(), replay.GetProperty("batchId").GetGuid());

        // 同键异参必须 409。
        var conflict = await SendAsync(_client, HttpMethod.Post, $"{Base}/openings/activate", new
        {
            batchId, revision, sourceToken, noAssets = true,
        }, "test-activate-key");
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);

        var reopened = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/openings/reopen", new
        {
            batchId, revision, reason = "期初需重新核对",
        }));
        Assert.Contains("总账期初保持不变", reopened.GetProperty("message").GetString());
        using (var db = _factory.NewContext())
        {
            Assert.Equal(FaBookState.Preparing, db.FaBooks.Single().State);
            Assert.Empty(db.FaOpenings.Where(o => o.Active));
            Assert.Empty(db.Vouchers);
        }
    }

    [Fact]
    public async Task PeriodLifecycle_ConfirmUndoSeal_PostingAndReverse()
    {
        await ActivateWithOneCardAsync();
        // 本用例验证次月计提，承接卡首月另有专项用例。
        var period = _startPeriod % 100 == 12 ? (_startPeriod / 100 + 1) * 100 + 1 : _startPeriod + 1;

        var preview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/periods/{period}/preview"));
        Assert.Equal(1, preview.GetProperty("expectedCount").GetInt32());
        Assert.True(preview.GetProperty("totalCharge").GetDecimal() > 0m);
        var inputRevision = preview.GetProperty("inputRevision").GetInt64();

        var staleConfirm = await SendAsync(_client, HttpMethod.Post, $"{Base}/periods/{period}/confirm", new
        {
            period, inputRevision = inputRevision - 1,
        });
        Assert.Equal(HttpStatusCode.Conflict, staleConfirm.StatusCode);

        var confirm = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/periods/{period}/confirm", new
        {
            period, inputRevision,
        }, "test-confirm-key"));
        Assert.Equal(preview.GetProperty("totalCharge").GetDecimal(), confirm.GetProperty("totalCharge").GetDecimal());

        var rec = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/periods/{period}/reconciliation"));
        Assert.Equal(10000m, rec.GetProperty("closingCost").GetDecimal());
        // 计提后、制证前，未制证来源金额应作为一项核对差异出现。
        Assert.True(rec.GetProperty("unpostedAmount").GetDecimal() > 0m);

        var postings = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/postings/preview?period={period}"));
        Assert.NotEmpty(postings.GetProperty("sources").EnumerateArray());
        Assert.Equal(postings.GetProperty("totalDebit").GetDecimal(), postings.GetProperty("totalCredit").GetDecimal());

        var generated = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/postings/generate", new
        {
            period, word = "记", date = $"{period / 100}-01-31",
        }, "test-posting-key"));
        var postingId = generated.GetProperty("postingId").GetGuid();
        Assert.True(generated.GetProperty("sourceCount").GetInt32() > 0);
        using (var db = _factory.NewContext())
        {
            Assert.Single(db.Vouchers.Where(v => v.Status == YunCai.Modules.Vouchers.Domain.VoucherStatus.Posted));
        }
        var postedRec = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/periods/{period}/reconciliation"));
        Assert.Equal(0m, postedRec.GetProperty("unpostedAmount").GetDecimal());
        Assert.Empty(postedRec.GetProperty("differences").EnumerateArray());

        await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/postings/{postingId}/reverse"));
        using (var db = _factory.NewContext())
        {
            Assert.Empty(db.Vouchers.Where(v => v.DeletedAt == null));
        }

        await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/periods/{period}/undo", new
        {
            period, runId = confirm.GetProperty("runId").GetGuid(), reason = "计提结果需重算",
        }));
        // 撤销后期间退回开放，需重新计提才能封存。
        var rePreview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/periods/{period}/preview"));
        await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/periods/{period}/confirm", new
        {
            period, inputRevision = rePreview.GetProperty("inputRevision").GetInt64(),
        }, "test-confirm-again-key"));
        await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/postings/generate", new
        {
            period, word = "记", date = $"{period / 100}-01-31",
        }, "test-posting-again-key"));
        await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/periods/{period}/seal", new { period }));
        var sealedConfirm = await SendAsync(_client, HttpMethod.Post, $"{Base}/periods/{period}/confirm", new
        {
            period, inputRevision = 0L,
        });
        Assert.False(sealedConfirm.IsSuccessStatusCode);
        await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/periods/{period}/unseal"));
    }

    [Fact]
    public async Task Documents_IdempotencyApplyReverse_AndAccountSetIsolation()
    {
        await ActivateWithOneCardAsync();
        Guid assetId;
        using (var db = _factory.NewContext())
        {
            assetId = db.FixedAssets.Single().Id;
        }

        var body = new
        {
            kind = 4,
            way = "业务单据",
            docDate = $"{_startPeriod / 100}-01-15",
            period = _startPeriod,
            reason = "价值调整",
            lines = new object[] { new { assetId, costDelta = 100m } },
        };
        var created = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/documents", body, "test-doc-key"));
        var docNo = created.GetProperty("docNo").GetString();
        var replay = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/documents", body, "test-doc-key"));
        Assert.Equal(docNo, replay.GetProperty("docNo").GetString());

        var different = await SendAsync(_client, HttpMethod.Post, $"{Base}/documents", new
        {
            kind = 4,
            way = "业务单据",
            docDate = $"{_startPeriod / 100}-01-15",
            period = _startPeriod,
            reason = "价值调整-不同参数",
            lines = new object[] { new { assetId, costDelta = 100m } },
        }, "test-doc-key");
        Assert.Equal(HttpStatusCode.Conflict, different.StatusCode);

        var list = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/documents?period={_startPeriod}"));
        Assert.True(list.GetProperty("total").GetInt32() >= 1);

        var docId = created.GetProperty("id").GetGuid();
        var applied = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/documents/{docId}/apply"));
        Assert.Equal(3, applied.GetProperty("status").GetInt32());
        await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/documents/{docId}/reverse", new { reason = "调整有误" }));

        // 不存在的账套必须 404，绝不跨账套读到数据。
        var otherSet = $"/accountsets/{Guid.NewGuid()}/fixedassets/v2/workbench?period={_startPeriod}";
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(_client, HttpMethod.Get, otherSet)).StatusCode);
    }

    [Fact]
    public async Task Workloads_SaveBumpsInputRevision_AndStaleRevisionConflicts()
    {
        await ActivateWithOneCardAsync();
        Guid assetId;
        using (var db = _factory.NewContext())
        {
            assetId = db.FixedAssets.Single().Id;
        }

        var saved = await ReadOkAsync(await SendAsync(_client, HttpMethod.Put,
            $"{Base}/periods/{_startPeriod}/workloads", new
            {
                period = _startPeriod,
                items = new object[] { new { assetId, quantity = 5m, unit = "小时" } },
            }));
        Assert.Equal(5m, saved.GetProperty("items")[0].GetProperty("quantity").GetDecimal());
        var revision = saved.GetProperty("inputRevision").GetInt64();

        var stale = await SendAsync(_client, HttpMethod.Put,
            $"{Base}/periods/{_startPeriod}/workloads", new
            {
                period = _startPeriod,
                inputRevision = revision - 1,
                items = new object[] { new { assetId, quantity = 6m, unit = "小时" } },
            });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
    }

    [Fact]
    public async Task CardsAndPeriodState_ReadOnlyQueries_RespectAccountSetAndPaging()
    {
        await ActivateWithOneCardAsync();
        var cards = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get,
            $"{Base}/cards?period={_startPeriod}&keyword=FA-V2-001&page=1&pageSize=10"));
        Assert.Equal(1, cards.GetProperty("total").GetInt32());
        var card = cards.GetProperty("items")[0];
        var cardId = card.GetProperty("id").GetGuid();
        Assert.Equal("FA-V2-001", card.GetProperty("code").GetString());
        Assert.Equal(60, card.GetProperty("months").GetInt32());

        var single = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get,
            $"{Base}/cards/{cardId}?period={_startPeriod}"));
        Assert.Equal(cardId, single.GetProperty("id").GetGuid());

        var preview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/periods/{_startPeriod}/preview"));
        Assert.True(preview.GetProperty("expectedCount").GetInt32() >= 1);
        var state = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/periods/{_startPeriod}"));
        Assert.Equal(1, state.GetProperty("state").GetInt32());
        Assert.True(state.GetProperty("inputRevision").GetInt64() >= 1);

        var missing = await SendAsync(_client, HttpMethod.Get, $"{Base}/periods/199901");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task LegacyFixedAssetWrites_AreBlockedAfterV2Activation_ReadsStillWork()
    {
        await ActivateWithOneCardAsync();
        var legacyBase = $"/accountsets/{_accountSetId}/fixedassets";

        var write = await SendAsync(_client, HttpMethod.Post, $"{legacyBase}/assets", new
        {
            code = "FA-OLD-001", name = "旧接口建卡", categoryId = _categoryId,
            startDate = $"{_startPeriod / 100}-01-01", originValue = 100m,
        });
        Assert.Equal(HttpStatusCode.Conflict, write.StatusCode);
        var body = await write.Content.ReadAsStringAsync();
        Assert.Contains("ASSET_LEGACY_WRITE_BLOCKED", body);

        var read = await SendAsync(_client, HttpMethod.Get, $"{legacyBase}/categories");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
    }

    [Fact]
    public async Task Closing_BlockedUntilAssetPeriodSealed()
    {
        await ActivateWithOneCardAsync();

        var response = await SendAsync(_client, HttpMethod.Post,
            $"/accountsets/{_accountSetId}/closing/carry-forward", new
            {
                year = _startPeriod / 100,
                month = _startPeriod % 100,
            });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("资产期间", body);
    }

    private async Task SetOpeningAsync(Guid accountId, decimal amount)
    {
        using var db = _factory.NewContext();
        var account = db.Accounts.Single(a => a.Id == accountId);
        account.SetOpeningBalance(amount);
        db.SaveChanges();
    }

    private async Task<(Guid BatchId, long Revision, string SourceToken)> SaveDraftWithAsync(
        object[] mappings, object[] cards, bool noAssets, string key)
    {
        var preview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/openings/preview"));
        var draft = await ReadOkAsync(await SendAsync(_client, HttpMethod.Put, $"{Base}/openings/draft", new
        {
            startPeriod = _startPeriod,
            expectedRevision = 0L,
            sourceToken = preview.GetProperty("sourceToken").GetString(),
            mappings,
            cards,
            noAssets,
        }, key));
        return (draft.GetProperty("batchId").GetGuid(), draft.GetProperty("revision").GetInt64(),
            preview.GetProperty("sourceToken").GetString()!);
    }

    [Fact]
    public async Task GlApply_CreditAccumulationUsesCreditSide_AndTrialSeesPostWriteBalances()
    {
        // 固定资产期初 0，其他科目贷方 14,520；卡片原值 19,200、累计折旧 4,680。
        await SetOpeningAsync(_costAccountId, 0m);
        await SetOpeningAsync(_accumAccountId, 0m);
        await SetOpeningAsync(_impairAccountId, 0m);
        using (var db = _factory.NewContext())
        {
            var equity = db.Accounts.Single(a => a.Code == "400101");
            equity.SetOpeningBalance(14520m);
            db.SaveChanges();
        }

        var (batchId, revision, _) = await SaveDraftWithAsync(Mapping(), new object[]
        {
            new
            {
                code = "FA-GL-001", name = "期初设备", categoryId = _categoryId.ToString(),
                startDate = $"{_startPeriod / 100 - 1}-12-01", originValue = 19200m, accumulated = 4680m,
                impairment = 0m, ytdCharge = 0m, usedMonths = 0, totalMonths = 60,
                residualRate = 0m, method = 1, debitAccountId = _expenseAccountId.ToString(),
            },
        }, false, "gl-direction-draft");

        var glPreview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/openings/gl-preview?batchId={batchId}&revision={revision}"));
        Assert.Equal(19200m, glPreview.GetProperty("trialDebit").GetDecimal());
        Assert.Equal(19200m, glPreview.GetProperty("trialCredit").GetDecimal());
        Assert.Equal(0m, glPreview.GetProperty("trialDifference").GetDecimal());
        var proposals = glPreview.GetProperty("proposals").EnumerateArray().ToList();
        Assert.Contains(proposals, p => p.GetProperty("accountId").GetGuid() == _costAccountId
            && p.GetProperty("action").GetString() == "可写入" && p.GetProperty("targetAmount").GetDecimal() == 19200m);
        Assert.Contains(proposals, p => p.GetProperty("accountId").GetGuid() == _accumAccountId
            && p.GetProperty("action").GetString() == "可写入" && p.GetProperty("targetAmount").GetDecimal() == 4680m);

        var apply = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/openings/gl-apply", new
        {
            batchId,
            revision,
            proposalToken = glPreview.GetProperty("proposalToken").GetString(),
            confirmedAccountIds = new[] { _costAccountId, _accumAccountId },
        }, "gl-direction-apply"));
        Assert.Equal(2, apply.GetProperty("writtenCount").GetInt32());
        Assert.Equal(19200m, apply.GetProperty("trialDebit").GetDecimal());
        Assert.Equal(19200m, apply.GetProperty("trialCredit").GetDecimal());

        var newBatchId = apply.GetProperty("batchId").GetGuid();
        using (var db = _factory.NewContext())
        {
            Assert.Equal(19200m, db.Accounts.Single(a => a.Id == _costAccountId).OpeningBalance);
            Assert.Equal(4680m, db.Accounts.Single(a => a.Id == _accumAccountId).OpeningBalance);
            Assert.Equal(3, db.FaOpeningBalances.Count(b => b.BatchId == newBatchId));
        }

        // 写入成功后新草稿继承映射与核对明细，重新取数仍能逐项核对且差额为零。
        var after = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/openings/preview"));
        Assert.Equal(newBatchId, after.GetProperty("batchId").GetGuid());
        var afterLines = after.GetProperty("lines").EnumerateArray()
            .Where(l => l.GetProperty("scope").GetInt32() == 1).ToList();
        Assert.Contains(afterLines, l => l.GetProperty("role").GetInt32() == 1 && l.GetProperty("difference").GetDecimal() == 0m);
        Assert.Contains(afterLines, l => l.GetProperty("role").GetInt32() == 2 && l.GetProperty("difference").GetDecimal() == 0m);
    }

    [Fact]
    public async Task GlApply_RejectsUnbalancedWrite_WithoutPersisting()
    {
        await SetOpeningAsync(_costAccountId, 0m);
        await SetOpeningAsync(_accumAccountId, 0m);
        await SetOpeningAsync(_impairAccountId, 0m);
        using (var db = _factory.NewContext())
        {
            var equity = db.Accounts.Single(a => a.Code == "400101");
            equity.SetOpeningBalance(0m);
            db.SaveChanges();
        }

        var (batchId, revision, _) = await SaveDraftWithAsync(Mapping(), new object[] { Card("FA-UNBAL-001") }, false,
            "unbalanced-draft");
        var glPreview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/openings/gl-preview?batchId={batchId}&revision={revision}"));
        Assert.Equal(10000m, glPreview.GetProperty("trialDifference").GetDecimal());

        var response = await SendAsync(_client, HttpMethod.Post, $"{Base}/openings/gl-apply", new
        {
            batchId,
            revision,
            proposalToken = glPreview.GetProperty("proposalToken").GetString(),
            confirmedAccountIds = new[] { _costAccountId },
        }, "unbalanced-apply");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("试算不平", body);

        using (var db = _factory.NewContext())
        {
            Assert.Equal(0m, db.Accounts.Single(a => a.Id == _costAccountId).OpeningBalance);
            Assert.Equal(1, db.FaOpeningBatches.Count(b => b.AccountSetId == _accountSetId));
        }
    }

    [Fact]
    public async Task FirstTimePreview_RecommendsMappings_AndValidatesWithoutExplicitMappings()
    {
        var preview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/openings/preview"));
        var lines = preview.GetProperty("lines").EnumerateArray().ToList();
        Assert.NotEmpty(lines);
        Assert.Contains(lines, l => l.GetProperty("role").GetInt32() == 1
            && l.GetProperty("glAmount").GetDecimal() == 10000m);
        Assert.Contains(lines, l => l.GetProperty("role").GetInt32() == 2);

        var draft = await ReadOkAsync(await SendAsync(_client, HttpMethod.Put, $"{Base}/openings/draft", new
        {
            startPeriod = _startPeriod,
            expectedRevision = 0L,
            sourceToken = preview.GetProperty("sourceToken").GetString(),
            mappings = Array.Empty<object>(),
            cards = new object[] { Card("FA-FIRST-001") },
            noAssets = false,
        }, "first-time-draft"));
        var batchId = draft.GetProperty("batchId").GetGuid();
        var revision = draft.GetProperty("revision").GetInt64();
        using (var db = _factory.NewContext())
        {
            Assert.True(db.FaOpeningBalances.Count(b => b.BatchId == batchId) >= 2);
        }

        var validate = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/openings/validate", new
        {
            batchId,
            revision,
            sourceToken = preview.GetProperty("sourceToken").GetString(),
        }));
        Assert.True(validate.GetProperty("ready").GetBoolean());
        Assert.Equal(0m, validate.GetProperty("differenceTotal").GetDecimal());

        // 重新打开已保存草稿时，预览必须回填卡片供继续编辑。
        var reopened = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/openings/preview"));
        Assert.Equal(1, reopened.GetProperty("cards").GetArrayLength());
        Assert.Equal("FA-FIRST-001", reopened.GetProperty("cards")[0].GetProperty("code").GetString());
        Assert.Equal(10000m, reopened.GetProperty("cards")[0].GetProperty("originValue").GetDecimal());
    }

    [Fact]
    public async Task OpeningAssistMapping_IsRejectedExplicitly()
    {
        var preview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/openings/preview"));
        var response = await SendAsync(_client, HttpMethod.Put, $"{Base}/openings/draft", new
        {
            startPeriod = _startPeriod,
            expectedRevision = 0L,
            sourceToken = preview.GetProperty("sourceToken").GetString(),
            mappings = new object[]
            {
                new { accountId = _costAccountId.ToString(), role = 1, assistKey = "1:00000000-0000-0000-0000-000000000001" },
            },
            cards = new object[] { Card("FA-ASSIST-001") },
            noAssets = false,
        }, "assist-mapping-draft");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("ASSET_OPENING_ASSIST_UNSUPPORTED", await response.Content.ReadAsStringAsync());
        using var db = _factory.NewContext();
        Assert.Empty(db.FaOpeningBatches.Where(b => b.AccountSetId == _accountSetId));
    }

    [Fact]
    public async Task NoAssetsActivation_BlockedWhenGlAssetBalanceExists()
    {
        var preview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/openings/preview"));
        var draft = await ReadOkAsync(await SendAsync(_client, HttpMethod.Put, $"{Base}/openings/draft", new
        {
            startPeriod = _startPeriod,
            expectedRevision = 0L,
            sourceToken = preview.GetProperty("sourceToken").GetString(),
            mappings = Array.Empty<object>(),
            cards = Array.Empty<object>(),
            noAssets = true,
        }, "no-assets-draft"));
        var response = await SendAsync(_client, HttpMethod.Post, $"{Base}/openings/activate", new
        {
            batchId = draft.GetProperty("batchId").GetGuid(),
            revision = draft.GetProperty("revision").GetInt64(),
            sourceToken = preview.GetProperty("sourceToken").GetString(),
            noAssets = true,
        }, "no-assets-activate");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("ASSET_OPENING_NOT_EMPTY", body);
        using (var db = _factory.NewContext())
        {
            Assert.Empty(db.FaBooks);
            Assert.Empty(db.FaOpenings);
        }
    }

    [Fact]
    public async Task NoAssetsActivation_SucceedsWhenRelatedAssetAccountsAreZero()
    {
        await SetOpeningAsync(_costAccountId, 0m);
        using (var db = _factory.NewContext())
        {
            var equity = db.Accounts.Single(a => a.Code == "400101");
            equity.SetOpeningBalance(0m);
            db.SaveChanges();
        }

        var preview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/openings/preview"));
        var draft = await ReadOkAsync(await SendAsync(_client, HttpMethod.Put, $"{Base}/openings/draft", new
        {
            startPeriod = _startPeriod,
            expectedRevision = 0L,
            sourceToken = preview.GetProperty("sourceToken").GetString(),
            mappings = Array.Empty<object>(),
            cards = Array.Empty<object>(),
            noAssets = true,
        }, "no-assets-zero-draft"));
        var activated = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/openings/activate", new
        {
            batchId = draft.GetProperty("batchId").GetGuid(),
            revision = draft.GetProperty("revision").GetInt64(),
            sourceToken = preview.GetProperty("sourceToken").GetString(),
            noAssets = true,
        }, "no-assets-zero-activate"));
        Assert.Equal(0, activated.GetProperty("cardCount").GetInt32());
        using (var db = _factory.NewContext())
        {
            Assert.Equal(FaBookState.Active, db.FaBooks.Single().State);
            Assert.Empty(db.FixedAssets);
        }
    }

    [Fact]
    public async Task MixedAssetAttrs_AreCountedOnlyInTheirOwnControlRole()
    {
        Guid intangibleCategoryId;
        Guid intangibleCostId;
        using (var db = _factory.NewContext())
        {
            var cost = Account.CreateRoot(_accountSetId, "170101", "无形资产", AccountCategory.Asset, BalanceDirection.Debit);
            cost.SetOpeningBalance(50000m);
            var accum = Account.CreateRoot(_accountSetId, "170201", "累计摊销", AccountCategory.Asset, BalanceDirection.Credit);
            db.Accounts.AddRange(cost, accum);
            db.SaveChanges();
            var category = FixedAssetCategory.Create(_accountSetId, "02", "软件", DepreciationMethod.StraightLine,
                FixedAssetAttr.Intangible, cost.Id, 120, 0m);
            db.FixedAssetCategories.Add(category);
            db.SaveChanges();
            intangibleCategoryId = category.Id;
            intangibleCostId = cost.Id;
        }

        var mappings = new object[]
        {
            new { accountId = _costAccountId.ToString(), role = 1, assistKey = "" },
            new { accountId = _accumAccountId.ToString(), role = 2, assistKey = "" },
            new { accountId = intangibleCostId.ToString(), role = 4, assistKey = "" },
        };
        var cards = new object[]
        {
            Card("FA-MIX-001"),
            new
            {
                code = "FA-MIX-002", name = "软件资产", categoryId = intangibleCategoryId.ToString(),
                startDate = $"{_startPeriod / 100 - 1}-12-01", originValue = 50000m, accumulated = 0m,
                impairment = 0m, ytdCharge = 0m, usedMonths = 0, totalMonths = 120,
                residualRate = 0m, method = 1, debitAccountId = _expenseAccountId.ToString(),
            },
        };
        await SaveDraftWithAsync(mappings, cards, false, "mixed-attrs-draft");

        var preview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/openings/preview"));
        var lines = preview.GetProperty("lines").EnumerateArray()
            .Where(l => l.GetProperty("scope").GetInt32() == 1).ToList();
        Assert.Contains(lines, l => l.GetProperty("role").GetInt32() == 1
            && l.GetProperty("cardAmount").GetDecimal() == 10000m);
        Assert.Contains(lines, l => l.GetProperty("role").GetInt32() == 4
            && l.GetProperty("cardAmount").GetDecimal() == 50000m);
    }

    [Fact]
    public async Task Reopen_RestoresDraftCards_AndReactivate_DoesNotDuplicateCard()
    {
        var activated = await ActivateWithOneCardAsync("reopen-activate-key");
        var confirmedBatchId = activated.GetProperty("batchId").GetGuid();
        using (var db = _factory.NewContext())
        {
            Assert.Single(db.FixedAssets);
        }

        await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/openings/reopen", new
        {
            batchId = confirmedBatchId,
            revision = 2L,
            reason = "重新核对期初",
        }));

        var preview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/openings/preview"));
        var draftBatchId = preview.GetProperty("batchId").GetGuid();
        Assert.NotEqual(Guid.Empty, draftBatchId);
        Assert.NotEqual(confirmedBatchId, draftBatchId);
        Assert.Equal(1, preview.GetProperty("cards").GetArrayLength());
        Assert.Equal("FA-V2-001", preview.GetProperty("cards")[0].GetProperty("code").GetString());
        var revision = preview.GetProperty("revision").GetInt64();
        var sourceToken = preview.GetProperty("sourceToken").GetString();

        var validate = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/openings/validate", new
        {
            batchId = draftBatchId,
            revision,
            sourceToken,
        }));
        Assert.True(validate.GetProperty("ready").GetBoolean());

        var reactivated = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/openings/activate", new
        {
            batchId = draftBatchId,
            revision,
            sourceToken,
            noAssets = false,
        }, "reopen-reactivate-key"));
        Assert.Equal(10000m, reactivated.GetProperty("costTotal").GetDecimal());
        using (var db = _factory.NewContext())
        {
            Assert.Single(db.FixedAssets);
            Assert.Single(db.FaOpenings.Where(o => o.Active));
            Assert.Equal(2, db.FaVersions.Count(v => v.AccountSetId == _accountSetId));
            Assert.Equal(FaBookState.Active, db.FaBooks.Single().State);
        }
    }

    [Fact]
    public async Task GlWriteEligibility_ClosesPermanentlyOnFirstPostedVoucher_NotRestoredByReverse()
    {
        var activated = await ActivateWithOneCardAsync("eligibility-activate");
        var batchId = activated.GetProperty("batchId").GetGuid();
        Guid equityId;
        long revision;
        using (var db = _factory.NewContext())
        {
            Assert.Null(db.AccountSets.Single(s => s.Id == _accountSetId).OpeningWriteClosedAt);
            revision = db.FaOpeningBatches.Single(b => b.Id == batchId).Revision;
            equityId = db.Accounts.Single(a => a.Code == "400101").Id;
        }

        // 建账阶段尚未记账：总账期初反写建议仍可只读预览。
        var openPreview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post,
            $"{Base}/openings/gl-preview?batchId={batchId}&revision={revision}"));
        Assert.True(openPreview.GetProperty("trialDebit").GetDecimal() >= 0m);

        // 首次有凭证过账 → 永久关闭反写资格。
        var period = NextPeriod(_startPeriod);
        var preview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/periods/{period}/preview"));
        await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/periods/{period}/confirm", new
        {
            period,
            inputRevision = preview.GetProperty("inputRevision").GetInt64(),
        }, "eligibility-confirm"));
        var generated = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/postings/generate", new
        {
            period,
            word = "记",
            date = $"{period / 100}-01-31",
        }, "eligibility-posting"));
        var postingId = generated.GetProperty("postingId").GetGuid();

        using (var db = _factory.NewContext())
        {
            Assert.NotNull(db.AccountSets.Single(s => s.Id == _accountSetId).OpeningWriteClosedAt);
            Assert.Single(db.Vouchers.Where(v => v.Status == YunCai.Modules.Vouchers.Domain.VoucherStatus.Posted));
        }

        var closedPreview = await SendAsync(_client, HttpMethod.Post,
            $"{Base}/openings/gl-preview?batchId={batchId}&revision={revision}");
        Assert.Equal(HttpStatusCode.Conflict, closedPreview.StatusCode);
        Assert.Contains("ASSET_GL_WRITE_CLOSED", await closedPreview.Content.ReadAsStringAsync());

        var closedApply = await SendAsync(_client, HttpMethod.Post, $"{Base}/openings/gl-apply", new
        {
            batchId,
            revision,
            proposalToken = "any",
            confirmedAccountIds = new[] { _costAccountId },
        }, "eligibility-apply");
        Assert.Equal(HttpStatusCode.Conflict, closedApply.StatusCode);
        Assert.Contains("ASSET_GL_WRITE_CLOSED", await closedApply.Content.ReadAsStringAsync());

        // 反过账/撤销凭证不恢复资格。
        await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/postings/{postingId}/reverse"));
        using (var db = _factory.NewContext())
        {
            Assert.NotNull(db.AccountSets.Single(s => s.Id == _accountSetId).OpeningWriteClosedAt);
            Assert.Empty(db.Vouchers.Where(v => v.DeletedAt == null));
        }

        var stillClosed = await SendAsync(_client, HttpMethod.Post,
            $"{Base}/openings/gl-preview?batchId={batchId}&revision={revision}");
        Assert.Equal(HttpStatusCode.Conflict, stillClosed.StatusCode);
        Assert.Contains("ASSET_GL_WRITE_CLOSED", await stillClosed.Content.ReadAsStringAsync());
        Assert.NotEqual(Guid.Empty, equityId);
    }

    [Fact]
    public async Task GlApply_RejectsStaleProposalAfterGlBalanceChanged()
    {
        await SetOpeningAsync(_costAccountId, 0m);
        await SetOpeningAsync(_accumAccountId, 0m);
        await SetOpeningAsync(_impairAccountId, 0m);
        using (var db = _factory.NewContext())
        {
            db.Accounts.Single(a => a.Code == "400101").SetOpeningBalance(10000m);
            db.SaveChanges();
        }

        var (batchId, revision, _) = await SaveDraftWithAsync(Mapping(), new object[] { Card("FA-STALE-001") }, false,
            "stale-gl-draft");
        var glPreview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post,
            $"{Base}/openings/gl-preview?batchId={batchId}&revision={revision}"));
        Assert.Equal(0m, glPreview.GetProperty("trialDifference").GetDecimal());
        var proposals = glPreview.GetProperty("proposals").EnumerateArray().ToList();
        Assert.Contains(proposals, p => p.GetProperty("accountId").GetGuid() == _costAccountId
            && p.GetProperty("action").GetString() == "可写入");

        // 预览后总账其他科目被改，旧建议令牌必须失效且不得写入。
        using (var db = _factory.NewContext())
        {
            db.Accounts.Single(a => a.Code == "400101").SetOpeningBalance(0m);
            db.SaveChanges();
        }

        var stale = await SendAsync(_client, HttpMethod.Post, $"{Base}/openings/gl-apply", new
        {
            batchId,
            revision,
            proposalToken = glPreview.GetProperty("proposalToken").GetString(),
            confirmedAccountIds = new[] { _costAccountId },
        }, "stale-gl-apply");
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Contains("ASSET_OPENING_STALE", await stale.Content.ReadAsStringAsync());
        using (var db = _factory.NewContext())
        {
            Assert.Equal(0m, db.Accounts.Single(a => a.Id == _costAccountId).OpeningBalance);
        }
    }

    [Fact]
    public async Task OpeningExcel_TemplateExportAndImportRoundTrip()
    {
        // 1. 模板可下载且是合法 xlsx：必填列带 *、表头含新增购置字段、带下拉校验与填写说明/基础资料页。
        var templateResponse = await SendAsync(_client, HttpMethod.Get, $"{Base}/openings/template");
        Assert.Equal(HttpStatusCode.OK, templateResponse.StatusCode);
        var templateBytes = await templateResponse.Content.ReadAsByteArrayAsync();
        Assert.True(templateBytes.Length > 100);
        Assert.Equal((byte)'P', templateBytes[0]);
        Assert.Equal((byte)'K', templateBytes[1]);
        using (var templateBook = new XSSFWorkbook(new MemoryStream(templateBytes)))
        {
            var sheet = templateBook.GetSheet("期初资产");
            Assert.NotNull(sheet);
            Assert.NotNull(templateBook.GetSheet("折旧分摊"));
            Assert.NotNull(templateBook.GetSheet("填写说明"));
            Assert.NotNull(templateBook.GetSheet("基础资料"));
            var optionIndex = templateBook.GetSheetIndex("选项");
            Assert.True(optionIndex >= 0);
            Assert.Equal(SheetVisibility.Hidden, templateBook.GetSheetVisibility(optionIndex));
            var header = sheet.GetRow(0);
            var headerTexts = Enumerable.Range(0, header.LastCellNum).Select(i => header.GetCell(i)?.StringCellValue).ToList();
            Assert.Contains("资产编号*", headerTexts);
            Assert.Contains("类别编码*", headerTexts);
            Assert.Contains("折旧对应科目编码*", headerTexts);
            Assert.Contains("规格型号", headerTexts);
            Assert.Contains("增加方式", headerTexts);
            Assert.Contains("供应商", headerTexts);
            Assert.Contains("备注", headerTexts);
            Assert.True(((XSSFSheet)sheet).GetDataValidations().Count >= 4);
        }

        // 2. 草稿导出 → 原样回导识别为「相同」，不产生冲突（含规格型号、增加方式、供应商、备注）。
        Guid vendorId;
        using (var db = _factory.NewContext())
        {
            var vendor = AssistItem.Create(_accountSetId, AssistType.Vendor, "V-XLSX", "表格供应商");
            db.AssistItems.Add(vendor);
            db.SaveChanges();
            vendorId = vendor.Id;
        }
        var (batchId, _, _) = await SaveDraftWithAsync(Mapping(), new object[]
        {
            Card("FA-XLSX-001", model: "X-100", acquisitionMethod: 3,
                vendorAssistItemId: vendorId, remark: "期初购置备注"),
        }, false, "xlsx-draft");
        var exportResponse = await SendAsync(_client, HttpMethod.Get, $"{Base}/openings/export?batchId={batchId}");
        Assert.Equal(HttpStatusCode.OK, exportResponse.StatusCode);
        var exportedBytes = await exportResponse.Content.ReadAsByteArrayAsync();
        Assert.True(exportedBytes.Length > 100);

        var roundTrip = await UploadOpeningExcelAsync(exportedBytes, batchId, _startPeriod);
        var rtResults = roundTrip.GetProperty("rows").EnumerateArray().ToList();
        Assert.Single(rtResults);
        Assert.Equal("FA-XLSX-001", rtResults[0].GetProperty("code").GetString());
        Assert.Equal("相同", rtResults[0].GetProperty("action").GetString());

        // 3. 新文件按表头 + 类别编码/科目编码导入，识别为「新增」。
        var rows = new List<Dictionary<string, object?>>
        {
            new()
            {
                ["资产编号"] = "FA-XLSX-002",
                ["资产名称"] = "Excel 导入设备",
                ["类别编码"] = "01",
                ["开始使用日期"] = $"{_startPeriod / 100 - 1}-12-01",
                ["原值"] = 20000m,
                ["期初累计折旧"] = 1000m,
                ["减值准备"] = 0m,
                ["当年已提"] = 0m,
                ["预计总月数"] = 60,
                ["净残值率(%)"] = 5m,
                ["已提月数"] = 0,
                ["折旧方法"] = "年限平均法",
                ["折旧对应科目编码"] = "660201",
                ["存放地点"] = "机房",
                ["责任人"] = "张三",
                ["使用人"] = "李四",
                ["规格型号"] = "M-200",
                ["增加方式"] = "接受捐赠",
                ["供应商"] = "表格供应商",
                ["备注"] = "Excel 期初备注",
            },
            new()
            {
                ["资产编号"] = "FA-XLSX-003",
                ["资产名称"] = "类别不存在",
                ["类别编码"] = "ZZ",
                ["开始使用日期"] = $"{_startPeriod / 100 - 1}-12-01",
                ["原值"] = 100m,
                ["期初累计折旧"] = 0m,
                ["减值准备"] = 0m,
                ["当年已提"] = 0m,
                ["预计总月数"] = 60,
                ["净残值率(%)"] = 0m,
                ["已提月数"] = 0,
                ["折旧方法"] = "年限平均法",
                ["折旧对应科目编码"] = "660201",
                ["存放地点"] = "",
                ["责任人"] = "",
                ["使用人"] = "",
                ["规格型号"] = "",
                ["增加方式"] = "",
                ["供应商"] = "",
                ["备注"] = "",
            },
        };
        using var ms = new MemoryStream();
        MiniExcel.SaveAs(ms, new Dictionary<string, object> { ["期初资产"] = rows }, excelType: ExcelType.XLSX);
        var imported = await UploadOpeningExcelAsync(ms.ToArray(), null, _startPeriod);
        var results = imported.GetProperty("rows").EnumerateArray().ToList();
        Assert.Equal(2, results.Count);
        var okRow = results.Single(r => r.GetProperty("code").GetString() == "FA-XLSX-002");
        Assert.Equal("新增", okRow.GetProperty("action").GetString());
        var badRow = results.Single(r => r.GetProperty("code").GetString() == "FA-XLSX-003");
        Assert.Equal("异常", badRow.GetProperty("action").GetString());
        Assert.Contains("资产类别", badRow.GetProperty("message").GetString());

        // 预检同时返回规范化后的有效卡片，供页面并入草稿；类别与科目编码已解析为账套 ID。
        var importCards = imported.GetProperty("cards").EnumerateArray().ToList();
        Assert.Single(importCards);
        Assert.Equal("FA-XLSX-002", importCards[0].GetProperty("code").GetString());
        Assert.Equal(_categoryId, importCards[0].GetProperty("categoryId").GetGuid());
        Assert.Equal(_expenseAccountId, importCards[0].GetProperty("debitAccountId").GetGuid());
        Assert.Equal(5m, importCards[0].GetProperty("residualRate").GetDecimal());
        Assert.Equal("M-200", importCards[0].GetProperty("model").GetString());
        Assert.Equal(4, importCards[0].GetProperty("acquisitionMethod").GetInt32());
        Assert.Equal(vendorId, importCards[0].GetProperty("vendorAssistItemId").GetGuid());
        Assert.Equal("Excel 期初备注", importCards[0].GetProperty("remark").GetString());

        // 模板表头带 * 的填写文件也必须能被导入（读取时去掉列名末尾 *）。
        using var starredBook = new XSSFWorkbook();
        var starredSheet = starredBook.CreateSheet("期初资产");
        var starredHeader = starredSheet.CreateRow(0);
        string[] starredHeaders = ["资产编号*", "资产名称*", "类别编码*", "开始使用日期*", "原值*", "折旧对应科目编码*", "期初累计折旧", "减值准备", "当年已提", "折旧方法", "预计总月数"];
        for (var i = 0; i < starredHeaders.Length; i++) starredHeader.CreateCell(i).SetCellValue(starredHeaders[i]);
        var starredRow = starredSheet.CreateRow(1);
        starredRow.CreateCell(0).SetCellValue("FA-XLSX-004");
        starredRow.CreateCell(1).SetCellValue("模板表头导入设备");
        starredRow.CreateCell(2).SetCellValue("01");
        starredRow.CreateCell(3).SetCellValue($"{_startPeriod / 100 - 1}-12-01");
        starredRow.CreateCell(4).SetCellValue(5000);
        starredRow.CreateCell(5).SetCellValue("660201");
        starredRow.CreateCell(6).SetCellValue(0);
        starredRow.CreateCell(7).SetCellValue(0);
        starredRow.CreateCell(8).SetCellValue(0);
        starredRow.CreateCell(9).SetCellValue("平均年限法");
        starredRow.CreateCell(10).SetCellValue(60);
        using var starredStream = new MemoryStream();
        starredBook.Write(starredStream, leaveOpen: true);
        var starredImport = await UploadOpeningExcelAsync(starredStream.ToArray(), null, _startPeriod);
        var starredResult = starredImport.GetProperty("rows").EnumerateArray().Single(r => r.GetProperty("code").GetString() == "FA-XLSX-004");
        Assert.Equal("新增", starredResult.GetProperty("action").GetString());

        // 年中回导时，Excel 空白须保留为待补，明确的 0 仍可导入。
        rows[0]["当年已提"] = null;
        using var midyearWorkbook = new MemoryStream();
        MiniExcel.SaveAs(midyearWorkbook, new Dictionary<string, object> { ["期初资产"] = rows },
            excelType: ExcelType.XLSX);
        var midyearImport = await UploadOpeningExcelAsync(midyearWorkbook.ToArray(), null, _startPeriod + 6);
        Assert.Equal("待补", midyearImport.GetProperty("rows")[0].GetProperty("action").GetString());
        Assert.Equal(JsonValueKind.Null, midyearImport.GetProperty("cards")[0].GetProperty("ytdCharge").ValueKind);
    }

    [Fact]
    public async Task OpeningWizard_CardAcquisitionDetails_ValidateActivate_AndPersistToCard()
    {
        Guid vendorId, deptId;
        using (var db = _factory.NewContext())
        {
            var vendor = AssistItem.Create(_accountSetId, AssistType.Vendor, "V001", "期初供应商");
            var dept = AssistItem.Create(_accountSetId, AssistType.Department, "D001", "行政部");
            db.AssistItems.AddRange(vendor, dept);
            db.SaveChanges();
            vendorId = vendor.Id;
            deptId = dept.Id;
        }
        var card = new
        {
            code = "FA-OPEN-INFO-001",
            name = "期初信息设备",
            categoryId = _categoryId.ToString(),
            startDate = $"{_startPeriod / 100 - 1}-12-01",
            originValue = 10000m,
            accumulated = 0m,
            impairment = 0m,
            ytdCharge = 0m,
            usedMonths = 0,
            totalMonths = 60,
            residualRate = 0m,
            method = 1,
            debitAccountId = _expenseAccountId.ToString(),
            deptId = deptId.ToString(),
            model = "SPEC-88",
            acquisitionMethod = 2,
            vendorAssistItemId = vendorId.ToString(),
            remark = "期初已验收",
            location = "A 座 3 层",
            manager = "王管理",
            occupant = "李使用",
        };
        var (batchId, revision, _) = await SaveDraftWithAsync(Mapping(), new[] { card }, false, "opening-card-info-draft");

        var preview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/openings/preview"));
        var saved = preview.GetProperty("cards").EnumerateArray().Single();
        Assert.Equal("SPEC-88", saved.GetProperty("model").GetString());
        Assert.Equal(2, saved.GetProperty("acquisitionMethod").GetInt32());
        Assert.Equal(vendorId, saved.GetProperty("vendorAssistItemId").GetGuid());
        Assert.Equal("期初已验收", saved.GetProperty("remark").GetString());
        var sourceToken = preview.GetProperty("sourceToken").GetString();

        var validate = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/openings/validate", new
        {
            batchId, revision, sourceToken,
        }));
        Assert.True(validate.GetProperty("ready").GetBoolean(), validate.ToString());
        await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/openings/activate", new
        {
            batchId, revision, sourceToken, noAssets = false,
        }, "opening-card-info-activate"));

        using var db2 = _factory.NewContext();
        var asset = db2.FixedAssets.Single(a => a.Code == "FA-OPEN-INFO-001");
        Assert.Equal("SPEC-88", asset.Model);
        Assert.Equal(2, asset.AcquisitionMethod);
        Assert.Equal(vendorId, asset.VendorAssistItemId);
        Assert.Equal("期初已验收", asset.Remark);
        Assert.Equal("行政部", asset.Dept);
        Assert.Equal(deptId, asset.DeptAssistItemId);
        Assert.Equal("A 座 3 层", asset.Location);
        Assert.Equal("王管理", asset.Manager);
        Assert.Equal("李使用", asset.Occupant);
    }

    [Fact]
    public async Task OpeningWizard_InvalidAcquisitionDetails_AreBlockedAtValidate()
    {
        var card = Card("FA-BAD-INFO-001", acquisitionMethod: 9, vendorAssistItemId: _categoryId,
            remark: new string('长', 501));
        var (batchId, revision, sourceToken) = await SaveDraftWithAsync(Mapping(), new[] { card }, false,
            "opening-bad-info-draft");
        var validate = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/openings/validate", new
        {
            batchId, revision, sourceToken,
        }));
        Assert.False(validate.GetProperty("ready").GetBoolean());
        var errors = validate.GetProperty("rowErrors").EnumerateArray().ToList();
        Assert.Contains(errors, e => e.GetProperty("column").GetString() == "增加方式");
        Assert.Contains(errors, e => e.GetProperty("column").GetString() == "供应商");
        Assert.Contains(errors, e => e.GetProperty("column").GetString() == "备注");
    }

    [Fact]
    public async Task OpeningPreviewPost_RecomputesWithExplicitMappings()
    {
        var preview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/openings/preview", new
        {
            startPeriod = _startPeriod,
            mappings = new object[]
            {
                new { accountId = _accumAccountId.ToString(), role = 1, assistKey = "" },
                new { accountId = _costAccountId.ToString(), role = 2, assistKey = "" },
            },
        }));
        var lines = preview.GetProperty("lines").EnumerateArray()
            .Where(l => l.GetProperty("scope").GetInt32() == 1).ToList();
        Assert.Contains(lines, l => l.GetProperty("role").GetInt32() == 1
            && l.GetProperty("accountId").GetGuid() == _accumAccountId);
        Assert.Contains(lines, l => l.GetProperty("role").GetInt32() == 2
            && l.GetProperty("accountId").GetGuid() == _costAccountId);
        Assert.DoesNotContain(lines, l => l.GetProperty("role").GetInt32() == 3);
    }

    private async Task<JsonElement> UploadOpeningExcelAsync(byte[] bytes, Guid? batchId, int startPeriod)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        form.Add(file, "file", "期初卡片.xlsx");
        var url = $"{Base}/openings/import?startPeriod={startPeriod}";
        if (batchId.HasValue) url += $"&batchId={batchId.Value}";
        var response = await _client.PostAsync(url, form);
        return await ReadOkAsync(response);
    }

    private static int NextPeriod(int period)
        => period % 100 == 12 ? (period / 100 + 1) * 100 + 1 : period + 1;

    [Fact]
    public async Task CrossAccountSetUser_IsDenied()
    {
        using (var db = _factory.NewContext())
        {
            var outsider = new User
            {
                Id = Guid.NewGuid().ToString("N"),
                Username = "fa-v2-outsider",
                DisplayName = "非本账套成员"
            };
            outsider.SetPassword(PasswordHasher.Hash("outsider-password"));
            db.Users.Add(outsider);
            db.SaveChanges();

            using var outsiderClient = _factory.CreateAuthenticatedClient(outsider.Id);
            var response = await SendAsync(outsiderClient, HttpMethod.Get, $"{Base}/workbench?period={_startPeriod}");
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }
    }

    [Fact]
    public async Task DocumentApply_UpdatesCardAndVersion_ReverseRestores_AggregatesPostings()
    {
        await ActivateWithOneCardAsync();
        Guid assetId;
        using (var db = _factory.NewContext())
        {
            assetId = db.FixedAssets.Single().Id;
        }

        // 调拨：更新实物位置与使用人，版本 +1，无需制证。
        var transfer = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/documents", new
        {
            kind = 3,
            way = "业务单据",
            docDate = $"{_startPeriod / 100}-01-10",
            period = _startPeriod,
            reason = "部门间调拨",
            lines = new object[]
            {
                new
                {
                    assetId,
                    afterJson = JsonSerializer.Serialize(new { location = "二号楼", occupant = "李四" }),
                },
            },
        }));
        var transferId = transfer.GetProperty("id").GetGuid();
        var transferApplied = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/documents/{transferId}/apply"));
        Assert.Equal(3, transferApplied.GetProperty("status").GetInt32());

        var afterTransfer = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/cards/{assetId}?period={_startPeriod}"));
        Assert.Equal("二号楼", afterTransfer.GetProperty("location").GetString());
        Assert.Equal("李四", afterTransfer.GetProperty("occupant").GetString());
        Assert.Equal(2, afterTransfer.GetProperty("versionSeq").GetInt32());

        // 价值调整 +500：卡片原值联动、版本 +1，需要制证。
        var adjust = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/documents", new
        {
            kind = 4,
            way = "业务单据",
            docDate = $"{_startPeriod / 100}-01-12",
            period = _startPeriod,
            reason = "原值调整",
            lines = new object[]
            {
                new { assetId, expectedSeq = 2, costDelta = 500m, counterAccountId = _expenseAccountId.ToString() },
            },
        }));
        var adjustId = adjust.GetProperty("id").GetGuid();
        await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/documents/{adjustId}/apply"));

        // 减值 +300：卡片减值联动、版本 +1。
        var impair = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/documents", new
        {
            kind = 7,
            way = "业务单据",
            docDate = $"{_startPeriod / 100}-01-15",
            period = _startPeriod,
            reason = "计提减值",
            lines = new object[]
            {
                new { assetId, expectedSeq = 3, impairDelta = 300m, counterAccountId = _expenseAccountId.ToString() },
            },
        }));
        var impairId = impair.GetProperty("id").GetGuid();
        await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/documents/{impairId}/apply"));

        var card = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/cards/{assetId}?period={_startPeriod}"));
        Assert.Equal(10500m, card.GetProperty("originValue").GetDecimal());
        Assert.Equal(300m, card.GetProperty("impairment").GetDecimal());
        Assert.Equal(4, card.GetProperty("versionSeq").GetInt32());

        // 期间试算：期初 10000，原值变动 500，减值变动 300，期末 10500 / 300。
        var preview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/periods/{_startPeriod}/preview"));
        var line = preview.GetProperty("lines")[0];
        Assert.Equal(10000m, line.GetProperty("openingCost").GetDecimal());
        Assert.Equal(500m, line.GetProperty("costChange").GetDecimal());
        Assert.Equal(300m, line.GetProperty("impairChange").GetDecimal());
        Assert.Equal(10500m, line.GetProperty("closingCost").GetDecimal());
        Assert.Equal(300m, line.GetProperty("closingImpair").GetDecimal());

        // 冲销减值单据（未制证）：卡片减值恢复为 0。
        await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/documents/{impairId}/reverse", new { reason = "减值依据不足" }));
        var afterReverse = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/cards/{assetId}?period={_startPeriod}"));
        Assert.Equal(0m, afterReverse.GetProperty("impairment").GetDecimal());

        var confirmPreview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/periods/{_startPeriod}/preview"));
        var confirm = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/periods/{_startPeriod}/confirm", new
        {
            period = _startPeriod,
            inputRevision = confirmPreview.GetProperty("inputRevision").GetInt64(),
        }, "doc-period-confirm-key"));
        Assert.Equal(166.67m, confirm.GetProperty("totalCharge").GetDecimal());

        // 旧卡首月计提 166.67，原值调整另记借贷各 500，已冲销减值单退出制证来源。
        var postings = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/postings/preview?period={_startPeriod}"));
        var sources = postings.GetProperty("sources").EnumerateArray().ToList();
        Assert.Contains(sources, s => s.GetProperty("accountId").GetGuid() == _costAccountId
            && s.GetProperty("side").GetInt32() == 1 && s.GetProperty("amount").GetDecimal() == 500m);
        Assert.Contains(sources, s => s.GetProperty("accountId").GetGuid() == _expenseAccountId
            && s.GetProperty("side").GetInt32() == 2 && s.GetProperty("amount").GetDecimal() == 500m);
        Assert.DoesNotContain(sources, s => s.GetProperty("amount").GetDecimal() == 300m);
        Assert.Equal(666.67m, postings.GetProperty("totalDebit").GetDecimal());
        Assert.Equal(postings.GetProperty("totalDebit").GetDecimal(), postings.GetProperty("totalCredit").GetDecimal());

        var rec = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/periods/{_startPeriod}/reconciliation"));
        Assert.Equal(666.67m, rec.GetProperty("unpostedAmount").GetDecimal());

        var generated = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/postings/generate", new
        {
            period = _startPeriod,
            word = "记",
            date = $"{_startPeriod / 100}-01-31",
            summary = "资产调整",
        }, "doc-posting-key"));
        Assert.True(generated.GetProperty("sourceCount").GetInt32() >= 2);
        var postedRec = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/periods/{_startPeriod}/reconciliation"));
        Assert.Equal(0m, postedRec.GetProperty("unpostedAmount").GetDecimal());
        await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/periods/{_startPeriod}/seal", new { period = _startPeriod }));

        // 变动流水只包含已生效未冲销单据：价值调整 500，已冲销减值不出现。
        var ledger = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get,
            $"{Base}/reports/change-ledger?fromPeriod={_startPeriod}&toPeriod={_startPeriod}"));
        var ledgerRows = ledger.GetProperty("rows").EnumerateArray().ToList();
        Assert.Contains(ledgerRows, r => r.GetProperty("label").GetString()!.Contains("价值调整")
            && r.GetProperty("amount").GetDecimal() == 500m);
        Assert.DoesNotContain(ledgerRows, r => r.GetProperty("label").GetString()!.Contains("减值"));
        Assert.Equal(500m, ledger.GetProperty("totalAmount").GetDecimal());
    }

    [Fact]
    public async Task DisposalDocument_TransfersOutInMonthCheck_PostsBalancedVoucher()
    {
        // 已提足的期初资产，处置转出原值及累计折旧。
        await SetOpeningAsync(_accumAccountId, 10000m);
        using (var db = _factory.NewContext())
        {
            db.Accounts.Single(a => a.Code == "400101").SetOpeningBalance(0m);
            db.SaveChanges();
        }
        await ActivateWithOneCardAsync(accumulated: 10000m);
        Guid assetId;
        using (var db = _factory.NewContext())
        {
            assetId = db.FixedAssets.Single().Id;
        }

        var disposal = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/documents", new
        {
            kind = 8,
            way = "业务单据",
            docDate = $"{_startPeriod / 100}-01-20",
            period = _startPeriod,
            reason = "报废处置",
            lines = new object[]
            {
                new
                {
                    assetId,
                    costDelta = -10000m,
                    accumDelta = -10000m,
                    impairDelta = 0m,
                    counterAccountId = _clearingAccountId.ToString(),
                },
            },
        }));
        var disposalId = disposal.GetProperty("id").GetGuid();
        await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/documents/{disposalId}/apply"));

        var disposedCard = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/cards/{assetId}?period={_startPeriod}"));
        Assert.Equal(4, disposedCard.GetProperty("physicalState").GetInt32());
        Assert.Equal(0m, disposedCard.GetProperty("originValue").GetDecimal());

        var preview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/periods/{_startPeriod}/preview"));
        var line = preview.GetProperty("lines").EnumerateArray()
            .Single(l => l.GetProperty("assetId").GetGuid() == assetId);
        Assert.Equal(10000m, line.GetProperty("outCost").GetDecimal());
        Assert.Equal(0m, line.GetProperty("closingCost").GetDecimal());
        Assert.Equal(0m, line.GetProperty("closingAccum").GetDecimal());
        Assert.Equal(0m, line.GetProperty("charge").GetDecimal());

        var confirm = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/periods/{_startPeriod}/confirm", new
        {
            period = _startPeriod,
            inputRevision = preview.GetProperty("inputRevision").GetInt64(),
        }, "disposal-confirm-key"));

        var rec = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/periods/{_startPeriod}/reconciliation"));
        Assert.Equal(10000m, rec.GetProperty("outCost").GetDecimal());
        Assert.Equal(0m, rec.GetProperty("closingCost").GetDecimal());
        Assert.Equal(-20000m, rec.GetProperty("unpostedAmount").GetDecimal());

        var postings = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/postings/preview?period={_startPeriod}"));
        Assert.Equal(postings.GetProperty("totalDebit").GetDecimal(), postings.GetProperty("totalCredit").GetDecimal());
        Assert.Equal(20000m, postings.GetProperty("totalDebit").GetDecimal());
        var generated = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/postings/generate", new
        {
            period = _startPeriod,
            word = "记",
            date = $"{_startPeriod / 100}-01-31",
            summary = "资产处置",
        }, "disposal-posting-key"));
        var postingId = generated.GetProperty("postingId").GetGuid();

        var postedRec = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/periods/{_startPeriod}/reconciliation"));
        Assert.Equal(0m, postedRec.GetProperty("unpostedAmount").GetDecimal());
        await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/periods/{_startPeriod}/seal", new { period = _startPeriod }));

        // 下期不再包含已处置卡片。
        var next = NextPeriod(_startPeriod);
        var nextPreview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/periods/{next}/preview"));
        Assert.Equal(0, nextPreview.GetProperty("expectedCount").GetInt32());

        // 已封存/已计提期间不能直接冲销单据；须解封、撤销凭证、撤销计提后再冲销，卡片恢复在账实物与余额。
        var blockedReverse = await SendAsync(_client, HttpMethod.Post, $"{Base}/documents/{disposalId}/reverse", new { reason = "处置撤销" });
        Assert.Equal(HttpStatusCode.Conflict, blockedReverse.StatusCode);
        await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/periods/{_startPeriod}/unseal"));
        var stillBlocked = await SendAsync(_client, HttpMethod.Post, $"{Base}/documents/{disposalId}/reverse", new { reason = "处置撤销" });
        Assert.Equal(HttpStatusCode.Conflict, stillBlocked.StatusCode);
        await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/postings/{postingId}/reverse"));
        await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/periods/{_startPeriod}/undo", new
        {
            period = _startPeriod,
            runId = confirm.GetProperty("runId").GetGuid(),
            reason = "处置撤销需重算",
        }));
        await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/documents/{disposalId}/reverse", new { reason = "处置撤销" }));
        var restored = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/cards/{assetId}?period={_startPeriod}"));
        Assert.NotEqual(4, restored.GetProperty("physicalState").GetInt32());
        Assert.Equal(10000m, restored.GetProperty("originValue").GetDecimal());
    }

    [Fact]
    public async Task InventoryV2_FreezeRecordReviewResolveGainLoss_AndComplete()
    {
        await ActivateWithOneCardAsync();
        Guid assetId;
        using (var db = _factory.NewContext())
        {
            assetId = db.FixedAssets.Single().Id;
        }

        // 创建盘点单：冻结在账卡片清单快照。
        var inventory = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/inventories", new
        {
            title = "年度固定资产盘点",
            period = _startPeriod,
        }));
        var inventoryId = inventory.GetProperty("id").GetGuid();
        Assert.Equal(1, inventory.GetProperty("status").GetInt32());
        Assert.NotEqual(JsonValueKind.Null, inventory.GetProperty("frozenAt").ValueKind);
        var lines = inventory.GetProperty("lines").EnumerateArray().ToList();
        Assert.Single(lines);
        var cardLineId = lines[0].GetProperty("id").GetGuid();
        Assert.Equal(assetId, lines[0].GetProperty("assetId").GetGuid());
        Assert.NotEqual(Guid.Empty, lines[0].GetProperty("frozenVersionId").GetGuid());

        // 未实盘未复核直接完成 → 400 列出阻断项。
        var notReady = await SendAsync(_client, HttpMethod.Post, $"{Base}/inventories/{inventoryId}/complete");
        Assert.Equal(HttpStatusCode.BadRequest, notReady.StatusCode);
        Assert.Contains("ASSET_INVENTORY_NOT_READY", await notReady.Content.ReadAsStringAsync());

        // 登记盘盈候选（不自动建卡）。
        var gainLine = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/inventories/{inventoryId}/lines", new
        {
            name = "遗失笔记本",
            code = "FA-GAIN-001",
            location = "会议室",
        }));
        var gainLineId = gainLine.GetProperty("id").GetGuid();
        Assert.Equal(4, gainLine.GetProperty("result").GetInt32());
        using (var db = _factory.NewContext())
        {
            Assert.Single(db.FixedAssets);
        }

        // 录入实盘：原卡盘亏，盘盈候选补充实盘信息。
        var recordCard = await ReadOkAsync(await SendAsync(_client, HttpMethod.Put,
            $"{Base}/inventories/{inventoryId}/lines/{cardLineId}", new
            {
                result = 3,
                note = "实物已丢失",
                actualLocation = "一号楼",
                evidenceRef = "照片-001",
            }));
        Assert.Equal(3, recordCard.GetProperty("result").GetInt32());
        var recordGain = await ReadOkAsync(await SendAsync(_client, HttpMethod.Put,
            $"{Base}/inventories/{inventoryId}/lines/{gainLineId}", new
            {
                actualLocation = "会议室",
                actualOccupant = "王五",
                evidenceRef = "照片-002",
            }));
        Assert.Equal(4, recordGain.GetProperty("result").GetInt32());

        // 未复核就处理差异 → 409。
        var unreviewed = await SendAsync(_client, HttpMethod.Post, $"{Base}/inventories/{inventoryId}/resolve", new
        {
            lineId = cardLineId,
            handling = "loss",
            expectedRevision = recordCard.GetProperty("revision").GetInt64(),
            counterAccountId = _clearingAccountId.ToString(),
        });
        Assert.Equal(HttpStatusCode.Conflict, unreviewed.StatusCode);
        Assert.Contains("ASSET_INVENTORY_NOT_REVIEWED", await unreviewed.Content.ReadAsStringAsync());

        // 复核确认两行。
        var reviewed = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/inventories/{inventoryId}/review", new
        {
            items = new object[]
            {
                new { lineId = cardLineId, expectedRevision = recordCard.GetProperty("revision").GetInt64(), decision = 2 },
                new { lineId = gainLineId, expectedRevision = recordGain.GetProperty("revision").GetInt64(), decision = 2 },
            },
        }));
        Assert.NotEqual(JsonValueKind.Null, reviewed.GetProperty("reviewedAt").ValueKind);
        var reviewedLines = reviewed.GetProperty("lines").EnumerateArray().ToList();
        var cardLineNow = reviewedLines.Single(l => l.GetProperty("id").GetGuid() == cardLineId);
        var gainLineNow = reviewedLines.Single(l => l.GetProperty("id").GetGuid() == gainLineId);

        // 盘盈建卡：生成新卡片与盘盈单，并沿用累计/减值科目映射。
        var gainResolved = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/inventories/{inventoryId}/resolve", new
        {
            lineId = gainLineId,
            handling = "gain",
            expectedRevision = gainLineNow.GetProperty("revision").GetInt64(),
            categoryId = _categoryId.ToString(),
            code = "FA-GAIN-001",
            cost = 500m,
            counterAccountId = _clearingAccountId.ToString(),
            reason = "盘盈估价",
        }));
        Assert.True(gainResolved.GetProperty("processed").GetBoolean());
        var gainAssetId = gainResolved.GetProperty("assetId").GetGuid();
        Assert.NotEqual(Guid.Empty, gainAssetId);
        using (var db = _factory.NewContext())
        {
            Assert.Equal(2, db.FixedAssets.Count());
            Assert.Equal(500m, db.FixedAssets.Single(a => a.Id == gainAssetId).OriginValue);
            var gainVersion = db.FaVersions.Where(v => v.AssetId == gainAssetId).OrderByDescending(v => v.Seq).First();
            Assert.Equal(_accumAccountId, gainVersion.AccumAccountId);
            Assert.Equal(_impairAccountId, gainVersion.ImpairAccountId);
            var gainDoc = db.FaDocuments.Single(d => d.ExternalRef == "年度固定资产盘点" && d.Kind == FaDocumentKind.CountGain);
            Assert.Equal(FaDocumentStatus.Applied, gainDoc.Status);
        }

        // 盘亏：生成处置单并生效，卡片原值清零、实物状态置处置。
        var lossResolved = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/inventories/{inventoryId}/resolve", new
        {
            lineId = cardLineId,
            handling = "loss",
            expectedRevision = cardLineNow.GetProperty("revision").GetInt64(),
            counterAccountId = _clearingAccountId.ToString(),
            reason = "盘亏处置",
        }));
        Assert.True(lossResolved.GetProperty("processed").GetBoolean());
        var disposalDocId = lossResolved.GetProperty("documentId").GetGuid();
        using (var db = _factory.NewContext())
        {
            var disposed = db.FixedAssets.Single(a => a.Id == assetId);
            Assert.Equal(FaPhysicalState.Disposed, disposed.PhysicalState);
            Assert.Equal(0m, disposed.OriginValue);
            var doc = db.FaDocuments.Single(d => d.Id == disposalDocId);
            Assert.Equal(FaDocumentKind.Disposal, doc.Kind);
            Assert.Equal(FaDocumentStatus.Applied, doc.Status);
        }

        var completed = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/inventories/{inventoryId}/complete"));
        Assert.Equal(2, completed.GetProperty("status").GetInt32());
        Assert.NotEqual(JsonValueKind.Null, completed.GetProperty("finishedAt").ValueKind);

        var list = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/inventories?period={_startPeriod}"));
        Assert.Equal(1, list.GetProperty("total").GetInt32());
        Assert.Equal(2, list.GetProperty("items")[0].GetProperty("lineCount").GetInt32());
        Assert.Equal(2, list.GetProperty("items")[0].GetProperty("differenceCount").GetInt32());

        // 跨账套访问盘点单必须 404。
        var otherSet = await SendAsync(_client, HttpMethod.Get,
            $"/accountsets/{Guid.NewGuid()}/fixedassets/v2/inventories/{inventoryId}");
        Assert.Equal(HttpStatusCode.NotFound, otherSet.StatusCode);
    }

    [Fact]
    public async Task InventoryV2_RequiresRecountAfterVersionChange_ThenTransferUpdatesCard()
    {
        await ActivateWithOneCardAsync();
        Guid assetId;
        using (var db = _factory.NewContext())
        {
            assetId = db.FixedAssets.Single().Id;
        }

        var inventory = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/inventories", new
        {
            title = "错位专项盘点",
            period = _startPeriod,
        }));
        var inventoryId = inventory.GetProperty("id").GetGuid();
        var lineId = inventory.GetProperty("lines")[0].GetProperty("id").GetGuid();

        var recorded = await ReadOkAsync(await SendAsync(_client, HttpMethod.Put,
            $"{Base}/inventories/{inventoryId}/lines/{lineId}", new
            {
                result = 2,
                actualLocation = "三号楼",
                actualOccupant = "赵六",
            }));
        await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/inventories/{inventoryId}/review", new
        {
            items = new object[]
            {
                new { lineId, expectedRevision = recorded.GetProperty("revision").GetInt64(), decision = 2 },
            },
        }));
        var reviewed = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/inventories/{inventoryId}"));
        var lineRev = reviewed.GetProperty("lines")[0].GetProperty("revision").GetInt64();

        // 冻结后卡片版本变化（价值调整）。
        var adjust = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/documents", new
        {
            kind = 4,
            way = "业务单据",
            docDate = $"{_startPeriod / 100}-01-18",
            period = _startPeriod,
            reason = "盘点期间调整",
            lines = new object[]
            {
                new { assetId, costDelta = 100m, counterAccountId = _expenseAccountId.ToString() },
            },
        }));
        await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/documents/{adjust.GetProperty("id").GetGuid()}/apply"));

        // 版本变化后直接处理差异必须 409，要求复盘。
        var staleResolve = await SendAsync(_client, HttpMethod.Post, $"{Base}/inventories/{inventoryId}/resolve", new
        {
            lineId,
            handling = "transfer",
            expectedRevision = lineRev,
            targetLocation = "三号楼",
            targetOccupant = "赵六",
        });
        Assert.Equal(HttpStatusCode.Conflict, staleResolve.StatusCode);
        Assert.Contains("ASSET_INVENTORY_RECOUNT", await staleResolve.Content.ReadAsStringAsync());

        // 要求复盘；复盘未重新确认前不能完成盘点。
        var recount = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/inventories/{inventoryId}/review", new
        {
            items = new object[]
            {
                new { lineId, expectedRevision = lineRev, decision = 4, reason = "卡片版本已变，需复盘" },
            },
        }));
        var recountLine = recount.GetProperty("lines")[0];
        var blockedComplete = await SendAsync(_client, HttpMethod.Post, $"{Base}/inventories/{inventoryId}/complete");
        Assert.Equal(HttpStatusCode.BadRequest, blockedComplete.StatusCode);
        Assert.Contains("ASSET_INVENTORY_NOT_READY", await blockedComplete.Content.ReadAsStringAsync());

        // 复盘重新核实并确认后，冻结版本刷新为当前版本，可按新版本发调拨。
        var rerecord = await ReadOkAsync(await SendAsync(_client, HttpMethod.Put,
            $"{Base}/inventories/{inventoryId}/lines/{lineId}", new
            {
                expectedRevision = recountLine.GetProperty("revision").GetInt64(),
                result = 2,
                note = "已复盘，实物确在三号楼",
                actualLocation = "三号楼",
                actualOccupant = "赵六",
            }));
        var rereview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/inventories/{inventoryId}/review", new
        {
            items = new object[]
            {
                new { lineId, expectedRevision = rerecord.GetProperty("revision").GetInt64(), decision = 2 },
            },
        }));
        var finalLine = rereview.GetProperty("lines")[0];
        var transferred = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/inventories/{inventoryId}/resolve", new
        {
            lineId,
            handling = "transfer",
            expectedRevision = finalLine.GetProperty("revision").GetInt64(),
            targetLocation = "三号楼",
            targetOccupant = "赵六",
        }));
        Assert.True(transferred.GetProperty("processed").GetBoolean());

        var card = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/cards/{assetId}?period={_startPeriod}"));
        Assert.Equal("三号楼", card.GetProperty("location").GetString());
        Assert.Equal("赵六", card.GetProperty("occupant").GetString());
        Assert.Equal(10100m, card.GetProperty("originValue").GetDecimal());

        var completed = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/inventories/{inventoryId}/complete"));
        Assert.Equal(2, completed.GetProperty("status").GetInt32());
    }

    [Fact]
    public async Task Reports_DrillDown_AggregateByPeriodAccountAndCheck()
    {
        await ActivateWithOneCardAsync();
        var next = NextPeriod(_startPeriod);

        var preview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/periods/{next}/preview"));
        var charge = preview.GetProperty("totalCharge").GetDecimal();
        Assert.True(charge > 0m);
        await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/periods/{next}/confirm", new
        {
            period = next,
            inputRevision = preview.GetProperty("inputRevision").GetInt64(),
        }, "report-confirm-key"));

        var summary = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get,
            $"{Base}/reports/summary?fromPeriod={next}&toPeriod={next}"));
        Assert.Equal("summary", summary.GetProperty("kind").GetString());
        Assert.Equal(1, summary.GetProperty("rowCount").GetInt32());
        var row = summary.GetProperty("rows")[0];
        Assert.Contains("FA-V2-001", row.GetProperty("label").GetString());
        Assert.Equal(charge, row.GetProperty("depreciation").GetDecimal());
        Assert.Equal(10000m, row.GetProperty("closingCost").GetDecimal());
        Assert.Equal(charge, row.GetProperty("closingAccum").GetDecimal());

        var dep = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get,
            $"{Base}/reports/depreciation?fromPeriod={next}&toPeriod={next}"));
        Assert.Equal(charge, dep.GetProperty("totalAmount").GetDecimal());

        var depSummary = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get,
            $"{Base}/reports/dep-summary?fromPeriod={next}&toPeriod={next}&accountId={_expenseAccountId}"));
        Assert.Equal(1, depSummary.GetProperty("rowCount").GetInt32());
        Assert.Equal(charge, depSummary.GetProperty("rows")[0].GetProperty("amount").GetDecimal());
        Assert.Contains("660201", depSummary.GetProperty("rows")[0].GetProperty("label").GetString());

        var check = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get,
            $"{Base}/reports/check?fromPeriod={next}&toPeriod={next}"));
        Assert.Equal(1, check.GetProperty("rowCount").GetInt32());
        Assert.Equal(charge, check.GetProperty("totalAmount").GetDecimal());

        // 非法类型与倒序期间均 400。
        var badKind = await SendAsync(_client, HttpMethod.Get,
            $"{Base}/reports/unknown?fromPeriod={next}&toPeriod={next}");
        Assert.Equal(HttpStatusCode.BadRequest, badKind.StatusCode);
        var reversed = await SendAsync(_client, HttpMethod.Get,
            $"{Base}/reports/summary?fromPeriod={next}&toPeriod={_startPeriod}");
        Assert.Equal(HttpStatusCode.BadRequest, reversed.StatusCode);
    }

    [Fact]
    public async Task AfterActivation_GlOpeningBalanceEditIsRejected_AndBalanceUnchanged()
    {
        // 启用后总账期初已锁定：改原值必须被拒，且余额分毫不动。
        await ActivateWithOneCardAsync("lock-after-activate");
        var response = await SendAsync(_client, HttpMethod.Put,
            $"/accountsets/{_accountSetId}/accounts/opening-balances",
            new { items = new[] { new { accountId = _costAccountId, amount = 8888m } } });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var db = _factory.NewContext();
        Assert.Equal(10000m, db.Accounts.Single(a => a.Id == _costAccountId).OpeningBalance);
    }

    [Fact]
    public async Task Activation_IsRejectedWhenAnotherFixedCategoryAccountIsNotMapped()
    {
        // 再建一个固定资产类别绑定 160102 末级科目，期初余额 3000；资本改为 13000。
        Guid otherCostId;
        using (var db = _factory.NewContext())
        {
            var cost = Account.CreateRoot(_accountSetId, "160102", "固定资产-其他", AccountCategory.Asset,
                BalanceDirection.Debit);
            cost.SetOpeningBalance(3000m);
            otherCostId = cost.Id;
            var category = FixedAssetCategory.Create(_accountSetId, "03", "运输工具",
                DepreciationMethod.StraightLine, FixedAssetAttr.Fixed, cost.Id, 48, 0m);
            db.Accounts.Add(cost);
            db.FixedAssetCategories.Add(category);
            var equity = db.Accounts.Single(a => a.Code == "400101");
            equity.SetOpeningBalance(13000m);
            db.SaveChanges();
        }

        // 映射仍只挂原 160101、单卡原值 10000：160102 的 3000 无人认领，全账不平，启用拒绝。
        var (batchId, revision, sourceToken) = await SaveDraftWithAsync(
            Mapping(), new object[] { Card("FA-PARTIAL-001") }, false, "partial-mapping-draft");
        var preview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/openings/preview"));
        var line = preview.GetProperty("lines").EnumerateArray().Single(x => x.GetProperty("accountId").GetGuid() == otherCostId);
        Assert.Equal(3000m, line.GetProperty("difference").GetDecimal());
        var activate = await SendAsync(_client, HttpMethod.Post, $"{Base}/openings/activate", new
        {
            batchId, revision, sourceToken, noAssets = false,
        }, "partial-mapping-activate");
        Assert.Equal(HttpStatusCode.BadRequest, activate.StatusCode);
        var body = await activate.Content.ReadAsStringAsync();
        Assert.Contains("ASSET_OPENING_NOT_READY", body);
        using var check = _factory.NewContext();
        Assert.Empty(check.FaBooks);
        Assert.Empty(check.FixedAssets);
    }

    private async Task<(Guid BatchId, long Revision, string SourceToken)> SaveDraftAtPeriodAsync(
        int startPeriod, string key, object[]? cards = null)
    {
        // 与 SaveDraftWithAsync 相同，但允许指定期初期间（用于选未来期间的场景）。
        var preview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/openings/preview?startPeriod={startPeriod}"));
        var draft = await ReadOkAsync(await SendAsync(_client, HttpMethod.Put, $"{Base}/openings/draft", new
        {
            startPeriod,
            expectedRevision = 0L,
            sourceToken = preview.GetProperty("sourceToken").GetString(),
            mappings = Mapping(),
            cards = cards ?? new[] { Card("FA-PERIOD-001") },
            noAssets = false,
        }, key));
        return (draft.GetProperty("batchId").GetGuid(), draft.GetProperty("revision").GetInt64(),
            preview.GetProperty("sourceToken").GetString()!);
    }

    [Fact]
    public async Task OpeningCards_MidyearInitialization_RejectsCurrentMonthAndRequiresExplicitYearToDateCharge()
    {
        var july = _startPeriod / 100 * 100 + 7;
        var sameMonth = Card("FA-JULY", startDate: $"{_startPeriod / 100}-07-01");
        var missingCharge = Card("FA-MISSING-YTD", ytdCharge: null);
        var explicitZero = Card("FA-ZERO-YTD");

        var preview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/openings/import-preview", new
        {
            startPeriod = july,
            rows = new[] { sameMonth, missingCharge, explicitZero },
        }));
        var rows = preview.GetProperty("rows");
        Assert.Equal("异常", rows[0].GetProperty("action").GetString());
        Assert.Contains("开始使用日期", rows[0].GetProperty("errors").GetRawText());
        Assert.Equal("待补", rows[1].GetProperty("action").GetString());
        Assert.Equal("新增", rows[2].GetProperty("action").GetString());
        var validCards = preview.GetProperty("cards");
        Assert.Equal(2, validCards.GetArrayLength());
        Assert.Equal(JsonValueKind.Null, validCards[0].GetProperty("ytdCharge").ValueKind);
        Assert.Equal(0m, validCards[1].GetProperty("ytdCharge").GetDecimal());

        // 草稿保留待补资料，正式核对必须识别同月卡和未填折旧。
        var (batchId, revision, sourceToken) = await SaveDraftAtPeriodAsync(
            july, "midyear-rules", [sameMonth, missingCharge]);
        var validation = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/openings/validate", new
        {
            batchId, revision, sourceToken,
        }));
        Assert.False(validation.GetProperty("ready").GetBoolean());
        var errors = validation.GetProperty("rowErrors").EnumerateArray().ToList();
        Assert.Contains(errors, error => error.GetProperty("row").GetInt32() == 1
            && error.GetProperty("column").GetString() == "开始使用日期");
        Assert.Contains(errors, error => error.GetProperty("row").GetInt32() == 2
            && error.GetProperty("column").GetString() == "当年已提");
    }

    [Fact]
    public async Task OpeningPeriod_LaterThanUnclosedStartPeriod_SavesButCannotActivate()
    {
        // 1 月建账且 1 月未关账：期初选 3 月，草稿可保存，但启用必须被拒。
        var march = _startPeriod / 100 * 100 + 3;
        var (batchId, revision, sourceToken) = await SaveDraftAtPeriodAsync(march, "later-period-draft");

        var activate = await SendAsync(_client, HttpMethod.Post, $"{Base}/openings/activate", new
        {
            batchId, revision, sourceToken, noAssets = false,
        }, "later-period-activate");
        Assert.Equal(HttpStatusCode.Conflict, activate.StatusCode);
        Assert.Contains("ASSET_OPENING_PERIOD_LOCKED", await activate.Content.ReadAsStringAsync());
        using var db = _factory.NewContext();
        Assert.Empty(db.FaBooks);
    }

    [Fact]
    public async Task Activation_IsRejectedWhenAssetsEmpty_ButTrialStillUnbalanced()
    {
        // 资产科目原值全部置零、资本保留 10000：无卡片也全账不平，启用必须拒绝。
        await SetOpeningAsync(_costAccountId, 0m);
        var (batchId, revision, sourceToken) = await SaveDraftWithAsync(
            Mapping(), Array.Empty<object>(), true, "empty-assets-draft");

        var activate = await SendAsync(_client, HttpMethod.Post, $"{Base}/openings/activate", new
        {
            batchId, revision, sourceToken, noAssets = true,
        }, "empty-assets-activate");
        Assert.Equal(HttpStatusCode.BadRequest, activate.StatusCode);
        var body = await activate.Content.ReadAsStringAsync();
        Assert.True(body.Contains("不平") || body.Contains("ASSET_OPENING_NOT_EMPTY"), body);
        using var db = _factory.NewContext();
        Assert.Empty(db.FaBooks);
        Assert.Equal(10000m, db.Accounts.Single(a => a.Code == "400101").OpeningBalance);
    }

    [Fact]
    public async Task DraftSave_TwoConsecutiveRequestsWithSameStaleRevision_SecondIsConflict()
    {
        // 初次保存后 revision=1；连续两次不同幂等键都携带旧的 expectedRevision=1，第二次必须 409。
        var firstPreview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/openings/preview"));
        var token = firstPreview.GetProperty("sourceToken").GetString();
        var first = await ReadOkAsync(await SendAsync(_client, HttpMethod.Put, $"{Base}/openings/draft", new
        {
            startPeriod = _startPeriod,
            expectedRevision = 0L,
            sourceToken = token,
            mappings = Mapping(),
            cards = new object[] { Card("FA-REV-001") },
            noAssets = false,
        }, "revision-first-save"));
        Assert.Equal(1L, first.GetProperty("revision").GetInt64());

        var okAgain = await ReadOkAsync(await SendAsync(_client, HttpMethod.Put, $"{Base}/openings/draft", new
        {
            startPeriod = _startPeriod,
            expectedRevision = 1L,
            sourceToken = token,
            mappings = Mapping(),
            cards = new object[] { Card("FA-REV-001", origin: 11000m) },
            noAssets = false,
        }, "revision-second-save"));
        Assert.Equal(2L, okAgain.GetProperty("revision").GetInt64());

        // 两次请求都携带同一个旧 revision=1：第二次键不同、版本已过期 → 409。
        var stale = await SendAsync(_client, HttpMethod.Put, $"{Base}/openings/draft", new
        {
            startPeriod = _startPeriod,
            expectedRevision = 1L,
            sourceToken = token,
            mappings = Mapping(),
            cards = new object[] { Card("FA-REV-001", origin: 12000m) },
            noAssets = false,
        }, "revision-stale-save");
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
    }

    [Fact]
    public async Task AfterActivation_PreviewReturnsConfirmedBatch_WithOriginalCards()
    {
        // 已启用后重新 GET preview：回填原批次 batchId、卡片仍是一张，且新增 confirmed 字段为 true。
        var activated = await ActivateWithOneCardAsync("confirmed-preview-activate");
        var confirmedBatchId = activated.GetProperty("batchId").GetGuid();

        var preview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/openings/preview"));
        Assert.Equal(confirmedBatchId, preview.GetProperty("batchId").GetGuid());
        Assert.True(preview.GetProperty("confirmed").GetBoolean());
        var cards = preview.GetProperty("cards").EnumerateArray().ToList();
        Assert.Single(cards);
        Assert.Equal("FA-V2-001", cards[0].GetProperty("code").GetString());
    }

    [Fact]
    public async Task TwoBooks_CanBothStartWithBatchOne()
    {
        await ActivateWithOneCardAsync("book-one");
        using var db = _factory.NewContext();
        var other = AccountSet.Create("测试账套二", "测试单位二", AccountingStandard.Enterprise,
            TaxpayerType.General, "人民币", _startPeriod / 100, 1);
        db.AccountSets.Add(other);
        db.FaOpeningBatches.Add(FaOpeningBatch.Create(other.Id, 1, _startPeriod, _startPeriod - 89));
        await db.SaveChangesAsync();
        Assert.Equal(2, db.FaOpeningBatches.Count(b => b.BatchNo == 1));
    }

    [Fact]
    public async Task OpeningExcel_WorkloadAndSplit_RoundTripAndActivate()
    {
        Guid production;
        using (var db = _factory.NewContext())
        {
            production = AddAccount(db, _accountSetId, "500101", "生产成本", AccountCategory.Cost, BalanceDirection.Debit);
            await db.SaveChangesAsync();
        }
        var card = new
        {
            code = "FA-SPLIT", name = "测试设备", categoryId = _categoryId,
            startDate = $"{_startPeriod / 100 - 1}-01-01", originValue = 10000m,
            method = 2, totalQty = 2000m, usedQty = 200m, totalMonths = 60, residualRate = 5m,
            allocations = new[] { new { debitAccountId = production, percent = 60m },
                new { debitAccountId = _expenseAccountId, percent = 40m } },
        };
        var (batchId, revision, sourceToken) = await SaveDraftWithAsync(Mapping(), [card], false, "split-save");
        var export = await SendAsync(_client, HttpMethod.Get, $"{Base}/openings/export?batchId={batchId}");
        var imported = await UploadOpeningExcelAsync(await export.Content.ReadAsByteArrayAsync(), batchId, _startPeriod);
        Assert.Equal("相同", imported.GetProperty("rows")[0].GetProperty("action").GetString());
        await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/openings/activate",
            new { batchId, revision, sourceToken, noAssets = false }, "split-activate"));
        using var check = _factory.NewContext();
        Assert.Equal(2000m, check.FaVersions.Single().TotalQty);
        Assert.Equal(2, check.FaAllocations.Count());
        var assetId = check.FaVersions.Single().AssetId;
        var period = _startPeriod;
        var preview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/periods/{period}/preview"));
        Assert.True(preview.GetProperty("workloads")[0].GetProperty("missing").GetBoolean());
        var saved = await ReadOkAsync(await SendAsync(_client, HttpMethod.Put, $"{Base}/periods/{period}/workloads",
            new { period, inputRevision = preview.GetProperty("inputRevision"), items = new[] { new { assetId, quantity = 180m } } }));
        var confirmed = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/periods/{period}/confirm",
            new { period, inputRevision = saved.GetProperty("inputRevision") }, "split-confirm"));
        Assert.Equal(950m, confirmed.GetProperty("totalCharge").GetDecimal());
        Assert.Equal(380m, check.FaMonths.Single().UsedQty);
        await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/postings/generate",
            new { period, word = "记", date = $"{period / 100}-01-31" }, "split-post"));
        Assert.Equal(570m, check.VoucherEntries.Single(e => e.AccountId == production).Debit);
        Assert.Equal(380m, check.VoucherEntries.Single(e => e.AccountId == _expenseAccountId).Debit);
        Assert.Equal(950m, check.VoucherEntries.Single(e => e.AccountId == _accumAccountId).Credit);
    }

    [Fact]
    public async Task SameCategory_DifferentPoliciesAndDepartments_PostSeparateDebits()
    {
        var first = AssistItem.Create(_accountSetId, AssistType.Department, "D01", "测试部门甲");
        var second = AssistItem.Create(_accountSetId, AssistType.Department, "D02", "测试部门乙");
        using (var db = _factory.NewContext())
        {
            db.AssistItems.AddRange(first, second);
            db.Accounts.Single(a => a.Id == _expenseAccountId).SetAssistTypes([(AssistType.Department, true)]);
            await db.SaveChangesAsync();
        }
        object Device(string code, int months, decimal rate, Guid deptId) => new
        {
            code, name = "测试设备", categoryId = _categoryId, startDate = $"{_startPeriod / 100 - 1}-12-01",
            originValue = 5000m, method = 1, totalMonths = months, residualRate = rate,
            debitAccountId = _expenseAccountId, deptId,
        };
        var (batchId, revision, sourceToken) = await SaveDraftWithAsync(Mapping(),
            [Device("A", 50, 0m, first.Id), Device("B", 25, 5m, second.Id)], false, "dept-save");
        await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/openings/activate",
            new { batchId, revision, sourceToken, noAssets = false }, "dept-activate"));
        var period = _startPeriod;
        var preview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/periods/{period}/preview"));
        Assert.Equal(290m, preview.GetProperty("totalCharge").GetDecimal());
        var inputRevision = preview.GetProperty("inputRevision").GetInt64();
        await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/periods/{period}/confirm",
            new { period, inputRevision }, "dept-confirm"));
        await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/postings/generate",
            new { period, word = "记", date = $"{period / 100}-01-31" }, "dept-post"));
        using var check = _factory.NewContext();
        var entries = check.VoucherEntries.Include(e => e.Assists).Where(e => e.AccountId == _expenseAccountId)
            .ToList().ToDictionary(e => e.Assists.Single().AssistItemId, e => e.Debit);
        Assert.Equal(100m, entries[first.Id]);
        Assert.Equal(190m, entries[second.Id]);
    }

    [Fact]
    public async Task AssistOpening_WritesBlankDetails_AndRejectsWrongDepartmentWithEqualTotal()
    {
        var dept = AssistItem.Create(_accountSetId, AssistType.Department, "D01", "测试部门甲");
        var other = AssistItem.Create(_accountSetId, AssistType.Department, "D02", "测试部门乙");
        using (var db = _factory.NewContext())
        {
            db.AssistItems.AddRange(dept, other);
            var account = db.Accounts.Single(a => a.Id == _costAccountId);
            account.SetOpeningBalance(0);
            account.SetAssistTypes([(AssistType.Department, true)]);
            await db.SaveChangesAsync();
        }
        var card = new
        {
            code = "FA-DEPT", name = "测试设备", categoryId = _categoryId, deptId = dept.Id,
            startDate = $"{_startPeriod / 100 - 1}-12-01", originValue = 10000m,
            method = 1, totalMonths = 50, residualRate = 0m, debitAccountId = _expenseAccountId,
        };
        var (batchId, revision, _) = await SaveDraftWithAsync(Mapping(), [card], false, "assist-save");
        var preview = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/openings/gl-preview?batchId={batchId}&revision={revision}"));
        await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/openings/gl-apply", new
        {
            batchId, revision, proposalToken = preview.GetProperty("proposalToken").GetString(),
            confirmedAccountIds = new[] { _costAccountId },
        }, "assist-apply"));
        using (var db = _factory.NewContext())
        {
            var account = db.Accounts.Include(a => a.OpeningAssistLines).Single(a => a.Id == _costAccountId);
            var line = Assert.Single(account.OpeningAssistLines);
            Assert.Equal(10000m, line.OpeningBalance);
            Assert.Equal(dept.Id, OpeningAssistCombo.Parse(line.ComboKey).Single().ItemId);
            account.RemoveOpeningAssistLine(line.Id);
            var key = OpeningAssistCombo.Normalize([new(AssistType.Department, other.Id)]);
            var swapped = account.GetOrCreateOpeningAssistLine(Guid.Empty, key);
            swapped.SetAmounts(10000m, 0m);
            db.AccountOpeningAssistLines.Add(swapped);
            await db.SaveChangesAsync();
        }
        var refreshed = await ReadOkAsync(await SendAsync(_client, HttpMethod.Get, $"{Base}/openings/preview"));
        var check = await ReadOkAsync(await SendAsync(_client, HttpMethod.Post, $"{Base}/openings/validate", new
        {
            batchId = refreshed.GetProperty("batchId"), revision = refreshed.GetProperty("revision"),
            sourceToken = refreshed.GetProperty("sourceToken"),
        }));
        Assert.False(check.GetProperty("ready").GetBoolean());
        Assert.Equal(2, check.GetProperty("lines").EnumerateArray().Count(l => l.GetProperty("difference").GetDecimal() != 0));
    }
}
