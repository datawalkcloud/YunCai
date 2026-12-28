import { useCallback, useEffect, useMemo, useRef, useState } from "react"
import { useNavigate } from "react-router"
import { DownloadIcon, PrintIcon, RefreshIcon } from "tdesign-icons-react";
import { Button, Popover, Table, Tooltip } from "antd"
import type { TableColumnsType } from "antd"

import { useAccountSets, useCurrentAccountSetId } from "@/accountSets/AccountSetsContext"
import { useAccountingPeriodBounds, useDefaultAccountingPeriod } from "@/accountSets/useCurrentAccountSet"
import { useAuth } from "@/auth/AuthContext"
import { ReportsApi, type IncomeStatementLineDto } from "@/apis-gen"
import { apiConfig, apiErrorMessage } from "@/lib/api-client"
import { printPdf } from "@/lib/print-pdf"
import { ReportPageShell } from "@/components/report/ReportPageShell"
import { ReportPeriodToolbar } from "@/components/report/ReportPeriodToolbar"
import { ReportDrilldownDrawer } from "@/components/report/ReportDrilldownDrawer"
import { downloadReportExport } from "@/components/report/report-export"
import { AMOUNT_COL } from "@/components/page/styles"
import { smallBusinessIncomeRows, smallBusinessIncomeTotal, smallBusinessIncomeTotals } from "@/lib/small-business-income"
import { setPath } from "@/accountSets/url-id"

type RowKind = "item" | "total"

/** 选定的会计期间。 */
interface Period {
    year: number
    month: number
}

/** 报表一行。total 为合计行（加粗）。 */
interface StatementLine {
    label: string
    line?: number
    dataLine?: number
    current: number
    yearToDate: number
    kind: RowKind
    /** 缩进层级，来自行次模板定义。 */
    indent?: number
    /** 金额取数公式（按列口径）；合计行为行次表达式，明细行来自后端科目构成。 */
    formula?: { current?: string; ytd?: string }
}

/** 会企02表明细行定义：名称与报表行次；金额由后端按行次填入。 */
interface LineDef {
    label: string
    line: number
    /** 减项：参与合计时取负（如营业成本、各项费用、营业外支出、所得税费用）。 */
    subtract?: boolean
    /** 缩进层级，用于展示明细项的层次。 */
    indent?: number
}

const def = (label: string, line: number, opts?: { subtract?: boolean; indent?: number }): LineDef => ({
    label,
    line,
    ...opts,
})

// ============ 会企02表标准行次模板（企业会计准则 2007 版式，）============
// 营业利润明细项（行次 1-10，其中 10 为投资收益的「其中」行，不参与合计）
const OPERATING_ITEMS: LineDef[] = [
    def("一、营业收入", 1),
    def("减：营业成本", 2, { subtract: true, indent: 1 }),
    def("税金及附加", 3, { subtract: true, indent: 1 }),
    def("销售费用", 4, { subtract: true, indent: 1 }),
    def("管理费用", 5, { subtract: true, indent: 1 }),
    def("财务费用", 6, { subtract: true, indent: 1 }),
    def("其中：利息费用（收入以“-”号填列）", 33, { indent: 2 }),
    def("资产减值损失", 7, { subtract: true, indent: 1 }),
    def("加：公允价值变动收益（损失以“－”号填列）", 8, { indent: 1 }),
    def("投资收益（损失以“－”号填列）", 9, { indent: 1 }),
    def("其中：对联营企业和合营企业的投资收益", 10, { indent: 2 }),
]
/** 参与营业利润合计的行次（排除「其中」行 10、33）。 */
const OPERATING_SUM_ITEMS = OPERATING_ITEMS.filter((d) => d.line !== 10 && d.line !== 33)

// 利润总额 = 营业利润 + 营业外收入 − 营业外支出（13/15 为「其中」行，不参与合计）
const PROFIT_ADJUST: LineDef[] = [
    def("加：营业外收入", 12, { indent: 1 }),
    def("其中：政府补助", 34, { indent: 2 }),
    def("其中：非流动资产处置利得", 13, { indent: 2 }),
    def("减：营业外支出", 14, { subtract: true, indent: 1 }),
    def("其中：非流动资产处置损失", 15, { indent: 2 }),
]
const PROFIT_ADJUST_SUM_ITEMS = PROFIT_ADJUST.filter((d) => d.line === 12 || d.line === 14)

