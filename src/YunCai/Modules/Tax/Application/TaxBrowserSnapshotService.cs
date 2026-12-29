using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Tax.Domain;
using YunCai.TaxGateway.Contracts;

namespace YunCai.Modules.Tax.Application;

public interface ITaxBrowserSnapshotStore
{
    Task<IReadOnlyList<TaxBrowserSnapshot>> ListAsync(
        Guid accountSetId, string taxpayerNumber, string dataset, string[] scopes, CancellationToken cancellationToken);

    Task SaveAsync(IReadOnlyList<TaxBrowserSnapshot> snapshots, CancellationToken cancellationToken);
}

public sealed record TaxBrowserSnapshotInput(string Scope, JsonElement[] Rows, string? LevyType, int? SourceRowCount);
public sealed record TaxBrowserSnapshotResult(
    string Scope, JsonElement[] Rows, string? LevyType, int? SourceRowCount, DateTimeOffset SavedAt);

public sealed class TaxBrowserSnapshotService(IAccountSetRepository accounts, ITaxBrowserSnapshotStore store)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

    public async Task<IReadOnlyList<TaxBrowserSnapshotResult>> ListAsync(
        Guid accountSetId, string dataset, string[] scopes, CancellationToken cancellationToken)
    {
        ValidateScopes(dataset, scopes);
        var taxpayer = await FindTaxpayerAsync(accountSetId, cancellationToken);
        if (taxpayer is null) return [];

        var snapshots = await store.ListAsync(accountSetId, taxpayer, dataset, scopes, cancellationToken);
        return snapshots.Select(ToResult).ToArray();
    }

    public async Task<IReadOnlyList<TaxBrowserSnapshotResult>> SaveAsync(
        Guid accountSetId, string dataset, string taxpayerNumber, TaxBrowserSnapshotInput[] snapshots,
        CancellationToken cancellationToken)
    {
        if (snapshots.Any(snapshot => snapshot is null))
            throw new ArgumentException("同步结果格式无效。");
        ValidateScopes(dataset, snapshots.Select(snapshot => snapshot.Scope).ToArray());
        var taxpayer = await FindTaxpayerAsync(accountSetId, cancellationToken);
        if (taxpayer is null || taxpayer != taxpayerNumber)
            throw new ArgumentException("纳税人识别号不一致，请核对当前账套后重新同步。");

        var now = DateTimeOffset.UtcNow;
        // 先校验整批结果，再一次保存。多年度中任一年失败都不覆盖已有记录。
        var records = snapshots.OrderBy(snapshot => snapshot.Scope, StringComparer.Ordinal).Select(snapshot =>
        {
            if (snapshot.Rows is null || snapshot.Rows.Length > 5_000 || snapshot.LevyType?.Length > 100 ||
                snapshot.SourceRowCount is < 0)
                throw new ArgumentException("同步结果格式或条数超出允许范围。");
            var data = snapshot with
            {
                Rows = snapshot.Rows.Select(row => NormalizeRow(dataset, snapshot.Scope, row)).ToArray(),
                LevyType = dataset == "taxKinds" ? snapshot.LevyType : null,
                SourceRowCount = dataset == "taxKinds" ? snapshot.SourceRowCount : null
            };
            return new TaxBrowserSnapshot(accountSetId, taxpayer, dataset, data.Scope, JsonSerializer.Serialize(data, Json), now);
        }).ToArray();

        await store.SaveAsync(records, cancellationToken);
        var stored = await store.ListAsync(accountSetId, taxpayer, dataset, records.Select(item => item.Scope).ToArray(), cancellationToken);
        return stored.Select(ToResult).ToArray();
    }

    private async Task<string?> FindTaxpayerAsync(Guid accountSetId, CancellationToken cancellationToken)
    {
        var account = await accounts.GetByIdAsync(accountSetId, cancellationToken);
        var taxpayer = account?.TaxpayerNumber?.Trim().ToUpperInvariant();
        return taxpayer is { Length: 18 } &&
            taxpayer.All(c => char.IsAsciiDigit(c) || char.IsAsciiLetterUpper(c)) ? taxpayer : null;
    }

    private static void ValidateScopes(string dataset, string[] scopes)
    {
        var annual = dataset switch
        {
            "financialReports" or "declarations" or "payments" or "certificates" or "certificateVouchers" => true,
            "taxKinds" or "todos" or "corrections" => false,
            _ => throw new ArgumentException("无法识别同步数据类型。")
        };
        if (scopes.Length is < 1 or > 3 || scopes.Distinct(StringComparer.Ordinal).Count() != scopes.Length ||
            scopes.Any(scope => annual
                ? scope is not { Length: 4 } ||
                    !int.TryParse(scope, NumberStyles.None, CultureInfo.InvariantCulture, out var year) || year is < 1900 or > 9998
                : scope != "current"))
            throw new ArgumentException("同步日期范围无效。");
    }

    private static TaxBrowserSnapshotResult ToResult(TaxBrowserSnapshot snapshot)
    {
        var data = JsonSerializer.Deserialize<TaxBrowserSnapshotInput>(snapshot.Payload, Json)!;
        return new(snapshot.Scope, data.Rows, data.LevyType, data.SourceRowCount, snapshot.SavedAt);
    }

    private static JsonElement NormalizeRow(string dataset, string scope, JsonElement row)
    {
        if (row.ValueKind != JsonValueKind.Object || row.GetRawText().Length > 16_384)
            throw new ArgumentException("同步数据行格式无效。");

        try
        {
            // 只保存页面使用的结构化字段，忽略税局原始响应或插件诊断字段。
            return dataset switch
            {
                "financialReports" => Normalize<TaxDeclarationRowDto>(row, item =>
                    !string.IsNullOrWhiteSpace(item.Key) && item.Status == "已申报" && item.Payable == 0 &&
                    (item.DeclareKind.Contains("财务报表") || item.DeclareKind.Contains("财务会计报告")) &&
                    DateOnly.TryParseExact(item.PeriodStart, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start) &&
                    DateOnly.TryParseExact(item.PeriodEnd, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end) &&
                    DateOnly.TryParseExact(item.DeclareDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var filed) &&
                    start <= end && end <= filed && item.DeclareDate.StartsWith(scope, StringComparison.Ordinal)),
                "declarations" => Normalize<TaxDeclarationRowDto>(row, item => item.Key.Length > 0),
                "payments" => Normalize<TaxPaymentRowDto>(row, item => item.Key.Length > 0, keepTreasuryDate: true),
                "certificates" => Normalize<TaxCertificateRowDto>(row, item => item.Key.Length > 0, keepTreasuryDate: true),
                "taxKinds" => Normalize<TaxKindRowDto>(row, item => item.Key.Length > 0 && item.Items is not null && item.Items.All(x => x is not null)),
                "todos" => Normalize<TodoRow>(row, item => item.Name.Length > 0 && item.CanCorrect != false),
                "corrections" => Normalize<CorrectionRow>(row, item =>
                    item.Position > 0 && item.Form.Length > 0 && item.Actions.All(action => action is "更正" or "作废")),
                "certificateVouchers" => Normalize<CertificateVoucher>(row, item => item.VoucherNo.Length > 0),
                _ => throw new ArgumentException("无法识别同步数据类型。")
            };
        }
        catch (JsonException)
        {
            throw new ArgumentException("同步数据行格式无效。");
        }
    }

    private static JsonElement Normalize<T>(JsonElement row, Func<T, bool> valid, bool keepTreasuryDate = false) where T : class
    {
        var item = row.Deserialize<T>(Json);
        if (item is null || !valid(item))
            throw new ArgumentException("同步数据行缺少有效字段。");

        // 只有缴款和完税证明快照额外保留入退库日期，不改变旧版网关 DTO。
        if (!keepTreasuryDate || !row.TryGetProperty("treasuryDate", out var date))
            return JsonSerializer.SerializeToElement(item, Json);

        if (date.ValueKind != JsonValueKind.String ||
            !DateOnly.TryParseExact(date.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            throw new ArgumentException("入（退）库日期无效。");

        var fields = JsonSerializer.SerializeToNode(item, Json)!.AsObject();
        fields["treasuryDate"] = date.GetString();
        return JsonSerializer.SerializeToElement(fields, Json);
    }

    private sealed record TodoRow(string Name, string DueDate, string Status,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? CanCorrect = null);
    private sealed record CorrectionRow(int Position, string Form, string PeriodStart, string PeriodEnd, string DeclaredOn,
        string Amount, string[] Actions);
    private sealed record CertificateVoucher(string VoucherNo, string PaidOn, string PeriodStart, string PeriodEnd, string AmountText);
}
