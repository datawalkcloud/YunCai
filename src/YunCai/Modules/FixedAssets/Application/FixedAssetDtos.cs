using YunCai.Modules.FixedAssets.Domain;

namespace YunCai.Modules.FixedAssets.Application
{
    /// <summary>资产类别 DTO。</summary>
    public sealed class FixedAssetCategoryDto
    {
        public Guid Id { get; init; }

        public string Code { get; init; } = null!;

        public string Name { get; init; } = null!;

        /// <summary>折旧方法枚举值（1 平均年限法 / 2 工作量法 / 3 双倍余额递减 / 4 年数总和）。</summary>
        public DepreciationMethod Method { get; init; }

        public string MethodText => MethodTextOf(Method);

        public string AttrText { get; init; } = null!;

        public Guid SubjectAccountId { get; init; }

        public string SubjectCode { get; init; } = null!;

        public string SubjectName { get; init; } = null!;

        public int Months { get; init; }

        /// <summary>净残值率，百分数 0–100（原值 10000 元时 5 表示残值 500 元，0.05 表示残值 5 元）。</summary>
        public decimal ResidualRate { get; init; }

        public string? Remark { get; init; }

        public static string AttrTextOf(FixedAssetAttr attr) => attr switch
        {
            FixedAssetAttr.Fixed => "固定资产",
            FixedAssetAttr.Intangible => "无形资产",
            _ => "长期待摊费用",
        };

        public static string MethodTextOf(DepreciationMethod method) => method switch
        {
            DepreciationMethod.Workload => "工作量法",
            DepreciationMethod.DoubleDecliningBalance => "双倍余额递减法",
            DepreciationMethod.SumOfYearsDigits => "年数总和法",
            _ => "平均年限法",
        };
    }

    /// <summary>新建 / 修改资产类别请求。</summary>
    public sealed class SaveFixedAssetCategoryRequest
    {
        public string Code { get; init; } = null!;

        public string Name { get; init; } = null!;

        /// <summary>折旧方法：1 平均年限法 / 2 工作量法 / 3 双倍余额递减法 / 4 年数总和法。</summary>
        public int Method { get; init; } = 1;

        /// <summary>资产属性（1 固定资产 / 2 无形资产 / 3 长期待摊费用）。</summary>
        public int Attr { get; init; }

        public Guid SubjectAccountId { get; init; }

        public int Months { get; init; }

        /// <summary>净残值率，百分数 0–100（原值 10000 元时 5 表示残值 500 元，0.05 表示残值 5 元）。</summary>
        public decimal ResidualRate { get; init; }
    }

    /// <summary>资产卡片 DTO。</summary>
    public sealed class FixedAssetDto
    {
        public Guid Id { get; init; }

        public string Code { get; init; } = null!;

        public Guid CategoryId { get; init; }

        public string CategoryName { get; init; } = null!;

        /// <summary>类别编码（导出列与回导匹配用，避免同名类别歧义）。</summary>
        public string CategoryCode { get; init; } = null!;

        public string AttrText { get; init; } = null!;

        public string Name { get; init; } = null!;

        public string? Model { get; init; }

        public string? Dept { get; init; }

        /// <summary>存放地点。</summary>
        public string? Location { get; init; }

        /// <summary>资产责任人。</summary>
        public string? Manager { get; init; }

        /// <summary>资产使用人。</summary>
        public string? Occupant { get; init; }

        public DateOnly StartDate { get; init; }

        public decimal OriginValue { get; init; }

        /// <summary>累计折旧（含初始化已提）。</summary>
        public decimal AccumulatedDepreciation { get; init; }

        /// <summary>本期折旧（最近一次计提期间的折旧额，与「本期折旧」列一致）。</summary>
        public decimal CurrentPeriodDepreciation { get; init; }

        /// <summary>资产净值 = 原值 − 累计折旧。</summary>
        public decimal NetValue => OriginValue - AccumulatedDepreciation;

        public string StatusText { get; init; } = null!;

        public DateOnly? ClearedDate { get; init; }