const TAX_ITEM: LineDef = def("减：所得税费用", 17, { subtract: true, indent: 1 })

// 其他综合收益（19-28）与每股收益（30-32）：当前账套无对应科目，按 0 列示，保持与行数一致
const OTHER_COMPREHENSIVE_ITEMS: LineDef[] = [
    def("五、其他综合收益的税后净额", 19),
    def("(一)以后不能重分类进损益的其他综合收益", 20, { indent: 1 }),
    def("1.重新计量设定受益计划净负债或净资产的变动", 21, { indent: 2 }),
    def("2.权益法下在被投资单位不能重分类进损益的其他综合收益中享有的份额", 22, { indent: 2 }),
    def("(二)以后将重分类进损益的其他综合收益", 23, { indent: 1 }),
    def("1.权益法下在被投资单位以后将重分类进损益的其他综合收益中享有的份额", 24, { indent: 2 }),
    def("2.可供出售金融资产公允价值变动损益", 25, { indent: 2 }),
    def("3.持有至到期投资重分类可供出售金融资产损益", 26, { indent: 2 }),
    def("4.现金流量套期损益的有效部分", 27, { indent: 2 }),
    def("5.外币财务报表折算差额", 28, { indent: 2 }),
]
const EPS_ITEMS: LineDef[] = [
    def("七、每股收益：", 30),
    def("(一) 基本每股收益", 31, { indent: 1 }),
    def("(二) 稀释每股收益", 32, { indent: 1 }),
]

/** 行次 → 金额与取数公式（本期/本年累计）。缺失的行次视为 0。 */
type AmountMap = Map<number, { current: number; yearToDate: number; formulaCurrent?: string; formulaYearToDate?: string }>

function amountOf(map: AmountMap, line: number) {
    return map.get(line) ?? { current: 0, yearToDate: 0 }
}

/** 合计行的行次表达式（如「第1行-第2行+第9行」），本期/本年累计口径相同。 */
function lineExpr(first: string, rest: Array<{ line: number; subtract?: boolean }>): string {
    return rest.reduce(
        (expr, d) => `${expr}${d.subtract ? "-" : "+"}第${d.line}行`,
        `第${first}行`,
    )
}

function toItems(defs: LineDef[], map: AmountMap): StatementLine[] {
    return defs.map((d): StatementLine => {
        const { current, yearToDate, formulaCurrent, formulaYearToDate } = amountOf(map, d.line)
        return { ...d, current, yearToDate, kind: "item", formula: { current: formulaCurrent, ytd: formulaYearToDate } }
    })
}

/** 按减项标记求净合计（减项取负）。 */
function netSum(defs: LineDef[], map: AmountMap, key: "current" | "yearToDate") {
    return defs.reduce((s, d) => {
        const v = amountOf(map, d.line)[key]
        return s + (d.subtract ? -v : v)
    }, 0)
}

function fmt(value: number, force = false): string {
    if (value === 0 && !force) return ""
    return value.toLocaleString("zh-CN", {
        minimumFractionDigits: 2,
        maximumFractionDigits: 2,
    })
}

