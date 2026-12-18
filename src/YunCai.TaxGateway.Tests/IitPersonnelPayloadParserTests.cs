using YunCai.TaxGateway.Contracts;
using YunCai.TaxGateway.Domain;
using YunCai.TaxGateway.Infrastructure;
using Xunit;

namespace YunCai.TaxGateway.Tests;

/// <summary>
/// 个税「人员信息采集」响应的解析测试（<see cref="IitPersonnelPayloadParser"/>）。
///
/// 样例按解析器认得的字段名风格拼出来，锁的是与脱敏号码相关的三条规则：
/// 点过明文开关后同一份名册会按脱敏和明文各回一遍，只留明文；同名两人都只有脱敏号时不能并成一个人；
/// 性别不能拿脱敏号的第 17 位猜。
/// </summary>
public sealed class IitPersonnelPayloadParserTests
{
    private const string Url = "https://etax.chinatax.gov.cn/iit/person/queryRyxx";

    [Fact]
    public void Parse_SameNameMaskedAndPlainId_KeepsOnlyPlainRow()
    {
        var body = """
            {
              "data": {
                "list": [
                  { "xm": "张三", "zjhm": "3301************34" },
                  { "xm": "张三", "zjhm": "330102199001011234" }
                ]
              }
            }
            """;

        var rows = IitPersonnelPayloadParser.Parse(Payload(body), out _);

        // 两条都留下，同步时脱敏那条会先按姓名把档案认走，明文那条再落成新档案 → 一个人变两条。
        var row = Assert.Single(rows);
        Assert.Equal("330102199001011234", row.IdNo);
    }

    [Fact]
    public void Parse_TwoSameNameMaskedIds_KeepsBothRows()
    {
        var body = """
            {
              "data": {
                "list": [
                  { "xm": "李四", "zjhm": "3301************34" },
                  { "xm": "李四", "zjhm": "3301************78" }
                ]
              }
            }
            """;

        var rows = IitPersonnelPayloadParser.Parse(Payload(body), out _);

        // 都没有明文号码时分不出谁是谁，两行都要交给同步按姓名逐个认领。
        Assert.Equal(2, rows.Count);
        Assert.All(rows, row => Assert.Equal("", row.GenderText));
    }

    [Fact]
    public void Parse_GenderInferredOnlyFromRealId()
    {
        var body = """
            {
              "data": {
                "list": [
                  { "xm": "王五", "zjhm": "330102199001011234" },
                  { "xm": "赵六", "zjhm": "330102199001011244" },
                  { "xm": "钱七", "zjhm": "3301************34" }
                ]
              }
            }
            """;

        var rows = IitPersonnelPayloadParser.Parse(Payload(body), out _).ToDictionary(row => row.Name);

        Assert.Equal("男", rows["王五"].GenderText);
        Assert.Equal("女", rows["赵六"].GenderText);
        // 脱敏号也是 18 位，第 17 位照样能取到数字，照推会把整个单位的人按掩码尾巴判成男。
        Assert.Equal("", rows["钱七"].GenderText);
    }

    private static IReadOnlyList<CapturedJsonPayload> Payload(string body)
        => [new CapturedJsonPayload(Url, body)];

    /// <summary>
    /// 真机样本（杭州数从科技 · 韩柯钦 · 2026-12-17 抓自 etax.chinatax.gov.cn 的 queryRyxxcjList）。
    /// 锁死四件事：
    ///   ① 主字段用拼音缩写 sfzjhm/xm/sjhm/rzsgcyrq，不是门户那套 zjhm/xm；
    ///   ② 证件类型走 mc 名（居民身份证），不是 201 码；
    ///   ③ rzsgcyrq 是 13 位毫秒 epoch（CST 零点）→ 必须解析成"当天"，少一天就废；
    ///   ④ 脱敏号照旧不猜性别、不写档（同 e2e 断言）。
    /// </summary>
    [Fact]
    public void Parse_RealItsWithholdingEnvelope_MapsChineseFields()
    {
        var body = """
            {
              "code": "SUCCESS",
              "params": null,
              "message": null,
              "data": {
                "content": [
                  {
                    "cjxh": "200000019625808396",
                    "zrrdah": "200000000523473660",
                    "sfzjlxDm": "201",
                    "sfzjlxmc": "居民身份证",
                    "sfzjhm": "3****************7",
                    "xm": "韩柯钦",
                    "zwxm": "韩柯钦",
                    "sjhm": "",
                    "rzsgcylxDm": "10",
                    "rzsgcylxmc": "雇员",
                    "rzsgcyrq": 1761062400000,
                    "lzrq": null,
                    "gxsj": 1786363470000,
                    "sfyzzt": "1",
                    "sfyzztmc": "验证通过"
                  }
                ],
                "total": 1
              }
            }
            """;

        var row = Assert.Single(IitPersonnelPayloadParser.Parse(Payload(body), out _));

        Assert.Equal("韩柯钦", row.Name);
        Assert.Equal("3****************7", row.IdNo);
        Assert.Equal("居民身份证", row.IdTypeText);
        Assert.Equal("雇员", row.EmployTypeText);
        Assert.Equal("2025-10-22", row.HireDate);
        Assert.Equal("", row.LeaveDate);
        Assert.Equal("验证通过", row.VerifyStateText);
        // 脱敏号第 17 位是 * ，不能猜性别。
        Assert.Equal("", row.GenderText);
    }

