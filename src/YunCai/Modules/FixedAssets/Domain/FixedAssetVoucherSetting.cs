namespace YunCai.Modules.FixedAssets.Domain
{
    /// <summary>
    /// 资产凭证科目映射设置（每账套至多一条）。
    /// 对应界面上的「折旧 / 摊销凭证设置」：把计提折旧、无形资产摊销、资产清理要用的科目定下来，
    /// 未配置时由服务层按编码前缀自动推断（1602 累计折旧 / 1702 累计摊销 / 6602 折旧费用 / 1606 固定资产清理）。
    /// </summary>
    public class FixedAssetVoucherSetting
    {
        private FixedAssetVoucherSetting()
        {
        }

        private FixedAssetVoucherSetting(Guid id, Guid accountSetId)
        {
            Id = id;
            AccountSetId = accountSetId;
        }

        /// <summary>设置标识。</summary>
        public Guid Id { get; private set; }

        /// <summary>所属账套标识。</summary>
        public Guid AccountSetId { get; private set; }

        /// <summary>折旧费用科目（计提固定资产折旧凭证借方）。</summary>
        public Guid? DepreciationExpenseAccountId { get; private set; }

        /// <summary>累计折旧科目（计提固定资产折旧凭证贷方）。</summary>
        public Guid? DepreciationAccountId { get; private set; }

        /// <summary>摊销费用科目（无形资产 / 长期待摊费用摊销凭证借方）。</summary>
        public Guid? AmortizationExpenseAccountId { get; private set; }

        /// <summary>累计摊销科目（无形资产摊销凭证贷方）。</summary>
        public Guid? AmortizationAccountId { get; private set; }

        /// <summary>固定资产清理科目（资产清理凭证借方）。</summary>
        public Guid? DisposalAccountId { get; private set; }

        /// <summary>
        /// 折旧费用归集维度（辅助核算）：0 不按维度归集（整批一张），
        /// 4 按使用部门、5 按核算项目（与辅助核算类别枚举取值一致）。
        /// 费用科目未配置对应辅助核算维度时，仅按维度拆行并在摘要标注，不强行挂辅助档案。
        /// </summary>
        public int DepreciationAssistDimension { get; private set; }

        /// <summary>为账套创建默认设置（全部留空，走自动推断）。</summary>
        public static FixedAssetVoucherSetting Create(Guid accountSetId)
            => new(Guid.NewGuid(), accountSetId);

        /// <summary>覆盖科目映射；传 null 表示该科目回落到自动推断。</summary>
        public void Update(
            Guid? depreciationExpenseAccountId,
            Guid? depreciationAccountId,
            Guid? amortizationExpenseAccountId,
            Guid? amortizationAccountId,
            Guid? disposalAccountId,
            int? depreciationAssistDimension = null)
        {
            DepreciationExpenseAccountId = EmptyToNull(depreciationExpenseAccountId);
            DepreciationAccountId = EmptyToNull(depreciationAccountId);
            AmortizationExpenseAccountId = EmptyToNull(amortizationExpenseAccountId);
            AmortizationAccountId = EmptyToNull(amortizationAccountId);
            DisposalAccountId = EmptyToNull(disposalAccountId);
            if (depreciationAssistDimension is { } dimension && dimension is not (0 or 4 or 5))
            {
                throw new ArgumentException("折旧费用归集维度只能是不归集（0）、部门（4）或项目（5）。");
            }

            DepreciationAssistDimension = depreciationAssistDimension ?? DepreciationAssistDimension;
        }

        private static Guid? EmptyToNull(Guid? value) => value is null || value == Guid.Empty ? null : value;
    }
}
