import { useCallback, useEffect, useMemo, useRef, useState } from "react"
import type { ReactNode } from "react"
import { useNavigate } from "react-router"
import { DownloadIcon, PrintIcon, RefreshIcon } from "tdesign-icons-react";
import { Button, Table, Tooltip } from "antd"
import type { TableColumnsType } from "antd"

import { useAccountSets, useCurrentAccountSetId } from "@/accountSets/AccountSetsContext"
import { useAccountingPeriodBounds, useDefaultAccountingPeriod } from "@/accountSets/useCurrentAccountSet"
import { useAuth } from "@/auth/AuthContext"
import { ReportsApi, type BalanceSheetLineDto } from "@/apis-gen"
import { apiConfig, apiErrorMessage } from "@/lib/api-client"
import { cn } from "@/lib/utils"
import { ReportPageShell } from "@/components/report/ReportPageShell"
import { ReportPeriodToolbar } from "@/components/report/ReportPeriodToolbar"
import { ReportDrilldownDrawer } from "@/components/report/ReportDrilldownDrawer"
import { downloadReportExport } from "@/components/report/report-export"
import { AMOUNT_COL } from "@/components/page/styles"
import { setPath } from "@/accountSets/url-id"

type RowKind = "section" | "item" | "detail" | "total"

/** 选定的会计期间。 */
interface Period {
    year: number
    month: number
}

/** 报表一行。section 为分类小标题（如“流动资产”），total 为合计行（加粗）。 */
interface SheetLine {
    label: string
    line?: number
    ending: number
    opening: number
    kind: RowKind
}

/** 会企01表明细行定义：名称与报表行次；金额由后端按行次填入。 */
interface LineDef {
    label: string
    line: number
}

const def = (label: string, line: number): LineDef => ({ label, line })

// ============ 会企01表标准行次模板（企业会计准则 2007 版式，）============
const CURRENT_ASSETS: LineDef[] = [
    def("货币资金", 1),
    def("以公允价值计量且其变动计入当期损益的金融资产", 2),
    def("应收票据", 3),
    def("应收账款", 4),
    def("预付账款", 5),
    def("应收利息", 6),
    def("应收股利", 7),
    def("其他应收款", 8),
    def("存货", 9),
    def("一年内到期的非流动资产", 10),
    def("其他流动资产", 11),
]
const NON_CURRENT_ASSETS: LineDef[] = [
    def("可供出售金融资产", 13),
    def("持有至到期投资", 14),
    def("长期应收款", 15),
    def("长期股权投资", 16),
    def("投资性房地产", 17),
    def("固定资产", 18),
    def("在建工程", 19),
    def("工程物资", 20),
    def("固定资产清理", 21),
    def("生产性生物资产", 22),
    def("油气资产", 23),
    def("无形资产", 24),
    def("开发支出", 25),
    def("商誉", 26),
    def("长期待摊费用", 27),
    def("递延所得税资产", 28),
    def("其他非流动资产", 29),
]
const CURRENT_LIABILITIES: LineDef[] = [
    def("短期借款", 32),
    def("以公允价值计量且其变动计入当期损益的金融负债", 33),
    def("应付票据", 34),
    def("应付账款", 35),
    def("预收款项", 36),
    def("应付职工薪酬", 37),
    def("应交税费", 38),
    def("应付利息", 39),
    def("应付股利", 40),
    def("其他应付款", 41),
    def("一年内到期的非流动负债", 42),
    def("其他流动负债", 43),
]
const NON_CURRENT_LIABILITIES: LineDef[] = [
    def("长期借款", 45),
    def("应付债券", 46),
    def("长期应付款", 47),
    def("专项应付款", 48),
    def("预计负债", 49),
    def("递延收益", 50),
    def("递延所得税负债", 51),
    def("其他非流动负债", 52),
]
const EQUITY: LineDef[] = [
    def("实收资本（或股本）", 55),
    def("资本公积", 56),
    def("减:库存股", 57),
    def("其他综合收益", 58),
    def("盈余公积", 59),
    def("未分配利润", 60),
]

