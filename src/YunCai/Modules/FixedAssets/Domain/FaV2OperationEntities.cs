using System.Text.Json;

namespace YunCai.Modules.FixedAssets.Domain
{
    /// <summary>fa_documents：通用业务单据头。草稿可改可作废，待执行可撤回，已生效经冲销标已冲销。</summary>
    public sealed class FaDocument : FaUpdatableEntity
    {
        private FaDocument()
        {
        }

        private FaDocument(Guid accountSetId, string docNo, FaDocumentKind kind, string way, DateOnly docDate, int period, string reason, Guid? reversesId, Guid? createdBy)
            : base(accountSetId, createdBy)
        {
            GuardPeriod(period);
            DocNo = Normalize(docNo, 50, "单据编号");
            Kind = kind;
            Way = Normalize(way, 32, "业务方式");
            DocDate = docDate;
            Period = period;
            Reason = Normalize(reason, 500, "业务原因");
            ReversesId = reversesId;
            Status = FaDocumentStatus.Draft;
        }

        public string DocNo { get; private set; } = null!;
        public FaDocumentKind Kind { get; private set; }
        public string Way { get; private set; } = null!;
        public DateOnly DocDate { get; private set; }
        public int Period { get; private set; }
        public FaDocumentStatus Status { get; private set; }
        public string Reason { get; private set; } = null!;
        public string? ExternalRef { get; private set; }
        public Guid? ReversesId { get; private set; }
        public DateTime? AppliedAt { get; private set; }
        public Guid? AppliedBy { get; private set; }

        public static FaDocument Create(Guid accountSetId, string docNo, FaDocumentKind kind, string way,
            DateOnly docDate, int period, string reason, Guid? reversesId = null, string? externalRef = null, Guid? createdBy = null)
        {
            var document = new FaDocument(accountSetId, docNo, kind, way, docDate, period, reason, reversesId, createdBy);
            document.ExternalRef = externalRef is null ? null : Normalize(externalRef, 120, "外部引用");
            return document;
        }

        public void Submit(Guid actor)
        {
            if (Status != FaDocumentStatus.Draft)
            {
                throw new InvalidOperationException("只有草稿单据可以提交执行。");
            }

            Status = FaDocumentStatus.Pending;
            Touch(actor);
        }

        public void Apply(Guid actor)
        {
            if (Status != FaDocumentStatus.Pending && Status != FaDocumentStatus.Draft)
            {
                throw new InvalidOperationException("当前单据状态不允许生效。");
            }

            Status = FaDocumentStatus.Applied;
            AppliedAt = DateTime.UtcNow;
            AppliedBy = actor;
            Touch(actor);
        }

        public void Withdraw(Guid actor)
        {
            if (Status != FaDocumentStatus.Pending)
            {
                throw new InvalidOperationException("只有待执行单据可以撤回。");
            }

            Status = FaDocumentStatus.Draft;
            Touch(actor);
        }

        public void Reverse(Guid actor)
        {
            if (Status != FaDocumentStatus.Applied)
            {
                throw new InvalidOperationException("只有已生效单据可以冲销。");
            }

            Status = FaDocumentStatus.Reversed;
            Touch(actor);
        }

        public void Void(Guid actor)
        {
            if (Status != FaDocumentStatus.Draft)
            {
                throw new InvalidOperationException("只有草稿单据可以作废。");
            }

            Status = FaDocumentStatus.Void;
            Touch(actor);
        }
    }

    /// <summary>fa_document_lines：一单一卡的业务意图与变更前后快照，JSON 字段保留原始输入证据。</summary>
    public sealed class FaDocumentLine : FaEntity
    {
        private FaDocumentLine()
        {
        }

        private FaDocumentLine(Guid accountSetId, Guid documentId, int lineNo, int policyPeriod, Guid? createdBy)
            : base(accountSetId, createdBy)
        {
            if (lineNo <= 0)
            {
                throw new ArgumentException("单据行号必须大于零。");
            }

            GuardPeriod(policyPeriod);
            DocumentId = documentId;
            LineNo = lineNo;
            PolicyPeriod = policyPeriod;
        }

