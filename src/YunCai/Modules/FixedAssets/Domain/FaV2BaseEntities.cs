using System.Text.Json;

namespace YunCai.Modules.FixedAssets.Domain
{
    /// <summary>资产 v2 新表公共字段：主键、账套隔离与审计。每表另有 UNIQUE(account_set_id, id)。</summary>
    public abstract class FaEntity
    {
        protected FaEntity()
        {
        }

        protected FaEntity(Guid accountSetId, Guid? createdBy)
        {
            if (accountSetId == Guid.Empty)
            {
                throw new ArgumentException("资产数据必须归属账套。");
            }

            Id = Guid.NewGuid();
            AccountSetId = accountSetId;
            CreatedAt = DateTime.UtcNow;
            CreatedBy = createdBy;
        }

        public Guid Id { get; protected set; }
        public Guid AccountSetId { get; protected set; }
        public DateTime CreatedAt { get; protected set; }
        public Guid? CreatedBy { get; protected set; }

        protected static void GuardPeriod(int period)
        {
            var year = period / 100;
            var month = period % 100;
            if (year is < 1900 or > 9999 || month is < 1 or > 12)
            {
                throw new ArgumentException("会计期间格式不正确，应为 yyyyMM 且月份为 1-12。");
            }
        }

        protected static string Normalize(string? value, int maxLength, string field)
        {
            var text = value?.Trim() ?? string.Empty;
            if (text.Length > maxLength)
            {
                throw new ArgumentException($"{field}不能超过 {maxLength} 个字符。");
            }

            return text;
        }
    }

    /// <summary>可更新实体的修订与更新审计。</summary>
    public abstract class FaUpdatableEntity : FaEntity
    {
        protected FaUpdatableEntity()
        {
        }

        protected FaUpdatableEntity(Guid accountSetId, Guid? createdBy) : base(accountSetId, createdBy)
        {
            Revision = 1;
        }

        public long Revision { get; protected set; }
        public DateTime? UpdatedAt { get; protected set; }
        public Guid? UpdatedBy { get; protected set; }

        protected void Touch(Guid? updatedBy)
        {
            Revision++;
            UpdatedAt = DateTime.UtcNow;
            UpdatedBy = updatedBy;
        }
    }

    /// <summary>fa_books：每账套一行，记录资产模块启用状态与基准期。</summary>
    public sealed class FaBook : FaUpdatableEntity
    {
        private FaBook()
        {
        }

        private FaBook(Guid accountSetId, int startPeriod, string currency, Guid? createdBy)
            : base(accountSetId, createdBy)
        {
            GuardPeriod(startPeriod);
            StartPeriod = startPeriod;
            Currency = Normalize(currency, 3, "币种");
            State = FaBookState.Preparing;
            PolicySchema = 1;
        }

        public int StartPeriod { get; private set; }
        public FaBookState State { get; private set; }
        public string Currency { get; private set; } = null!;
        public int PolicySchema { get; private set; }
        public DateTime? ActivatedAt { get; private set; }
        public Guid? ActivatedBy { get; private set; }
        public string? BaselineRef { get; private set; }

        public static FaBook Create(Guid accountSetId, int startPeriod, string currency, Guid? createdBy = null)
            => new(accountSetId, startPeriod, currency, createdBy);

        public void Activate(Guid actor, string baselineRef, int? startPeriod = null)
        {
            if (State == FaBookState.Active || State == FaBookState.ReadOnly)
            {
                throw new InvalidOperationException("资产账簿已启用，不能重复启用。");
            }

            if (startPeriod.HasValue)
            {
                GuardPeriod(startPeriod.Value);
                StartPeriod = startPeriod.Value;
            }
            State = FaBookState.Active;
            ActivatedAt = DateTime.UtcNow;
            ActivatedBy = actor;
            BaselineRef = Normalize(baselineRef, 100, "基准引用");
            Touch(actor);
        }

        public void SetReadOnly(Guid actor)
        {
            State = FaBookState.ReadOnly;
            Touch(actor);
        }

        /// <summary>撤销启用后回到准备态，允许重新核对并再次启用；旧确认批次与快照保留。</summary>
        public void Reopen(Guid actor)
        {
            State = FaBookState.Preparing;
            ActivatedAt = null;
            ActivatedBy = null;
            BaselineRef = null;
            Touch(actor);
        }
    }

    /// <summary>fa_opening_batches：一次保存的资产初始化版本，区分草稿、已确认、替代与撤销。</summary>
    public sealed class FaOpeningBatch : FaUpdatableEntity
    {
        private FaOpeningBatch()
        {
        }