// ============ 会小企01表标准行次模板（小企业会计准则，）============
const SB_CURRENT_ASSETS: LineDef[] = [
    def("货币资金", 1),
    def("短期投资", 2),
    def("应收票据", 3),
    def("应收账款", 4),
    def("预付账款", 5),
    def("应收股利", 6),
    def("应收利息", 7),
    def("其他应收款", 8),
    def("存货", 9),
]
/** 存货明细行（「其中」），金额已含在存货主行 9 中，仅作展示。 */
const SB_INVENTORY_DETAILS: LineDef[] = [
    def("其中：原材料", 10),
    def("在产品", 11),
    def("库存商品", 12),
    def("周转材料", 13),
]
const SB_OTHER_CURRENT_ASSET = def("其他流动资产", 14)
const SB_NON_CURRENT_HEAD: LineDef[] = [
    def("长期债券投资", 16),
    def("长期股权投资", 17),
]
const SB_FIXED_ASSETS: LineDef[] = [
    def("固定资产原价", 18),
    def("减：累计折旧", 19),
]
const SB_NON_CURRENT_TAIL: LineDef[] = [
    def("在建工程", 21),
    def("工程物资", 22),
    def("固定资产清理", 23),
    def("生产性生物资产", 24),
    def("无形资产", 25),
    def("开发支出", 26),
    def("长期待摊费用", 27),
    def("其他非流动资产", 28),
]
const SB_CURRENT_LIABILITIES: LineDef[] = [
    def("短期借款", 31),
    def("应付票据", 32),
    def("应付账款", 33),
    def("预收账款", 34),
    def("应付职工薪酬", 35),
    def("应交税费", 36),
    def("应付利息", 37),
    def("应付利润", 38),
    def("其他应付款", 39),
]
const SB_OTHER_CURRENT_LIABILITY = def("其他流动负债", 40)
const SB_NON_CURRENT_LIABILITIES: LineDef[] = [
    def("长期借款", 42),
    def("长期应付款", 43),
    def("递延收益", 44),
    def("其他非流动负债", 45),
]
const SB_EQUITY: LineDef[] = [
    def("实收资本（或股本）", 48),
    def("资本公积", 49),
    def("盈余公积", 50),
    def("未分配利润", 51),
]

// ============ 会企01表（现行企业会计准则，财会〔2019〕6 号）标准行次模板 ============
const CUR19_ASSETS: LineDef[] = [
    def("货币资金", 1),
    def("交易性金融资产", 2),
    def("衍生金融资产", 3),
    def("应收票据", 4),
    def("应收账款", 5),
    def("应收款项融资", 6),
    def("预付款项", 7),
    def("其他应收款", 8),
    def("存货", 9),
    def("合同资产", 10),
    def("持有待售资产", 11),
    def("一年内到期的非流动资产", 12),
    def("其他流动资产", 13),
]
const CUR19_NON_CURRENT_ASSETS: LineDef[] = [
    def("债权投资", 15),
    def("其他债权投资", 16),
    def("长期应收款", 17),
    def("长期股权投资", 18),
    def("其他权益工具投资", 19),
    def("其他非流动金融资产", 20),
    def("投资性房地产", 21),
    def("固定资产", 22),
    def("在建工程", 23),
    def("生产性生物资产", 24),
    def("油气资产", 25),
    def("使用权资产", 26),
    def("无形资产", 27),
    def("开发支出", 28),
    def("商誉", 29),
    def("长期待摊费用", 30),
    def("递延所得税资产", 31),
    def("其他非流动资产", 32),
]
const CUR19_LIABILITIES: LineDef[] = [
    def("短期借款", 35),
    def("交易性金融负债", 36),
    def("衍生金融负债", 37),
    def("应付票据", 38),
    def("应付账款", 39),
    def("预收款项", 40),
    def("合同负债", 41),
    def("应付职工薪酬", 42),
    def("应交税费", 43),
    def("其他应付款", 44),
    def("持有待售负债", 45),
    def("一年内到期的非流动负债", 46),
    def("其他流动负债", 47),
]
const CUR19_NON_CURRENT_LIABILITIES: LineDef[] = [
    def("长期借款", 49),
    def("应付债券", 50),
    def("租赁负债", 51),
    def("长期应付款", 52),
    def("预计负债", 53),
    def("递延收益", 54),
    def("递延所得税负债", 55),
    def("其他非流动负债", 56),
]
const CUR19_EQUITY: LineDef[] = [
    def("实收资本（或股本）", 59),
    def("其他权益工具", 60),
    def("资本公积", 61),
    def("减：库存股", 62),
    def("其他综合收益", 63),
    def("专项储备", 64),
    def("盈余公积", 65),
    def("未分配利润", 66),
]

/** 行次 → 金额（期末/年初）。缺失的行次视为 0。 */
type AmountMap = Map<number, { ending: number; opening: number }>

function amountOf(map: AmountMap, line: number) {
    return map.get(line) ?? { ending: 0, opening: 0 }
}