        public Guid DocumentId { get; private set; }
        public int LineNo { get; private set; }
        public Guid? AssetId { get; private set; }
        public int? ExpectedSeq { get; private set; }
        public Guid? InventoryLineId { get; private set; }
        public decimal CostDelta { get; private set; }
        public decimal AccumDelta { get; private set; }
        public decimal ImpairDelta { get; private set; }
        public decimal ProceedsExTax { get; private set; }
        public decimal OutputTax { get; private set; }
        public decimal Fee { get; private set; }
        public decimal InputTax { get; private set; }
        public Guid? CounterAccountId { get; private set; }
        public Guid? TargetCategoryId { get; private set; }
        public Guid? TargetDeptId { get; private set; }
        public Guid? TargetProjectId { get; private set; }
        public int PolicyPeriod { get; private set; }
        public string BeforeData { get; private set; } = "{}";
        public string AfterData { get; private set; } = "{}";
        public bool ActiveResolution { get; private set; }

        public static FaDocumentLine Create(Guid accountSetId, Guid documentId, int lineNo, int policyPeriod, Guid? assetId = null, Guid? createdBy = null)
        {
            var line = new FaDocumentLine(accountSetId, documentId, lineNo, policyPeriod, createdBy);
            line.AssetId = assetId == Guid.Empty ? null : assetId;
            return line;
        }

        public void FillAmounts(decimal costDelta, decimal accumDelta, decimal proceedsExTax = 0m,
            decimal outputTax = 0m, decimal fee = 0m, decimal inputTax = 0m, decimal impairDelta = 0m)
        {
            if (proceedsExTax < 0m || outputTax < 0m || fee < 0m || inputTax < 0m)
            {
                throw new ArgumentException("价税和费用不能为负数。");
            }

            CostDelta = costDelta;
            AccumDelta = accumDelta;
            ImpairDelta = impairDelta;
            ProceedsExTax = proceedsExTax;
            OutputTax = outputTax;
            Fee = fee;
            InputTax = inputTax;
        }

        public void FillTargets(Guid? counterAccountId = null, Guid? targetCategoryId = null,
            Guid? targetDeptId = null, Guid? targetProjectId = null, int? expectedSeq = null, Guid? inventoryLineId = null)
        {
            CounterAccountId = counterAccountId;
            TargetCategoryId = targetCategoryId;
            TargetDeptId = targetDeptId;
            TargetProjectId = targetProjectId;
            ExpectedSeq = expectedSeq;
            InventoryLineId = inventoryLineId;
        }

        public void FillData(string beforeData, string afterData)
        {
            // 校验 JSON 合法性，避免损坏的快照入库。
            using var _ = JsonDocument.Parse(beforeData);
            using var __ = JsonDocument.Parse(afterData);
            BeforeData = beforeData;
            AfterData = afterData;
        }

        public void MarkResolution(bool active)
            => ActiveResolution = active;

        public void BindAsset(Guid assetId)
        {
            if (AssetId is not null && AssetId != assetId)
            {
                throw new InvalidOperationException("单据行已关联其他卡片。");
            }

            AssetId = assetId;
        }
    }

    /// <summary>fa_workloads：一卡一月一个修订的工作量录入；空缺不建零行，明确零量保留原因。</summary>
    public sealed class FaWorkload : FaEntity
    {
        private FaWorkload()
        {
        }

        private FaWorkload(Guid accountSetId, Guid assetId, int period, int seq, decimal quantity, string unit, Guid sourceLineId, Guid? createdBy)
            : base(accountSetId, createdBy)
        {
            GuardPeriod(period);
            if (quantity < 0m || seq <= 0)
            {
                throw new ArgumentException("工作量不能为负且修订号必须大于零。");
            }

            AssetId = assetId;
            Period = period;
            Seq = seq;
            Quantity = quantity;
            Unit = Normalize(unit, 20, "工作量单位");
            SourceLineId = sourceLineId;
            Active = true;
        }

        public Guid AssetId { get; private set; }
        public int Period { get; private set; }
        public int Seq { get; private set; }
        public decimal Quantity { get; private set; }
        public string Unit { get; private set; } = null!;
        public Guid SourceLineId { get; private set; }
        public bool Active { get; private set; }

