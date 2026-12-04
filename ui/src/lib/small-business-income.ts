/** 会小企02表：展示行次按表内顺序，取数键沿用利润表接口。 */
const layout = [
    [1, "一、营业收入", 0],
    [2, "减：营业成本", 1],
    [3, "税金及附加", 1],
    [104, "其中：消费税", 2],
    [105, "营业税", 2],
    [106, "城市维护建设税", 2],
    [107, "资源税", 2],
    [108, "土地增值税", 2],
    [109, "城镇土地使用税、房产税、车船税、印花税", 2],
    [110, "教育费附加、矿产资源补偿费、排污费", 2],
    [4, "销售费用", 1],
    [112, "其中：商品维修费", 2],
    [113, "广告费和业务宣传费", 2],
    [5, "管理费用", 1],
    [115, "其中：开办费", 2],
    [116, "业务招待费", 2],
    [117, "研究费用", 2],
    [6, "财务费用", 1],
    [33, "其中：利息费用（收入以“-”号填列）", 2],
    [9, "加：投资收益（亏损以“-”号填列）", 1],
    [0, "二、营业利润（亏损以“-”号填列）", 0, "Operating"],
    [12, "加：营业外收入", 1],
    [34, "其中：政府补助", 2],
    [14, "减：营业外支出", 1],
    [125, "其中：坏账损失", 2],
    [126, "无法收回的长期债券投资损失", 2],
    [127, "无法收回的长期股权投资损失", 2],
    [128, "自然灾害等不可抗力因素造成的损失", 2],
    [129, "税收滞纳金", 2],
    [0, "三、利润总额（亏损总额以“-”号填列）", 0, "Profit"],
    [17, "减：所得税费用", 1],
    [0, "四、净利润（净亏损以“-”号填列）", 0, "Net"],
] as const

export function smallBusinessIncomeRows<T>(read: (line: number) => T) {
    return layout.map(([dataLine, label, indent, total], index) => ({
        line: index + 1,
        dataLine,
        label,
        indent,
        total,
        data: read(dataLine),
    }))
}

export const smallBusinessIncomeTotals = {
    Operating: { first: 1, rest: [2, 3, 11, 14, 18, 20] as const },
    Profit: { first: 21, rest: [22, 24] as const },
    Net: { first: 30, rest: [31] as const },
}

export function smallBusinessIncomeTotal(total: keyof typeof smallBusinessIncomeTotals, value: (line: number) => number) {
    const operating = value(1) - value(2) - value(3) - value(4) - value(5) - value(6) + value(9)
    if (total === "Operating") return operating
    const profit = operating + value(12) - value(14)
    return total === "Profit" ? profit : profit - value(17)
}