function toItems(defs: LineDef[], map: AmountMap): SheetLine[] {
    return defs.map((d): SheetLine => ({ ...d, ...amountOf(map, d.line), kind: "item" }))
}

function sumEnding(items: SheetLine[]) {
    return items.reduce((s, i) => s + i.ending, 0)
}
function sumOpening(items: SheetLine[]) {
    return items.reduce((s, i) => s + i.opening, 0)
}

function fmt(value: number, force = false): string {
    if (value === 0 && !force) return ""
    return value.toLocaleString("zh-CN", {
        minimumFractionDigits: 2,
        maximumFractionDigits: 2,
    })
}

function buildAssetRows(map: AmountMap): SheetLine[] {
    const current = toItems(CURRENT_ASSETS, map)
    const nonCurrent = toItems(NON_CURRENT_ASSETS, map)
    const currentTotal = { ending: sumEnding(current), opening: sumOpening(current) }
    const nonCurrentTotal = { ending: sumEnding(nonCurrent), opening: sumOpening(nonCurrent) }
    return [
        { label: "流动资产：", ending: 0, opening: 0, kind: "section" },
        ...current,
        { label: "流动资产合计", line: 12, ...currentTotal, kind: "total" },
        // 与右侧「流动负债合计」对齐用的空行（版式）
        { label: "", ending: 0, opening: 0, kind: "section" },
        { label: "非流动资产：", ending: 0, opening: 0, kind: "section" },
        ...nonCurrent,
        { label: "非流动资产合计", line: 30, ...nonCurrentTotal, kind: "total" },
        {
            label: "资产总计",
            line: 31,
            ending: currentTotal.ending + nonCurrentTotal.ending,
            opening: currentTotal.opening + nonCurrentTotal.opening,
            kind: "total",
        },
    ]
}

function buildLiabilityRows(map: AmountMap): SheetLine[] {
    const curLiabItems = toItems(CURRENT_LIABILITIES, map)
    const nonCurLiabItems = toItems(NON_CURRENT_LIABILITIES, map)
    const equityItems = toItems(EQUITY, map)
    const curLiab = { ending: sumEnding(curLiabItems), opening: sumOpening(curLiabItems) }
    const nonCurLiab = { ending: sumEnding(nonCurLiabItems), opening: sumOpening(nonCurLiabItems) }
    const liabTotal = {
        ending: curLiab.ending + nonCurLiab.ending,
        opening: curLiab.opening + nonCurLiab.opening,
    }
    const equityTotal = { ending: sumEnding(equityItems), opening: sumOpening(equityItems) }
    return [
        { label: "流动负债：", ending: 0, opening: 0, kind: "section" },
        ...curLiabItems,
        { label: "流动负债合计", line: 44, ...curLiab, kind: "total" },
        { label: "非流动负债：", ending: 0, opening: 0, kind: "section" },
        ...nonCurLiabItems,
        { label: "非流动负债合计", line: 53, ...nonCurLiab, kind: "total" },
        { label: "负债合计", line: 54, ...liabTotal, kind: "total" },
        { label: "所有者权益（或股东权益）：", ending: 0, opening: 0, kind: "section" },
        ...equityItems,
        { label: "所有者权益（或股东权益）合计", line: 61, ...equityTotal, kind: "total" },
        {
            label: "负债和所有者权益（或股东权益）总计",
            line: 62,
            ending: liabTotal.ending + equityTotal.ending,
            opening: liabTotal.opening + equityTotal.opening,
            kind: "total",
        },
    ]
}

/** 会企01表（现行，2019 报表格式）左半：流动资产 1-13、非流动资产 15-32，合计行 14/33/34。 */
function buildCurrentAssetRows(map: AmountMap): SheetLine[] {
    const current = toItems(CUR19_ASSETS, map)
    const nonCurrent = toItems(CUR19_NON_CURRENT_ASSETS, map)
    const currentTotal = { ending: sumEnding(current), opening: sumOpening(current) }
    const nonCurrentTotal = { ending: sumEnding(nonCurrent), opening: sumOpening(nonCurrent) }
    return [
        { label: "流动资产：", ending: 0, opening: 0, kind: "section" },
        ...current,
        { label: "流动资产合计", line: 14, ...currentTotal, kind: "total" },
        blankRow(),
        { label: "非流动资产：", ending: 0, opening: 0, kind: "section" },
        ...nonCurrent,
        { label: "非流动资产合计", line: 33, ...nonCurrentTotal, kind: "total" },
        {
            label: "资产总计",
            line: 34,
            ending: currentTotal.ending + nonCurrentTotal.ending,
            opening: currentTotal.opening + nonCurrentTotal.opening,
            kind: "total",
        },
    ]
}