        public static FaWorkload Create(Guid accountSetId, Guid assetId, int period, int seq,
            decimal quantity, string unit, Guid sourceLineId, Guid? createdBy = null)
            => new(accountSetId, assetId, period, seq, quantity, unit, sourceLineId, createdBy);

        public void Deactivate() => Active = false;
    }

    /// <summary>fa_movements：已生效的财务或实物影响流水；撤销追加反号流水并关联原行。</summary>
    public sealed class FaMovement : FaEntity
    {
        private FaMovement()
        {
        }

        private FaMovement(Guid accountSetId, Guid assetId, int period, int seq, FaMovementKind kind,
            Guid? documentLineId, Guid? monthId, Guid? beforeVersionId, Guid afterVersionId,
            decimal costDelta, decimal accumDelta, decimal impairDelta, bool requiresPosting, Guid? reversalOf, Guid? createdBy)
            : base(accountSetId, createdBy)
        {
            GuardPeriod(period);
            if (seq <= 0 || documentLineId is null && monthId is null)
            {
                throw new ArgumentException("流水序号必须大于零，且至少关联单据行或月结果。");
            }

            AssetId = assetId;
            Period = period;
            Seq = seq;
            Kind = kind;
            DocumentLineId = documentLineId;
            MonthId = monthId;
            BeforeVersionId = beforeVersionId;
            AfterVersionId = afterVersionId;
            CostDelta = costDelta;
            AccumDelta = accumDelta;
            ImpairDelta = impairDelta;
            RequiresPosting = requiresPosting;
            ReversalOf = reversalOf;
        }

        public Guid AssetId { get; private set; }
        public int Period { get; private set; }
        public int Seq { get; private set; }
        public FaMovementKind Kind { get; private set; }
        public Guid? DocumentLineId { get; private set; }
        public Guid? MonthId { get; private set; }
        public Guid? BeforeVersionId { get; private set; }
        public Guid AfterVersionId { get; private set; }
        public decimal CostDelta { get; private set; }
        public decimal AccumDelta { get; private set; }
        public decimal ImpairDelta { get; private set; }
        public bool RequiresPosting { get; private set; }
        public Guid? ReversalOf { get; private set; }
        public string Details { get; private set; } = "{}";

        public static FaMovement Create(Guid accountSetId, Guid assetId, int period, int seq, FaMovementKind kind,
            Guid? documentLineId, Guid? monthId, Guid? beforeVersionId, Guid afterVersionId,
            decimal costDelta, decimal accumDelta, decimal impairDelta, bool requiresPosting,
            Guid? reversalOf = null, Guid? createdBy = null, string details = "{}")
        {
            var movement = new FaMovement(accountSetId, assetId, period, seq, kind, documentLineId, monthId,
                beforeVersionId, afterVersionId, costDelta, accumDelta, impairDelta, requiresPosting, reversalOf, createdBy);
            using var _ = JsonDocument.Parse(details);
            movement.Details = details;
            return movement;
        }
    }

    /// <summary>fa_periods：每核算月一行；输入变更递增 input_revision，用于试算过期校验。</summary>
    public sealed class FaPeriod : FaUpdatableEntity
    {
        private FaPeriod()
        {
        }

        private FaPeriod(Guid accountSetId, int period, Guid? createdBy) : base(accountSetId, createdBy)
        {
            GuardPeriod(period);
            Period = period;
            State = FaPeriodState.Open;
            InputRevision = 1;
        }

        public int Period { get; private set; }
        public FaPeriodState State { get; private set; }
        public long InputRevision { get; private set; }
        public DateTime? SealedAt { get; private set; }
        public Guid? SealedBy { get; private set; }
        public string? CheckTotals { get; private set; }

        public static FaPeriod Create(Guid accountSetId, int period, Guid? createdBy = null)
            => new(accountSetId, period, createdBy);

        public long BumpInput(Guid actor)
        {
            InputRevision++;
            Touch(actor);
            return InputRevision;
        }

        public void MarkCalculated(Guid actor)
        {
            State = FaPeriodState.Calculated;
            Touch(actor);
        }