        /// <summary>是否为期初（资产初始化）卡片。</summary>
        public bool IsInitial { get; init; }

        /// <summary>卡片生效折旧方法（覆盖值优先，否则取类别默认）。</summary>
        public DepreciationMethod Method { get; init; }

        public string MethodText => FixedAssetCategoryDto.MethodTextOf(Method);

        /// <summary>卡片生效折旧月数。</summary>
        public int Months { get; init; }

        /// <summary>卡片生效净残值率（%）。</summary>
        /// <summary>净残值率，百分数 0–100（原值 10000 元时 5 表示残值 500 元，0.05 表示残值 5 元）。</summary>
        public decimal ResidualRate { get; init; }

        /// <summary>预计总工作量（工作量法）。</summary>
        public decimal? TotalWorkload { get; init; }

        /// <summary>累计已录入工作量。</summary>
        public decimal Workload { get; init; }

        /// <summary>使用部门辅助核算档案标识。</summary>
        public Guid? DeptAssistItemId { get; init; }

        /// <summary>核算项目辅助核算档案标识。</summary>
        public Guid? ProjectAssistItemId { get; init; }

        /// <summary>取得方式（1 购入 / 2 自行建造 / 3 投资者投入 / 4 接受捐赠 / 5 其他），未录入为 null。</summary>
        public int? AcquisitionMethod { get; init; }

        public string? AcquisitionMethodText => AcquisitionMethodTextOf(AcquisitionMethod);

        /// <summary>供应商辅助核算档案标识。</summary>
        public Guid? VendorAssistItemId { get; init; }

        /// <summary>备注。</summary>
        public string? Remark { get; init; }

        /// <summary>建卡时间（UTC，只读）；存量老卡片为 null。</summary>
        public DateTime? RecordedAt { get; init; }

        /// <summary>录入当期是否计提折旧（true = 起用当月即计提；false = 起用当月不计提、次月起提）。</summary>
        public bool ChargeInCurrentPeriod { get; init; }

        /// <summary>折旧（摊销）费用分摊行（按使用部门分摊费用科目）；未设置分摊时为空。</summary>
        public IReadOnlyList<FixedAssetExpenseAllocationDto> ExpenseAllocations { get; init; } = [];

        public static string? AcquisitionMethodTextOf(int? acquisitionMethod) => acquisitionMethod switch
        {
            1 => "购入",
            2 => "自行建造",
            3 => "投资者投入",
            4 => "接受捐赠",
            5 => "其他",
            _ => null,
        };
    }

    /// <summary>资产折旧（摊销）费用分摊行 DTO（列表 / 编辑回显用）。</summary>
    public sealed class FixedAssetExpenseAllocationDto
    {
        public Guid Id { get; init; }

        public int LineNo { get; init; }

        /// <summary>使用部门辅助核算档案标识。</summary>
        public Guid? DeptAssistItemId { get; init; }

        /// <summary>分摊比例（百分数，全行合计 100）。</summary>
        public decimal Percent { get; init; }

        /// <summary>折旧（摊销）费用科目标识。</summary>
        public Guid ExpenseAccountId { get; init; }
    }

    /// <summary>资产折旧费用分摊行请求（录入 / 修改卡片时提交）。</summary>
    public sealed class SaveFixedAssetExpenseAllocationRequest
    {
        /// <summary>使用部门辅助核算档案标识（可空）。</summary>
        public Guid? DeptAssistItemId { get; init; }

        /// <summary>分摊比例（百分数，>0 且各行合计 100）。</summary>
        public decimal Percent { get; init; }

        /// <summary>折旧（摊销）费用科目标识（须为本账套启用的末级借方科目）。</summary>
        public Guid ExpenseAccountId { get; init; }
    }

    /// <summary>新建 / 修改资产卡片请求。</summary>
    public sealed class SaveFixedAssetRequest
    {
        public string Code { get; init; } = null!;

        public Guid CategoryId { get; init; }

        public string Name { get; init; } = null!;

        public string? Model { get; init; }

        public string? Dept { get; init; }