        private FaOpeningBatch(Guid accountSetId, int batchNo, int startPeriod, int asOf, Guid? createdBy)
            : base(accountSetId, createdBy)
        {
            GuardPeriod(startPeriod);
            GuardPeriod(asOf);
            BatchNo = batchNo;
            // 每次保存创建新行，沿用单调递增的批次号，避免新旧草稿的初始版本相同。
            Revision = batchNo;
            StartPeriod = startPeriod;
            AsOf = asOf;
            State = FaOpeningBatchState.Draft;
            Origin = FaOpeningBatchOrigin.Normal;
        }

        public int BatchNo { get; private set; }
        public int StartPeriod { get; private set; }
        public int AsOf { get; private set; }
        public FaOpeningBatchState State { get; private set; }
        public FaOpeningBatchOrigin Origin { get; private set; }
        public long MappingRevision { get; private set; }
        public string? SourceToken { get; private set; }
        public DateTime? FetchedAt { get; private set; }
        public bool NoAssets { get; private set; }
        public int CardCount { get; private set; }
        public Guid? DraftDocId { get; private set; }
        public Guid? PreviousBatchId { get; private set; }
        public Guid? ConfirmedBy { get; private set; }
        public DateTime? ConfirmedAt { get; private set; }
        public Guid? ReopenedBy { get; private set; }
        public DateTime? ReopenedAt { get; private set; }
        public string? Reason { get; private set; }

        public static FaOpeningBatch Create(Guid accountSetId, int batchNo, int startPeriod, int asOf, Guid? createdBy = null)
            => new(accountSetId, batchNo, startPeriod, asOf, createdBy);

        public void BindSource(string? sourceToken, long mappingRevision, DateTime? fetchedAt, int cardCount, Guid? draftDocId, Guid? previousBatchId, FaOpeningBatchOrigin origin)
        {
            SourceToken = sourceToken is null ? null : Normalize(sourceToken, 128, "来源令牌");
            MappingRevision = mappingRevision;
            FetchedAt = fetchedAt;
            CardCount = cardCount;
            DraftDocId = draftDocId;
            PreviousBatchId = previousBatchId;
            Origin = origin;
        }

        public void SetNoAssets(bool noAssets) => NoAssets = noAssets;

        public void Confirm(Guid actor)
        {
            if (State != FaOpeningBatchState.Draft)
            {
                throw new InvalidOperationException("只有草稿批次可以确认启用。");
            }

            State = FaOpeningBatchState.Confirmed;
            ConfirmedBy = actor;
            ConfirmedAt = DateTime.UtcNow;
            Touch(actor);
        }

        public void Supersede(Guid actor)
        {
            State = FaOpeningBatchState.Superseded;
            Touch(actor);
        }

        public void Reopen(Guid actor, string reason)
        {
            State = FaOpeningBatchState.Reopened;
            ReopenedBy = actor;
            ReopenedAt = DateTime.UtcNow;
            Reason = Normalize(reason, 500, "撤销原因");
            Touch(actor);
        }
    }

    /// <summary>fa_opening_balances：每批每末级科目每核对组合的总账与卡片余额行。</summary>
    public sealed class FaOpeningBalance : FaEntity
    {
        private FaOpeningBalance()
        {
        }

        private FaOpeningBalance(
            Guid accountSetId,
            Guid batchId,
            Guid accountId,
            FaOpeningAccountRole role,
            FaOpeningScope scope,
            string assistKey,
            string assistLabels,
            decimal glAmount,
            decimal cardAmount,
            decimal openingNet,
            decimal postedDebit,
            decimal postedCredit,
            string accountLabel,
            Guid? createdBy)
            : base(accountSetId, createdBy)
        {
            BatchId = batchId;
            AccountId = accountId;
            Role = role;
            Scope = scope;
            AssistKey = Normalize(assistKey, 512, "辅助组合键");
            AssistLabels = Normalize(assistLabels, 2000, "辅助标签");
            GlAmount = glAmount;
            CardAmount = cardAmount;
            OpeningNet = openingNet;
            PostedDebit = postedDebit;
            PostedCredit = postedCredit;
            AccountLabel = Normalize(accountLabel, 200, "科目名称");
        }

        public Guid BatchId { get; private set; }
        public Guid AccountId { get; private set; }
        public FaOpeningAccountRole Role { get; private set; }
        public FaOpeningScope Scope { get; private set; }
        public string AssistKey { get; private set; } = null!;
        public string AssistLabels { get; private set; } = null!;
        public decimal OpeningNet { get; private set; }
        public decimal PostedDebit { get; private set; }
        public decimal PostedCredit { get; private set; }
        public decimal GlAmount { get; private set; }
        public decimal CardAmount { get; private set; }
        public string AccountLabel { get; private set; } = null!;
        public FaProposalAction? ProposalAction { get; private set; }
        public decimal? TargetAmount { get; private set; }