/** 会企01表（现行，2019 报表格式）右半：流动负债 35-47、非流动负债 49-56、所有者权益 59-66。 */
function buildCurrentLiabilityRows(map: AmountMap): SheetLine[] {
    const curLiabItems = toItems(CUR19_LIABILITIES, map)
    const nonCurLiabItems = toItems(CUR19_NON_CURRENT_LIABILITIES, map)
    const equityItems = toItems(CUR19_EQUITY, map)
    const curLiab = { ending: sumEnding(curLiabItems), opening: sumOpening(curLiabItems) }
    const nonCurLiab = { ending: sumEnding(nonCurLiabItems), opening: sumOpening(nonCurLiabItems) }
    const liabTotal = {
        ending: curLiab.ending + nonCurLiab.ending,
        opening: curLiab.opening + nonCurLiab.opening,
    }
    const equityTotal = { ending: sumEnding(equityItems), opening: sumOpening(equityItems) }
    return [
        { label: "流动负债：", ending: 0, opening: 0, kind: "section" },
        ...curLiabItems,
        { label: "流动负债合计", line: 48, ...curLiab, kind: "total" },
        { label: "非流动负债：", ending: 0, opening: 0, kind: "section" },
        ...nonCurLiabItems,
        { label: "非流动负债合计", line: 57, ...nonCurLiab, kind: "total" },
        { label: "负债合计", line: 58, ...liabTotal, kind: "total" },
        { label: "所有者权益（或股东权益）：", ending: 0, opening: 0, kind: "section" },
        ...equityItems,
        { label: "所有者权益（或股东权益）合计", line: 67, ...equityTotal, kind: "total" },
        {
            label: "负债和所有者权益（或股东权益）总计",
            line: 68,
            ending: liabTotal.ending + equityTotal.ending,
            opening: liabTotal.opening + equityTotal.opening,
            kind: "total",
        },
    ]
}

// ============ 会民非01表标准行次模板（民间非营利组织，行次不连续）============
const NP_CURRENT_ASSETS: LineDef[] = [
    def("货币资金", 1), def("短期投资", 2), def("应收款项", 3), def("预付账款", 4),
    def("存货", 8), def("待摊费用", 9), def("一年内到期的长期债权投资", 15), def("其他流动资产", 18),
]
const NP_LONG_INVEST: LineDef[] = [def("长期股权投资", 21), def("长期债权投资", 24)]
const NP_FIXED_TAIL: LineDef[] = [def("在建工程", 34), def("文物文化资产", 35), def("固定资产清理", 38)]
const NP_OTHER_ASSETS: LineDef[] = [def("无形资产", 41), def("长期待摊费用", 45), def("受托代理资产", 51)]
const NP_CURRENT_LIAB: LineDef[] = [
    def("短期借款", 61), def("应付款项", 62), def("应付工资", 63), def("应交税金", 65),
    def("预收账款", 66), def("预提费用", 71), def("预计负债", 72), def("一年内到期的长期负债", 74),
    def("其他流动负债", 78),
]
const NP_LONG_LIAB: LineDef[] = [def("长期借款", 81), def("长期应付款", 84), def("其他长期负债", 88)]
const NP_NET_ASSETS: LineDef[] = [def("非限定性净资产", 101), def("限定性净资产", 105)]

