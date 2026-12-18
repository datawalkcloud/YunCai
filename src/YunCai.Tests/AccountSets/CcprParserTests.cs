using YunCai.Modules.AccountSets.Infrastructure;
using Xunit;

namespace YunCai.Tests.AccountSets;

/// <summary>
/// 中间价报文解析器测试：直接标价、百单位日元、间接标价取倒数、占位符跳过、按日期倒序。
/// 样本取自 chinamoney CcprHisNew 真实响应（2026-12-18）。
/// </summary>
public sealed class CcprParserTests
{
    private static string SampleJson()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Resources", "chinamoney_ccpr_sample.json");
        return File.ReadAllText(path);
    }

    [Fact]
    public void Parse_RealSample_LatestFixingFirst()
    {
        var fixings = CcprParser.Parse(SampleJson());

        Assert.NotEmpty(fixings);
        Assert.Equal(new DateOnly(2026, 12, 18), fixings[0].Date);
        Assert.True(fixings[0].Date >= fixings[^1].Date); // 倒序
    }

    [Fact]
    public void Parse_NormalizesDirectHundredAndIndirect()
    {
        var latest = CcprParser.Parse(SampleJson())[0];
        var map = latest.CnyPerUnit;

        // 直接标价 USD/CNY = 6.7060 → 1 USD = 6.7060 CNY。
        Assert.Equal(6.7060m, map["USD"]);
        // 百单位 100JPY/CNY = 4.1495 → 1 JPY = 0.041495 CNY。
        Assert.Equal(0.041495m, map["JPY"]);
        // 间接标价 CNY/MOP = 1.2041 → 1 MOP = 1 / 1.2041 CNY。
        Assert.Equal(Math.Round(1m / 1.2041m, 8), Math.Round(map["MOP"], 8));
        // 间接标价 CNY/RUB = 12.4491 → 1 RUB = 1 / 12.4491 CNY。
        Assert.Equal(Math.Round(1m / 12.4491m, 8), Math.Round(map["RUB"], 8));
    }

    [Fact]
    public void Parse_SkipsPlaceholderCells()
    {
        const string json = """
        {"data":{"head":["USD/CNY","EUR/CNY"]},
         "records":[{"date":"2026-12-18","values":["6.7060","---"]}]}
        """;

        var latest = CcprParser.Parse(json)[0];

        Assert.True(latest.CnyPerUnit.ContainsKey("USD"));
        Assert.False(latest.CnyPerUnit.ContainsKey("EUR")); // 占位符不入库
    }

    [Fact]
    public void Parse_MissingStructure_Throws()
    {
        Assert.ThrowsAny<Exception>(() => CcprParser.Parse("{\"data\":{}}"));
    }
}