        public static FaOpeningBalance Create(
            Guid accountSetId, Guid batchId, Guid accountId, FaOpeningAccountRole role,
            FaOpeningScope scope, string assistKey, string assistLabels,
            decimal glAmount, decimal cardAmount, decimal openingNet,
            decimal postedDebit, decimal postedCredit, string accountLabel, Guid? createdBy = null)
            => new(accountSetId, batchId, accountId, role, scope, assistKey, assistLabels,
                glAmount, cardAmount, openingNet, postedDebit, postedCredit, accountLabel, createdBy);

        public void SetProposal(FaProposalAction action, decimal? targetAmount)
        {
            ProposalAction = action;
            TargetAmount = targetAmount;
        }
    }

    /// <summary>fa_openings：每张承接卡的正式期初锚点；按批次与卡唯一，启用后仅 active 行生效。</summary>
    public sealed class FaOpening : FaEntity
    {
        private FaOpening()
        {
        }

        private FaOpening(
            Guid accountSetId, Guid batchId, Guid assetId, Guid? sourceLineId, int asOf,
            decimal cost, decimal accum, decimal impairment, decimal ytdCharge,
            int usedMonths, decimal usedQty, int? remainingMonths, Guid versionId,
            string sourceRef, Guid? createdBy)
            : base(accountSetId, createdBy)
        {
            GuardPeriod(asOf);
            if (accum + impairment > cost)
            {
                throw new ArgumentException("期初累计与减值之和不能超过原值。");
            }

            BatchId = batchId;
            AssetId = assetId;
            SourceLineId = sourceLineId;
            AsOf = asOf;
            Cost = cost;
            Accum = accum;
            Impairment = impairment;
            YtdCharge = ytdCharge;
            UsedMonths = usedMonths;
            UsedQty = usedQty;
            RemainingMonths = remainingMonths;
            VersionId = versionId;
            SourceRef = Normalize(sourceRef, 120, "来源引用");
            Active = true;
        }

        public Guid BatchId { get; private set; }
        public Guid AssetId { get; private set; }
        public Guid? SourceLineId { get; private set; }
        public int AsOf { get; private set; }
        public decimal Cost { get; private set; }
        public decimal Accum { get; private set; }
        public decimal Impairment { get; private set; }
        public decimal YtdCharge { get; private set; }
        public int UsedMonths { get; private set; }
        public decimal UsedQty { get; private set; }
        public int? RemainingMonths { get; private set; }
        public Guid VersionId { get; private set; }
        public string SourceRef { get; private set; } = null!;
        public Guid? VerifiedBy { get; private set; }
        public bool Active { get; private set; }

        public static FaOpening Create(
            Guid accountSetId, Guid batchId, Guid assetId, Guid? sourceLineId, int asOf,
            decimal cost, decimal accum, decimal impairment, decimal ytdCharge,
            int usedMonths, decimal usedQty, int? remainingMonths, Guid versionId,
            string sourceRef, Guid? createdBy = null)
            => new(accountSetId, batchId, assetId, sourceLineId, asOf, cost, accum, impairment, ytdCharge,
                usedMonths, usedQty, remainingMonths, versionId, sourceRef, createdBy);

        public void Deactivate(Guid actor)
        {
            Active = false;
            VerifiedBy = actor;
        }
    }

    /// <summary>fa_versions：每次生效的完整卡片快照；实物与核算生效期分列，历史只读。</summary>
    public sealed class FaVersion : FaEntity
    {
        private FaVersion()
        {
        }

        private FaVersion(Guid accountSetId, Guid assetId, int seq, Guid? sourceLineId, DateOnly physicalDate, int policyPeriod, Guid? createdBy)
            : base(accountSetId, createdBy)
        {
            if (seq <= 0)
            {
                throw new ArgumentException("版本号必须大于零。");
            }

            GuardPeriod(policyPeriod);
            AssetId = assetId;
            Seq = seq;
            SourceLineId = sourceLineId;
            PhysicalDate = physicalDate;
            PolicyPeriod = policyPeriod;
        }

