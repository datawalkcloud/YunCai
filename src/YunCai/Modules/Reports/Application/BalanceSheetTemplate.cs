using YunCai.Modules.AccountSets.Domain;

namespace YunCai.Modules.Reports.Application
{
    /// <summary>资产负债表版式。由账套选用的会计标准决定。</summary>
    public enum BalanceSheetTemplate
    {
        /// <summary>企业会计准则（2001 / 2006 版）：会企01表（2007 版式）。</summary>
        Enterprise = 1,

        /// <summary>小企业会计准则（2011）：会小企01表。</summary>
        SmallBusiness = 2,

        /// <summary>企业会计准则（现行）：会企01表（财会〔2019〕6 号一般企业财务报表格式）。</summary>
        Current = 3,

        /// <summary>民间非营利组织会计制度：会民非01表（财会〔2004〕7 号 / 2024 新制度沿用）。</summary>
        NonProfit = 4,
    }

    public static class BalanceSheetTemplates
    {
        /// <summary>
        /// 按账套的会计标准选版式：小企业 → 会小企01表；现行企业会计准则 → 2019 版会企01表；
        /// 民间非营利组织 → 会民非01表；其余（企业 2001 / 新准则 2006）沿用 2007 版会企01表。
        /// </summary>
        public static BalanceSheetTemplate Resolve(AccountingStandard standard)
            => standard switch
            {
                AccountingStandard.SmallBusiness => BalanceSheetTemplate.SmallBusiness,
                AccountingStandard.EnterpriseCurrent => BalanceSheetTemplate.Current,
                AccountingStandard.NonProfit or AccountingStandard.NonProfit2024 => BalanceSheetTemplate.NonProfit,
                _ => BalanceSheetTemplate.Enterprise,
            };

        /// <summary>版式角标（报表右上角与导出抬头第二行）。</summary>
        public static string Title(BalanceSheetTemplate template)
            => template switch
            {
                BalanceSheetTemplate.SmallBusiness => "会小企01表",
                BalanceSheetTemplate.NonProfit => "会民非01表",
                _ => "会企01表",
            };
    }
}