/** 金额单元格：负数标红；有取数公式时悬浮出现等号图标，点击弹出公式明细（对标主流代账软件）。 */
function AmountCell({ value, formula, force }: { value: number; formula?: string; force?: boolean }) {
    const [open, setOpen] = useState(false)
    const amount = <span className={value < 0 ? "text-(--danger)" : undefined}>{fmt(value, force)}</span>
    if (!formula) return amount

    return (
        <span className="group inline-flex items-center gap-1">
            {amount}
            {/* 外层拦住冒泡：点等号只开公式弹层，不触发行点击的下钻。 */}
            <span className="inline-flex items-center" onClick={(e) => e.stopPropagation()}>
                <Popover
                    open={open}
                    onOpenChange={setOpen}
                    trigger={["click"]}
                    placement="topLeft"
                    content={
                        <div className="max-w-[360px] text-[12.5px] leading-5 whitespace-pre-wrap">
                            <div>公式：</div>
                            <div>{formula}</div>
                        </div>
                    }
                >
                    <span
                        className={[
                            "inline-flex h-4 w-4 shrink-0 cursor-pointer items-center justify-center rounded-full bg-(--brand) text-white transition-opacity",
                            open ? "opacity-100" : "opacity-0 group-hover:opacity-100",
                        ].join(" ")}
                    >
                        <span className="text-[10px] leading-none font-bold">=</span>
                    </span>
                </Popover>
            </span>
        </span>
    )
}

/** 明细行：透传后端取数公式；合计行用行次表达式。 */
function itemRow(
    label: string,
    line: number,
    data: ReturnType<typeof amountOf>,
    indent = 1,
): StatementLine {
    return {
        label,
        line,
        current: data.current,
        yearToDate: data.yearToDate,
        kind: "item",
        indent,
        formula: { current: data.formulaCurrent, ytd: data.formulaYearToDate },
    }
}

/** 会小企02表保留全部明细行，行次与下钻取数键分别使用。 */
function buildSmallBusinessRows(map: AmountMap): StatementLine[] {
    return smallBusinessIncomeRows((key) => amountOf(map, key)).map(({ line, dataLine, label, indent, total, data }) => {
        if (!total) return { ...itemRow(label, line, data, indent), dataLine }

        const { first, rest } = smallBusinessIncomeTotals[total]
        const additions: readonly number[] = total === "Operating" ? [20] : total === "Profit" ? [22] : []
        const expression = lineExpr(String(first), rest.map((key) => ({ line: key, subtract: !additions.includes(key) })))
        return {
            label,
            line,
            current: smallBusinessIncomeTotal(total, (key) => amountOf(map, key).current),
            yearToDate: smallBusinessIncomeTotal(total, (key) => amountOf(map, key).yearToDate),
            kind: "total",
            formula: { current: expression, ytd: expression },
        }
    })
}

/** 企业会计准则（会企02表）利润表行序列：1-32 行，含「其中」子项、其他综合收益与每股收益。 */
function buildEnterpriseRows(map: AmountMap): StatementLine[] {
    const operating = toItems(OPERATING_ITEMS, map)
    const operatingProfit = {
        current: netSum(OPERATING_SUM_ITEMS, map, "current"),
        yearToDate: netSum(OPERATING_SUM_ITEMS, map, "yearToDate"),
    }
    const adjust = toItems(PROFIT_ADJUST, map)
    const totalProfit = {
        current: operatingProfit.current + netSum(PROFIT_ADJUST_SUM_ITEMS, map, "current"),
        yearToDate: operatingProfit.yearToDate + netSum(PROFIT_ADJUST_SUM_ITEMS, map, "yearToDate"),
    }
    const taxData = amountOf(map, TAX_ITEM.line)
    const tax = itemRow(TAX_ITEM.label, TAX_ITEM.line, taxData, TAX_ITEM.indent)
    const net = {
        current: totalProfit.current - taxData.current,
        yearToDate: totalProfit.yearToDate - taxData.yearToDate,
    }
    const otherComprehensive = netSum(OTHER_COMPREHENSIVE_ITEMS.filter((d) => d.line === 19), map, "current")
    const otherComprehensiveYtd = netSum(OTHER_COMPREHENSIVE_ITEMS.filter((d) => d.line === 19), map, "yearToDate")
    const comprehensive = {
        current: net.current + otherComprehensive,
        yearToDate: net.yearToDate + otherComprehensiveYtd,
    }

    // 合计行公式用行次表达式：营业利润 = 1-2-…-6-7+8+9；利润总额 = 11+12-14；净利润 = 16-17；综合收益 = 18+19。
    const opExpr = lineExpr(
        "1",
        OPERATING_SUM_ITEMS.slice(1).map((d) => ({ line: d.line, subtract: d.subtract })),
    )
    const profitExpr = lineExpr(
        "11",
        PROFIT_ADJUST_SUM_ITEMS.map((d) => ({ line: d.line, subtract: d.subtract })),
    )
    const netExpr = lineExpr("16", [{ line: TAX_ITEM.line, subtract: true }])
    const total = (label: string, line: number, data: { current: number; yearToDate: number }, expr: string): StatementLine => ({
        label,
        line,
        current: data.current,
        yearToDate: data.yearToDate,
        kind: "total",
        formula: { current: expr, ytd: expr },
    })

    return [
        ...operating,
        total("二、营业利润（亏损以“－”号填列）", 11, operatingProfit, opExpr),
        ...adjust,
        total("三、利润总额（亏损总额以“－”号填列）", 16, totalProfit, profitExpr),
        tax,
        total("四、净利润（净亏损以“－”号填列）", 18, net, netExpr),
        ...toItems(OTHER_COMPREHENSIVE_ITEMS, map),
        total("六、综合收益总额", 29, comprehensive, lineExpr("18", [{ line: 19 }])),
        ...toItems(EPS_ITEMS, map),
    ]
}

