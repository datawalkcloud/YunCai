namespace YunCai.Modules.FixedAssets.Domain
{
    /// <summary>资产账簿（模块开关）状态。准备 → 试算 → 启用 → 只读。</summary>
    public enum FaBookState : int
    {
        Preparing = 1,
        Trial = 2,
        Active = 3,
        ReadOnly = 4,
    }

    /// <summary>期初批次状态：当前草稿、已确认、被新草稿替代、已撤销。</summary>
    public enum FaOpeningBatchState : int
    {
        Draft = 1,
        Confirmed = 2,
        Superseded = 3,
        Reopened = 4,
    }

    /// <summary>期初批次来源：普通草稿、总账写入后刷新、撤销重开。</summary>
    public enum FaOpeningBatchOrigin : int
    {
        Normal = 1,
        AfterGlApply = 2,
        Reopened = 3,
    }

    /// <summary>期初余额行作用范围：科目总行、完整辅助组合行。</summary>
    public enum FaOpeningScope : int
    {
        Account = 1,
        Assist = 2,
    }

    /// <summary>期初余额科目角色（由映射确定，一个科目一个角色）。</summary>
    public enum FaOpeningAccountRole : int
    {
        FixedCost = 1,
        FixedAccum = 2,
        FixedImpair = 3,
        IntangibleCost = 4,
        IntangibleAccum = 5,
        IntangibleImpair = 6,
        LongTermCost = 7,
    }

    /// <summary>期初科目建议动作。</summary>
    public enum FaProposalAction : int
    {
        Unchanged = 1,
        ToFill = 2,
        Conflict = 3,
        Manual = 4,
    }

    /// <summary>实物状态。</summary>
    public enum FaPhysicalState : int
    {
        InUse = 1,
        Idle = 2,
        Paused = 3,
        Disposed = 4,
    }

    /// <summary>分配行来源。</summary>
    public enum FaAllocationSource : int
    {
        AccountSetDefault = 1,
        CategoryDefault = 2,
        Import = 3,
        Batch = 4,
        Manual = 5,
    }

    /// <summary>凭证模板场景。</summary>
    public enum FaRuleScene : int
    {
        Purchase = 1,
        Depreciation = 2,
        Amortization = 3,
        ValueAdjust = 4,
        Disposal = 5,
        DisposalProceeds = 6,
        DisposalExpense = 7,
        DisposalSettlement = 8,
    }

    /// <summary>凭证模板行方向。</summary>
    public enum FaRuleSide : int
    {
        Debit = 1,
        Credit = 2,
    }

    /// <summary>凭证模板金额来源。</summary>
    public enum FaRuleAmountKey : int
    {
        Cost = 1,
        Tax = 2,
        Charge = 3,
        Proceeds = 4,
        Fee = 5,
        Net = 6,
        Accum = 7,
        Impair = 8,
        Clearing = 9,
    }

    /// <summary>凭证模板科目来源。</summary>
    public enum FaRuleAccountSource : int
    {
        Fixed = 1,
        Category = 2,
        CardCost = 3,
        CardAccum = 4,
        CardImpair = 5,
        ExpenseAllocation = 6,
        CounterAccount = 7,
    }

    /// <summary>凭证模板辅助来源。</summary>
    public enum FaRuleAssistSource : int
    {
        None = 1,
        Card = 2,
        Allocation = 3,
        Document = 4,
    }

    /// <summary>通用业务单据类型。</summary>
    public enum FaDocumentKind : int
    {
        OpeningDraft = 1,
        Purchase = 2,
        Transfer = 3,
        ValueAdjust = 4,
        EstimateChange = 5,
        DepreciationPolicyChange = 6,
        Impairment = 7,
        Disposal = 8,
        CountGain = 9,
        CountLoss = 10,
        Correction = 11,
    }

    /// <summary>业务单据状态：草稿、待执行、已生效、已冲销、已作废。</summary>
    public enum FaDocumentStatus : int
    {
        Draft = 1,
        Pending = 2,
        Applied = 3,
        Reversed = 4,
        Void = 5,
    }

    /// <summary>发生额类型。</summary>
    public enum FaMovementKind : int
    {
        Opening = 1,
        Purchase = 2,
        Transfer = 3,
        CostAdjust = 4,
        AccumAdjust = 5,
        ImpairAdjust = 6,
        Depreciation = 7,
        Disposal = 8,
        Gain = 9,
        Reversal = 10,
    }

    /// <summary>期间状态：开放、已计提、已封存。</summary>
    public enum FaPeriodState : int
    {
        Open = 1,
        Calculated = 2,
        Sealed = 3,
    }

    /// <summary>计提批次状态：有效、已撤销。</summary>
    public enum FaRunStatus : int
    {
        Active = 1,
        Voided = 2,
    }

    /// <summary>零额原因。</summary>
    public enum FaZeroReason : int
    {
        FullyDepreciated = 1,
        WorkloadZero = 2,
        Paused = 3,
        IdleContinue = 4,
        NoChargeableBase = 5,
        NewThisMonth = 6,
        DisposedThisMonth = 7,
    }

    /// <summary>凭证关联来源。</summary>
    public enum FaPostingOrigin : int
    {
        Auto = 1,
        Matched = 2,
    }

    /// <summary>凭证关联状态。</summary>
    public enum FaPostingStatus : int
    {
        Active = 1,
        Detached = 2,
    }

    /// <summary>盘点差异复核结论。</summary>
    public enum FaInventoryDecision : int
    {
        Pending = 1,
        Confirmed = 2,
        Rejected = 3,
        Recount = 4,
    }
}
