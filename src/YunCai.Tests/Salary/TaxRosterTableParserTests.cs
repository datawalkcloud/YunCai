using YunCai.Modules.Salary.Api;
using Xunit;

namespace YunCai.Tests.Salary;

/// <summary>
/// 「税局人员信息采集表」Excel 解析测试（<see cref="TaxRosterTableParser"/>）。
/// 锁死：联系电话/证照号码列名别名映射、明文身份证号推性别与出生日期、脱敏号不推导、噪声行丢弃。
/// </summary>
public sealed class TaxRosterTableParserTests
{
    private static Dictionary<string, string?> Row(params (string Key, string? Value)[] cells)
    {
        var d = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var (k, v) in cells)
        {
            d[k] = v;
        }

        return d;
    }

    [Fact]
    public void Maps_PhoneAndId_ByTaxExportHeaders()
    {
        var sheet = new List<Dictionary<string, string?>>
        {
            Row(("姓名", "韩柯钦"), ("证照号码", "330102196503011234"), ("联系电话", "13400005680")),
        };

        var result = TaxRosterTableParser.Parse(sheet);

        var row = Assert.Single(result.Rows);
        Assert.Equal("韩柯钦", row.Name);
        Assert.Equal("13400005680", row.Phone);
        Assert.Equal("330102196503011234", row.IdNo);
    }

    [Fact]
    public void Derives_GenderAndBirth_FromPlainId_WhenColumnsMissing()
    {
        // 330102 19650301 1 23 4：第7-14位=19650301，第17位=1（奇）→ 男。
        var sheet = new List<Dictionary<string, string?>>
        {
            Row(("姓名", "男职员"), ("证件号码", "330102196503011234")),
        };

        var row = Assert.Single(TaxRosterTableParser.Parse(sheet).Rows);
        Assert.Equal("1965-03-01", row.BirthDate);
        Assert.Equal("男", row.GenderText);
    }

    [Fact]
    public void Uses_ExplicitBirthAndGender_OverDerivation()
    {
        var sheet = new List<Dictionary<string, string?>>
        {
            Row(("姓名", "甲"), ("证照号码", "330102196503011234"), ("出生日期", "1965/03/01"), ("性别", "女")),
        };

        var row = Assert.Single(TaxRosterTableParser.Parse(sheet).Rows);
        Assert.Equal("1965-03-01", row.BirthDate);
        Assert.Equal("女", row.GenderText);
    }

    [Fact]
    public void MaskedId_DoesNotDerive_AndKeepsPhone()
    {
        var sheet = new List<Dictionary<string, string?>>
        {
            Row(("姓名", "乙"), ("证照号码", "3301************34"), ("联系电话", "13800001111")),
        };

        var row = Assert.Single(TaxRosterTableParser.Parse(sheet).Rows);
        // 脱敏号推不出性别/生日；手机号明文照常带出（写档时由 Writable 处理）。
        Assert.Equal("", row.GenderText);
        Assert.Equal("", row.BirthDate);
        Assert.Equal("13800001111", row.Phone);
    }

    [Fact]
    public void Drops_NoiseRows_WithoutNameOrContact()
    {
        var sheet = new List<Dictionary<string, string?>>
        {
            Row(("姓名", ""), ("证照号码", "")),
            Row(("姓名", "丙")), // 既无证件号又无手机号 → 视为噪声
            Row(("姓名", "丁"), ("联系电话", "13700002222")),
        };

        var result = TaxRosterTableParser.Parse(sheet);
        var row = Assert.Single(result.Rows);
        Assert.Equal("丁", row.Name);
    }

    [Fact]
    public void ReportsMissingColumns_WhenHeadersUnrecognized()
    {
        var sheet = new List<Dictionary<string, string?>>
        {
            Row(("员工名字", "张三"), ("身份证", "330102199001011234")),
        };

        var result = TaxRosterTableParser.Parse(sheet);
        Assert.Empty(result.Rows);
        Assert.NotEmpty(result.MissingColumns);
    }

    [Fact]
    public void RealFormat1_ClientNormalList_HeadersAndPlaintext()
    {
        // 真实表头：客户端普通列表导出（境内人员信息列表.xls），证件号/手机号都是明文。
        var sheet = new List<Dictionary<string, string?>>
        {
            Row(
                ("工号", ""), ("姓名", "韩柯钦"), ("证件类型", "居民身份证"), ("证件号码", "341204196503012197"),
                ("性别", "男"), ("出生日期", "1965-03-01"), ("手机号码", "13485585680"),
                ("任职受雇从业日期", "2025-10-22"), ("是否残疾", "否"), ("是否烈属", "否"), ("是否孤老", "否"),
                ("任职受雇从业类型", "雇员")),
        };

        var row = Assert.Single(TaxRosterTableParser.Parse(sheet).Rows);
        Assert.Equal("韩柯钦", row.Name);
        Assert.Equal("341204196503012197", row.IdNo);
        Assert.Equal("13485585680", row.Phone);
        Assert.Equal("男", row.GenderText);
        Assert.Equal("1965-03-01", row.BirthDate);
        Assert.Equal("居民身份证", row.IdTypeText);
        Assert.Equal("雇员", row.EmployTypeText);
        Assert.Equal("2025-10-22", row.HireDate);
    }

    [Fact]
    public void RealFormat2_HallTable_FiltersSubHeaderAndNumberRows()
    {
        // 办税大厅A表采集表：真实人员行 + 子表头行(姓名…) + 列号行(1.0|2.0…)，后两者必须被丢弃。
        var sheet = new List<Dictionary<string, string?>>
        {
            Row(("纳税人姓名（中文）", "韩柯钦"), ("身份证件号码", "341204196503012197"), ("手机号码", "13485585680"),
                ("性别", "男"), ("出生日期", "1965-03-01"), ("身份证件类型", "__201__居民身份证")),
            Row(("纳税人姓名（中文）", "姓名"), ("身份证件号码", "身份证件号码"), ("手机号码", "手机号码")), // 子表头
            Row(("纳税人姓名（中文）", "2.0"), ("身份证件号码", "5.0"), ("手机号码", "21.0")), // 列号行
        };

        var row = Assert.Single(TaxRosterTableParser.Parse(sheet).Rows);
        Assert.Equal("韩柯钦", row.Name);
        Assert.Equal("13485585680", row.Phone);
        // 「__201__居民身份证」剥编码前缀成「居民身份证」。
        Assert.Equal("居民身份证", row.IdTypeText);
    }

    [Fact]
    public void TaxpayerId_FallsBackToIdNo_OnlyWhenIdNoEmpty()
    {
        // 外籍：只有纳税人识别号、没有证件号码 → 兜底写入证件号。
        var foreigner = new List<Dictionary<string, string?>>
        {
            Row(("姓名", "John"), ("纳税人识别号", "15200000000123")),
        };
        Assert.Equal("15200000000123", Assert.Single(TaxRosterTableParser.Parse(foreigner).Rows).IdNo);

        // 居民：证件号码与纳税人识别号都在 → 用证件号码（纳税人识别号不覆盖）。
        var resident = new List<Dictionary<string, string?>>
        {
            Row(("姓名", "韩柯钦"), ("证件号码", "341204196503012197"), ("纳税人识别号", "999999999999999999")),
        };
        Assert.Equal("341204196503012197", Assert.Single(TaxRosterTableParser.Parse(resident).Rows).IdNo);
    }
}