    /// <summary>
    /// 全号 + Y 标志：验证出生日期从身份证号第 7–14 位推导、三标志从 cjbz/lsbz/glbz 解析。
    /// 这是单位登记正常、能出明文时的形态。
    /// </summary>
    [Fact]
    public void Parse_FullIdWithReductionFlags_DerivesBirthAndFlags()
    {
        var body = """
            {
              "data": {
                "list": [
                  { "xm": "周八", "sfzjhm": "110101199003074512", "cjbz": "Y", "lsbz": "N", "glbz": "Y" },
                  { "xm": "吴九", "sfzjhm": "310101198512203210", "cjbz": "N", "lsbz": "Y", "glbz": "N" }
                ]
              }
            }
            """;

        var rows = IitPersonnelPayloadParser.Parse(Payload(body), out _).ToDictionary(r => r.Name);

        Assert.Equal("1990-03-07", rows["周八"].BirthDate);
        Assert.Equal("男", rows["周八"].GenderText); // 第17位=1 奇
        Assert.True(rows["周八"].IsDisabled);
        Assert.False(rows["周八"].IsMartyrFamily);
        Assert.True(rows["周八"].IsSoloElder);

        Assert.Equal("1985-12-20", rows["吴九"].BirthDate);
        Assert.True(rows["吴九"].IsMartyrFamily);
        Assert.False(rows["吴九"].IsDisabled);
        Assert.False(rows["吴九"].IsSoloElder);
    }

    /// <summary>
    /// 真机单人详情接口 queryJnwRyxx（杭州数从 · 韩柯钦）：data 是扁平对象，带 csrq/xbDm/sjhm（脱敏）。
    /// 与插件解析器同一口径——列表行 + 详情行同名同证号合并成一条：手机号/生日/性别从详情补上，脱敏号不猜。
    /// </summary>
    [Fact]
    public void Parse_FlatDetailObject_ParsesAlone()
    {
        var body = """
            {
              "code": "SUCCESS",
              "data": {
                "zwxm": "韩柯钦", "sfzjhm": "3****************7", "sfzjlxDm": "201", "sfzjlxmc": "居民身份证",
                "csrq": "1965-03-01", "xbDm": "1", "sjhm": "134****5680",
                "rzsgcylxDm": "10", "rzsgcyrq": 1761062400000, "cjbz": "N", "lsbz": "N", "glbz": "N"
              }
            }
            """;

        var row = Assert.Single(IitPersonnelPayloadParser.Parse(Payload(body), out _));

        Assert.Equal("134****5680", row.Phone);
        Assert.Equal("1965-03-01", row.BirthDate);
        Assert.Equal("男", row.GenderText);
    }

    [Fact]
    public void Parse_ListAndDetailSamePerson_MergesIntoOneRicherRow()
    {
        var list = """
            {
              "code": "SUCCESS",
              "data": {
                "content": [
                  { "cjxh": "200000019625808396", "zrrdah": "200000000523473660", "sfzjlxDm": "201",
                    "sfzjlxmc": "居民身份证", "sfzjhm": "3****************7", "xm": "韩柯钦", "zwxm": "韩柯钦",
                    "sjhm": "", "rzsgcylxDm": "10", "rzsgcylxmc": "雇员", "rzsgcyrq": 1761062400000,
                    "sfyzzt": "1", "sfyzztmc": "验证通过" }
                ],
                "total": 1
              }
            }
            """;
        var detail = """
            {
              "code": "SUCCESS",
              "data": {
                "zwxm": "韩柯钦", "sfzjhm": "3****************7", "sfzjlxDm": "201", "sfzjlxmc": "居民身份证",
                "csrq": "1965-03-01", "xbDm": "1", "sjhm": "134****5680"
              }
            }
            """;

        var payloads = new List<CapturedJsonPayload>
        {
            new("https://etax.chinatax.gov.cn/web/dkdj/ryxx/queryRyxxcjList", list),
            new("https://etax.chinatax.gov.cn/web/dkdj/ryxx/queryJnwRyxx", detail),
        };

        var row = Assert.Single(IitPersonnelPayloadParser.Parse(payloads, out _));

        Assert.Equal("134****5680", row.Phone);
        Assert.Equal("1965-03-01", row.BirthDate);
        Assert.Equal("男", row.GenderText);
        // 列表独有的字段仍在。
        Assert.Equal("雇员", row.EmployTypeText);
        Assert.Equal("验证通过", row.VerifyStateText);
        // 详情没给明文就不编造，证件号仍是脱敏的。
        Assert.Equal("3****************7", row.IdNo);
    }
}
