namespace YunCai.Modules.FixedAssets.Domain
{
    /// <summary>折旧方法。平均年限法按「应折旧总额 ÷ 折旧月数」逐月计提；
    /// 工作量法按本期工作量 × 单位折旧额计提（每期须先录入本期工作量）；
    /// 双倍余额递减按账面净值 × 2 ÷ 折旧月数逐月递减，最后 24 期改按（净值 − 残值）平均；
    /// 年数总和按应折旧总额 ×（剩余年限 ÷ 年数总和）分年计提，年内均摊到月。
    /// 各类方法最终都以应折旧总额封顶，末期吃尾差。</summary>
    public enum DepreciationMethod
    {
        /// <summary>平均年限法。</summary>
        StraightLine = 1,

        /// <summary>工作量法。</summary>
        Workload = 2,

        /// <summary>双倍余额递减法。</summary>
        DoubleDecliningBalance = 3,

        /// <summary>年数总和法。</summary>
        SumOfYearsDigits = 4,
    }

    /// <summary>资产属性。</summary>
    public enum FixedAssetAttr
    {
        /// <summary>固定资产。</summary>
        Fixed = 1,

        /// <summary>无形资产。</summary>
        Intangible = 2,

        /// <summary>长期待摊费用。</summary>
        LongTermExpense = 3,
    }

    /// <summary>资产状态。</summary>
    public enum FixedAssetStatus
    {
        /// <summary>使用中。</summary>
        InUse = 1,

        /// <summary>已清理。</summary>
        Cleared = 2,

        /// <summary>已停用（暂停计提，可启用恢复）。</summary>
        Disabled = 3,
    }

    /// <summary>资产变动单类别。</summary>
    public enum FixedAssetChangeKind
    {
        /// <summary>原值调整。</summary>
        OriginValueAdjust = 1,

        /// <summary>累计折旧调整。</summary>
        AccumulatedDepreciationAdjust = 2,

        /// <summary>资产清理。</summary>
        Clearing = 3,

        /// <summary>每月计提折旧。</summary>
        Depreciation = 4,

        /// <summary>新增资产（建卡时自动生成，仅用于变更记录展示）。</summary>
        Add = 5,

        /// <summary>部门调拨（使用部门 / 部门辅助档案变更）。</summary>
        DeptTransfer = 6,

        /// <summary>使用年限变更（卡片级覆盖折旧月数，影响未来期间）。</summary>
        ServiceLifeChange = 7,

        /// <summary>折旧方法变更（卡片级覆盖，影响未来期间）。</summary>
        MethodChange = 8,

        /// <summary>停用（暂停计提）。</summary>
        Disable = 9,

        /// <summary>启用（恢复计提）。</summary>
        Enable = 10,

        /// <summary>工作量调整（录入本期工作量，工作量法计提依据）。</summary>
        WorkloadAdjust = 11,

        /// <summary>卡片要素调整（类别 / 起用日等影响折旧口径的编辑留痕）。</summary>
        CardEdit = 12,

        /// <summary>存放地点调拨（实物位置变更，不影响折旧口径）。</summary>
        LocationTransfer = 13,

        /// <summary>使用人变更（实际占用人变更，可与责任人不同）。</summary>
        OccupantChange = 14,
    }

    /// <summary>资产变动单状态。变动单发起即生效（写变更记录并作用到卡片），
    /// 界面「状态」列由关联变更记录的凭证回填情况派生（见 DTO），此处只登记单据本身的状态。</summary>
    public enum ChangeOrderStatus
    {
        /// <summary>已生效。</summary>
        Applied = 1,
    }

    /// <summary>盘点单状态。</summary>
    public enum InventoryStatus
    {
        /// <summary>盘点中（可录入实盘结果）。</summary>
        Counting = 1,

        /// <summary>已完成（差异须已处理）。</summary>
        Finished = 2,
    }

    /// <summary>盘点单明细的实盘结果。</summary>
    public enum InventoryResult
    {
        /// <summary>未盘。</summary>
        Pending = 1,

        /// <summary>正常（账实相符）。</summary>
        Found = 2,

        /// <summary>盘亏（账上有、实物无，需清理处理）。</summary>
        Loss = 3,

        /// <summary>盘盈（实物有、账上无，需建卡处理）。</summary>
        Gain = 4,
    }
}