// ============ 会企02表（现行企业会计准则，财会〔2019〕6 号）标准行次模板 ============
// 营业利润明细项（行次 1-18，其中 8/9/12/13 为「其中」子项，不参与合计）
const CUR_OPERATING_ITEMS: LineDef[] = [
    def("一、营业收入", 1),
    def("减：营业成本", 2, { subtract: true, indent: 1 }),
    def("税金及附加", 3, { subtract: true, indent: 1 }),
    def("销售费用", 4, { subtract: true, indent: 1 }),
    def("管理费用", 5, { subtract: true, indent: 1 }),
    def("研发费用", 6, { subtract: true, indent: 1 }),
    def("财务费用", 7, { subtract: true, indent: 1 }),
    def("其中：利息费用", 8, { indent: 2 }),
    def("利息收入", 9, { indent: 2 }),
    def("加：其他收益", 10, { indent: 1 }),
    def("投资收益（损失以“－”号填列）", 11, { indent: 1 }),
    def("其中：对联营企业和合营企业的投资收益", 12, { indent: 2 }),
    def("以摊余成本计量的金融资产终止确认收益", 13, { indent: 2 }),
    def("净敞口套期收益（损失以“－”号填列）", 14, { indent: 1 }),
    def("公允价值变动收益（损失以“－”号填列）", 15, { indent: 1 }),
    def("信用减值损失（损失以“-”号填列）", 16, { subtract: true, indent: 1 }),
    def("资产减值损失（损失以“-”号填列）", 17, { subtract: true, indent: 1 }),
    def("资产处置收益（损失以“-”号填列）", 18, { indent: 1 }),
]
const CUR_OPERATING_SUM_ITEMS = CUR_OPERATING_ITEMS.filter((d) => ![8, 9, 12, 13].includes(d.line))
const CUR_PROFIT_ADJUST: LineDef[] = [
    def("加：营业外收入", 20, { indent: 1 }),
    def("减：营业外支出", 21, { subtract: true, indent: 1 }),
]
const CUR_TAX_ITEM: LineDef = def("减：所得税费用", 23, { subtract: true, indent: 1 })
const CUR_OTHER_COMPREHENSIVE_ITEMS: LineDef[] = [
    def("五、其他综合收益的税后净额", 25),
    def("(一)不能重分类进损益的其他综合收益", 26, { indent: 1 }),
    def("1.重新计量设定受益计划变动额", 27, { indent: 2 }),
    def("2.权益法下不能转损益的其他综合收益", 28, { indent: 2 }),
    def("3.其他权益工具投资公允价值变动", 29, { indent: 2 }),
    def("4.企业自身信用风险公允价值变动", 30, { indent: 2 }),
    def("(二)将重分类进损益的其他综合收益", 31, { indent: 1 }),
    def("1.权益法下可转损益的其他综合收益", 32, { indent: 2 }),
    def("2.其他债权投资公允价值变动", 33, { indent: 2 }),
    def("3.金融资产重分类计入其他综合收益的金额", 34, { indent: 2 }),
    def("4.其他债权投资信用减值准备", 35, { indent: 2 }),
    def("5.现金流量套期储备", 36, { indent: 2 }),
    def("6.外币财务报表折算差额", 37, { indent: 2 }),
]
const CUR_EPS_ITEMS: LineDef[] = [
    def("七、每股收益：", 39),
    def("(一)基本每股收益", 40, { indent: 1 }),
    def("(二)稀释每股收益", 41, { indent: 1 }),
]