        /// <summary>存放地点（实物字段）。</summary>
        public string? Location { get; init; }

        /// <summary>资产责任人（实物字段）。</summary>
        public string? Manager { get; init; }

        /// <summary>资产使用人（实物字段，可与责任人不同）。</summary>
        public string? Occupant { get; init; }

        /// <summary>使用部门辅助核算档案（部门归集）。</summary>
        public Guid? DeptAssistItemId { get; init; }

        /// <summary>核算项目辅助核算档案（项目归集）。</summary>
        public Guid? ProjectAssistItemId { get; init; }

        /// <summary>取得方式（1 购入 / 2 自行建造 / 3 投资者投入 / 4 接受捐赠 / 5 其他）；0 或未传按空处理。</summary>
        public int? AcquisitionMethod { get; init; }

        /// <summary>供应商辅助核算档案（须为本账套启用的末级供应商档案）。</summary>
        public Guid? VendorAssistItemId { get; init; }

        /// <summary>备注（最长 500 字符）。</summary>
        public string? Remark { get; init; }

        /// <summary>编辑时是否提交取得方式明细：默认 false，省略即保留已有值；
        /// 显式置 true 才按本次请求写入（含清空）。新建不受此开关影响。</summary>
        public bool UpdateAcquisitionDetails { get; init; }

        /// <summary>录入当期是否计提折旧（是/否）；新建未传按否（起用当月不计提、次月起提），编辑省略保留原值。</summary>
        public bool? ChargeInCurrentPeriod { get; init; }

        /// <summary>使用部门（多选，部门辅助核算档案标识列表）。提供时按档案名称以「；」拼接写入 Dept，
        /// 首项作为主部门档案；null 时沿用 Dept / DeptAssistItemId 旧字段，空列表表示清空。</summary>
        public IReadOnlyList<Guid>? DeptAssistItemIds { get; init; }

        /// <summary>折旧（摊销）费用分摊行：按使用部门把折旧费用分摊到费用科目，比例合计须为 100。
        /// null 表示未提交（新建不设，编辑保留原值）；空列表表示清空分摊。</summary>
        public IReadOnlyList<SaveFixedAssetExpenseAllocationRequest>? ExpenseAllocations { get; init; }

        public DateOnly StartDate { get; init; }

        public decimal OriginValue { get; init; }

        /// <summary>初始化累计折旧：新建时直接落卡；编辑期初卡片且尚未计提折旧时可再次修正。</summary>
        public decimal? InitialAccumulatedDepreciation { get; init; }

        /// <summary>卡片级折旧方法覆盖（null = 取类别默认）。</summary>
        public DepreciationMethod? MethodOverride { get; init; }

        /// <summary>卡片级折旧月数覆盖。</summary>
        public int? MonthsOverride { get; init; }

        /// <summary>卡片级净残值率覆盖（%）。</summary>
        /// <summary>卡片覆盖的净残值率，百分数 0–100；空为取类别默认。</summary>
        public decimal? ResidualRateOverride { get; init; }

        /// <summary>预计总工作量（工作量法必填）。</summary>
        public decimal? TotalWorkload { get; init; }

        /// <summary>变更落账的会计期间（yyyyMM）；缺省按当前系统月。已结账期间拒绝写入。</summary>
        public int? Period { get; init; }
    }

    /// <summary>计提折旧行 DTO（折旧摊销明细表）。</summary>
    public sealed class DepreciationLedgerRowDto
    {
        public Guid AssetId { get; init; }

        public string AssetCode { get; init; } = null!;

        public string CategoryName { get; init; } = null!;

        public string AttrText { get; init; } = null!;

        public string AssetName { get; init; } = null!;

        public string? Model { get; init; }

        public string? Dept { get; init; }

        public decimal OriginValue { get; init; }

        /// <summary>本期折旧。</summary>
        public decimal PeriodDepreciation { get; init; }

        /// <summary>本年累计折旧。</summary>
        public decimal YearAccumulated { get; init; }

