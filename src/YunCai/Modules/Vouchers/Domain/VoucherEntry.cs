using YunCai.Modules.Assist.Domain;
using YunCai.Modules.Accounting.Domain;

namespace YunCai.Modules.Vouchers.Domain
{
    /// <summary>
    /// 记账凭证分录（会计分录）：凭证中的一行，登记某一科目的借方或贷方发生额。
    /// 一条分录只能填写借方或贷方其一。行号由所属 <see cref="Voucher"/> 统一维护，
    /// 分录的创建与修改均通过聚合根进行。
    /// </summary>
    public class VoucherEntry
    {
        private readonly List<VoucherEntryAssist> _assists = new();

        // EF Core 物化实体所需的无参构造函数。
        private VoucherEntry()
        {
        }

        internal VoucherEntry(
            Guid id,
            Guid voucherId,
            string summary,
            Guid accountId,
            decimal debit,
            decimal credit,
            decimal quantity = 0m,
            decimal unitPrice = 0m)
        {
            Id = id;
            VoucherId = voucherId;
            Summary = summary;
            AccountId = accountId;
            Debit = debit;
            Credit = credit;
            Quantity = quantity;
            UnitPrice = unitPrice;
        }

        /// <summary>分录标识。</summary>
        public Guid Id { get; private set; }

        /// <summary>所属凭证标识。</summary>
        public Guid VoucherId { get; private set; }

        /// <summary>凭证内的分录行号（自 1 递增，由凭证重排）。</summary>
        public int LineNumber { get; private set; }

        /// <summary>摘要。</summary>
        public string Summary { get; private set; } = null!;

        /// <summary>会计科目标识（应为末级科目）。</summary>
        public Guid AccountId { get; private set; }

        /// <summary>借方金额。</summary>
        public decimal Debit { get; private set; }

        /// <summary>贷方金额。</summary>
        public decimal Credit { get; private set; }

        /// <summary>数量。仅数量核算科目使用；非数量科目恒为 0。</summary>
        public decimal Quantity { get; private set; }

        /// <summary>单价。仅数量核算科目使用；非数量科目恒为 0。</summary>
        public decimal UnitPrice { get; private set; }

        public Guid? CurrencyId { get; private set; }
        public decimal? ForeignAmount { get; private set; }
        public decimal? ExchangeRate { get; private set; }
        public int? ConvertType { get; private set; }

        internal void SetForeign(ForeignMoney? money)
        {
            CurrencyId = money?.CurrencyId;
            ForeignAmount = money?.ForeignAmount;
            ExchangeRate = money?.ExchangeRate;
            ConvertType = money?.ConvertType;
        }

        /// <summary>
        /// 期末调汇：给一条纯本位币调整分录挂币种标签（原币记 0、借/贷金额为重估差额）。
        /// 使账簿「分币种」聚合时把该调整计入对应币别的本位币发生额，而原币余额不受影响。
        /// </summary>
        internal void SetRevaluationCurrency(Guid currencyId, decimal rate, int convertType)
        {
            CurrencyId = currencyId;
            ForeignAmount = 0m;
            ExchangeRate = rate;
            ConvertType = convertType;
        }

        internal ForeignMoney? CopyForeign(bool negate = false) => CurrencyId is Guid id
            ? new(id, ForeignAmount!.Value * (negate ? -1 : 1), ExchangeRate!.Value, ConvertType!.Value)
            : null;


        /// <summary>该分录登记的辅助核算取值（未启用辅助核算时为空集合）。</summary>
        public IReadOnlyList<VoucherEntryAssist> Assists => _assists;

        /// <summary>由所属凭证设置行号。</summary>
        internal void SetLineNumber(int lineNumber) => LineNumber = lineNumber;

        /// <summary>
        /// 由所属凭证更新分录内容。科目变更会使原有辅助核算维度失效，故一并清空取值，
        /// 由调用方随后通过 <see cref="SetAssists"/> 重新登记。
        /// </summary>
        internal void Update(string summary, Guid accountId, decimal debit, decimal credit, decimal quantity = 0m, decimal unitPrice = 0m)
        {
            if (accountId != AccountId)
            {
                _assists.Clear();
            }

            Summary = summary;
            AccountId = accountId;
            Debit = debit;
            Credit = credit;
            Quantity = quantity;
            UnitPrice = unitPrice;
        }

        /// <summary>由所属凭证整体覆盖辅助核算取值（同一「类别 + 档案」只保留一条）。</summary>
        internal void SetAssists(IReadOnlyCollection<AssistRef> references)
        {
            _assists.Clear();
            foreach (var reference in references.Distinct())
            {
                _assists.Add(VoucherEntryAssist.Create(Id, AccountId, reference));
            }
        }
    }
}