        public Guid AssetId { get; private set; }
        public int Seq { get; private set; }
        public Guid? SourceLineId { get; private set; }
        public DateOnly PhysicalDate { get; private set; }
        public int PolicyPeriod { get; private set; }
        public Guid CategoryId { get; private set; }
        public FixedAssetAttr Attr { get; private set; }
        public string Name { get; private set; } = null!;
        public Guid? DeptId { get; private set; }
        public Guid? ProjectId { get; private set; }
        public string? Location { get; private set; }
        public string? Manager { get; private set; }
        public string? Occupant { get; private set; }
        public FaPhysicalState PhysicalState { get; private set; }
        public string Profile { get; private set; } = "{}";
        public Guid PolicySegmentId { get; private set; }
        public DepreciationMethod Method { get; private set; }
        public int Algorithm { get; private set; } = 1;
        public int? FirstPeriod { get; private set; }
        public int? Months { get; private set; }
        public decimal ResidualRate { get; private set; }
        public decimal Residual { get; private set; }
        public decimal BaseAmount { get; private set; }
        public decimal? TotalQty { get; private set; }
        public bool Paused { get; private set; }
        public Guid CostAccountId { get; private set; }
        public Guid? AccumAccountId { get; private set; }
        public Guid? ImpairAccountId { get; private set; }
        public string Labels { get; private set; } = "{}";
        public DateOnly? ServiceYearStart { get; private set; }
        public decimal? YearOpenBookValue { get; private set; }
        public int SegmentUsedMonths { get; private set; }
        public decimal SegmentUsedQty { get; private set; }
        public string CostAssistKey { get; private set; } = string.Empty;
        public string AccumAssistKey { get; private set; } = string.Empty;
        public string ImpairAssistKey { get; private set; } = string.Empty;

        public static FaVersion Create(
            Guid accountSetId, Guid assetId, int seq, Guid? sourceLineId,
            DateOnly physicalDate, int policyPeriod, Guid categoryId, FixedAssetAttr attr,
            string name, Guid costAccountId, Guid policySegmentId, Guid? createdBy = null)
        {
            var version = new FaVersion(accountSetId, assetId, seq, sourceLineId, physicalDate, policyPeriod, createdBy);
            version.CategoryId = categoryId;
            version.Attr = attr;
            version.Name = Normalize(name, 100, "资产名称");
            version.CostAccountId = costAccountId;
            version.PolicySegmentId = policySegmentId == Guid.Empty ? Guid.NewGuid() : policySegmentId;
            return version;
        }

        public void FillPolicy(
            DepreciationMethod method, int? firstPeriod, int? months, decimal residualRate,
            decimal residual, decimal baseAmount, decimal? totalQty, bool paused,
            int algorithm = 1, int segmentUsedMonths = 0, decimal segmentUsedQty = 0m,
            DateOnly? serviceYearStart = null, decimal? yearOpenBookValue = null)
        {
            if (months is <= 0)
            {
                throw new ArgumentException("折旧月数必须大于零。");
            }

            if (residualRate is < 0m or > 100m)
            {
                throw new ArgumentException("净残值率必须在 0-100 之间。");
            }

            if (firstPeriod.HasValue)
            {
                GuardPeriod(firstPeriod.Value);
            }

            Method = method;
            Algorithm = algorithm;
            FirstPeriod = firstPeriod;
            Months = months;
            ResidualRate = residualRate;
            Residual = residual;
            BaseAmount = baseAmount;
            TotalQty = totalQty;
            Paused = paused;
            SegmentUsedMonths = segmentUsedMonths;
            SegmentUsedQty = segmentUsedQty;
            ServiceYearStart = serviceYearStart;
            YearOpenBookValue = yearOpenBookValue;
        }

        public void FillPhysical(
            Guid? deptId, Guid? projectId, string? location, string? manager, string? occupant,
            FaPhysicalState physicalState, Guid? accumAccountId, Guid? impairAccountId,
            string? profile = null, string? labels = null,
            string costAssistKey = "", string accumAssistKey = "", string impairAssistKey = "")
        {
            DeptId = deptId;
            ProjectId = projectId;
            Location = location is null ? null : Normalize(location, 100, "存放地点");
            Manager = manager is null ? null : Normalize(manager, 100, "责任人");
            Occupant = occupant is null ? null : Normalize(occupant, 100, "使用人");
            PhysicalState = physicalState;
            AccumAccountId = accumAccountId;
            ImpairAccountId = impairAccountId;
            Profile = profile ?? "{}";
            Labels = labels ?? "{}";
            CostAssistKey = Normalize(costAssistKey, 512, "原值辅助组合");
            AccumAssistKey = Normalize(accumAssistKey, 512, "累计辅助组合");
            ImpairAssistKey = Normalize(impairAssistKey, 512, "减值辅助组合");
        }