        /// <summary>累计折旧。</summary>
        public decimal TotalAccumulated { get; init; }

        /// <summary>减值准备（模型暂未启用，恒为 0）。</summary>
        public decimal Impairment => 0m;

        public decimal NetValue => OriginValue - TotalAccumulated - Impairment;
    }

    /// <summary>资产变动记录 DTO。</summary>
    public sealed class FixedAssetChangeDto
    {
        public Guid Id { get; init; }

        public Guid AssetId { get; init; }

        public string AssetCode { get; init; } = null!;

        public string AssetName { get; init; } = null!;

        public string KindText { get; init; } = null!;

        public string Before { get; init; } = null!;

        public string After { get; init; } = null!;

        public string Period { get; init; } = null!;

        public decimal Amount { get; init; }

        /// <summary>已关联的凭证标识（未生成为 null）。</summary>
        public Guid? VoucherId { get; init; }

        /// <summary>关联凭证字号（形如「记-12」）。</summary>
        public string? VoucherText { get; init; }

        public static string KindTextOf(FixedAssetChangeKind kind) => kind switch
        {
            FixedAssetChangeKind.Add => "新增",
            FixedAssetChangeKind.OriginValueAdjust => "原值调整",
            FixedAssetChangeKind.AccumulatedDepreciationAdjust => "累计折旧调整",
            FixedAssetChangeKind.Clearing => "资产清理",
            FixedAssetChangeKind.DeptTransfer => "部门调拨",
            FixedAssetChangeKind.LocationTransfer => "存放地点调拨",
            FixedAssetChangeKind.OccupantChange => "使用人变更",
            FixedAssetChangeKind.ServiceLifeChange => "使用年限变更",
            FixedAssetChangeKind.MethodChange => "折旧方法变更",
            FixedAssetChangeKind.Disable => "停用",
            FixedAssetChangeKind.Enable => "启用",
            FixedAssetChangeKind.WorkloadAdjust => "工作量调整",
            FixedAssetChangeKind.CardEdit => "卡片要素调整",
            _ => "每月计提",
        };
    }

    /// <summary>资产汇总行 DTO（按部门 / 类别分组）。</summary>
    public sealed class FixedAssetSummaryRowDto
    {
        public string GroupName { get; init; } = null!;

        /// <summary>资产原值：期初数 / 本期增加 / 本期减少 / 期末数。</summary>
        public decimal OriginOpening { get; init; }

        public decimal OriginIncrease { get; init; }

        public decimal OriginDecrease { get; init; }

        public decimal OriginClosing { get; init; }

        /// <summary>累计折旧四列。</summary>
        public decimal DepOpening { get; init; }

        public decimal DepIncrease { get; init; }

        public decimal DepDecrease { get; init; }

        public decimal DepClosing { get; init; }

        /// <summary>
        /// 减值准备四列（模型暂未启用，恒为 0）。
        /// 列表与导出已不再输出这几列，字段保留只为 API 契约向后兼容，启用减值时改成真实取数。
        /// </summary>
        public decimal ImpairOpening => 0m;

        public decimal ImpairIncrease => 0m;

        public decimal ImpairDecrease => 0m;

        public decimal ImpairClosing => 0m;

        /// <summary>资产净值四列。</summary>
        public decimal NetOpening => OriginOpening - DepOpening - ImpairOpening;

        public decimal NetIncrease => OriginIncrease - DepIncrease - ImpairIncrease;

        public decimal NetDecrease => OriginDecrease - DepDecrease - ImpairDecrease;

        public decimal NetClosing => OriginClosing - DepClosing - ImpairClosing;
    }

    /// <summary>资产核对总账行 DTO。</summary>
    public sealed class FixedAssetCheckRowDto
    {
        /// <summary>项目（会计科目 / 资产卡片 / 差异）。</summary>
        public string Item { get; init; } = null!;

        public string Name { get; init; } = null!;

        public decimal Opening { get; init; }

        public decimal Debit { get; init; }

        public decimal Credit { get; init; }

        public decimal Balance { get; init; }