/** 会民非01表左半：流动资产/长期投资/固定资产原价-折旧-净值/无形资产，合计行 20/30/40/60。 */
function buildNonProfitAssetRows(map: AmountMap): SheetLine[] {
    const current = toItems(NP_CURRENT_ASSETS, map)
    const invest = toItems(NP_LONG_INVEST, map)
    const fixedOriginal = amountOf(map, 31)
    const depreciation = amountOf(map, 32)
    const netFixed = { ending: fixedOriginal.ending - depreciation.ending, opening: fixedOriginal.opening - depreciation.opening }
    const fixedTail = toItems(NP_FIXED_TAIL, map)
    const other = toItems(NP_OTHER_ASSETS, map)
    const sum = (a: { ending: number; opening: number }, b: { ending: number; opening: number }) => ({
        ending: a.ending + b.ending, opening: a.opening + b.opening,
    })
    const currentTotal = { ending: sumEnding(current), opening: sumOpening(current) }
    const investTotal = { ending: sumEnding(invest), opening: sumOpening(invest) }
    const fixedTotal = sum(sum(netFixed, { ending: sumEnding(fixedTail), opening: sumOpening(fixedTail) }), { ending: 0, opening: 0 })
    const otherTotal = { ending: sumEnding(other), opening: sumOpening(other) }
    const assetTotal = sum(sum(currentTotal, investTotal), sum(fixedTotal, otherTotal))
    return [
        { label: "流动资产：", ending: 0, opening: 0, kind: "section" },
        ...current,
        { label: "流动资产合计", line: 20, ...currentTotal, kind: "total" },
        { label: "长期投资：", ending: 0, opening: 0, kind: "section" },
        ...invest,
        { label: "长期投资合计", line: 30, ...investTotal, kind: "total" },
        { label: "固定资产：", ending: 0, opening: 0, kind: "section" },
        { label: "固定资产原价", line: 31, ...fixedOriginal, kind: "item" },
        { label: "减：累计折旧", line: 32, ...depreciation, kind: "item" },
        { label: "固定资产净值", line: 33, ...netFixed, kind: "total" },
        ...fixedTail,
        { label: "固定资产合计", line: 40, ...fixedTotal, kind: "total" },
        { label: "无形资产及其他资产：", ending: 0, opening: 0, kind: "section" },
        ...other,
        { label: "资产总计", line: 60, ...assetTotal, kind: "total" },
    ]
}

/** 会民非01表右半：流动负债/长期负债/受托代理负债/净资产，合计行 80/90/100/110/120。 */
function buildNonProfitLiabilityRows(map: AmountMap): SheetLine[] {
    const curLiab = toItems(NP_CURRENT_LIAB, map)
    const longLiab = toItems(NP_LONG_LIAB, map)
    const agency = amountOf(map, 91)
    const netAssets = toItems(NP_NET_ASSETS, map)
    const curTotal = { ending: sumEnding(curLiab), opening: sumOpening(curLiab) }
    const longTotal = { ending: sumEnding(longLiab), opening: sumOpening(longLiab) }
    const liabTotal = { ending: curTotal.ending + longTotal.ending + agency.ending, opening: curTotal.opening + longTotal.opening + agency.opening }
    const netTotal = { ending: sumEnding(netAssets), opening: sumOpening(netAssets) }
    return [
        { label: "流动负债：", ending: 0, opening: 0, kind: "section" },
        ...curLiab,
        { label: "流动负债合计", line: 80, ...curTotal, kind: "total" },
        { label: "长期负债：", ending: 0, opening: 0, kind: "section" },
        ...longLiab,
        { label: "长期负债合计", line: 90, ...longTotal, kind: "total" },
        { label: "受托代理负债", line: 91, ...agency, kind: "item" },
        { label: "负债合计", line: 100, ...liabTotal, kind: "total" },
        { label: "净资产：", ending: 0, opening: 0, kind: "section" },
        ...netAssets,
        { label: "净资产合计", line: 110, ...netTotal, kind: "total" },
        { label: "负债和净资产总计", line: 120, ending: liabTotal.ending + netTotal.ending, opening: liabTotal.opening + netTotal.opening, kind: "total" },
    ]
}

/** 表格一行 = 左右两半各一条报表行；较短的一侧留空。 */
interface SheetRow {
    id: number
    a?: SheetLine
    b?: SheetLine
}

const blankRow = (): SheetLine => ({ label: "", ending: 0, opening: 0, kind: "section" })

