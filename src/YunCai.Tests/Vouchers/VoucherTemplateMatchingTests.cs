using YunCai.Modules.Vouchers.Domain;
using Xunit;

namespace YunCai.Tests.Vouchers;

/// <summary>
/// 统一凭证模板的智能匹配与角色解析（纯领域，无数据库）：
/// 日记账按「摘要 + 备注」命中摘要关键字，发票按商品 / 客户 / 种类命中，
/// 发票三档科目（对方 / 收入或商品 / 税额）由模板行的取值来源解析。
/// </summary>
public sealed class VoucherTemplateMatchingTests
{
    private static Guid NewId() => Guid.NewGuid();

    [Fact]
    public void JournalMatch_HitsOnSummaryOrRemarkKeyword_AndCounterIsNonMoneyLine()
    {
        var money = NewId();
        var expense = NewId();
        var template = VoucherTemplate.Create(NewId(), "回收顾客二手光盘", VoucherTemplateType.DailyExpense);
        template.SetSummaryKeywords("回收,二手");
        // 借 店铺顾客回收(expense) 100%，贷 支付宝(money) 100%
        template.ReplaceLines(
        [
            ("回收顾客二手光盘", expense, true, TemplateValueSource.EntryAmount, 100m),
            ("支付宝付款", money, false, TemplateValueSource.EntryAmount, 100m),
        ]);

        // 摘要不含关键词、备注含「回收」也应命中（摘要 + 备注合并文本）
        Assert.True(template.JournalMatchScore("7月流水 回收") > 0);
        Assert.Equal(expense, template.JournalCounterAccountId(money));

        // 只有一行且就是货币资金科目时没有对方科目
        var onlyMoney = VoucherTemplate.Create(NewId(), "只有货币资金", VoucherTemplateType.Other);
        onlyMoney.SetSummaryKeywords("转账");
        onlyMoney.ReplaceLines([("转账", money, true, TemplateValueSource.EntryAmount, 100m)]);
        Assert.Null(onlyMoney.JournalCounterAccountId(money));
    }

    [Fact]
    public void JournalMatch_NoKeywordHit_ScoresZero()
    {
        var template = VoucherTemplate.Create(NewId(), "无关键字", VoucherTemplateType.Other);
        template.SetSummaryKeywords("快递");

        Assert.Equal(0, template.JournalMatchScore("银行手续费"));
    }

    [Fact]
    public void InvoiceMatch_ScoresAcrossGoodsPartnerType_AndDirectionGate()
    {
        var template = VoucherTemplate.Create(NewId(), "销售货物", VoucherTemplateType.Sales);
        template.SetDirection(TemplateDirection.Sales);
        template.SetGoodsKeywords("游戏光盘");

        Assert.True(template.InvoiceDirectionMatches(1));  // 销项
        Assert.False(template.InvoiceDirectionMatches(2)); // 进项被方向挡住
        Assert.True(template.InvoiceMatchScore("二手游戏光盘", "光盘店铺顾客", "增值税普通发票") > 0);
        Assert.Equal(0, template.InvoiceMatchScore("备份U盘", "光盘店铺顾客", "增值税普通发票"));
    }

    [Fact]
    public void InvoiceRoleAccounts_DerivedFromLineValueSource()
    {
        var counter = NewId();
        var income = NewId();
        var tax = NewId();
        var template = VoucherTemplate.Create(NewId(), "销售商品或服务", VoucherTemplateType.Sales);
        template.ReplaceLines(
        [
            ("销售商品", counter, true, TemplateValueSource.InvoiceTotal, 100m),
            ("确认收入", income, false, TemplateValueSource.InvoiceAmount, 100m),
            ("销项税额", tax, false, TemplateValueSource.InvoiceTax, 100m),
        ]);

        Assert.Equal(counter, template.CounterAccountId);
        Assert.Equal(income, template.SubjectAccountId);
        Assert.Equal(tax, template.TaxAccountId);
    }

    [Fact]
    public void InvoiceRoleAccounts_MissingSource_ReturnsNull()
    {
        var income = NewId();
        var template = VoucherTemplate.Create(NewId(), "无税模板", VoucherTemplateType.Sales);
        template.ReplaceLines(
        [
            ("确认收入", income, false, TemplateValueSource.InvoiceAmount, 100m),
        ]);

        Assert.Null(template.CounterAccountId);
        Assert.Equal(income, template.SubjectAccountId);
        Assert.Null(template.TaxAccountId);
    }
}