        /// <summary>差异行以蓝色链接呈现。</summary>
        public bool IsDiff { get; init; }
    }

    /// <summary>期间计提结果。</summary>
    public sealed class DepreciatePeriodResultDto
    {
        public int Period { get; init; }

        public int DepreciatedCount { get; init; }

        public IReadOnlyList<string> Skipped { get; init; } = [];
    }

    /// <summary>资产凭证科目设置 DTO。</summary>
    public sealed class FixedAssetVoucherSettingDto
    {
        public Guid? DepreciationExpenseAccountId { get; init; }

        public Guid? DepreciationAccountId { get; init; }

        public Guid? AmortizationExpenseAccountId { get; init; }

        public Guid? AmortizationAccountId { get; init; }

        public Guid? DisposalAccountId { get; init; }

        /// <summary>折旧费用归集维度：0 不归集 / 4 按部门 / 5 按项目。</summary>
        public int DepreciationAssistDimension { get; init; }

        /// <summary>折旧费用科目（配置值或自动推断值）。</summary>
        public string? DepreciationExpenseAccountText { get; init; }

        public string? DepreciationAccountText { get; init; }

        public string? AmortizationExpenseAccountText { get; init; }

        public string? AmortizationAccountText { get; init; }

        public string? DisposalAccountText { get; init; }

        /// <summary>折旧科目是否已解析到（false 表示账套缺科目，需先补科目）。</summary>
        public bool DepreciationResolved { get; init; }

        public bool AmortizationResolved { get; init; }

        public bool DisposalResolved { get; init; }
    }

    /// <summary>保存资产凭证科目设置请求（留空回落到自动推断）。</summary>
    public sealed class SaveFixedAssetVoucherSettingRequest
    {
        public Guid? DepreciationExpenseAccountId { get; init; }

        public Guid? DepreciationAccountId { get; init; }

        public Guid? AmortizationExpenseAccountId { get; init; }

        public Guid? AmortizationAccountId { get; init; }

        public Guid? DisposalAccountId { get; init; }

        /// <summary>折旧费用归集维度：0 不归集 / 4 按部门 / 5 按项目；null 保持不变。</summary>
        public int? DepreciationAssistDimension { get; init; }
    }

    /// <summary>折旧凭证生成请求。</summary>
    public sealed class GenerateDepreciationVoucherRequest
    {
        /// <summary>计提期间（yyyyMM）。</summary>
        public int Period { get; init; }

        /// <summary>凭证字，默认「记」。</summary>
        public string? Word { get; init; }

        public string Preparer { get; init; } = "系统";
    }

    /// <summary>某期间的折旧凭证信息（用于界面回显「折旧凭证」列）。</summary>
    public sealed class DepreciationVoucherInfoDto
    {
        public int Period { get; init; }

        /// <summary>本期已计提的变动条数。</summary>
        public int ChangeCount { get; init; }

        /// <summary>本期计提金额合计。</summary>
        public decimal TotalAmount { get; init; }

        /// <summary>本期折旧凭证是否已生成。</summary>
        public bool Generated { get; init; }

        public Guid? VoucherId { get; init; }

        public string? VoucherText { get; init; }
    }

    /// <summary>变更凭证分录（预览 / 提交共用）。</summary>
    public sealed class ChangeVoucherEntryDto
    {
        public string Summary { get; init; } = string.Empty;

        public Guid AccountId { get; init; }

        public string AccountText { get; init; } = string.Empty;

        public decimal Debit { get; init; }

        public decimal Credit { get; init; }
    }

    /// <summary>变更记录生成凭证的预览（含建议分录，界面可改科目与金额）。</summary>
    public sealed class ChangeVoucherPreviewDto
    {
        public Guid ChangeId { get; init; }

        public string KindText { get; init; } = null!;

        public string AssetCode { get; init; } = null!;

        public string AssetName { get; init; } = null!;

        public DateOnly Date { get; init; }

        public IReadOnlyList<ChangeVoucherEntryDto> Entries { get; init; } = [];