/** 会小企01表左半：存货明细与固定资产原价/累计折旧分行列示，固定资产以账面价值参与合计。 */
function buildSmallBusinessAssetRows(map: AmountMap): SheetLine[] {
    const current = toItems(SB_CURRENT_ASSETS, map)
    const otherCurrent = { ...SB_OTHER_CURRENT_ASSET, ...amountOf(map, SB_OTHER_CURRENT_ASSET.line), kind: "item" as const }
    const currentTotal = {
        ending: sumEnding(current) + otherCurrent.ending,
        opening: sumOpening(current) + otherCurrent.opening,
    }
    const head = toItems(SB_NON_CURRENT_HEAD, map)
    const fixed = toItems(SB_FIXED_ASSETS, map)
    const bookValue = {
        label: "固定资产账面价值",
        line: 20,
        ending: amountOf(map, 18).ending - amountOf(map, 19).ending,
        opening: amountOf(map, 18).opening - amountOf(map, 19).opening,
        kind: "item" as const,
    }
    const tail = toItems(SB_NON_CURRENT_TAIL, map)
    const nonCurrentTotal = {
        ending: sumEnding(head) + bookValue.ending + sumEnding(tail),
        opening: sumOpening(head) + bookValue.opening + sumOpening(tail),
    }
    return [
        { label: "流动资产", ending: 0, opening: 0, kind: "section" },
        ...current,
        ...SB_INVENTORY_DETAILS.map((d): SheetLine => ({ ...d, ...amountOf(map, d.line), kind: "detail" })),
        otherCurrent,
        { label: "流动资产合计", line: 15, ...currentTotal, kind: "total" },
        { label: "非流动资产", ending: 0, opening: 0, kind: "section" },
        ...head,
        ...fixed,
        bookValue,
        ...tail,
        { label: "非流动资产合计", line: 29, ...nonCurrentTotal, kind: "total" },
        {
            label: "资产合计",
            line: 30,
            ending: currentTotal.ending + nonCurrentTotal.ending,
            opening: currentTotal.opening + nonCurrentTotal.opening,
            kind: "total",
        },
    ]
}

/** 会小企01表右半：流动负债 31-41、非流动负债 42-47、所有者权益 48-53。 */
function buildSmallBusinessLiabilityRows(map: AmountMap): SheetLine[] {
    const curLiab = toItems(SB_CURRENT_LIABILITIES, map)
    const otherCurLiab = { ...SB_OTHER_CURRENT_LIABILITY, ...amountOf(map, SB_OTHER_CURRENT_LIABILITY.line), kind: "item" as const }
    const curLiabTotal = {
        ending: sumEnding(curLiab) + otherCurLiab.ending,
        opening: sumOpening(curLiab) + otherCurLiab.opening,
    }
    const nonCurLiab = toItems(SB_NON_CURRENT_LIABILITIES, map)
    const nonCurLiabTotal = { ending: sumEnding(nonCurLiab), opening: sumOpening(nonCurLiab) }
    const liabTotal = {
        ending: curLiabTotal.ending + nonCurLiabTotal.ending,
        opening: curLiabTotal.opening + nonCurLiabTotal.opening,
    }
    const equity = toItems(SB_EQUITY, map)
    const equityTotal = { ending: sumEnding(equity), opening: sumOpening(equity) }
    return [
        { label: "流动负债", ending: 0, opening: 0, kind: "section" },
        ...curLiab,
        // 与左侧四项存货明细对齐。
        blankRow(),
        blankRow(),
        blankRow(),
        blankRow(),
        otherCurLiab,
        { label: "流动负债合计", line: 41, ...curLiabTotal, kind: "total" },
        { label: "非流动负债", ending: 0, opening: 0, kind: "section" },
        ...nonCurLiab,
        { label: "非流动负债合计", line: 46, ...nonCurLiabTotal, kind: "total" },
        { label: "负债合计", line: 47, ...liabTotal, kind: "total" },
        // 与左侧固定资产清理/生物资产对齐的留白（2 行）
        blankRow(),
        blankRow(),
        { label: "所有者权益（或股东权益）", ending: 0, opening: 0, kind: "section" },
        ...equity,
        { label: "所有者权益（或股东权益）合计", line: 52, ...equityTotal, kind: "total" },
        {
            label: "负债和所有者权益（或股东权益）",
            line: 53,
            ending: liabTotal.ending + equityTotal.ending,
            opening: liabTotal.opening + equityTotal.opening,
            kind: "total",
        },
    ]
}

/**
 * 半张表共用的 4 列（名称 / 行次 / 期末 / 年初）。
 * 资产负债表是左右对排的打印格式，取数按 kind 决定缩进与加粗，空侧渲染空单元格。
 */