        public void Seal(Guid actor, string checkTotals)
        {
            if (State != FaPeriodState.Calculated)
            {
                throw new InvalidOperationException("只有已计提期间可以封存。");
            }

            State = FaPeriodState.Sealed;
            SealedAt = DateTime.UtcNow;
            SealedBy = actor;
            CheckTotals = Normalize(checkTotals, 4000, "核对合计");
            Touch(actor);
        }

        public void Unseal(Guid actor)
        {
            if (State != FaPeriodState.Sealed)
            {
                throw new InvalidOperationException("只有已封存期间可以解封。");
            }

            State = FaPeriodState.Calculated;
            Touch(actor);
        }

        /// <summary>撤销有效计提批次后退回开放态，允许重新试算。</summary>
        public void ReopenToOpen(Guid actor)
        {
            State = FaPeriodState.Open;
            Touch(actor);
        }
    }

    /// <summary>fa_runs：一次成功确认的计提批次；每期间至多一条有效批次。</summary>
    public sealed class FaRun : FaEntity
    {
        private FaRun()
        {
        }

        private FaRun(Guid accountSetId, Guid periodId, int period, int runNo, long inputRevision,
            int expectedCount, int zeroCount, decimal total, Guid? createdBy)
            : base(accountSetId, createdBy)
        {
            GuardPeriod(period);
            PeriodId = periodId;
            Period = period;
            RunNo = runNo;
            InputRevision = inputRevision;
            ExpectedCount = expectedCount;
            ZeroCount = zeroCount;
            Total = total;
            Status = FaRunStatus.Active;
        }

        public Guid PeriodId { get; private set; }
        public int Period { get; private set; }
        public int RunNo { get; private set; }
        public long InputRevision { get; private set; }
        public FaRunStatus Status { get; private set; }
        public int ExpectedCount { get; private set; }
        public int ZeroCount { get; private set; }
        public decimal Total { get; private set; }
        public DateTime? VoidedAt { get; private set; }
        public Guid? VoidedBy { get; private set; }
        public string? VoidReason { get; private set; }

        public static FaRun Create(Guid accountSetId, Guid periodId, int period, int runNo, long inputRevision,
            int expectedCount, int zeroCount, decimal total, Guid? createdBy = null)
            => new(accountSetId, periodId, period, runNo, inputRevision, expectedCount, zeroCount, total, createdBy);

        public void Void(Guid actor, string reason)
        {
            Status = FaRunStatus.Voided;
            VoidedAt = DateTime.UtcNow;
            VoidedBy = actor;
            VoidReason = Normalize(reason, 500, "撤销原因");
        }
    }

    /// <summary>fa_months：每批每卡的月度结存与计算依据；三式勾稽由数据库 CHECK 与领域共同保证。</summary>
    public sealed class FaMonth : FaEntity
    {
        private FaMonth()
        {
        }

        private FaMonth(Guid accountSetId, Guid runId, Guid assetId, int period,
            Guid physicalVersionId, Guid policyVersionId, Guid? workloadId,
            decimal openingCost, decimal openingAccum, decimal openingImpair, Guid? createdBy)
            : base(accountSetId, createdBy)
        {
            GuardPeriod(period);
            RunId = runId;
            AssetId = assetId;
            Period = period;
            PhysicalVersionId = physicalVersionId;
            PolicyVersionId = policyVersionId;
            WorkloadId = workloadId;
            OpeningCost = openingCost;
            OpeningAccum = openingAccum;
            OpeningImpair = openingImpair;
            Active = true;
        }

        public Guid RunId { get; private set; }
        public Guid AssetId { get; private set; }
        public int Period { get; private set; }
        public Guid PhysicalVersionId { get; private set; }
        public Guid PolicyVersionId { get; private set; }
        public Guid? WorkloadId { get; private set; }
        public decimal OpeningCost { get; private set; }
        public decimal OpeningAccum { get; private set; }
        public decimal OpeningImpair { get; private set; }
        public decimal CostChange { get; private set; }
        public decimal AccumChange { get; private set; }
        public decimal ImpairChange { get; private set; }
        public decimal Charge { get; private set; }
        public decimal OutCost { get; private set; }
        public decimal OutAccum { get; private set; }
        public decimal OutImpair { get; private set; }
        public decimal ClosingCost { get; private set; }
        public decimal ClosingAccum { get; private set; }
        public decimal ClosingImpair { get; private set; }
        public int UsedMonths { get; private set; }
        public decimal UsedQty { get; private set; }
        public FaZeroReason? ZeroReason { get; private set; }
        public string Calc { get; private set; } = "{}";
        public bool Active { get; private set; }