        /// <summary>无法自动给出分录时的说明（界面仅允许手工录入）。</summary>
        public string? Hint { get; init; }
    }

    /// <summary>变更记录生成凭证请求。</summary>
    public sealed class GenerateChangeVoucherRequest
    {
        public IReadOnlyList<ChangeVoucherEntryInput> Entries { get; init; } = [];

        public DateOnly? Date { get; init; }

        public string? Word { get; init; }

        public string Preparer { get; init; } = "系统";
    }

    /// <summary>变更凭证分录输入。</summary>
    public sealed class ChangeVoucherEntryInput
    {
        public string? Summary { get; init; }

        public Guid AccountId { get; init; }

        public decimal Debit { get; init; }

        public decimal Credit { get; init; }
    }

    /// <summary>资产批量操作结果。</summary>
    public sealed class FixedAssetBulkResultDto
    {
        public int Affected { get; init; }

        public int Skipped { get; init; }

        public IReadOnlyList<string> Messages { get; init; } = [];
    }

    /// <summary>资产导入结果。</summary>
    public sealed class FixedAssetImportResultDto
    {
        public int Imported { get; init; }

        public int Updated { get; init; }

        public IReadOnlyList<FixedAssetImportFailureDto> Failures { get; init; } = [];
    }

    /// <summary>资产导入失败明细。</summary>
    public sealed class FixedAssetImportFailureDto
    {
        public int Row { get; init; }

        public string Reason { get; init; } = null!;
    }

    /// <summary>资产导入行（由 Excel 解析而来）。</summary>
    public sealed class FixedAssetImportRow
    {
        public int Row { get; init; }

        public string? Code { get; init; }

        public string? CategoryCode { get; init; }

        public string? CategoryName { get; init; }

        public string? Name { get; init; }

        public string? Model { get; init; }

        public string? Dept { get; init; }

        /// <summary>存放地点（导入列，与导出一致）。</summary>
        public string? Location { get; init; }

        /// <summary>责任人（导入列，与导出一致）。</summary>
        public string? Manager { get; init; }

        /// <summary>使用人（导入列，与导出一致）。</summary>
        public string? Occupant { get; init; }

        public string? StartDate { get; init; }

        public string? OriginValue { get; init; }

        public string? AccumulatedDepreciation { get; init; }
    }

    /// <summary>批量操作请求（资产 / 类别通用）。</summary>
    public sealed class FixedAssetBulkIdsRequest
    {
        public IReadOnlyList<Guid> Ids { get; init; } = [];
    }

    /// <summary>复制资产请求。</summary>
    public sealed class CopyFixedAssetRequest
    {
        /// <summary>新资产编号；留空时自动在原名后追加序号。</summary>
        public string? Code { get; init; }

        /// <summary>新资产名称；留空时沿用原名称。</summary>
        public string? Name { get; init; }
    }

    // —— 资产变动单 ——

    /// <summary>发起资产变动单请求：一条请求 = 一张变动单，发起即生效并写变更记录留痕。</summary>
    public sealed class CreateAssetChangeRequest
    {
        /// <summary>目标资产卡片标识。</summary>
        public Guid AssetId { get; init; }

        /// <summary>
        /// 变动类型（支持：1 原值变更 / 2 累计折旧调整 / 6 部门调拨 / 7 使用年限变更 /
        /// 8 折旧方法变更 / 9 停用 / 10 启用 / 13 存放地点调拨 / 14 使用人变更；
        /// 每月计提与清理走各自专用入口）。
        /// </summary>
        public FixedAssetChangeKind Kind { get; init; }

        /// <summary>生效会计期间（yyyyMM），缺省取请求参数或系统当前月；已结账期间拒绝。</summary>
        public int? Period { get; init; }

        /// <summary>发起人（控制器按登录态回填当前用户名）。</summary>
        public string? Initiator { get; set; }

        /// <summary>原值变更：新原值。</summary>
        public decimal? NewOriginValue { get; init; }

        /// <summary>累计折旧调整：新累计折旧。</summary>
        public decimal? NewAccumulatedDepreciation { get; init; }

