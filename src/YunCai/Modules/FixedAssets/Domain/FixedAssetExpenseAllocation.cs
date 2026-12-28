namespace YunCai.Modules.FixedAssets.Domain
{
    /// <summary>
    /// 资产折旧（摊销）费用分摊行：按使用部门把当期折旧费用分摊到费用科目；
    /// 百分比合计 100，生成折旧凭证时按比例拆分借方金额并挂使用部门辅助核算。
    /// </summary>
    public class FixedAssetExpenseAllocation
    {
        /// <summary>分摊比例（百分数）上限。</summary>
        public const decimal MaxPercent = 100m;

        private FixedAssetExpenseAllocation()
        {
        }

        public FixedAssetExpenseAllocation(
            Guid id,
            Guid accountSetId,
            Guid assetId,
            int lineNo,
            Guid? deptAssistItemId,
            decimal percent,
            Guid expenseAccountId)
        {
            if (lineNo <= 0)
            {
                throw new ArgumentException("分摊行号必须大于零。");
            }

            if (percent <= 0m || percent > MaxPercent)
            {
                throw new ArgumentException("分摊比例须大于 0 且不超过 100。");
            }

            if (expenseAccountId == Guid.Empty)
            {
                throw new ArgumentException("分摊费用科目不能为空。");
            }

            Id = id;
            AccountSetId = accountSetId;
            AssetId = assetId;
            LineNo = lineNo;
            DeptAssistItemId = deptAssistItemId is null || deptAssistItemId == Guid.Empty ? null : deptAssistItemId;
            Percent = percent;
            ExpenseAccountId = expenseAccountId;
            CreatedAt = DateTime.UtcNow;
        }

        /// <summary>分摊行标识。</summary>
        public Guid Id { get; private set; }

        /// <summary>所属账套标识。</summary>
        public Guid AccountSetId { get; private set; }

        /// <summary>资产卡片标识。</summary>
        public Guid AssetId { get; private set; }

        /// <summary>行号（自 1 起，凭证按行号顺序拆分金额）。</summary>
        public int LineNo { get; private set; }

        /// <summary>使用部门辅助核算档案标识，可为空。</summary>
        public Guid? DeptAssistItemId { get; private set; }

        /// <summary>分摊比例（百分数，>0 且全行合计 100）。</summary>
        public decimal Percent { get; private set; }

        /// <summary>折旧（摊销）费用科目标识（借方）。</summary>
        public Guid ExpenseAccountId { get; private set; }

        /// <summary>记录时间。</summary>
        public DateTime CreatedAt { get; private set; }
    }
}
