namespace YunCai.Modules.Funds.Domain;

/// <summary>银行代码为金融监管机构编码，不是具体开户网点的联行号。</summary>
public sealed record BankOption(string Code, string Name, bool SupportsConnection);

public static class BankCatalog
{
    public const string Hangzhou = "B0151H233010001";
    public const string Other = "OTHER";
    // 金融监管总局《银行业金融机构法人名单》（截至 2025-06-30）的银行及信用社条目。
    // 编码保持稳定；名单外的新设或境外机构用「其他银行」登记，不开放互联。
    public static IReadOnlyList<BankOption> All { get; } = Load();
    private static readonly HashSet<string> Codes = All.Select(b => b.Code).ToHashSet(StringComparer.Ordinal);

    public static bool Contains(string code) => Codes.Contains(code);

    private static IReadOnlyList<BankOption> Load()
    {
        using var stream = typeof(BankCatalog).Assembly.GetManifestResourceStream("YunCai.BankCatalog.tsv")!;
        using var reader = new StreamReader(stream);
        var items = new List<BankOption>();
        while (reader.ReadLine() is { } line)
        {
            var fields = line.Split('\t');
            items.Add(new BankOption(fields[0], fields[1], fields[0] == Hangzhou));
        }
        items.Add(new BankOption(Other, "其他银行", false));
        return items.AsReadOnly();
    }
}