        /// <summary>部门调拨：新使用部门名称。</summary>
        public string? NewDept { get; init; }

        /// <summary>部门调拨：新「部门」辅助核算档案（可选）。</summary>
        public Guid? NewDeptAssistItemId { get; init; }

        /// <summary>存放地点调拨：新存放地点。</summary>
        public string? NewLocation { get; init; }

        /// <summary>使用人变更：新使用人。</summary>
        public string? NewOccupant { get; init; }

        /// <summary>使用年限变更：新折旧月数。</summary>
        public int? NewMonths { get; init; }

        /// <summary>折旧方法变更：新方法。</summary>
        public DepreciationMethod? NewMethod { get; init; }

        /// <summary>折旧方法变更：工作量法的预计总工作量（切到工作量法时必填）。</summary>
        public decimal? NewTotalWorkload { get; init; }
    }

    /// <summary>资产变动单 DTO（含派生的凭证状态）。</summary>
    public sealed class FixedAssetChangeOrderDto
    {
        public Guid Id { get; init; }

        public Guid AssetId { get; init; }

        public string AssetCode { get; init; } = null!;

        public string AssetName { get; init; } = null!;

        public FixedAssetChangeKind Kind { get; init; }

        public string KindText { get; init; } = null!;

        /// <summary>生效期间（yyyy-MM 文本）。</summary>
        public string Period { get; init; } = null!;

        /// <summary>变更前后快照（JSON：字段 → { before, after }）。</summary>
        public string Snapshot { get; init; } = null!;

        public string Initiator { get; init; } = null!;

        /// <summary>关联变更记录标识。</summary>
        public Guid ChangeId { get; init; }

        /// <summary>关联凭证字号（未生成为 null）。</summary>
        public string? VoucherText { get; init; }

        /// <summary>发起时间。</summary>
        public DateTime CreatedAt { get; init; }
    }

    /// <summary>录入本期工作量请求（工作量法计提前置）。</summary>
    public sealed class RecordAssetWorkloadRequest
    {
        /// <summary>会计期间（yyyyMM），不得早于上次计提期间。</summary>
        public int Period { get; init; }

        /// <summary>本期工作量（大于零）。</summary>
        public decimal Workload { get; init; }
    }

    // —— 折旧汇总表 / 资产变动表 ——

    /// <summary>折旧汇总表行（按使用部门或资产类别分组）。</summary>
    public sealed class DepreciationSummaryRowDto
    {
        public string GroupName { get; init; } = null!;

        public int AssetCount { get; init; }

        public decimal OriginValue { get; init; }

        /// <summary>本期折旧。</summary>
        public decimal PeriodDepreciation { get; init; }

        /// <summary>本年累计折旧。</summary>
        public decimal YearAccumulated { get; init; }

        /// <summary>累计折旧。</summary>
        public decimal TotalAccumulated { get; init; }

        public decimal NetValue => OriginValue - TotalAccumulated;
    }

    /// <summary>资产变动表行（覆盖全部变动类型，含每月计提）。</summary>
    public sealed class AssetChangeLedgerRowDto
    {
        /// <summary>变动期间（yyyy-MM）。</summary>
        public string Period { get; init; } = null!;

        public string AssetCode { get; init; } = null!;

        public string CategoryName { get; init; } = null!;

        public string AssetName { get; init; } = null!;

        public string KindText { get; init; } = null!;

        public string Before { get; init; } = null!;

        public string After { get; init; } = null!;

        public decimal Amount { get; init; }

        public string? VoucherText { get; init; }
    }

    // —— 资产盘点 ——

    /// <summary>新建盘点单请求：按部门 / 存放地点筛选在册卡片生成盘点表。</summary>
    public sealed class CreateAssetInventoryRequest
    {
        public string Title { get; init; } = null!;

        /// <summary>盘点期间（yyyyMM），缺省取系统当前月。</summary>
        public int? Period { get; init; }

        public string? DeptFilter { get; init; }

        public string? LocationFilter { get; init; }

        public string? Remark { get; init; }