function halfColumns(
    nameTitle: string,
    pick: (row: SheetRow) => SheetLine | undefined,
    onDrill: (line: SheetLine) => void,
    isDrillable: (line: SheetLine) => boolean,
    showZeroTotals: boolean,
): TableColumnsType<SheetRow> {
    /** 该侧为空时补一个占位单元格，保持网格完整。 */
    const cell = (render: (line: SheetLine) => ReactNode) =>
        (_: unknown, row: SheetRow) => {
            const line = pick(row)
            return line ? render(line) : null
        }

    /** 合计行/分类行铺浅底，四列一起铺，扫读时不会只看到文字加粗。 */
    const rowCell = (row: SheetRow) => {
        const line = pick(row)
        return {
            className:
                line?.kind === "total"
                    ? "bg-(--table-zebra-bg) font-semibold text-(--foreground)"
                    : line?.kind === "section"
                      ? "bg-(--brand-soft) font-medium"
                      : undefined,
        }
    }

    return [
        {
            title: nameTitle,
            onCell: rowCell,
            render: cell((line) =>
                line.kind === "section" ? (
                    <span className="font-medium">{line.label}</span>
                ) : isDrillable(line) ? (
                    <span
                        className={cn(
                            "cursor-pointer hover:text-(--brand) hover:underline",
                            line.kind === "total" ? "font-medium" : line.kind === "detail" ? "ml-8" : "ml-4",
                        )}
                        title="查看该行的科目明细"
                        onClick={() => onDrill(line)}
                    >
                        {line.label}
                    </span>
                ) : (
                    <span className={cn(
                        line.kind === "total" ? "font-medium" : line.kind === "detail" ? "ml-8" : "ml-4",
                    )}>{line.label}</span>
                ),
            ),
        },
        {
            title: "行次",
            align: "center",
            width: 56,
            onCell: rowCell,
            render: cell((line) => <span className="tabular-nums text-muted-foreground">{line.line}</span>),
        },
        {
            title: "期末余额",
            width: 130,
            ...AMOUNT_COL,
            onCell: rowCell,
            render: cell((line) => (
                <span className={line.kind === "total" ? "font-medium" : undefined}>{fmt(line.ending, showZeroTotals && line.kind === "total")}</span>
            )),
        },
        {
            title: "年初余额",
            width: 130,
            ...AMOUNT_COL,
            onCell: rowCell,
            render: cell((line) => (
                <span className={line.kind === "total" ? "font-medium" : undefined}>{fmt(line.opening, showZeroTotals && line.kind === "total")}</span>
            )),
        },
    ]
}

