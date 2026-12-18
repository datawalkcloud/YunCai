namespace YunCai.Modules.Vouchers.Domain
{
    using YunCai.Modules.Assist.Domain;

    /// <summary>
    /// 购销类业务的记账方向。与具体单据类型无关：
    /// 凡「一边挂往来、一边记收入或成本，中间可能有一段税额」的业务都按此登记分录。
    /// </summary>
    public enum BookingDirection
    {
        /// <summary>收入方向（销项）。</summary>
        Sales = 1,

        /// <summary>成本费用方向（进项）。</summary>
        Purchase = 2,
    }

    /// <summary>
    /// 购销业务的标准分录编排：把「金额 / 税额 / 价税合计」按方向落到凭证分录上。
    /// 收入方向 借 对方科目 价税合计 / 贷 收入科目 金额、贷 税额科目 税额；
    /// 成本方向 借 科目 金额、借 税额科目 税额 / 贷 对方科目 价税合计。
    /// 税额为零（免税、不得抵扣等情形）时不产生税额行；金额与税额全为零应由调用方在编单前拒绝。
    /// </summary>
    public static class BookingEntries
    {
        /// <summary>
        /// 按方向登记分录。税额科目为空或税额为零时不登记税额行；
        /// 往来与本科目两行始终登记，金额为零时由 <see cref="Voucher.AddEntry"/> 按单边规则拒绝，
        /// 与既有发票入账的行为保持一致。
        /// <paramref name="subjectAssists"/> 仅挂到收入 / 成本（本科目）行，往来行与税额行不带辅助核算。
        /// </summary>
        public static void Compose(
            Voucher voucher,
            BookingDirection direction,
            string summary,
            Guid counterAccountId,
            Guid subjectAccountId,
            Guid? taxAccountId,
            decimal amount,
            decimal tax,
            IReadOnlyCollection<AssistRef>? subjectAssists = null)
        {
            ArgumentNullException.ThrowIfNull(voucher);
            var withTax = amount + tax;

            if (direction == BookingDirection.Sales)
            {
                voucher.AddEntry(summary, counterAccountId, withTax, 0m);
                voucher.AddEntry(summary, subjectAccountId, 0m, amount, subjectAssists);
                if (tax != 0m && taxAccountId is { } salesTax) voucher.AddEntry(summary, salesTax, 0m, tax);
            }
            else
            {
                voucher.AddEntry(summary, subjectAccountId, amount, 0m, subjectAssists);
                if (tax != 0m && taxAccountId is { } purchaseTax) voucher.AddEntry(summary, purchaseTax, tax, 0m);
                voucher.AddEntry(summary, counterAccountId, 0m, withTax);
            }
        }
    }
}