        /// <summary>盘点人（控制器按登录态回填）。</summary>
        public string? Initiator { get; set; }
    }

    /// <summary>盘点单 DTO（列表视图不带明细，详情带明细）。</summary>
    public sealed class AssetInventoryDto
    {
        public Guid Id { get; init; }

        public string Title { get; init; } = null!;

        public int Period { get; init; }

        /// <summary>盘点状态（1 盘点中 / 2 已完成）。</summary>
        public int Status { get; init; }

        public string StatusText { get; init; } = null!;

        public string Initiator { get; init; } = null!;

        public string? Remark { get; init; }

        public string? DeptFilter { get; init; }

        public string? LocationFilter { get; init; }

        public DateTime CreatedAt { get; init; }

        public DateTime? FinishedAt { get; init; }

        /// <summary>明细行数。</summary>
        public int LineCount { get; init; }

        /// <summary>差异行数（盘盈 / 盘亏）。</summary>
        public int DiffCount { get; init; }

        public IReadOnlyList<AssetInventoryLineDto> Lines { get; init; } = [];
    }

    /// <summary>盘点明细行 DTO。</summary>
    public sealed class AssetInventoryLineDto
    {
        public Guid Id { get; init; }

        /// <summary>账面卡片标识；盘盈候选未建卡时为空。</summary>
        public Guid? AssetId { get; init; }

        public string? Code { get; init; }

        public string Name { get; init; } = null!;

        public string? Model { get; init; }

        public string? Dept { get; init; }

        public string? Location { get; init; }

        /// <summary>账面状态快照（使用中 / 已停用）。</summary>
        public string BookStatusText { get; init; } = null!;

        /// <summary>实盘结果（1 未盘 / 2 正常 / 3 盘亏 / 4 盘盈）。</summary>
        public int Result { get; init; }

        public string ResultText { get; init; } = null!;

        public string? Note { get; init; }

        /// <summary>差异是否已处理（盘盈已建卡 / 盘亏已清理）。</summary>
        public bool Processed { get; init; }
    }

    /// <summary>录入盘点实盘结果请求。</summary>
    public sealed class UpdateInventoryLineRequest
    {
        /// <summary>实盘结果（1 未盘 / 2 正常 / 3 盘亏 / 4 盘盈候选行默认）。</summary>
        public int Result { get; init; }

        public string? Note { get; init; }
    }

    /// <summary>盘点时新增盘盈候选行请求（实物有、账上无）。</summary>
    public sealed class AddInventoryGainCandidateRequest
    {
        public string Name { get; init; } = null!;

        public string? Model { get; init; }

        public string? Dept { get; init; }

        public string? Location { get; init; }
    }

    /// <summary>处理盘点差异请求：盘亏按指定日期清理；盘盈按指定类别与原值建卡（起用日取盘点期间月初）。</summary>
    public sealed class ProcessInventoryDiffRequest
    {
        /// <summary>要处理的明细行标识（一次提交一批同类型差异）。</summary>
        public IReadOnlyList<Guid> LineIds { get; init; } = [];

        /// <summary>盘亏：清理日期，缺省取盘点期间月末。</summary>
        public DateOnly? ClearedDate { get; init; }

        /// <summary>盘盈：入账资产类别。</summary>
        public Guid? CategoryId { get; init; }

        /// <summary>盘盈：入账原值。</summary>
        public decimal? OriginValue { get; init; }
    }

    /// <summary>盘点差异处理结果。</summary>
    public sealed class InventoryProcessResultDto
    {
        public int Handled { get; init; }

        public IReadOnlyList<string> Messages { get; init; } = [];
    }

    /// <summary>资产标签打印请求。</summary>
    public sealed class AssetLabelPrintRequest
    {
        /// <summary>要打印标签的资产卡片标识。</summary>
        public IReadOnlyList<Guid> Ids { get; init; } = [];

        /// <summary>二维码扫码后的定位地址（可空，缺省仅编码资产编号）。</summary>
        public string? ScanBaseUrl { get; init; }
    }
}