        public static FaMonth Create(Guid accountSetId, Guid runId, Guid assetId, int period,
            Guid physicalVersionId, Guid policyVersionId, Guid? workloadId,
            decimal openingCost, decimal openingAccum, decimal openingImpair, Guid? createdBy = null)
            => new(accountSetId, runId, assetId, period, physicalVersionId, policyVersionId, workloadId,
                openingCost, openingAccum, openingImpair, createdBy);

        public void FillResult(decimal costChange, decimal accumChange, decimal impairChange, decimal charge,
            decimal outCost, decimal outAccum, decimal outImpair, int usedMonths, decimal usedQty,
            FaZeroReason? zeroReason, string calc)
        {
            CostChange = costChange;
            AccumChange = accumChange;
            ImpairChange = impairChange;
            Charge = charge;
            OutCost = outCost;
            OutAccum = outAccum;
            OutImpair = outImpair;
            ClosingCost = openingCheck(OpeningCost + costChange - outCost, "期末原值");
            ClosingAccum = openingCheck(OpeningAccum + accumChange + charge - outAccum, "期末累计");
            ClosingImpair = openingCheck(OpeningImpair + impairChange - outImpair, "期末减值");
            if (ClosingCost < ClosingAccum + ClosingImpair)
            {
                throw new InvalidOperationException("期末原值不能小于累计与减值之和。");
            }

            UsedMonths = usedMonths;
            UsedQty = usedQty;
            ZeroReason = zeroReason;
            using var _ = JsonDocument.Parse(calc);
            Calc = calc;
        }

        private static decimal openingCheck(decimal value, string label)
        {
            if (value < 0m)
            {
                throw new InvalidOperationException($"{label}不能为负，请核对期初与变动。");
            }

            return value;
        }

        public void Deactivate() => Active = false;
    }

    /// <summary>fa_expenses：每月结果每分摊行；金额合计等于所属月结果的 charge。</summary>
    public sealed class FaExpense : FaEntity
    {
        private FaExpense()
        {
        }

        private FaExpense(Guid accountSetId, Guid monthId, Guid allocationId, decimal amount, bool extraCent, Guid? createdBy)
            : base(accountSetId, createdBy)
        {
            if (amount < 0m)
            {
                throw new ArgumentException("分摊金额不能为负。");
            }

            MonthId = monthId;
            AllocationId = allocationId;
            Amount = amount;
            ExtraCent = extraCent;
        }

        public Guid MonthId { get; private set; }
        public Guid AllocationId { get; private set; }
        public decimal Amount { get; private set; }
        public bool ExtraCent { get; private set; }

        public static FaExpense Create(Guid accountSetId, Guid monthId, Guid allocationId,
            decimal amount, bool extraCent, Guid? createdBy = null)
            => new(accountSetId, monthId, allocationId, amount, extraCent, createdBy);
    }

    /// <summary>fa_postings：一次来源关联对应一张凭证；自动或匹配已有，解除保留原快照。</summary>
    public sealed class FaPosting : FaUpdatableEntity
    {
        private FaPosting()
        {
        }

        private FaPosting(Guid accountSetId, int period, Guid? voucherId, string voucherRef,
            FaPostingOrigin origin, string voucherSnapshot, Guid? createdBy)
            : base(accountSetId, createdBy)
        {
            GuardPeriod(period);
            Period = period;
            VoucherId = voucherId;
            VoucherRef = Normalize(voucherRef, 100, "凭证引用");
            Origin = origin;
            VoucherSnapshot = voucherSnapshot;
            Status = FaPostingStatus.Active;
        }

        public int Period { get; private set; }
        public Guid? VoucherId { get; private set; }
        public string VoucherRef { get; private set; } = null!;
        public FaPostingOrigin Origin { get; private set; }
        public FaPostingStatus Status { get; private set; }
        public string VoucherSnapshot { get; private set; } = null!;
        public DateTime? DetachedAt { get; private set; }
        public string? DetachReason { get; private set; }

