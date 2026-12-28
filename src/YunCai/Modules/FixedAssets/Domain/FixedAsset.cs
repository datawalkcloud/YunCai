namespace YunCai.Modules.FixedAssets.Domain
{
    /// <summary>
    /// 固定资产卡片聚合根。登记资产原值、开始使用日期与所属类别，另可存放地点、责任人、使用人等实物字段，
    /// 以及卡片级折旧参数（方法 / 折旧月数 / 净残值率 / 预计总工作量），未覆盖时取类别默认值。
    /// 折旧按所选方法逐月计提（见 <see cref="DepreciationMethod"/> 注释），累计折旧不超过应折旧总额；
    /// 默认为当月起用次月计提（起用日不例外），录入时选择「录入当期是否折旧」为是则起用当月即开始计提；
    /// 停用暂停计提、启用恢复；清理后终止计提且不可逆。
    /// </summary>
    public class FixedAsset
    {
        /// <summary>资产编号最大长度。</summary>
        public const int MaxCodeLength = 50;

        /// <summary>资产名称最大长度。</summary>
        public const int MaxNameLength = 100;

        /// <summary>规格型号 / 部门最大长度。</summary>
        public const int MaxTextLength = 100;

        /// <summary>备注最大长度。</summary>
        public const int MaxRemarkLength = 500;

        private FixedAsset()
        {
        }

        private FixedAsset(
            Guid id,
            Guid accountSetId,
            string code,
            Guid categoryId,
            string name,
            string? model,
            string? dept,
            DateOnly startDate,
            decimal originValue)
        {
            Id = id;
            AccountSetId = accountSetId;
            Code = code;
            CategoryId = categoryId;
            Name = name;
            Model = model;
            Dept = dept;
            StartDate = startDate;
            OriginValue = originValue;
            AccumulatedDepreciation = 0m;
            Status = FixedAssetStatus.InUse;
            RecordedAt = DateTime.UtcNow;
        }

        /// <summary>资产卡片标识。</summary>
        public Guid Id { get; private set; }

        /// <summary>所属账套标识。</summary>
        public Guid AccountSetId { get; private set; }

        /// <summary>资产编号，同一账套内唯一。</summary>
        public string Code { get; private set; } = null!;

        /// <summary>所属资产类别标识。</summary>
        public Guid CategoryId { get; private set; }

        /// <summary>资产名称。</summary>
        public string Name { get; private set; } = null!;

        /// <summary>规格型号，可为空。</summary>
        public string? Model { get; private set; }

        /// <summary>使用部门，可为空。</summary>
        public string? Dept { get; private set; }

        /// <summary>存放地点，可为空（标签打印与盘点筛选用）。</summary>
        public string? Location { get; private set; }

        /// <summary>资产责任人，可为空。</summary>
        public string? Manager { get; private set; }

        /// <summary>资产使用人，可为空（与责任人可不同：责任人管台账，使用人是实际占用者）。</summary>
        public string? Occupant { get; private set; }

        /// <summary>使用部门对应的「部门」辅助核算档案，可为空；折旧凭证按部门归集时挂到分录上。</summary>
        public Guid? DeptAssistItemId { get; private set; }

        /// <summary>核算项目对应的「项目」辅助核算档案，可为空；折旧凭证按项目归集时使用。</summary>
        public Guid? ProjectAssistItemId { get; private set; }

        /// <summary>开始使用日期。</summary>
        public DateOnly StartDate { get; private set; }

        /// <summary>资产原值，必须大于零。</summary>
        public decimal OriginValue { get; private set; }

        /// <summary>累计折旧（含初始化录入的已提折旧）。</summary>
        public decimal AccumulatedDepreciation { get; private set; }

        /// <summary>资产状态。</summary>
        public FixedAssetStatus Status { get; private set; }

        /// <summary>是否为期初（资产初始化）卡片；期初卡片只在「资产初始化」页签展示。</summary>
        public bool IsInitial { get; private set; }

        /// <summary>最后计提折旧的期间（yyyyMM，0 表示未计提过）。</summary>
        public int LastDepreciatedPeriod { get; private set; }

        /// <summary>清理日期（已清理时填写）。</summary>
        public DateOnly? ClearedDate { get; private set; }

        /// <summary>卡片级折旧方法覆盖；null 取类别默认。</summary>
        public DepreciationMethod? MethodOverride { get; private set; }

        /// <summary>卡片级折旧月数覆盖；null 取类别默认。</summary>
        public int? MonthsOverride { get; private set; }

        /// <summary>卡片级预计净残值率（百分比）覆盖；null 取类别默认。</summary>
        public decimal? ResidualRateOverride { get; private set; }

        /// <summary>预计总工作量（工作量法必填，大于零）；其余方法可为空。</summary>
        public decimal? TotalWorkload { get; private set; }

        /// <summary>累计已录入工作量（工作量法）。</summary>
        public decimal Workload { get; private set; }

        /// <summary>取得日（区分于达到预定可使用日与入账日）。</summary>
        public DateOnly? AcquiredDate { get; private set; }

        /// <summary>入账日期。</summary>
        public DateOnly? BookDate { get; private set; }

        /// <summary>取得方式（1 购入 / 2 自行建造 / 3 投资者投入 / 4 接受捐赠 / 5 其他），可为空。</summary>
        public int? AcquisitionMethod { get; private set; }

        /// <summary>供应商对应的「供应商」辅助核算档案，可为空。</summary>
        public Guid? VendorAssistItemId { get; private set; }

        /// <summary>备注，可为空。</summary>
        public string? Remark { get; private set; }

        /// <summary>建卡时间（UTC）；存量老卡片为 null。</summary>
        public DateTime? RecordedAt { get; private set; }

        /// <summary>录入当期是否计提折旧（true = 起用当月即计提；false = 起用当月不计提、次月起提）。</summary>
        public bool ChargeInCurrentPeriod { get; private set; }

        /// <summary>已确认减值准备（贷方余额，单列不并入累计折旧）。</summary>
        public decimal Impairment { get; private set; }

        /// <summary>实物使用状态（与会计暂停分列）。</summary>
        public FaPhysicalState PhysicalState { get; private set; } = FaPhysicalState.InUse;

        /// <summary>已标记待处置（处置月批次内完成转出）。</summary>
        public bool PendingDisposal { get; private set; }

        /// <summary>乐观并发修订号。</summary>
        public long Revision { get; private set; } = 1;

        /// <summary>不透明资产标签标识（复制账套时重发）。</summary>
        public Guid? TagId { get; private set; }

        /// <summary>标记待处置（等待期间可撤回）。</summary>
        public void MarkPendingDisposal(bool pending)
        {
            PendingDisposal = pending;
            Revision++;
        }

        /// <summary>设置标签标识。</summary>
        public void SetTag(Guid? tagId)
        {
            TagId = tagId;
            Revision++;
        }

        /// <summary>资产 v2 期初启用：按期初核对结果同步账面原值、累计折旧与减值。</summary>
        public void SyncV2Balances(decimal originValue, decimal accumulated, decimal impairment)
        {
            if (originValue < 0m || accumulated < 0m || impairment < 0m || accumulated + impairment > originValue)
            {
                throw new ArgumentException("期初原值、累计折旧与减值不合法。");
            }

            OriginValue = originValue;
            AccumulatedDepreciation = accumulated;
            Impairment = impairment;
            Revision++;
        }

        /// <summary>资产 v2 单据生效：按差额同步原值、累计折旧与减值，任何一项不得为负。</summary>
        public void ApplyV2Delta(decimal costDelta, decimal accumDelta, decimal impairDelta)
        {
            if (costDelta == 0m && accumDelta == 0m && impairDelta == 0m)
            {
                return;
            }

            var cost = OriginValue + costDelta;
            var accum = AccumulatedDepreciation + accumDelta;
            var impair = Impairment + impairDelta;
            if (cost < 0m)
            {
                throw new InvalidOperationException("资产原值不能为负。");
            }

            if (accum < 0m)
            {
                throw new InvalidOperationException("累计折旧不能为负。");
            }

            if (impair < 0m)
            {
                throw new InvalidOperationException("减值准备不能为负。");
            }

            if (cost < accum + impair)
            {
                throw new InvalidOperationException("资产原值不能小于累计折旧与减值之和。");
            }

            OriginValue = cost;
            AccumulatedDepreciation = accum;
            Impairment = impair;
            Revision++;
        }

        /// <summary>资产 v2 实物信息变更（调拨 / 盘点纠错）。</summary>
        public void SetV2Physical(string? dept, string? location, string? manager, string? occupant)
        {
            Dept = Normalize(dept);
            Location = Normalize(location);
            Manager = Normalize(manager);
            Occupant = Normalize(occupant);
            Revision++;
        }

        /// <summary>资产 v2 处置生效：卡片转已清理，实物状态转已处置。</summary>
        public void DisposeV2(DateOnly date)
        {
            if (date < StartDate)
            {
                throw new ArgumentException("处置日期不得早于开始使用日期。");
            }

            Status = FixedAssetStatus.Cleared;
            ClearedDate = date;
            PhysicalState = FaPhysicalState.Disposed;
            PendingDisposal = false;
            Revision++;
        }

        /// <summary>资产 v2 处置冲销：恢复在账与使用中状态。</summary>
        public void RestoreV2()
        {
            if (Status == FixedAssetStatus.Cleared)
            {
                Status = FixedAssetStatus.InUse;
                ClearedDate = null;
            }

            PhysicalState = FaPhysicalState.InUse;
            PendingDisposal = false;
            Revision++;
        }

        /// <summary>卡片生效折旧参数：卡片覆盖优先，未覆盖取类别默认。</summary>
        public readonly record struct DepreciationProfile(
            DepreciationMethod Method,
            int Months,
            decimal ResidualRate,
            decimal? TotalWorkload);

        /// <summary>应折旧总额 = 原值 × (1 − 净残值率)。</summary>
        public decimal DepreciableBase(decimal residualRate)
            => decimal.Round(OriginValue * (1m - residualRate / 100m), 2);

        /// <summary>月折旧额 = 应折旧总额 ÷ 折旧年限月数（仅平均年限法语义，其余方法见 <see cref="ComputePeriodDepreciation"/>）。</summary>
        public decimal MonthlyDepreciation(decimal residualRate, int months)
            => months <= 0 ? 0m : decimal.Round(DepreciableBase(residualRate) / months, 2);

        /// <summary>取卡片生效的折旧参数（覆盖值优先）。</summary>
        public DepreciationProfile ProfileFor(FixedAssetCategory category)
            => new(MethodOverride ?? category.Method, MonthsOverride ?? category.Months, ResidualRateOverride ?? category.ResidualRate, TotalWorkload);

        /// <summary>
        /// 计算本期应提折旧额（不含封顶，封顶由 <see cref="Depreciate"/> 统一处理）。
        /// <paramref name="depreciatedPeriods"/> 为该卡片已计提过的期间数（年界类方法据此定位所属年度），
        /// <paramref name="periodWorkload"/> 为本期工作量（工作量法必填）。
        /// </summary>
        public decimal ComputePeriodDepreciation(
            DepreciationProfile profile,
            decimal depreciableBase,
            int depreciatedPeriods,
            decimal periodWorkload = 0m)
        {
            switch (profile.Method)
            {
                case DepreciationMethod.Workload:
                {
                    if (profile.TotalWorkload is not { } total || total <= 0m)
                        throw new InvalidOperationException("工作量法资产须先录入预计总工作量。");

                    if (periodWorkload <= 0m)
                        throw new InvalidOperationException("请先录入本期工作量再计提折旧。");

                    // 单位折旧额 = (原值 − 残值) ÷ 预计总工作量，本期折旧 = 单位额 × 本期工作量。
                    return decimal.Round(depreciableBase / total * periodWorkload, 2);
                }

                case DepreciationMethod.DoubleDecliningBalance:
                {
                    if (profile.Months <= 0)
                        throw new InvalidOperationException("折旧月数必须大于零。");

                    var bookNet = OriginValue - AccumulatedDepreciation;
                    var remaining = profile.Months - depreciatedPeriods;
                    if (remaining > 24)
                    {
                        // 前段：账面净值 × 2 ÷ 折旧月数（不扣残值，末期由封顶兜底）。
                        return decimal.Round(bookNet * 2m / profile.Months, 2);
                    }

                    // 最后 24 期：改为（账面净值 − 预计残值）平均摊销。
                    var residual = OriginValue - depreciableBase;
                    return remaining <= 0 ? 0m : decimal.Round((bookNet - residual) / remaining, 2);
                }

                case DepreciationMethod.SumOfYearsDigits:
                {
                    if (profile.Months <= 0)
                        throw new InvalidOperationException("折旧月数必须大于零。");

                    var totalYears = (int)Math.Ceiling(profile.Months / 12m);
                    var yearIndex = depreciatedPeriods / 12 + 1; // 本期所在服务年度（1 起）
                    if (yearIndex > totalYears)
                        return 0m;

                    var sumOfYears = totalYears * (totalYears + 1) / 2;
                    var monthsInYear = Math.Min(12, profile.Months - (yearIndex - 1) * 12);
                    return decimal.Round(depreciableBase * (totalYears - yearIndex + 1) / sumOfYears / monthsInYear, 2);
                }

                default:
                {
                    // 剩余寿命重摊：（应折旧总额 − 已提）÷ 剩余月数。原值 / 累计折旧调整后下期自动按新口径；
                    // 从未调整时与「总额 ÷ 总月数」等价（尾差由末期封顶兜底）。
                    var remainingMonths = profile.Months - depreciatedPeriods;
                    if (remainingMonths <= 0)
                    {
                        return 0m;
                    }

                    var baseLeft = depreciableBase - AccumulatedDepreciation;
                    return baseLeft <= 0m ? 0m : decimal.Round(baseLeft / remainingMonths, 2);
                }
            }
        }

        /// <summary>新建资产卡片，须归属于某一账套；<paramref name="isInitial"/> 标记期初初始化卡片。</summary>
        public static FixedAsset Create(
            Guid accountSetId,
            string code,
            Guid categoryId,
            string name,
            string? model,
            string? dept,
            DateOnly startDate,
            decimal originValue,
            bool isInitial = false)
        {
            GuardCommon(code, name, startDate, originValue);
            return new FixedAsset(
                Guid.NewGuid(),
                accountSetId,
                code.Trim(),
                categoryId,
                name.Trim(),
                Normalize(model),
                Normalize(dept),
                startDate,
                originValue)
            {
                IsInitial = isInitial,
            };
        }

        /// <summary>标记为期初承接卡（仅初始化启用流程调用）。</summary>
        public void MarkAsInitial()
        {
            IsInitial = true;
            Revision++;
        }

        /// <summary>修改卡片要素（编号 / 类别 / 名称 / 型号 / 部门 / 起用日 / 原值，及实物与折旧覆盖字段）。
        /// 覆盖字段传 null 表示清空回落类别默认；<paramref name="totalWorkload"/> 传 null 同理由服务层按方法校验。</summary>
        public void Update(
            string code,
            Guid categoryId,
            string name,
            string? model,
            string? dept,
            DateOnly startDate,
            decimal originValue,
            string? location = null,
            string? manager = null,
            string? occupant = null,
            DepreciationMethod? methodOverride = null,
            int? monthsOverride = null,
            decimal? residualRateOverride = null,
            decimal? totalWorkload = null,
            Guid? deptAssistItemId = null,
            Guid? projectAssistItemId = null)
        {
            GuardCommon(code, name, startDate, originValue);
            GuardDepreciationOverrides(methodOverride, monthsOverride, residualRateOverride, totalWorkload);
            Code = code.Trim();
            CategoryId = categoryId;
            Name = name.Trim();
            Model = Normalize(model);
            Dept = Normalize(dept);
            Location = Normalize(location);
            Manager = Normalize(manager);
            Occupant = Normalize(occupant);
            DeptAssistItemId = EmptyToNull(deptAssistItemId);
            ProjectAssistItemId = EmptyToNull(projectAssistItemId);
            StartDate = startDate;
            OriginValue = originValue;
            MethodOverride = methodOverride;
            MonthsOverride = monthsOverride;
            ResidualRateOverride = residualRateOverride;
            TotalWorkload = totalWorkload;
        }

        /// <summary>调整辅助核算档案挂接（部门调拨变动专用，允许清空）。</summary>
        public void SetAssistLinks(Guid? deptAssistItemId, Guid? projectAssistItemId)
        {
            DeptAssistItemId = EmptyToNull(deptAssistItemId);
            ProjectAssistItemId = EmptyToNull(projectAssistItemId);
        }

        /// <summary>录入取得方式、供应商与备注（基础元数据，允许显式清空）；
        /// 取得方式限 1 购入 / 2 自行建造 / 3 投资者投入 / 4 接受捐赠 / 5 其他，备注超长拒绝，空串归一为 null。</summary>
        public void SetAcquisitionDetails(int? acquisitionMethod, Guid? vendorAssistItemId, string? remark)
        {
            if (acquisitionMethod is { } method && method is < 1 or > 5)
            {
                throw new ArgumentException("取得方式无效，应为 1 购入 / 2 自行建造 / 3 投资者投入 / 4 接受捐赠 / 5 其他。");
            }

            var normalizedRemark = Normalize(remark);
            if (normalizedRemark is { } text && text.Length > MaxRemarkLength)
            {
                throw new ArgumentException($"备注不能超过 {MaxRemarkLength} 个字符。", nameof(remark));
            }

            AcquisitionMethod = acquisitionMethod;
            VendorAssistItemId = EmptyToNull(vendorAssistItemId);
            Remark = normalizedRemark;
            Revision++;
        }

        /// <summary>设置录入当期是否计提折旧（true = 起用当月即计提；false = 起用当月不计提、次月起提）。
        /// 已开始计提的卡片不得再改口径。</summary>
        public void SetChargeInCurrentPeriod(bool chargeInCurrentPeriod)
        {
            if (LastDepreciatedPeriod != 0 && ChargeInCurrentPeriod != chargeInCurrentPeriod)
            {
                throw new ArgumentException("资产已开始计提折旧，不能再修改录入当期是否折旧。");
            }

            ChargeInCurrentPeriod = chargeInCurrentPeriod;
            Revision++;
        }

        /// <summary>直接调整累计折旧（初始化录入 / 变更单），不得低于零或高于应折旧总额。</summary>
        public void AdjustAccumulatedDepreciation(decimal value, decimal depreciableBase)
        {
            if (value < 0m)
            {
                throw new ArgumentException("累计折旧不能为负数。");
            }

            if (value > depreciableBase)
            {
                throw new ArgumentException("累计折旧不能超过应折旧总额。");
            }

            AccumulatedDepreciation = value;
        }

        /// <summary>
        /// 计提某一期间的折旧。同一期间只能计提一次；期间必须晚于上次计提期间且不早于开始使用期间；
        /// 默认起用当月不计提（次月起步），录入时选择「录入当期是否折旧」为是则起用当月可计提；
        /// 清理 / 停用状态不再计提。返回本次计提金额。
        /// </summary>
        public decimal Depreciate(int period, decimal monthlyAmount, decimal depreciableBase, DateOnly periodEndDate, decimal periodWorkload = 0m)
        {
            if (Status == FixedAssetStatus.Cleared)
            {
                throw new InvalidOperationException("资产已清理，不能再计提折旧。");
            }

            if (Status == FixedAssetStatus.Disabled)
            {
                throw new InvalidOperationException("资产已停用，计提折旧前先启用。");
            }

            if (LastDepreciatedPeriod == period)
            {
                throw new InvalidOperationException($"期间 {period} 已计提过折旧。");
            }

            if (LastDepreciatedPeriod != 0 && period <= LastDepreciatedPeriod)
            {
                throw new InvalidOperationException("计提期间必须晚于上次计提期间。");
            }

            var startPeriod = StartDate.Year * 100 + StartDate.Month;
            if (period < startPeriod)
            {
                throw new InvalidOperationException("计提期间不能早于开始使用期间。");
            }

            if (period == startPeriod && !ChargeInCurrentPeriod)
            {
                // 当月新增次月计提：起用当月不计提，起用日无论是否为 1 号；录入当期选择折旧的卡片除外。
                throw new InvalidOperationException($"资产 {StartDate:yyyy-MM} 起用，当月不计提折旧。");
            }

            var remaining = depreciableBase - AccumulatedDepreciation;
            if (remaining <= 0m)
            {
                throw new InvalidOperationException("应折旧总额已提足，不能再计提。");
            }

            var amount = monthlyAmount > remaining ? remaining : monthlyAmount;
            AccumulatedDepreciation += amount;
            LastDepreciatedPeriod = period;
            if (periodWorkload > 0m)
            {
                Workload += periodWorkload;
            }

            return amount;
        }

        /// <summary>录入本期工作量（工作量法计提依据）。只累计卡片已录入工作量，计提仍走 <see cref="Depreciate"/>。</summary>
        public void RecordWorkload(decimal workload)
        {
            if (Status == FixedAssetStatus.Cleared)
            {
                throw new InvalidOperationException("资产已清理，不能再录入工作量。");
            }

            if (workload <= 0m)
            {
                throw new ArgumentException("本期工作量必须大于零。");
            }

            Workload += workload;
        }

        /// <summary>调整使用年限（卡片覆盖折旧月数）。新年限不得小于已计提期间数。</summary>
        public void ChangeServiceLife(int months)
        {
            if (Status == FixedAssetStatus.Cleared)
            {
                throw new InvalidOperationException("资产已清理，不能再变更使用年限。");
            }

            if (months <= 0)
            {
                throw new ArgumentException("折旧年限（月）必须大于零。");
            }

            if (months < CountDepreciatedPeriodsEstimate())
            {
                throw new ArgumentException("新的折旧月数不能小于已计提期间数。");
            }

            MonthsOverride = months;
        }

        /// <summary>变更折旧方法（卡片覆盖，从下一期起生效）。工作量法须已具备预计总工作量。</summary>
        public void ChangeMethod(DepreciationMethod method, decimal? totalWorkload)
        {
            if (Status == FixedAssetStatus.Cleared)
            {
                throw new InvalidOperationException("资产已清理，不能再变更折旧方法。");
            }

            if (method == DepreciationMethod.Workload && (totalWorkload ?? TotalWorkload) is not > 0m)
            {
                throw new ArgumentException("工作量法必须先录入预计总工作量。");
            }

            MethodOverride = method;
            if (totalWorkload is > 0m)
            {
                TotalWorkload = totalWorkload;
            }
        }

        /// <summary>停用资产（暂停计提，可启用恢复）。清理是不可逆的，停用不是。</summary>
        public void Disable()
        {
            if (Status != FixedAssetStatus.InUse)
            {
                throw new InvalidOperationException(Status == FixedAssetStatus.Disabled ? "资产已停用。" : "资产已清理。");
            }

            Status = FixedAssetStatus.Disabled;
        }

        /// <summary>启用资产（恢复计提）。</summary>
        public void Enable()
        {
            if (Status != FixedAssetStatus.Disabled)
            {
                throw new InvalidOperationException(Status == FixedAssetStatus.InUse ? "资产在使用中，无需启用。" : "资产已清理，不能启用。");
            }

            Status = FixedAssetStatus.InUse;
        }

        /// <summary>清理资产（终止计提）。清理后不可再修改卡片要素。停用中的资产也允许直接清理。</summary>
        public void Clear(DateOnly clearedDate)
        {
            if (Status == FixedAssetStatus.Cleared)
            {
                throw new InvalidOperationException("资产已清理。");
            }

            if (clearedDate < StartDate)
            {
                throw new ArgumentException("清理日期不得早于开始使用日期。");
            }

            Status = FixedAssetStatus.Cleared;
            ClearedDate = clearedDate;
        }

        /// <summary>按期间推进口径估算已计提期间数（计提逐月推进，取「最后计提期间 − 首个可提期间 + 1」与
        /// 卡片计提进度的一致性上界；无计提记录时为 0）。仅用于年限变更的粗校验。</summary>
        private int CountDepreciatedPeriodsEstimate()
        {
            if (LastDepreciatedPeriod == 0)
            {
                return 0;
            }

            var first = StartDate.Year * 100 + StartDate.Month + (ChargeInCurrentPeriod ? 0 : 1);
            var y1 = first / 100;
            var m1 = first % 100;
            if (m1 > 12)
            {
                (y1, m1) = (y1 + 1, m1 - 12);
            }

            var firstKey = y1 * 100 + m1;
            var periods = (LastDepreciatedPeriod / 100 - firstKey / 100) * 12 + LastDepreciatedPeriod % 100 - firstKey % 100 + 1;
            return periods < 0 ? 0 : periods;
        }

        private static void GuardCommon(string code, string name, DateOnly startDate, decimal originValue)
        {
            if (string.IsNullOrWhiteSpace(code))
            {
                throw new ArgumentException("资产编号不能为空。");
            }

            if (code.Trim().Length > MaxCodeLength)
            {
                throw new ArgumentException($"资产编号不能超过 {MaxCodeLength} 个字符。", nameof(code));
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("资产名称不能为空。");
            }

            if (name.Trim().Length > MaxNameLength)
            {
                throw new ArgumentException($"资产名称不能超过 {MaxNameLength} 个字符。", nameof(name));
            }

            if (originValue <= 0m)
            {
                throw new ArgumentException("资产原值必须大于零。");
            }
        }

        private static void GuardDepreciationOverrides(
            DepreciationMethod? methodOverride,
            int? monthsOverride,
            decimal? residualRateOverride,
            decimal? totalWorkload)
        {
            if (monthsOverride is { } months && months <= 0)
            {
                throw new ArgumentException("折旧年限（月）必须大于零。");
            }

            if (residualRateOverride is { } rate && (rate < 0m || rate > 100m))
            {
                throw new ArgumentException("预计净残值率必须在 0-100 之间。");
            }

            if (totalWorkload is { } workload && workload <= 0m)
            {
                throw new ArgumentException("预计总工作量必须大于零。");
            }

            if (methodOverride == DepreciationMethod.Workload && (totalWorkload is null || totalWorkload <= 0m))
            {
                throw new ArgumentException("工作量法必须填写预计总工作量。");
            }
        }

        private static string? Normalize(string? value)
            => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        private static Guid? EmptyToNull(Guid? value) => value is null || value == Guid.Empty ? null : value;
    }
}