export default function BalanceSheetPage() {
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
    const [lines, setLines] = useState<BalanceSheetLineDto[]>([])
    const [standard, setStandard] = useState(1)
    const [templateTitle, setTemplateTitle] = useState("会企01表")
    const [endingDate, setEndingDate] = useState("")
    const [loading, setLoading] = useState(true)
    const [error, setError] = useState<string | null>(null)
    const [loaded, setLoaded] = useState(false)
    const [drill, setDrill] = useState<SheetLine | null>(null)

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
            const res = await new ReportsApi(apiConfig(token)).accountsetsAccountSetIdReportsBalanceSheetGet({
                accountSetId,
                year: period.year,
                month: period.month,
            })
            if (id !== requestId.current) return
            setLines(res.lines ?? [])
            setStandard(res.standard ?? 1)
            setTemplateTitle(res.templateTitle ?? "会企01表")
            setEndingDate(res.endingDate ?? "")
            setLoaded(true)
        } catch (err) {
            if (id !== requestId.current) return
            const message = await apiErrorMessage(err, "加载资产负债表失败，请重试。")
            if (id === requestId.current) setError(message)
        } finally {
            if (id === requestId.current) setLoading(false)
        }
    }, [accountSetId, token, period, currentSet])

    useEffect(() => {
        void load()
        return () => { requestId.current++ }
    }, [load])

    const { assetRows, liabilityRows, balanced } = useMemo(() => {
        const map: AmountMap = new Map()
        for (const l of lines) {
            if (l.line != null) {
                map.set(l.line, { ending: l.ending ?? 0, opening: l.opening ?? 0 })
            }
        }
        // 版式跟随账套会计标准：小企业用会小企01表，现行准则用 2019 版会企01表，
        // 民非用会民非01表，其余用 2007 版会企01表。
        const smallBusiness = standard === 2
        const current = standard === 5
        const nonProfit = standard === 3 || standard === 6
        const assets = nonProfit
            ? buildNonProfitAssetRows(map)
            : smallBusiness
              ? buildSmallBusinessAssetRows(map)
              : current
                ? buildCurrentAssetRows(map)
                : buildAssetRows(map)
        const liabilities = nonProfit
            ? buildNonProfitLiabilityRows(map)
            : smallBusiness
              ? buildSmallBusinessLiabilityRows(map)
              : current
                ? buildCurrentLiabilityRows(map)
                : buildLiabilityRows(map)
        const assetTotal = assets[assets.length - 1]
        const liabTotal = liabilities[liabilities.length - 1]
        // 金额以分为单位比较，规避浮点误差。
        const eq = (a: number, b: number) => Math.round(a * 100) === Math.round(b * 100)
        return {
            assetRows: assets,
            liabilityRows: liabilities,
            balanced: eq(assetTotal.ending, liabTotal.ending) && eq(assetTotal.opening, liabTotal.opening),
        }
    }, [lines, standard])

    // 左右两半按行号并排，较短的一侧留空。
    const rows: SheetRow[] = useMemo(
        () => Array.from({ length: Math.max(assetRows.length, liabilityRows.length) }, (_, i) => ({
            id: i,
            a: assetRows[i],
            b: liabilityRows[i],
        })),
        [assetRows, liabilityRows],
    )

    // 只有后端真的给出金额的行次才能下钻（合计行与「固定资产账面价值」等派生行由前端计算）。
    const drillableLines = useMemo(
        () => new Set(lines.filter((l) => l.line != null).map((l) => l.line!)),
        [lines],
    )
    const isDrillable = useCallback(
        (line: SheetLine) => line.kind !== "section" && line.line != null && drillableLines.has(line.line),
        [drillableLines],
    )

    /** 从下钻浮层进入科目明细账，沿用报表所选月份的日期区间。 */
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

    /** 打印：后端按账套准则生成 A4 PDF 后在新窗口打开（不含浏览器页眉页脚）。 */
    const printSheet = useCallback(async () => {
        if (!token || !accountSetId || !period) return
        // 先同步开窗，避免取数完成后被浏览器当作非用户操作而拦截。
        const win = window.open("", "_blank")
        try {
            const res = await fetch(
                `/api/accountsets/${accountSetId}/reports/balance-sheet/pdf?year=${period.year}&month=${period.month}`,
                { headers: { Authorization: `Bearer ${token}` } },
            )
            if (!res.ok) {
                win?.close()
                setError("生成打印稿失败，请重试。")
                return
            }
            const url = URL.createObjectURL(await res.blob())
            if (win) {
                win.location.href = url
            } else {
                window.open(url, "_blank")
            }
            window.setTimeout(() => URL.revokeObjectURL(url), 60_000)
        } catch {
            win?.close()
            setError("生成打印稿失败，请重试。")
        }
    }, [token, accountSetId, period])

    /** 导出当前期间的资产负债表（后端按账套准则生成 .xls 两栏版式）。 */
    const exportSheet = useCallback(async () => {
        if (!token || !accountSetId || !period) return
        await downloadReportExport(
            `/api/accountsets/${accountSetId}/reports/export?kind=balance-sheet&year=${period.year}&month=${period.month}`,
            token,
            `资产负债表_${period.year}年${String(period.month).padStart(2, "0")}月.xls`,
        )
    }, [token, accountSetId, period])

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
                                icon={<PrintIcon />}
                                onClick={() => void printSheet()}
                                disabled={!accountSetId || loading || !period}
                            >
                                打印
                            </Button>
                            <Button
                                icon={<DownloadIcon />}
                                onClick={() => void exportSheet()}
                                disabled={!accountSetId || loading}
                            >
                                导出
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
                            <span>{templateTitle}</span>
                            <span>{endingDate}</span>
                            <span>单位：元</span>
                        </>
                    }
                />
            }
            loading={loading && !loaded}
            error={error}
            placeholder={!accountSetId ? "请先选择账套。" : undefined}
            footer={
                loaded && !loading ? (
                    <span className={cn("text-[12.5px]", balanced ? "text-(--muted-foreground)" : "text-(--danger)")}>
                        {balanced ? "资产总计 = 负债和所有者权益总计" : "试算不平衡，请核对数据"}
                    </span>
                ) : undefined
            }
        >
            <Table<SheetRow>
                columns={[
                    ...halfColumns("资产", (r) => r.a, setDrill, isDrillable, standard !== 2),
                    ...halfColumns("负债和所有者权益", (r) => r.b, setDrill, isDrillable, standard !== 2),
                ]}
                dataSource={rows}
                rowKey="id"
                pagination={false}
                scroll={{ x: 900 }}
            />

            {period && (
                <ReportDrilldownDrawer
                    open={drill != null}
                    onClose={() => setDrill(null)}
                    accountSetId={accountSetId}
                    token={token}
                    kind="balance-sheet"
                    year={period.year}
                    month={period.month}
                    line={drill?.line ?? null}
                    title={drill ? `科目明细 · ${drill.label}` : "科目明细"}
                    currentLabel="期末余额"
                    yearToDateLabel="年初余额"
                    onOpenLedger={openSubsidiary}
                />
            )}
        </ReportPageShell>
    )
}