/** 企业会计准则（现行，会企02表 2019 版式）利润表行序列：行次 1-41，含合计行现算。 */
function buildCurrentRows(map: AmountMap): StatementLine[] {
    const operating = toItems(CUR_OPERATING_ITEMS, map)
    const operatingProfit = {
        current: netSum(CUR_OPERATING_SUM_ITEMS, map, "current"),
        yearToDate: netSum(CUR_OPERATING_SUM_ITEMS, map, "yearToDate"),
    }
    const adjust = toItems(CUR_PROFIT_ADJUST, map)
    const totalProfit = {
        current: operatingProfit.current + netSum(CUR_PROFIT_ADJUST, map, "current"),
        yearToDate: operatingProfit.yearToDate + netSum(CUR_PROFIT_ADJUST, map, "yearToDate"),
    }
    const taxData = amountOf(map, CUR_TAX_ITEM.line)
    const tax = itemRow(CUR_TAX_ITEM.label, CUR_TAX_ITEM.line, taxData, CUR_TAX_ITEM.indent)
    const net = {
        current: totalProfit.current - taxData.current,
        yearToDate: totalProfit.yearToDate - taxData.yearToDate,
    }
    const otherComprehensive = netSum(CUR_OTHER_COMPREHENSIVE_ITEMS.filter((d) => d.line === 25), map, "current")
    const otherComprehensiveYtd = netSum(CUR_OTHER_COMPREHENSIVE_ITEMS.filter((d) => d.line === 25), map, "yearToDate")
    const comprehensive = {
        current: net.current + otherComprehensive,
        yearToDate: net.yearToDate + otherComprehensiveYtd,
    }
    const opExpr = lineExpr("1", CUR_OPERATING_SUM_ITEMS.slice(1).map((d) => ({ line: d.line, subtract: d.subtract })))
    const profitExpr = lineExpr("19", CUR_PROFIT_ADJUST.map((d) => ({ line: d.line, subtract: d.subtract })))
    const netExpr = lineExpr("22", [{ line: CUR_TAX_ITEM.line, subtract: true }])
    const total = (label: string, line: number, data: { current: number; yearToDate: number }, expr: string): StatementLine => ({
        label,
        line,
        current: data.current,
        yearToDate: data.yearToDate,
        kind: "total",
        formula: { current: expr, ytd: expr },
    })
    return [
        ...operating,
        total("二、营业利润（亏损以“－”号填列）", 19, operatingProfit, opExpr),
        ...adjust,
        total("三、利润总额（亏损总额以“－”号填列）", 22, totalProfit, profitExpr),
        tax,
        total("四、净利润（净亏损以“－”号填列）", 24, net, netExpr),
        ...toItems(CUR_OTHER_COMPREHENSIVE_ITEMS, map),
        total("六、综合收益总额", 38, comprehensive, lineExpr("24", [{ line: 25 }])),
        ...toItems(CUR_EPS_ITEMS, map),
    ]
}

