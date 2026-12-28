namespace YunCai.Modules.AccountSets.Domain
{
    /// <summary>
    /// 会计准则（会计制度）。决定账套采用的科目体系与报表格式。
    /// </summary>
    public enum AccountingStandard
    {
        /// <summary>企业会计准则（预置沿用 2001 版《企业会计制度》编码体系，见 PresetChart.Enterprise：实收资本 4001 等权益 4xxx、成本类与损益类编码详见预置表）。</summary>
        Enterprise = 1,

        /// <summary>小企业会计准则（见 PresetChart.SmallBusiness：实收资本 3001、本年利润 3103、生产成本 4001）。</summary>
        SmallBusiness = 2,

        /// <summary>民间非营利组织会计制度：净资产 3xxx、收入 4xxx、费用 5xxx。</summary>
        NonProfit = 3,

        /// <summary>企业会计准则（2006 年颁）：权益 4xxx、成本 5xxx、损益 6xxx，即财会〔2006〕18 号附录 A 的编码体系。</summary>
        NewEnterprise2006 = 4,

        /// <summary>
        /// 企业会计准则（2019 年）：在 2006 科目体系上纳入新收入、新金融工具、新租赁等修订科目，
        /// 报表按财会〔2019〕6 号一般企业财务报表格式列示。
        /// </summary>
        EnterpriseCurrent = 5,

        /// <summary>
        /// 民间非营利组织会计制度（现行）：财会〔2024〕25 号，自 2026-01-01 施行。
        /// 在 2004 版基础上调整科目编号（管理费用 5301、筹资费用 5401 等）并新增
        /// 以前年度净资产调整、总部拨款收入、税金及附加、资产减值损失、所得税费用等科目。
        /// 报表仍用会民非01/02/03 表格式（按新制度项目口径）。
        /// </summary>
        NonProfit2024 = 6,
    }

    /// <summary>
    /// 纳税人性质。影响增值税核算方式。
    /// </summary>
    public enum TaxpayerType
    {
        /// <summary>一般纳税人。</summary>
        General = 1,

        /// <summary>小规模纳税人。</summary>
        SmallScale = 2,
    }

    /// <summary>
    /// 资产负债表取辅助核算余额的范围。往来类科目挂了多种辅助核算时，
    /// 只取供应商/客户能让报表的应收应付与往来对账单严格对应；取全部则把部门、项目等维度一并计入。
    /// </summary>
    public enum BalanceAssistScope
    {
        /// <summary>仅供应商 / 客户辅助核算余额参与计算。</summary>
        VendorCustomerOnly = 1,

        /// <summary>所有辅助核算余额参与计算。</summary>
        All = 2,
    }

    /// <summary>
    /// 币别折算方式：原币金额折算为本位币金额的算法。
    /// 报价习惯为「1 外币 = 若干本位币」的用乘法（美元、欧元等），
    /// 习惯按「多少外币 = 1 本位币」报价的（如日元、韩元常按百元报价）可用除法。
    /// </summary>
    public enum CurrencyConvertType
    {
        /// <summary>原币 * 汇率 = 本位币。</summary>
        Multiply = 1,

        /// <summary>原币 / 汇率 = 本位币。</summary>
        Divide = 2,
    }
}
