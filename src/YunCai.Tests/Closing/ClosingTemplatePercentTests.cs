using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Accounting.Infrastructure;
using YunCai.Modules.Closing.Application;
using YunCai.Modules.Closing.Domain;
using YunCai.Modules.Closing.Infrastructure;
using YunCai.Modules.Vouchers.Domain;
using YunCai.Modules.Vouchers.Infrastructure;
using YunCai.Tests.Support;
using Xunit;

namespace YunCai.Tests.Closing;

/// <summary>
/// 结转模板「按比例计提」测试：非固定金额行按来源取数 × 计提比例计算（四舍五入到分）；
/// 固定金额行与比例无关。验证通用自动转账引擎的按比例取数口径。
/// </summary>
public sealed class ClosingTemplatePercentTests : IDisposable
{
    private readonly LedgerHarness _h = new();
    private readonly ClosingTemplateService _service;

    public ClosingTemplatePercentTests()
    {
        var ctx = _h.Context;
        _service = new ClosingTemplateService(
            new ClosingTemplateRepository(ctx),
            new AccountSetRepository(ctx),
            new AccountRepository(ctx),
            new VoucherRepository(ctx));
    }

    public void Dispose() => _h.Dispose();

    /// <summary>构造一张本期已过账凭证使来源科目发生额为 baseAmount，再按「取数方式 × percent」预览被测行金额。</summary>
    private decimal PreviewLineAmount(
        Guid source, Guid expense, Guid cash, ClosingTemplateSourceType sourceType, decimal percent, decimal baseAmount)
    {
        var (baseEntry, counter) = sourceType == ClosingTemplateSourceType.PeriodCredit
            ? (_h.Entry("发生额", source, 0m, baseAmount), _h.Entry("对方", cash, baseAmount, 0m))
            : (_h.Entry("发生额", source, baseAmount, 0m), _h.Entry("对方", cash, 0m, baseAmount));
        _h.AddVoucher(new DateOnly(2026, 1, 31), VoucherStatus.Posted, baseEntry, counter);

        var template = new SaveClosingTemplateRequest
        {
            Name = "计提" + percent + (int)sourceType,
            IsEnabled = true,
            Lines =
            [
                new SaveClosingTemplateLineRequest
                {
                    Summary = "按比例计提",
                    AccountId = expense,
                    Direction = BalanceDirection.Debit,
                    SourceType = sourceType,
                    SourceAccountId = source,
                    Percent = percent,
                },
            ],
        };

        _service.CreateAsync(_h.AccountSet.Id, template).GetAwaiter().GetResult();
        var preview = _service.PreviewAsync(_h.AccountSet.Id, 2026, 1).GetAwaiter().GetResult();
        var item = preview.Templates.Single(t => t.Name == template.Name);
        return item.Lines.Single(l => l.AccountId == expense).Amount;
    }

    [Fact]
    public void PeriodCredit_TimesFourteenPercent()
    {
        var source = _h.AddAccount("2211", "应付职工薪酬", AccountCategory.Liability, BalanceDirection.Credit).Id;
        var expense = _h.AddAccount("6602", "福利费", AccountCategory.ProfitAndLoss, BalanceDirection.Debit).Id;
        var cash = _h.AddAccount("1001", "库存现金", AccountCategory.Asset, BalanceDirection.Debit).Id;

        var amount = PreviewLineAmount(source, expense, cash, ClosingTemplateSourceType.PeriodCredit, 14m, 1000m);
        Assert.Equal(140m, amount);
    }

    [Fact]
    public void PeriodDebit_TimesTenPercent_Rounds()
    {
        var source = _h.AddAccount("2212", "其他应收", AccountCategory.Asset, BalanceDirection.Debit).Id;
        var expense = _h.AddAccount("6603", "费用", AccountCategory.ProfitAndLoss, BalanceDirection.Debit).Id;
        var cash = _h.AddAccount("1002", "银行存款", AccountCategory.Asset, BalanceDirection.Debit).Id;

        // 1234.56 × 10% = 123.456 → 四舍五入到分 123.46。
        var amount = PreviewLineAmount(source, expense, cash, ClosingTemplateSourceType.PeriodDebit, 10m, 1234.56m);
        Assert.Equal(123.46m, amount);
    }

    [Fact]
    public void DefaultPercent_FullAmount()
    {
        var source = _h.AddAccount("2213", "应付款", AccountCategory.Liability, BalanceDirection.Credit).Id;
        var expense = _h.AddAccount("6604", "费用", AccountCategory.ProfitAndLoss, BalanceDirection.Debit).Id;
        var cash = _h.AddAccount("1003", "现金", AccountCategory.Asset, BalanceDirection.Debit).Id;

        var amount = PreviewLineAmount(source, expense, cash, ClosingTemplateSourceType.PeriodCredit, 100m, 500m);
        Assert.Equal(500m, amount);
    }
}