/** 民间非营利组织业务活动表（会民非02表）：收入与费用分列，合计与净资产变动额现算。 */
function buildNonProfitRows(map: AmountMap): StatementLine[] {
    const revenueDefs: LineDef[] = [
        def("一、收入 其中：捐赠收入", 1, { indent: 0 }),
        def("会费收入", 2, { indent: 1 }),
        def("提供服务收入", 3, { indent: 1 }),
        def("商品销售收入", 4, { indent: 1 }),
        def("政府补助收入", 5, { indent: 1 }),
        def("投资收益", 6, { indent: 1 }),
        def("其他收入", 9, { indent: 1 }),
    ]
    const expenseDefs: LineDef[] = [
        def("二、费用 （一）业务活动成本", 12, { indent: 0 }),
        def("（二）管理费用", 21, { indent: 1 }),
        def("（三）筹资费用", 24, { indent: 1 }),
        def("（四）其他费用", 28, { indent: 1 }),
    ]
    const revenue = netSum(revenueDefs, map, "current")
    const revenueYtd = netSum(revenueDefs, map, "yearToDate")
    const expense = netSum(expenseDefs, map, "current")
    const expenseYtd = netSum(expenseDefs, map, "yearToDate")
    const total = (label: string, line: number, current: number, yearToDate: number, expr: string): StatementLine => ({
        label, line, current, yearToDate, kind: "total", formula: { current: expr, ytd: expr },
    })
    const revenueExpr = lineExpr("1", revenueDefs.slice(1).map((d) => ({ line: d.line })))
    const expenseExpr = lineExpr("12", expenseDefs.slice(1).map((d) => ({ line: d.line })))
    const change = amountOf(map, 40)
    return [
        ...toItems(revenueDefs, map),
        total("收入合计", 11, revenue, revenueYtd, revenueExpr),
        ...toItems(expenseDefs, map),
        total("费用合计", 35, expense, expenseYtd, expenseExpr),
        total("三、限定性净资产转为非限定性净资产", 40, change.current, change.yearToDate, "第40行"),
        total("四、净资产变动额（若为净资产减少额，以“-”号填列）", 45,
            revenue - expense + change.current, revenueYtd - expenseYtd + change.yearToDate,
            "第11行-第35行+第40行"),
    ]
}

/**
 * 依据账套会计标准选择利润表版式：小企业会计准则（枚举值 2）→ 会小企02表；
 * 现行企业会计准则（枚举值 5）→ 2019 版会企02表；其余 → 2007 版会企02表。
 * 账套列表异步加载，标准未就绪时返回空表，避免首屏闪现错误版式。
 */
function buildRows(map: AmountMap, standard?: number): StatementLine[] {
    if (standard == null) return []
    if (standard === 2) return buildSmallBusinessRows(map)
    if (standard === 5) return buildCurrentRows(map)
    if (standard === 3 || standard === 6) return buildNonProfitRows(map)
    return buildEnterpriseRows(map)
}

/**
 * 明细项缩进：antd 的 .ant-table-cell 内边距压过 Tailwind 的 pl-*，故缩进做在单元格内的 span 上。
 * 每级 16px（会企02表模板目前仅 0/1 两级）。
 */
function indentCls(indent?: number): string {
    if (!indent) return ""
    return indent >= 2 ? "ml-8" : "ml-4"
}

/** 合计行加粗并浅底，与明细行区分；此前两者同为常规字重，金额一眼扫不出来。 */
function cellCls(row: StatementLine): string {
    return row.kind === "total" ? "bg-(--table-zebra-bg) font-semibold text-(--foreground)" : ""
}

/** 会企02表四列：项目、行次、本年累计金额、本期金额（列序）。 */
function buildColumns(isDrillable: (row: StatementLine) => boolean, showZeroTotals: boolean): TableColumnsType<StatementLine> {
    return [
        {
            title: "项目",
            onCell: (row) => ({ className: cellCls(row) }),
            render: (_, row) =>
                row.indent ? (
                    <span
                        className={[
                            indentCls(row.indent),
                            isDrillable(row) ? "cursor-pointer hover:text-(--brand) hover:underline" : "",
                        ].join(" ")}
                    >
                        {row.label}
                    </span>
                ) : isDrillable(row) ? (
                    <span className="cursor-pointer hover:text-(--brand) hover:underline">{row.label}</span>
                ) : (
                    row.label
                ),
        },
        {
            title: "行次",
            dataIndex: "line",
            align: "center",
            width: 64,
            onCell: () => ({ className: "tabular-nums text-muted-foreground" }),
        },
        {
            title: "本年累计金额",
            width: 160,
            ...AMOUNT_COL,
            render: (_, row) => <AmountCell value={row.yearToDate} formula={row.formula?.ytd} force={showZeroTotals && row.kind === "total"} />,
            onCell: (row) => ({ className: cellCls(row) }),
        },
        {
            title: "本期金额",
            width: 160,
            ...AMOUNT_COL,
            render: (_, row) => <AmountCell value={row.current} formula={row.formula?.current} force={showZeroTotals && row.kind === "total"} />,
            onCell: (row) => ({ className: cellCls(row) }),
        },
    ]
}