        public static FaPosting Create(Guid accountSetId, int period, Guid? voucherId, string voucherRef,
            FaPostingOrigin origin, string voucherSnapshot, Guid? createdBy = null)
        {
            using var _ = JsonDocument.Parse(voucherSnapshot);
            return new FaPosting(accountSetId, period, voucherId, voucherRef, origin, voucherSnapshot, createdBy);
        }

        public void Detach(Guid actor, string reason)
        {
            Status = FaPostingStatus.Detached;
            DetachedAt = DateTime.UtcNow;
            DetachReason = Normalize(reason, 500, "解除原因");
            VoucherId = null;
            Touch(actor);
        }
    }

    /// <summary>fa_posting_lines：一个来源流水/费用行分配到一条凭证分录。</summary>
    public sealed class FaPostingLine : FaEntity
    {
        private FaPostingLine()
        {
        }

        private FaPostingLine(Guid accountSetId, Guid postingId, Guid movementId, Guid? expenseId,
            int sourceSeq, int voucherLineNo, Guid? ruleId, Guid accountId, FaRuleSide side,
            decimal amount, string dimensions, Guid? createdBy)
            : base(accountSetId, createdBy)
        {
            if (amount <= 0m || sourceSeq <= 0 || voucherLineNo <= 0)
            {
                throw new ArgumentException("关联金额与分录序号必须大于零。");
            }

            PostingId = postingId;
            MovementId = movementId;
            ExpenseId = expenseId;
            SourceSeq = sourceSeq;
            VoucherLineNo = voucherLineNo;
            RuleId = ruleId;
            AccountId = accountId;
            Side = side;
            Amount = amount;
            Dimensions = dimensions;
            Active = true;
        }

        public Guid PostingId { get; private set; }
        public Guid MovementId { get; private set; }
        public Guid? ExpenseId { get; private set; }
        public int SourceSeq { get; private set; }
        public int VoucherLineNo { get; private set; }
        public Guid? RuleId { get; private set; }
        public Guid AccountId { get; private set; }
        public FaRuleSide Side { get; private set; }
        public decimal Amount { get; private set; }
        public string Dimensions { get; private set; } = null!;
        public bool Active { get; private set; }

        public static FaPostingLine Create(Guid accountSetId, Guid postingId, Guid movementId, Guid? expenseId,
            int sourceSeq, int voucherLineNo, Guid? ruleId, Guid accountId, FaRuleSide side,
            decimal amount, string dimensions = "{}", Guid? createdBy = null)
            => new(accountSetId, postingId, movementId, expenseId, sourceSeq, voucherLineNo,
                ruleId, accountId, side, amount, dimensions, createdBy);

        public void Deactivate() => Active = false;
    }

    /// <summary>fa_commands：每个成功写命令的幂等回执；同键同参返回原回执，同键异参拒绝。</summary>
    public sealed class FaCommand : FaEntity
    {
        private FaCommand()
        {
        }

        private FaCommand(Guid accountSetId, string operation, string requestKey, Guid actorId,
            string payloadDigest, Guid resourceId, string result, Guid? createdBy)
            : base(accountSetId, createdBy ?? actorId)
        {
            Operation = Normalize(operation, 64, "操作名");
            RequestKey = Normalize(requestKey, 100, "请求键");
            ActorId = actorId;
            PayloadDigest = Normalize(payloadDigest, 128, "参数摘要");
            ResourceId = resourceId;
            using var _ = JsonDocument.Parse(result);
            Result = result;
        }

        public string Operation { get; private set; } = null!;
        public string RequestKey { get; private set; } = null!;
        public Guid ActorId { get; private set; }
        public string PayloadDigest { get; private set; } = null!;
        public Guid ResourceId { get; private set; }
        public string Result { get; private set; } = null!;

        public static FaCommand Create(Guid accountSetId, string operation, string requestKey, Guid actorId,
            string payloadDigest, Guid resourceId, string result, Guid? createdBy = null)
            => new(accountSetId, operation, requestKey, actorId, payloadDigest, resourceId, result, createdBy);

        public bool Matches(Guid actor, string digest)
            => ActorId == actor && string.Equals(PayloadDigest, digest, StringComparison.Ordinal);
    }
}
