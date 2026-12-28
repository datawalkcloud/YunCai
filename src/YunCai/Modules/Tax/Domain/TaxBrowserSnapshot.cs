namespace YunCai.Modules.Tax.Domain;

public sealed record TaxBrowserSnapshot(
    Guid AccountSetId,
    string TaxpayerNumber,
    string Dataset,
    string Scope,
    string Payload,
    DateTimeOffset SavedAt);