export default function IncomeStatementPage() {
    const { token } = useAuth()
    const { accountSets } = useAccountSets()
    const accountSetId = useCurrentAccountSetId() ?? ""
    const routeAccountSetId = useCurrentAccountSetId()
    const navigate = useNavigate()
    const currentSet = accountSets.find((s) => s.id === accountSetId)
    const periodBounds = useAccountingPeriodBounds()

    const defaultPeriod = useDefaultAccountingPeriod()
    const [overridePeriod, setPeriod] = useState<Period | null>(null)
    const period = overridePeriod ?? defaultPeriod
    const [lines, setLines] = useState<IncomeStatementLineDto[]>([])
    const [periodText, setPeriodText] = useState("")
    const [loading, setLoading] = useState(true)
    const [error, setError] = useState<string | null>(null)
    const [loaded, setLoaded] = useState(false)
    const [printing, setPrinting] = useState(false)
    const [drill, setDrill] = useState<StatementLine | null>(null)

    const requestId = useRef(0)
    const load = useCallback(async () => {
        if (!accountSetId || !currentSet) return
        const id = ++requestId.current
        setLoading(true)
        setLoaded(false)
        setLines([])
        setDrill(null)
        setError(null)
        try {
            const res = await new ReportsApi(apiConfig(token)).accountsetsAccountSetIdReportsIncomeStatementGet({
                accountSetId,
                year: period.year,
                month: period.month,
            })
            if (id !== requestId.current) return
            setLines(res.lines ?? [])
            setPeriodText(res.periodText ?? "")
            setLoaded(true)
        } catch (err) {
            if (id !== requestId.current) return
            const message = await apiErrorMessage(err, "加载利润表失败，请重试。")
            if (id === requestId.current) setError(message)
        } finally {
            if (id === requestId.current) setLoading(false)
        }
    }, [accountSetId, token, period, currentSet])

    useEffect(() => {
        void load()
        return () => { requestId.current++ }
    }, [load])

    const rows = useMemo(() => {
        const map: AmountMap = new Map()
        for (const l of lines) {
            if (l.line != null) {
                map.set(l.line, {
                    current: l.current ?? 0,
                    yearToDate: l.yearToDate ?? 0,
                    formulaCurrent: l.formulaCurrent ?? undefined,
                    formulaYearToDate: l.formulaYearToDate ?? undefined,
                })
            }
        }
        return buildRows(map, currentSet?.standard)
    }, [lines, currentSet?.standard])

    // 只有后端真的给出发生额的行次才能下钻（合计行由前端汇总，「其中」子项无数据时不可点）。
    const drillableLines = useMemo(
        () => new Set(lines.filter((l) => l.line != null).map((l) => l.line!)),
        [lines],
    )
    const isDrillable = useCallback(
        (row: StatementLine) => row.kind === "item" && drillableLines.has(row.dataLine ?? row.line ?? 0),
        [drillableLines],
    )
    const columns = useMemo(() => buildColumns(isDrillable, currentSet?.standard !== 2), [isDrillable, currentSet?.standard])

    /** 从下钻浮层进入科目明细账（明细账行再点开即凭证详情），沿用报表所选月份。 */
    const openSubsidiary = useCallback(
        (code: string) => {
            if (!routeAccountSetId || !period) return
            const mm = String(period.month).padStart(2, "0")
            const lastDay = new Date(period.year, period.month, 0).getDate()
            const params = new URLSearchParams({
                account: code,
                startDate: `${period.year}-${mm}-01`,
                endDate: `${period.year}-${mm}-${String(lastDay).padStart(2, "0")}`,
            })
            setDrill(null)
            navigate(setPath(routeAccountSetId, `/ledger/subsidiary?${params.toString()}`))
        },
        [routeAccountSetId, period, navigate],
    )

    /** 导出当前期间的利润表（后端生成 .xlsx）。 */
    const exportSheet = useCallback(async () => {
        if (!token || !accountSetId || !period) return
        await downloadReportExport(
            `/api/accountsets/${accountSetId}/reports/export?kind=income-statement&year=${period.year}&month=${period.month}`,
            token,
            `利润表_${period.year}年${String(period.month).padStart(2, "0")}月.xlsx`,
        )
    }, [token, accountSetId, period])

    /** 打印：后端按会企02表版式渲染 PDF，在新窗口预览（浏览器打印的页眉页脚不再出现）。 */
    const printSheet = useCallback(async () => {
        if (!token || !accountSetId || !period || printing) return
        setPrinting(true)
        try {
            await printPdf(
                `/api/accountsets/${accountSetId}/reports/pdf?kind=income-statement&year=${period.year}&month=${period.month}`,
                token,
            )
        } catch (err) {
            setError(await apiErrorMessage(err, "生成打印稿失败，请重试。"))
        } finally {
            setPrinting(false)
        }
    }, [token, accountSetId, period, printing])

    return (
        <ReportPageShell
            toolbar={
                <ReportPeriodToolbar
                    value={period}
                    min={periodBounds.min}
                    max={periodBounds.max}
                    onChange={setPeriod}
                    loading={loading && !loaded}
                    disabled={!accountSetId}
                    actions={
                        <>
                            <Button
                                icon={<DownloadIcon />}
                                onClick={() => void exportSheet()}
                                disabled={!accountSetId || loading}
                            >
                                导出
                            </Button>
                            <Button
                                icon={<PrintIcon />}
                                loading={printing}
                                onClick={() => void printSheet()}
                                disabled={!accountSetId || !period}
                            >
                                打印
                            </Button>
                            <Tooltip title="刷新">
                                <Button
                                    type="text"
                                    shape="circle"
                                    aria-label="刷新"
                                    icon={<RefreshIcon className={loading ? "animate-spin" : undefined} />}
                                    onClick={() => void load()}
                                    disabled={loading || !accountSetId}
                                />
                            </Tooltip>
                        </>
                    }
                    meta={
                        <>
                            <span>编制单位：{currentSet?.companyName ?? "——"}</span>
                            <span>{currentSet?.standard == null ? "——" : currentSet.standard === 2 ? "会小企02表" : (currentSet.standard === 3 || currentSet.standard === 6) ? "会民非02表" : "会企02表"}</span>
                            <span>{periodText}</span>
                            <span>单位：元</span>
                        </>
                    }
                />
            }
            loading={loading && !loaded}
            error={error}
            placeholder={!accountSetId ? "请先选择账套。" : undefined}
        >
            <Table<StatementLine>
                columns={columns}
                dataSource={rows}
                // 行次 + 行名构成稳定键：报表行静态有序且行名唯一，避免依赖数组索引。
                rowKey={(r) => `${r.line ?? "-"}|${r.label}`}
                pagination={false}
                scroll={{ x: 560 }}
                onRow={(row) =>
                    isDrillable(row)
                        ? { onClick: () => setDrill(row), className: "cursor-pointer" }
                        : {}
                }
            />

            {period && (
                <ReportDrilldownDrawer
                    open={drill != null}
                    onClose={() => setDrill(null)}
                    accountSetId={accountSetId}
                    token={token}
                    kind="income-statement"
                    year={period.year}
                    month={period.month}
                    line={drill?.dataLine ?? drill?.line ?? null}
                    title={drill ? `科目明细 · ${drill.label}` : "科目明细"}
                    currentLabel="本期金额"
                    yearToDateLabel="本年累计"
                    onOpenLedger={openSubsidiary}
                />
            )}
        </ReportPageShell>
    )
}
