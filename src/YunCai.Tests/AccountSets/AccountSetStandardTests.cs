using YunCai.Modules.AccountSets.Domain;
using Xunit;

namespace YunCai.Tests.AccountSets;

/// <summary>
/// 可建账的会计准则：企业、小企业、民非等六套准则各有预置科目表；
/// 已建账套可在六套准则之间自由切换，切换只改准则本身，不自动替换既有科目与凭证。
/// </summary>
public static class AccountSetStandardTests
{
    private static readonly AccountingStandard[] AllStandards =
    [
        AccountingStandard.Enterprise,
        AccountingStandard.SmallBusiness,
        AccountingStandard.NonProfit,
        AccountingStandard.NewEnterprise2006,
        AccountingStandard.EnterpriseCurrent,
        AccountingStandard.NonProfit2024,
    ];

    private static AccountSet Create(AccountingStandard standard) =>
        AccountSet.Create(
            "测试账套",
            "测试账套有限公司",
            standard,
            TaxpayerType.General,
            "人民币",
            2026,
            1);

    [Theory]
    [InlineData(AccountingStandard.Enterprise)]
    [InlineData(AccountingStandard.SmallBusiness)]
    [InlineData(AccountingStandard.NonProfit)]
    [InlineData(AccountingStandard.NewEnterprise2006)]
    [InlineData(AccountingStandard.EnterpriseCurrent)]
    [InlineData(AccountingStandard.NonProfit2024)]
    public static void Create_accepts_standard_with_preset_chart(AccountingStandard standard)
    {
        Assert.Equal(standard, Create(standard).Standard);
    }

    [Fact]
    public static void Create_rejects_unsupported_standard()
    {
        // 没有预置科目表的准则取值（脏数据或将来新增却忘了配表）不得建账。
        var ex = Assert.Throws<ArgumentException>(() => Create((AccountingStandard)99));

        Assert.Contains("会计准则取值无效", ex.Message);
    }

    [Fact]
    public static void Any_standard_can_switch_to_any_other()
    {
        foreach (var from in AllStandards)
        {
            foreach (var to in AllStandards)
            {
                var set = Create(from);

                set.UpdateProfile("测试账套有限公司", to, TaxpayerType.General, "人民币");

                Assert.Equal(to, set.Standard);
            }
        }
    }

    [Fact]
    public static void UpdateProfile_rejects_unsupported_standard()
    {
        var set = Create(AccountingStandard.Enterprise);

        var ex = Assert.Throws<ArgumentException>(() =>
            set.UpdateProfile("测试账套有限公司", (AccountingStandard)99, TaxpayerType.General, "人民币"));

        Assert.Contains("会计准则取值无效", ex.Message);
        Assert.Equal(AccountingStandard.Enterprise, set.Standard);
    }
}
