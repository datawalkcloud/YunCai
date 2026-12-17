namespace YunCai.Modules.Reports.Domain.CashFlow
{
    /// <summary>
    /// 现金流量表默认取数公式：明细行用 AUTO() 沿用系统凭证归类口径，小计/净额/净增加额
    /// 由行次引用汇总，期初/期末现金余额取现金科目余额。用户可在「编辑公式」中按行覆盖。
    /// </summary>
    public static class CashFlowFormulaDefaults
    {
        private static readonly IReadOnlyDictionary<int, string> Formulas = new Dictionary<int, string>
        {
            [1] = "AUTO()",
            [2] = "AUTO()",
            [3] = "AUTO()",
            [4] = "R1+R2+R3",
            [5] = "AUTO()",
            [6] = "AUTO()",
            [7] = "AUTO()",
            [8] = "AUTO()",
            [9] = "R5+R6+R7+R8",
            [10] = "R4-R9",
            [11] = "AUTO()",
            [12] = "AUTO()",
            [13] = "AUTO()",
            [14] = "AUTO()",
            [15] = "AUTO()",
            [16] = "R11+R12+R13+R14+R15",
            [17] = "AUTO()",
            [18] = "AUTO()",
            [19] = "AUTO()",
            [20] = "AUTO()",
            [21] = "R17+R18+R19+R20",
            [22] = "R16-R21",
            [23] = "AUTO()",
            [24] = "AUTO()",
            [25] = "AUTO()",
            [26] = "R23+R24+R25",
            [27] = "AUTO()",
            [28] = "AUTO()",
            [29] = "AUTO()",
            [30] = "R27+R28+R29",
            [31] = "R26-R30",
            [32] = "0",
            [33] = "R10+R22+R31+R32",
            [34] = "QC(\"1001\")+QC(\"1002\")+QC(\"1012\")",
            [35] = "R34+R33+R32",
        };

        public static readonly IReadOnlyDictionary<int, string> SmallBusiness = CashFlowSmallBusinessRows.All
            .ToDictionary(row => row.Line, row => row.Line switch
            {
                7 => "R1+R2-R3-R4-R5-R6",
                13 => "R8+R9+R10-R11-R12",
                19 => "R14+R15-R16-R17-R18",
                20 => "R7+R13+R19",
                21 => """QC("1001")+QC("1002")+QC("1012")""",
                22 => """QM("1001")+QM("1002")+QM("1012")""",
                _ => "AUTO()",
            });

        /// <summary>
        /// 民间非营利组织（会民非03表）默认公式：三段各先算流入/流出小计再得净额，
        /// 净增加额(61) = 经营净额(24)+投资净额(44)+筹资净额(59)+汇率影响(60)。
        /// 表式不含期初/期末现金余额行。
        /// </summary>
        public static readonly IReadOnlyDictionary<int, string> NonProfit = CashFlowNonProfitRows.All
            .ToDictionary(row => row.Line, row => row.Line switch
            {
                13 => "R1+R2+R3+R4+R5+R8",
                23 => "R14+R15+R16+R19",
                24 => "R13-R23",
                34 => "R25+R26+R27+R30",
                43 => "R35+R36+R39",
                44 => "R34-R43",
                50 => "R45+R48",
                58 => "R51+R52+R55",
                59 => "R50-R58",
                61 => "R24+R44+R59+R60",
                _ => "AUTO()",
            });

        /// <summary>全部行次的默认公式。</summary>
        public static IReadOnlyDictionary<int, string> All => Formulas;

        /// <summary>某行的默认公式；未知行次返回 "0"。</summary>
        public static string For(int line) => Formulas.GetValueOrDefault(line, "0");
    }
}