        public void RebindSegment(Guid segmentId)
            => PolicySegmentId = segmentId == Guid.Empty ? Guid.NewGuid() : segmentId;
    }

    /// <summary>fa_allocations：某版本的一条折旧/摊销借方分配行；借方可为成本或费用科目。</summary>
    public sealed class FaAllocation : FaEntity
    {
        private FaAllocation()
        {
        }

        private FaAllocation(Guid accountSetId, Guid versionId, int lineNo, Guid debitAccountId, decimal weight, FaAllocationSource source, Guid? createdBy)
            : base(accountSetId, createdBy)
        {
            if (lineNo <= 0)
            {
                throw new ArgumentException("分配行号必须大于零。");
            }

            if (weight <= 0m)
            {
                throw new ArgumentException("分配权重必须大于零。");
            }

            VersionId = versionId;
            LineNo = lineNo;
            DebitAccountId = debitAccountId;
            Weight = weight;
            Source = source;
        }

        public Guid VersionId { get; private set; }
        public int LineNo { get; private set; }
        public Guid DebitAccountId { get; private set; }
        public Guid? DeptId { get; private set; }
        public Guid? ProjectId { get; private set; }
        public decimal Weight { get; private set; }
        public FaAllocationSource Source { get; private set; }
        public string Labels { get; private set; } = "{}";

        public static FaAllocation Create(
            Guid accountSetId, Guid versionId, int lineNo, Guid debitAccountId,
            decimal weight, FaAllocationSource source, Guid? deptId = null, Guid? projectId = null,
            string? labels = null, Guid? createdBy = null)
        {
            var allocation = new FaAllocation(accountSetId, versionId, lineNo, debitAccountId, weight, source, createdBy);
            allocation.DeptId = deptId;
            allocation.ProjectId = projectId;
            allocation.Labels = labels ?? "{}";
            return allocation;
        }
    }

    /// <summary>fa_rules：按类别 + 属性 + 场景 + 增减方式匹配的一行凭证模板规则。</summary>
    public sealed class FaRule : FaUpdatableEntity
    {
        private FaRule()
        {
        }

        private FaRule(Guid accountSetId, Guid? categoryId, FixedAssetAttr attr, FaRuleScene scene, string way,
            int effectiveFrom, int ruleVersion, int lineNo, FaRuleSide side, FaRuleAmountKey amountKey,
            FaRuleAccountSource accountSource, FaRuleAssistSource assistSource, string summary, Guid? createdBy)
            : base(accountSetId, createdBy)
        {
            GuardPeriod(effectiveFrom);
            if (lineNo <= 0 || ruleVersion <= 0)
            {
                throw new ArgumentException("规则版本号与行号必须大于零。");
            }

            CategoryId = categoryId;
            Attr = attr;
            Scene = scene;
            Way = Normalize(way, 32, "增减方式");
            EffectiveFrom = effectiveFrom;
            RuleVersion = ruleVersion;
            LineNo = lineNo;
            Side = side;
            AmountKey = amountKey;
            AccountSource = accountSource;
            AssistSource = assistSource;
            Summary = Normalize(summary, 200, "摘要");
            Enabled = true;
        }

        public Guid? CategoryId { get; private set; }
        public FixedAssetAttr Attr { get; private set; }
        public FaRuleScene Scene { get; private set; }
        public string Way { get; private set; } = null!;
        public int EffectiveFrom { get; private set; }
        public int RuleVersion { get; private set; }
        public int LineNo { get; private set; }
        public FaRuleSide Side { get; private set; }
        public FaRuleAmountKey AmountKey { get; private set; }
        public FaRuleAccountSource AccountSource { get; private set; }
        public Guid? AccountId { get; private set; }
        public FaRuleAssistSource AssistSource { get; private set; }
        public string Summary { get; private set; } = null!;
        public bool Enabled { get; private set; }

        public static FaRule Create(
            Guid accountSetId, Guid? categoryId, FixedAssetAttr attr, FaRuleScene scene, string way,
            int effectiveFrom, int ruleVersion, int lineNo, FaRuleSide side, FaRuleAmountKey amountKey,
            FaRuleAccountSource accountSource, FaRuleAssistSource assistSource, string summary,
            Guid? accountId = null, Guid? createdBy = null)
        {
            var rule = new FaRule(accountSetId, categoryId, attr, scene, way, effectiveFrom, ruleVersion,
                lineNo, side, amountKey, accountSource, assistSource, summary, createdBy);
            rule.AccountId = accountId;
            return rule;
        }

        public void SetEnabled(bool enabled, Guid actor)
        {
            Enabled = enabled;
            Touch(actor);
        }
    }
}
