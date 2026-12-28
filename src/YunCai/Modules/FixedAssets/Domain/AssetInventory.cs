namespace YunCai.Modules.FixedAssets.Domain
{
    /// <summary>
    /// 资产盘点单：按账套 / 部门 / 存放地点筛选在册卡片生成盘点明细，逐条录入实盘结果，
    /// 完成后盘盈建卡、盘亏清理并生成变更凭证（差异处理写回卡片与变更记录）。
    /// 盘点单状态 <see cref="InventoryStatus.Counting"/> 可录入与增删盘盈行，
    /// 全部明细落定（正常 / 盘亏已处理 / 盘盈已建卡）后才可置为 <see cref="InventoryStatus.Finished"/>。
    /// </summary>
    public class AssetInventory
    {
        /// <summary>盘点单标题最大长度。</summary>
        public const int MaxTitleLength = 100;

        /// <summary>筛选 / 备注文本最大长度。</summary>
        public const int MaxTextLength = 100;

        private readonly List<AssetInventoryLine> _lines = [];

        private AssetInventory()
        {
        }

        public AssetInventory(
            Guid id,
            Guid accountSetId,
            string title,
            int period,
            string? deptFilter,
            string? locationFilter,
            string initiator,
            string? remark)
        {
            if (accountSetId == Guid.Empty)
            {
                throw new ArgumentException("盘点单必须归属账套。");
            }

            if (string.IsNullOrWhiteSpace(title))
            {
                throw new ArgumentException("盘点单标题不能为空。");
            }

            if (title.Trim().Length > MaxTitleLength)
            {
                throw new ArgumentException($"盘点单标题不能超过 {MaxTitleLength} 个字符。");
            }

            if (period is < 100000 or > 999999)
            {
                throw new ArgumentException("盘点期间格式不正确，应为 yyyyMM。");
            }

            Id = id;
            AccountSetId = accountSetId;
            Title = title.Trim();
            Period = period;
            DeptFilter = Normalize(deptFilter);
            LocationFilter = Normalize(locationFilter);
            Initiator = string.IsNullOrWhiteSpace(initiator) ? "系统" : initiator.Trim();
            Remark = Normalize(remark);
            Status = InventoryStatus.Counting;
            CreatedAt = DateTime.UtcNow;
        }

        /// <summary>盘点单标识。</summary>
        public Guid Id { get; private set; }

        /// <summary>所属账套标识。</summary>
        public Guid AccountSetId { get; private set; }

        /// <summary>盘点单标题。</summary>
        public string Title { get; private set; } = null!;

        /// <summary>盘点期间（yyyyMM）。</summary>
        public int Period { get; private set; }

        /// <summary>按使用部门筛选（空为全部）。</summary>
        public string? DeptFilter { get; private set; }

        /// <summary>按存放地点筛选（空为全部）。</summary>
        public string? LocationFilter { get; private set; }

        /// <summary>盘点人 / 发起人。</summary>
        public string Initiator { get; private set; } = null!;

        /// <summary>备注。</summary>
        public string? Remark { get; private set; }

        /// <summary>盘点单状态。</summary>
        public InventoryStatus Status { get; private set; }

        /// <summary>创建时间。</summary>
        public DateTime CreatedAt { get; private set; }

        /// <summary>完成时间。</summary>
        public DateTime? FinishedAt { get; private set; }

        /// <summary>冻结盘点清单时间。</summary>
        public DateTime? FrozenAt { get; private set; }

        /// <summary>乐观并发修订号。</summary>
        public long Revision { get; private set; } = 1;

        /// <summary>复核人。</summary>
        public Guid? ReviewedBy { get; private set; }

        /// <summary>复核时间。</summary>
        public DateTime? ReviewedAt { get; private set; }

        /// <summary>冻结清单（冻结后不可增删行）。</summary>
        public void Freeze(Guid? reviewer = null)
        {
            FrozenAt = DateTime.UtcNow;
            ReviewedBy = reviewer;
            ReviewedAt = reviewer is null ? null : FrozenAt;
            Revision++;
        }

        /// <summary>冻结实际盘点清单（不视为复核）。</summary>
        public void FreezeSnapshot()
        {
            if (FrozenAt.HasValue)
            {
                return;
            }

            FrozenAt = DateTime.UtcNow;
            Revision++;
        }

        /// <summary>记录复核（资产 v2 复核动作）。</summary>
        public void MarkReviewed(Guid reviewer)
        {
            ReviewedBy = reviewer;
            ReviewedAt = DateTime.UtcNow;
            Revision++;
        }

        /// <summary>盘点明细（只读视图）。</summary>
        public IReadOnlyList<AssetInventoryLine> Lines => _lines;

        /// <summary>追加盘点明细行（生成盘点表 / 登记盘盈候选时调用）。</summary>
        public AssetInventoryLine AddLine(AssetInventoryLine line)
        {
            GuardEditable();
            if (line.AccountSetId != AccountSetId)
            {
                throw new ArgumentException("盘点明细与盘点单不属于同一账套。");
            }

            _lines.Add(line);
            return line;
        }

        /// <summary>移除一条明细（仅盘点中允许，用于删除未处理的盘盈候选行）。</summary>
        public void RemoveLine(AssetInventoryLine line)
        {
            GuardEditable();
            if (!_lines.Remove(line))
            {
                throw new ArgumentException("该明细不属于本盘点单。");
            }
        }

        /// <summary>完成盘点：全部明细须已落定（正常 / 未盘按正常确认 / 盘亏与盘盈须已处理）。</summary>
        public void Finish()
        {
            GuardEditable();
            if (_lines.Count == 0)
            {
                throw new InvalidOperationException("盘点单没有明细，无法完成。");
            }

            var pending = _lines.Count(l => !l.IsSettled);
            if (pending > 0)
            {
                throw new InvalidOperationException($"还有 {pending} 条差异未处理（未盘 / 盘亏未清理 / 盘盈未建卡），不能完成盘点。");
            }

            Status = InventoryStatus.Finished;
            FinishedAt = DateTime.UtcNow;
        }

        private void GuardEditable()
        {
            if (Status == InventoryStatus.Finished)
            {
                throw new InvalidOperationException("盘点单已完成，不能再修改。");
            }
        }

        private static string? Normalize(string? value)
            => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    /// <summary>
    /// 盘点明细行：账面卡片快照（编号 / 名称 / 部门 / 存放地点 / 状态）+ 实盘结果。
    /// 盘盈候选行 <see cref="AssetId"/> 为空并携带建卡要素（名称等），处理成功后回填新卡片标识并标记已处理。
    /// </summary>
    public class AssetInventoryLine
    {
        /// <summary>文本列最大长度。</summary>
        public const int MaxTextLength = 100;

        private AssetInventoryLine()
        {
        }

        public AssetInventoryLine(
            Guid id,
            Guid inventoryId,
            Guid accountSetId,
            Guid? assetId,
            string? code,
            string name,
            string? model,
            string? dept,
            string? location,
            string bookStatusText)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("盘点明细缺少资产名称。");
            }

            Id = id;
            InventoryId = inventoryId;
            AccountSetId = accountSetId;
            AssetId = assetId == Guid.Empty ? null : assetId;
            Code = Normalize(code);
            Name = name.Trim();
            Model = Normalize(model);
            Dept = Normalize(dept);
            Location = Normalize(location);
            BookStatusText = bookStatusText;
            Result = AssetId is null ? InventoryResult.Gain : InventoryResult.Pending;
        }

        /// <summary>明细标识。</summary>
        public Guid Id { get; private set; }

        /// <summary>所属盘点单标识。</summary>
        public Guid InventoryId { get; private set; }

        /// <summary>所属账套标识（冗余，保证按账套过滤可直接下推）。</summary>
        public Guid AccountSetId { get; private set; }

        /// <summary>账面卡片标识；盘盈候选行为空，建卡后回填。</summary>
        public Guid? AssetId { get; private set; }

        /// <summary>账面 / 拟登记资产编号。</summary>
        public string? Code { get; private set; }

        /// <summary>资产名称。</summary>
        public string Name { get; private set; } = null!;

        /// <summary>规格型号。</summary>
        public string? Model { get; private set; }

        /// <summary>使用部门。</summary>
        public string? Dept { get; private set; }

        /// <summary>存放地点。</summary>
        public string? Location { get; private set; }

        /// <summary>账面状态快照文本（发起盘点时卡片状态）。</summary>
        public string BookStatusText { get; private set; } = null!;

        /// <summary>实盘结果。</summary>
        public InventoryResult Result { get; private set; }

        /// <summary>实盘备注。</summary>
        public string? Note { get; private set; }

        /// <summary>差异是否已处理（盘盈已建卡 / 盘亏已清理）。</summary>
        public bool Processed { get; private set; }

        /// <summary>处理（建卡 / 清理）生成的变更记录标识。</summary>
        public Guid? ChangeId { get; private set; }

        /// <summary>冻结时的卡片版本标识。</summary>
        public Guid? FrozenVersionId { get; private set; }

        /// <summary>实盘存放地点。</summary>
        public string? ActualLocation { get; private set; }

        /// <summary>实盘使用人。</summary>
        public string? ActualOccupant { get; private set; }

        /// <summary>复核结论。</summary>
        public FaInventoryDecision? Decision { get; private set; }

        /// <summary>差异依据（照片 / 单据引用）。</summary>
        public string? EvidenceRef { get; private set; }

        /// <summary>乐观并发修订号。</summary>
        public long Revision { get; private set; } = 1;

        /// <summary>记录冻结时的卡片版本标识（冻结前写入）。</summary>
        public void FreezeVersion(Guid versionId)
        {
            FrozenVersionId = versionId;
        }

        /// <summary>登记实盘地点、使用人与依据。</summary>
        public void RecordPhysical(string? actualLocation, string? actualOccupant, string? evidenceRef)
        {
            ActualLocation = actualLocation is null ? null : Normalize(actualLocation, 100, "实盘存放地点");
            ActualOccupant = actualOccupant is null ? null : Normalize(actualOccupant, 100, "实盘使用人");
            EvidenceRef = evidenceRef is null ? null : Normalize(evidenceRef, 200, "差异依据");
            Revision++;
        }

        /// <summary>记录复核结论。</summary>
        public void Review(FaInventoryDecision decision)
        {
            Decision = decision;
            Revision++;
        }

        /// <summary>该行是否已落定：正常 / 未盘按正常确认后 / 盘亏已清理 / 盘盈已建卡。</summary>
        public bool IsSettled => Result switch
        {
            InventoryResult.Found => true,
            InventoryResult.Pending => true, // 未盘不阻塞完成（盘点口径：视为正常确认）
            InventoryResult.Loss => Processed,
            InventoryResult.Gain => Processed,
            _ => false,
        };

        /// <summary>录入实盘结果。</summary>
        public void Record(InventoryResult result, string? note = null)
        {
            if (result == InventoryResult.Gain && AssetId is not null)
            {
                throw new ArgumentException("账面在册卡片不能标记为盘盈，盘盈请通过「新增盘盈资产」登记。");
            }

            if (Processed)
            {
                throw new InvalidOperationException("该明细差异已处理，不能再改实盘结果。");
            }

            Result = result;
            Note = string.IsNullOrWhiteSpace(note) ? Note : note.Trim();
        }

        /// <summary>标记差异已处理（盘盈建卡 / 盘亏清理成功时调用），回填新卡片与变更记录。</summary>
        public void MarkProcessed(Guid? newAssetId, Guid changeId)
        {
            if (Processed)
            {
                throw new InvalidOperationException("该明细已处理。");
            }

            if (newAssetId is not null)
            {
                AssetId = newAssetId;
            }

            Processed = true;
            ChangeId = changeId;
        }

        private static string? Normalize(string? value)
            => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        private static string Normalize(string? value, int maxLength, string field)
        {
            var text = Normalize(value) ?? string.Empty;
            if (text.Length > maxLength)
            {
                throw new ArgumentException($"{field}不能超过 {maxLength} 个字符。");
            }

            return text;
        }
    }
}
