using YunCai.Modules.Assist.Domain;

namespace YunCai.Modules.Settlement.Domain
{
    /// <summary>
    /// 核销单聚合根：把一笔收款 / 付款核销到某个往来单位（客户 / 供应商）名下的若干来源分录上，
    /// 每张核销单登记一组「来源分录 + 本次核销金额」的分摊，合计即核销总额。
    /// 核销不改动凭证本身，只建立台账式的对应关系，供未核销余额、账龄与往来对账使用。
    /// 同一来源分录被多张核销单累计分摊，累计不得超过其原始金额。
    /// </summary>
    public class SettlementRecord
    {
        /// <summary>备注最大长度。</summary>
        public const int MaxMemoLength = 200;

        /// <summary>核销说明最大长度。</summary>
        public const int MaxLines = 200;

        private readonly List<SettlementAllocation> _allocations = [];

        // EF Core 物化实体所需的无参构造函数。
        private SettlementRecord()
        {
        }

        private SettlementRecord(Guid id, Guid accountSetId, AssistType assistType, Guid assistItemId, DateOnly date, string memo)
        {
            Id = id;
            AccountSetId = accountSetId;
            AssistType = assistType;
            AssistItemId = assistItemId;
            Date = date;
            Memo = memo;
        }

        /// <summary>核销单标识。</summary>
        public Guid Id { get; private set; }

        /// <summary>所属账套标识。</summary>
        public Guid AccountSetId { get; private set; }

        /// <summary>往来维度（客户 = 应收核销，供应商 = 应付核销）。</summary>
        public AssistType AssistType { get; private set; }

        /// <summary>往来单位档案标识。</summary>
        public Guid AssistItemId { get; private set; }

        /// <summary>核销日期。</summary>
        public DateOnly Date { get; private set; }

        /// <summary>备注 / 摘要。</summary>
        public string Memo { get; private set; } = null!;

        /// <summary>分摊明细。</summary>
        public IReadOnlyList<SettlementAllocation> Allocations => _allocations;

        /// <summary>核销总额（分摊合计）。</summary>
        public decimal TotalAmount => _allocations.Sum(a => a.Amount);

        /// <summary>新建核销单并整体设置分摊明细。</summary>
        public static SettlementRecord Create(
            Guid accountSetId,
            AssistType assistType,
            Guid assistItemId,
            DateOnly date,
            string? memo,
            IEnumerable<(Guid VoucherEntryId, decimal Amount)> allocations)
        {
            ArgumentNullException.ThrowIfNull(allocations);
            if (accountSetId == Guid.Empty)
            {
                throw new ArgumentException("必须指定所属账套。");
            }

            if (assistType != AssistType.Customer && assistType != AssistType.Vendor)
            {
                throw new ArgumentException("核销维度只能是客户或供应商。");
            }

            if (assistItemId == Guid.Empty)
            {
                throw new ArgumentException("必须选择往来单位。");
            }

            var trimmed = NormalizeMemo(memo);
            var record = new SettlementRecord(Guid.NewGuid(), accountSetId, assistType, assistItemId, date, trimmed);

            var seen = new HashSet<Guid>();
            var index = 0;
            foreach (var (entryId, amount) in allocations)
            {
                index++;
                if (entryId == Guid.Empty)
                {
                    throw new ArgumentException("分摊明细必须指定来源分录。");
                }

                if (!seen.Add(entryId))
                {
                    throw new ArgumentException("同一来源分录在一张核销单内不能重复分摊。");
                }

                if (amount <= 0m)
                {
                    throw new ArgumentException("每笔核销金额必须大于 0。");
                }

                if (index > MaxLines)
                {
                    throw new ArgumentException($"一张核销单最多分摊 {MaxLines} 条来源分录。");
                }

                record._allocations.Add(new SettlementAllocation(Guid.NewGuid(), record.Id, entryId, amount));
            }

            if (record._allocations.Count == 0)
            {
                throw new ArgumentException("核销单至少需要一条分摊明细。");
            }

            return record;
        }

        /// <summary>整体替换分摊明细（编辑时使用）。</summary>
        public void ReplaceAllocations(IEnumerable<(Guid VoucherEntryId, decimal Amount)> allocations, DateOnly date, string? memo)
        {
            ArgumentNullException.ThrowIfNull(allocations);
            Date = date;
            Memo = NormalizeMemo(memo);
            _allocations.Clear();

            var seen = new HashSet<Guid>();
            foreach (var (entryId, amount) in allocations)
            {
                if (entryId == Guid.Empty || amount <= 0m)
                {
                    throw new ArgumentException("分摊明细的来源分录与金额均须有效（金额大于 0）。");
                }

                if (!seen.Add(entryId))
                {
                    throw new ArgumentException("同一来源分录在一张核销单内不能重复分摊。");
                }

                _allocations.Add(new SettlementAllocation(Guid.NewGuid(), Id, entryId, amount));
            }

            if (_allocations.Count == 0)
            {
                throw new ArgumentException("核销单至少需要一条分摊明细。");
            }
        }

        private static string NormalizeMemo(string? memo)
        {
            var value = memo?.Trim();
            if (string.IsNullOrEmpty(value))
            {
                return "往来核销";
            }

            return value.Length > MaxMemoLength ? value[..MaxMemoLength] : value;
        }
    }

    /// <summary>核销单中的一条分摊：把某笔核销金额对应到一张凭证的某条来源分录。</summary>
    public class SettlementAllocation
    {
        // EF Core 物化实体所需的无参构造函数。
        private SettlementAllocation()
        {
        }

        internal SettlementAllocation(Guid id, Guid settlementId, Guid voucherEntryId, decimal amount)
        {
            Id = id;
            SettlementId = settlementId;
            VoucherEntryId = voucherEntryId;
            Amount = amount;
        }

        /// <summary>分摊标识。</summary>
        public Guid Id { get; private set; }

        /// <summary>所属核销单标识。</summary>
        public Guid SettlementId { get; private set; }

        /// <summary>来源凭证分录标识。</summary>
        public Guid VoucherEntryId { get; private set; }

        /// <summary>本次核销金额。</summary>
        public decimal Amount { get; private set; }
    }
}
