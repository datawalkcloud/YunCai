using YunCai.Modules.AccountSets.Domain;
using Xunit;

namespace YunCai.Tests.AccountSets;

/// <summary>
/// 账套身份文本（名称 / 单位 / 本位币）拦截非法字符：控制字符、U+FFFD 替换符、
/// 孤立代理项一律拒写，防止编码错乱的脏数据落库；正常中英文与常用标点照常通过。
/// </summary>
public static class AccountSetIllegalCharTests
{
    private static AccountSet Valid() =>
        AccountSet.Create("杭州数从科技有限公司2026", "杭州数从科技有限公司",
            AccountingStandard.Enterprise, TaxpayerType.General, "人民币", 2026, 12);

    [Fact]
    public static void Create_rejects_replacement_char()
    {
        // U+FFFD 是解码失败的标志，正是「中文丢成问号/乱码」落库前的典型产物。
        var ex = Assert.Throws<ArgumentException>(() =>
            AccountSet.Create("账套\uFFFD2026", "公司", AccountingStandard.Enterprise,
                TaxpayerType.General, "人民币", 2026, 12));

        Assert.Contains("账套名称包含非法字符", ex.Message);
    }

    [Fact]
    public static void Create_rejects_control_char()
    {
        var ex = Assert.Throws<ArgumentException>(() =>
            AccountSet.Create("账套\u0007名", "公司", AccountingStandard.Enterprise,
                TaxpayerType.General, "人民币", 2026, 12));

        Assert.Contains("账套名称包含非法字符", ex.Message);
    }

    [Fact]
    public static void Create_rejects_lone_surrogate()
    {
        // 单个高代理项（无配对低代理）＝非法 UTF-16 码位。
        var ex = Assert.Throws<ArgumentException>(() =>
            AccountSet.Create("账套\uD800", "公司", AccountingStandard.Enterprise,
                TaxpayerType.General, "人民币", 2026, 12));

        Assert.Contains("账套名称包含非法字符", ex.Message);
    }

    [Fact]
    public static void Create_rejects_illegal_base_currency()
    {
        var ex = Assert.Throws<ArgumentException>(() =>
            AccountSet.Create("账套", "公司", AccountingStandard.Enterprise,
                TaxpayerType.General, "人民\uFFFD币", 2026, 12));

        Assert.Contains("记账本位币包含非法字符", ex.Message);
    }

    [Fact]
    public static void Create_accepts_normal_text()
    {
        // 回归：中文、数字、连字符、括号、常用标点不得被误伤。
        var set = AccountSet.Create("测试-账套（2026）A1", "某某有限公司",
            AccountingStandard.Enterprise, TaxpayerType.General, "人民币", 2026, 12);

        Assert.Equal("测试-账套（2026）A1", set.Name);
        Assert.Equal("人民币", set.BaseCurrency);
    }

    [Fact]
    public static void Rename_rejects_illegal_char_and_keeps_old()
    {
        var set = Valid();
        var before = set.Name;

        Assert.Throws<ArgumentException>(() => set.Rename("坏名字\u0000"));

        Assert.Equal(before, set.Name);
    }

    [Fact]
    public static void UpdateProfile_rejects_illegal_company_name_and_keeps_old()
    {
        var set = Valid();
        var before = set.CompanyName;

        Assert.Throws<ArgumentException>(() =>
            set.UpdateProfile("公司\uFFFD", AccountingStandard.Enterprise, TaxpayerType.General, "人民币"));

        Assert.Equal(before, set.CompanyName);
    }
}
