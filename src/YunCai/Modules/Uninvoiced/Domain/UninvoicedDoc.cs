namespace YunCai.Modules.Uninvoiced.Domain
{
    /// <summary>无票业务的资金方向。</summary>
    public enum UninvoicedDirection
    {
        /// <summary>收入端：已向顾客收款或已取得收款权利，但未开具发票。</summary>
        Income = 1,

        /// <summary>成本费用端：支出真实发生，但取得的是不具备抵扣资格的记账依据。</summary>
        Expense = 2,
    }

    /// <summary>无票业务的税务处理口径，决定凭证上是否出现税额行。</summary>
    public enum UninvoicedTaxTreatment
    {
        /// <summary>照常计提销项税额（内贸未开票收入，申报进「未开具发票」栏）。</summary>
        OutputTax = 1,

        /// <summary>不计提销项税额（出口免税等免征情形），明细行税额必须为零。</summary>
        Exempt = 2,

        /// <summary>以非增值税扣税凭证据以列支，不得抵扣进项税额，明细行税额必须为零。</summary>
        NoDeduct = 3,
    }

    /// <summary>无票业务的入账状态。</summary>
    public enum UninvoicedStatus
    {
        /// <summary>未入账。</summary>
        Pending = 1,

        /// <summary>已生成记账凭证。</summary>
        Posted = 2,

        /// <summary>暂不入账。</summary>
        Suspended = 3,
    }

    /// <summary>
    /// 无票业务单据聚合根：不依赖发票也能确认一笔收入或成本的入账依据。
    /// 与发票池相互独立——发票池以「票」为主线（票号判重、认证、进销稽核），
    /// 这里以「业务」为主线（按所属期归集、以自制说明或境外单据为凭），
    /// 因此不会把无真实票号的记录混进发票口径，一览表与申报取数不受影响。
    /// 金额 / 税额 / 价税合计由明细行汇总。
    /// </summary>
    public class UninvoicedDoc
    {
        /// <summary>往来单位名称最大长度。</summary>
        public const int MaxCounterpartyLength = 200;

        /// <summary>记账依据类型最大长度。</summary>
        public const int MaxEvidenceTypeLength = 50;

        /// <summary>单据编号最大长度。</summary>
        public const int MaxEvidenceNoLength = 50;

        private readonly List<UninvoicedDocLine> _lines = new();

        private UninvoicedDoc()
        {
        }

        private UninvoicedDoc(
            Guid id,
            Guid accountSetId,
            UninvoicedDirection direction,
            UninvoicedTaxTreatment taxTreatment,
            DateOnly inputDate,
            DateOnly bizDate,
            int taxPeriod,
            string counterparty,
            string evidenceType,
            string? evidenceNo,
            string? bizType,
            string? source,
            string? remark)
        {
            Id = id;
            AccountSetId = accountSetId;
            Direction = direction;
            TaxTreatment = taxTreatment;
            InputDate = inputDate;
            BizDate = bizDate;
            TaxPeriod = taxPeriod;
            Counterparty = counterparty;
            EvidenceType = evidenceType;
            EvidenceNo = evidenceNo;
            BizType = bizType;
            Source = source;
            Remark = remark;
            Status = UninvoicedStatus.Pending;
        }

        /// <summary>单据标识。</summary>
        public Guid Id { get; private set; }

        /// <summary>所属账套标识。</summary>
        public Guid AccountSetId { get; private set; }

        /// <summary>资金方向（收入 / 成本费用）。</summary>
        public UninvoicedDirection Direction { get; private set; }

        /// <summary>税务处理口径。</summary>
        public UninvoicedTaxTreatment TaxTreatment { get; private set; }

        /// <summary>录入日期。</summary>
        public DateOnly InputDate { get; private set; }

        /// <summary>业务发生日期（收入实现或费用发生的当天），凭证日期默认取此日。</summary>
        public DateOnly BizDate { get; private set; }

        /// <summary>所属期（yyyyMM）。补开发票时需要按原所属期冲减，故独立于业务发生日期保存。</summary>
        public int TaxPeriod { get; private set; }

        /// <summary>客户名称（收入端）/ 供应商名称（成本费用端）。</summary>
        public string Counterparty { get; private set; } = null!;

        /// <summary>记账依据类型（自制结算单 / 发货清单 / 平台结算账单 / 境外商业发票 / 付汇水单 等）。</summary>
        public string EvidenceType { get; private set; } = null!;

        /// <summary>记账依据上的单据编号，可为空。</summary>
        public string? EvidenceNo { get; private set; }

        /// <summary>业务类型，可为空。</summary>
        public string? BizType { get; private set; }

        /// <summary>单据来源（手工新增 / 导入…），可为空。</summary>
        public string? Source { get; private set; }

        /// <summary>备注。</summary>
        public string? Remark { get; private set; }

        /// <summary>入账状态。</summary>
        public UninvoicedStatus Status { get; private set; }

        /// <summary>生成凭证标识（入账后回填）。</summary>
        public Guid? VoucherId { get; private set; }

        /// <summary>明细行集合。</summary>
        public IReadOnlyList<UninvoicedDocLine> Lines => _lines;

        /// <summary>合计金额（不含税）。</summary>
        public decimal TotalAmount => _lines.Sum(l => l.Amount);

        /// <summary>合计税额。</summary>
        public decimal TotalTax => _lines.Sum(l => l.TaxAmount);

        /// <summary>价税合计。</summary>
        public decimal TotalWithTax => TotalAmount + TotalTax;

        /// <summary>是否免征或不得抵扣（明细行税额必须为零）。</summary>
        public bool TaxIgnored => TaxTreatment is UninvoicedTaxTreatment.Exempt or UninvoicedTaxTreatment.NoDeduct;

        /// <summary>新建无票业务单据，须归属于某一账套；至少一行明细。</summary>
        public static UninvoicedDoc Create(
            Guid accountSetId,
            UninvoicedDirection direction,
            UninvoicedTaxTreatment taxTreatment,
            DateOnly inputDate,
            DateOnly bizDate,
            int? taxPeriod,
            string counterparty,
            string evidenceType,
            string? evidenceNo,
            string? bizType,
            string? source,
            string? remark)
        {
            if (accountSetId == Guid.Empty)
            {
                throw new ArgumentException("必须指定所属账套。");
            }

            if (!Enum.IsDefined(direction))
            {
                throw new ArgumentException("业务方向无效。");
            }

            if (!Enum.IsDefined(taxTreatment))
            {
                throw new ArgumentException("税务处理口径无效。");
            }

            GuardText(counterparty, "往来单位名称", MaxCounterpartyLength);
            GuardText(evidenceType, "记账依据", MaxEvidenceTypeLength);
            GuardEvidenceNo(evidenceNo);
            GuardPeriod(taxPeriod ?? PeriodOf(bizDate));

            return new UninvoicedDoc(
                Guid.NewGuid(),
                accountSetId,
                direction,
                taxTreatment,
                inputDate,
                bizDate,
                taxPeriod ?? PeriodOf(bizDate),
                counterparty.Trim(),
                evidenceType.Trim(),
                Normalize(evidenceNo),
                Normalize(bizType),
                Normalize(source),
                Normalize(remark));
        }

        /// <summary>修改单据头信息（不含状态）。</summary>
        public void Update(
            UninvoicedDirection direction,
            UninvoicedTaxTreatment taxTreatment,
            DateOnly inputDate,
            DateOnly bizDate,
            int? taxPeriod,
            string counterparty,
            string evidenceType,
            string? evidenceNo,
            string? bizType,
            string? remark)
        {
            if (!Enum.IsDefined(direction))
            {
                throw new ArgumentException("业务方向无效。");
            }

            if (!Enum.IsDefined(taxTreatment))
            {
                throw new ArgumentException("税务处理口径无效。");
            }

            GuardText(counterparty, "往来单位名称", MaxCounterpartyLength);
            GuardText(evidenceType, "记账依据", MaxEvidenceTypeLength);
            GuardEvidenceNo(evidenceNo);
            var period = taxPeriod ?? PeriodOf(bizDate);
            GuardPeriod(period);

            Direction = direction;
            TaxTreatment = taxTreatment;
            InputDate = inputDate;
            BizDate = bizDate;
            TaxPeriod = period;
            Counterparty = counterparty.Trim();
            EvidenceType = evidenceType.Trim();
            EvidenceNo = Normalize(evidenceNo);
            BizType = Normalize(bizType);
            Remark = Normalize(remark);
        }

        /// <summary>
        /// 整体替换明细行。行金额必须为正；免征 / 不得抵扣口径下不得填写税额，
        /// 照常计税口径下税额不能为负。
        /// </summary>
        public void ReplaceLines(IReadOnlyList<(string goodsName, decimal amount, decimal taxRate, decimal taxAmount)> lines)
        {
            if (lines.Count == 0)
            {
                throw new ArgumentException("至少要有一行明细。");
            }

            var result = new List<UninvoicedDocLine>();
            for (var i = 0; i < lines.Count; i++)
            {
                var (goodsName, amount, taxRate, taxAmount) = lines[i];
                if (string.IsNullOrWhiteSpace(goodsName))
                {
                    throw new ArgumentException($"第 {i + 1} 行名称不能为空。");
                }

                if (amount <= 0m)
                {
                    throw new ArgumentException($"第 {i + 1} 行金额必须大于零。");
                }

                if (taxRate < 0m || taxRate > 100m)
                {
                    throw new ArgumentException($"第 {i + 1} 行税率必须在 0-100 之间。");
                }

                if (TaxIgnored && taxAmount != 0m)
                {
                    throw new ArgumentException(
                        TaxTreatment == UninvoicedTaxTreatment.NoDeduct
                            ? $"第 {i + 1} 行不得填写税额：非增值税扣税凭证只能作为成本费用依据，不能抵扣进项税额。"
                            : $"第 {i + 1} 行不得填写税额：本单按免征处理，不计提销项税额。");
                }

                if (taxAmount < 0m)
                {
                    throw new ArgumentException($"第 {i + 1} 行税额不能为负数。");
                }

                result.Add(new UninvoicedDocLine(Guid.NewGuid(), Id, i + 1, goodsName.Trim(), amount, taxRate, taxAmount));
            }

            _lines.Clear();
            _lines.AddRange(result);
        }

        /// <summary>变更入账状态。</summary>
        public void ChangeStatus(UninvoicedStatus status)
        {
            if (!Enum.IsDefined(status))
            {
                throw new ArgumentException("入账状态无效。");
            }

            Status = status;
        }

        /// <summary>回填生成凭证标识。</summary>
        public void AttachVoucher(Guid voucherId)
        {
            VoucherId = voucherId == Guid.Empty ? null : voucherId;
        }

        /// <summary>
        /// 自愈：清除指向已删除凭证的残留引用并回退为未入账，使该单能重新走入账流程。
        /// 与发票池同一套语义：凭证进回收站后若仍留引用，该单会被「已入账」永久排除。
        /// </summary>
        public bool ClearStaleVoucher(IReadOnlySet<Guid> existingVoucherIds)
        {
            if (VoucherId is not { } id || existingVoucherIds.Contains(id))
            {
                return false;
            }

            VoucherId = null;
            if (Status == UninvoicedStatus.Posted)
            {
                Status = UninvoicedStatus.Pending;
            }

            return true;
        }

        /// <summary>摘要：往来单位[-业务类型][-记账依据]。</summary>
        public string BuildSummary()
        {
            var text = Counterparty;
            if (!string.IsNullOrWhiteSpace(BizType)) text += $"-{BizType}";
            if (!string.IsNullOrWhiteSpace(EvidenceType)) text += $"-{EvidenceType}";
            return text;
        }

        /// <summary>业务日期所属期（yyyyMM）。</summary>
        public static int PeriodOf(DateOnly date) => date.Year * 100 + date.Month;

        private static void GuardPeriod(int taxPeriod)
        {
            var year = taxPeriod / 100;
            var month = taxPeriod % 100;
            if (year < 1900 || year > 9999 || month < 1 || month > 12)
            {
                throw new ArgumentException("所属期格式应为 yyyyMM，且月份在 1-12 之间。");
            }
        }

        private static void GuardEvidenceNo(string? evidenceNo)
        {
            if (!string.IsNullOrWhiteSpace(evidenceNo) && evidenceNo.Trim().Length > MaxEvidenceNoLength)
            {
                throw new ArgumentException($"单据编号不能超过 {MaxEvidenceNoLength} 个字符。");
            }
        }

        private static void GuardText(string value, string field, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException($"{field}不能为空。");
            }

            if (value.Trim().Length > maxLength)
            {
                throw new ArgumentException($"{field}不能超过 {maxLength} 个字符。");
            }
        }

        private static string? Normalize(string? value)
            => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    /// <summary>无票业务单据明细行。</summary>
    public class UninvoicedDocLine
    {
        private UninvoicedDocLine()
        {
        }

        internal UninvoicedDocLine(Guid id, Guid docId, int lineNumber, string goodsName, decimal amount, decimal taxRate, decimal taxAmount)
        {
            Id = id;
            DocId = docId;
            LineNumber = lineNumber;
            GoodsName = goodsName;
            Amount = amount;
            TaxRate = taxRate;
            TaxAmount = taxAmount;
        }

        /// <summary>明细行标识。</summary>
        public Guid Id { get; private set; }

        /// <summary>所属单据标识。</summary>
        public Guid DocId { get; private set; }

        /// <summary>行号（从 1 开始）。</summary>
        public int LineNumber { get; private set; }

        /// <summary>品名 / 费用项目名称。</summary>
        public string GoodsName { get; private set; } = null!;

        /// <summary>金额（不含税）。</summary>
        public decimal Amount { get; private set; }

        /// <summary>税率（百分比）。</summary>
        public decimal TaxRate { get; private set; }

        /// <summary>税额。</summary>
        public decimal TaxAmount { get; private set; }
    }
}
