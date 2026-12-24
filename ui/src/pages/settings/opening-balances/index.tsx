import { useCallback, useEffect, useMemo, useRef, useState } from "react"
import { Alert, Button, Empty, Input, Spin, Table, Tabs } from "antd"
import type { TableColumnsType } from "antd"
import {
    AddIcon,
    CalculatorIcon,
    CheckCircleIcon,
    CloseIcon,
    DownloadIcon,
    RefreshIcon,
    RemoveIcon,
    SaveIcon,
    UploadIcon,
    ErrorTriangleFilledIcon,
} from "tdesign-icons-react";

import { useAuth } from "@/auth/AuthContext"
import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext"
import {
    AssistItemsApi,
    CurrenciesApi,
    type CurrencyDto,
    type OpeningBalanceRowDto,
} from "@/apis-gen"
import { apiConfig, apiErrorMessage } from "@/lib/api-client"
import { fmtAmount } from "@/lib/format"
import { convertForeign } from "@/lib/foreign-currency"
import { cn } from "@/lib/utils"
import { SectionCard } from "@/components/page/section"
import { StatusPill } from "@/components/page/status-pill"
import { NumberField } from "@/components/fields/number-field"
import { AssistCombosModal, type AssistDim, type AssistRefLocal } from "./assist-combos-modal"

/**
 * 说明：本页面读取/提交的「辅助期初明细」字段（isAssistAccounted / assistDims / assistRows、
 * 以及保存请求里的 assistLines / debitAccum / creditAccum）来自后端新增的接口形态。
 * 这些字段尚未在 apis-gen 生成类型中体现，因此此处用本地镜像类型 + 原生 fetch 承载（与发票录入页
 * 绕开未重生成客户端的既有约定一致）。后端接口就绪并重生成 apis-gen 后可切回强类型 AccountsApi。
 */

/** 本币（非外币行）的稳定标识，对应后端 OpeningAssistCombo.LocalCurrencyId。 */
const ZERO_GUID = "00000000-0000-0000-0000-000000000000"

/** 科目类别页签：与「期初」一致（资产/负债/共同/权益/成本/损益）。 */
const CATEGORY_TABS = [
    { value: 1, label: "资产" },
    { value: 2, label: "负债" },
    { value: -1, label: "共同" },
    { value: 3, label: "权益" },
    { value: 4, label: "成本" },
    { value: 5, label: "损益" },
]

const ASSIST_TYPE_LABEL: Record<number, string> = {
    1: "客户", 2: "供应商", 3: "职员", 4: "部门", 5: "项目", 6: "存货", 7: "现金流",
}

/** 科目层级缩进。 */
const LEVEL_INDENT = ["", "pl-4", "pl-8", "pl-12", "pl-16", "pl-20", "pl-24", "pl-28", "pl-32", "pl-36"]
function indentFor(level?: number): string {
    return LEVEL_INDENT[Math.max(0, Math.min(LEVEL_INDENT.length - 1, (level ?? 1) - 1))]
}

type ForeignCell = { amount?: number | null; rate?: number; base?: number | null; convertType?: number }

/** 后端返回的期初科目行（含新增辅助字段）的本地镜像。 */
interface RowExt extends OpeningBalanceRowDto {
    isAssistAccounted?: boolean
    assistDims?: { type: number; isRequired: boolean }[]
    debitAccum?: number | null
    creditAccum?: number | null
    hasUnassigned?: boolean
    assistRows?: AssistRowWire[]
}

interface AssistRowWire {
    id?: string
    comboKey: string
    assists?: { type: number; itemId: string }[]
    currencyId?: string
    foreignAmount?: number
    exchangeRate?: number
    convertType?: number
    openingBalance?: number
    openingQuantity?: number
    debitAccum?: number | null
    creditAccum?: number | null
    yearOpeningBalance?: number | null
    version?: number
}

/** 前端可编辑的辅助明细子行草稿。 */
interface AssistDraft {
    /** 稳定前端键：已落库行用后端 id，新增行用 crypto.randomUUID()。 */
    key: string
    /** 已落库行的主键；undefined 表示本次新增。 */
    id?: string
    comboKey: string
    assists: AssistRefLocal[]
    currencyId: string
    amount: number | null
    quantity: number
    debitAccum: number | null
    /** 累计是否「未知」：true=待补录（后端存 null）；false=按 debitAccum 具体值（含 0）。 */
    debitUnknown: boolean
    creditAccum: number | null
    creditUnknown: boolean
    foreign?: ForeignCell
    version: number
}

const EMPTY_COMBO_KEY = ""

function makeKey(): string {
    return typeof crypto !== "undefined" && crypto.randomUUID ? crypto.randomUUID() : `k-${Math.random().toString(36).slice(2)}`
}

function comboFromAssists(assists: AssistRefLocal[]): string {
    return assists
        .filter((a) => a.itemId)
        .slice()
        .sort((x, y) => x.type - y.type || x.itemId.localeCompare(y.itemId))
        .map((a) => `${a.type}:${a.itemId.replace(/-/g, "").toLowerCase()}`)
        .join(";")
}

/** 年初余额反算：借方＝期初－借累计＋贷累计；贷方＝期初＋借累计－贷累计。任一未知返回 null。 */
function computeYear(direction: number, opening: number, debit: number | null, credit: number | null): number | null {
    if (debit === null || credit === null) return null
    return direction === 1 ? opening - debit + credit : opening + debit - credit
}

export default function OpeningBalancesPage() {
    const { token } = useAuth()
    const accountSetId = useCurrentAccountSetId()

    const [data, setData] = useState<{ rows: RowExt[]; totalDebit?: number; totalCredit?: number; balanced?: boolean } | null>(null)
    const [loading, setLoading] = useState(false)
    const [saving, setSaving] = useState(false)
    const [error, setError] = useState<string | null>(null)
    const [savedTip, setSavedTip] = useState(false)
    const [checkMessage, setCheckMessage] = useState<string | null>(null)
    const importInputRef = useRef<HTMLInputElement>(null)
    const [importing, setImporting] = useState(false)

    const [activeCategory, setActiveCategory] = useState(1)
    const [currencies, setCurrencies] = useState<CurrencyDto[]>([])
    /** 关键词搜索：命中科目名/编码或子行档案名时带出并自动展开。 */
    const [keyword, setKeyword] = useState("")

    /** 普通科目：accountId -> 期初余额 / 数量 / 外币。 */
    const [edits, setEdits] = useState<Record<string, number>>({})
    const [qtyEdits, setQtyEdits] = useState<Record<string, number>>({})
    const [foreignEdits, setForeignEdits] = useState<Record<string, Record<string, ForeignCell>>>({})
    const [accumEdits, setAccumEdits] = useState<Record<string, { debit?: number | null; credit?: number | null }>>({})

    /** 辅助科目草稿：accountId -> 子行列表（权威集合）。仅在用户展开/编辑/增删后置入。 */
    const [assistDraft, setAssistDraft] = useState<Record<string, AssistDraft[]>>({})
    /** 旧余额拆分模式：accountId -> 原始待分配总额。仅当科目当前只有空组合承接行时记录；
     *  此模式下「未录入辅助核算」行是只读残差（原额 − 已分配），科目总额固定＝原额，避免重复累计（P0）。 */
    const [legacyTotals, setLegacyTotals] = useState<Record<string, number>>({})
    /** 用户真正改动过的辅助科目（区别于加载时的 seed 预置），只有被标记的才参与提交/脏标记。 */
    const [assistTouched, setAssistTouched] = useState<Record<string, true>>({})
    /** 弹窗：当前编辑辅助组合的科目行。 */
    const [comboModalAccount, setComboModalAccount] = useState<RowExt | null>(null)
    /** 受控展开的行键。 */
    const [expandedKeys, setExpandedKeys] = useState<string[]>([])

    // —— 数据加载 —— //
    const applyDto = useCallback((dto: any) => {
        const rows: RowExt[] = dto?.rows ?? []
        setData({ rows, totalDebit: dto?.totalDebit, totalCredit: dto?.totalCredit, balanced: dto?.balanced })
        setEdits({})
        setQtyEdits({})
        setForeignEdits({})
        setAccumEdits({})
        // 预置所有辅助科目的草稿，展开/编辑/删除均直接读写它。
        const seeded: Record<string, AssistDraft[]> = {}
        const legacy: Record<string, number> = {}
        for (const row of rows) {
            if (!row.isLeaf || !row.isAssistAccounted || !row.accountId) continue
            const wires = row.assistRows ?? []
            seeded[row.accountId] = wires.map((a) => ({
                key: a.id && a.id !== ZERO_GUID ? a.id : makeKey(),
                id: a.id && a.id !== ZERO_GUID ? a.id : undefined,
                comboKey: a.comboKey ?? "",
                assists: a.assists ?? [],
                currencyId: a.currencyId || ZERO_GUID,
                amount: a.openingBalance ?? 0,
                quantity: a.openingQuantity ?? 0,
                debitAccum: a.debitAccum ?? null,
                debitUnknown: a.debitAccum == null,
                creditAccum: a.creditAccum ?? null,
                creditUnknown: a.creditAccum == null,
                foreign: a.foreignAmount ? { amount: a.foreignAmount, rate: a.exchangeRate, base: a.openingBalance, convertType: a.convertType } : undefined,
                version: a.version ?? 0,
            }))
            // 拆分模式：科目有既存期初（不论是否已部分分配）时记录待分配总额，未分配行＝原额−已分配（只读），
            // 只有当已分配＝原额（残差为 0）才退出拆分、转入正常录入。修复「重新打开后继续分配仍虚增总额」（P0）。
            if ((row.openingBalance ?? 0) !== 0) legacy[row.accountId] = row.openingBalance ?? 0
        }
        setAssistDraft(seeded)
        setLegacyTotals(legacy)
        setAssistTouched({})
    }, [])

    const load = useCallback(async () => {
        if (!accountSetId) return
        setLoading(true)
        setError(null)
        try {
            const res = await fetch(`/api/accountsets/${accountSetId}/Accounts/opening-balances`, {
                headers: { Authorization: `Bearer ${token}` },
            })
            if (!res.ok) {
                setError(await apiErrorMessage(res, "加载期初余额失败，请重试。"))
                return
            }
            applyDto(await res.json())
        } catch (err) {
            setError(await apiErrorMessage(err, "加载期初余额失败，请重试。"))
        } finally {
            setLoading(false)
        }
    }, [token, accountSetId, applyDto])

    useEffect(() => { void load() }, [load])

    useEffect(() => {
        if (!accountSetId) return
        let cancelled = false
        new CurrenciesApi(apiConfig(token))
            .accountsetsAccountSetIdCurrenciesGet({ accountSetId })
            .then((list) => { if (!cancelled) setCurrencies((list ?? []).filter((c) => !c.isBase)) })
            .catch(() => { if (!cancelled) setError("币别档案加载失败，请刷新后重试。") })
        return () => { cancelled = true }
    }, [token, accountSetId])

    // —— 辅助子行：草稿已在加载时按回显预置 —— //
    const draftOf = useCallback((row: RowExt): AssistDraft[] => assistDraft[row.accountId!] ?? [], [assistDraft])

    // 已分配（非空组合）金额合计（按方向为正）。
    const allocatedSum = useCallback(
        (list: AssistDraft[]) => list.filter((d) => d.comboKey !== EMPTY_COMBO_KEY)
            .reduce((s, d) => s + (d.amount ?? 0), 0),
        [])
    // 拆分模式下的「未录入辅助核算」残差 = 原额 − 已分配；非拆分模式返回 null（该行按草稿独立值）。
    const residualOf = useCallback(
        (id: string, list: AssistDraft[]) => (legacyTotals[id] !== undefined ? legacyTotals[id] - allocatedSum(list) : null),
        [legacyTotals, allocatedSum])
    // 拆分是否「进行中」：有原额且尚未分配完（残差非零）。分配完即退出锁定，转入正常录入。
    const isSplitting = useCallback(
        (id: string, list: AssistDraft[]) => legacyTotals[id] !== undefined && Math.abs(legacyTotals[id] - allocatedSum(list)) >= 0.005,
        [legacyTotals, allocatedSum])

    const patchAssist = useCallback((accountId: string, key: string, patch: Partial<AssistDraft>) => {
        setAssistTouched((prev) => (prev[accountId] ? prev : { ...prev, [accountId]: true }))
        setAssistDraft((prev) => {
            const list = prev[accountId] ?? []
            return { ...prev, [accountId]: list.map((r) => (r.key === key ? { ...r, ...patch } : r)) }
        })
        setSavedTip(false)
    }, [])

    const removeAssist = useCallback((accountId: string, target: AssistDraft) => {
        // 金额/数量/外币非零，或累计有非零值时才拦截；累计清零（0 或未知）即视为可删（P1）。
        const guarded = !!target.amount || !!target.quantity
            || !!(target.debitAccum && target.debitAccum !== 0)
            || !!(target.creditAccum && target.creditAccum !== 0)
            || !!target.foreign?.amount
        if (guarded) {
            setError("含金额、累计、数量或外币的明细行不能直接删除，请先清空其数值。")
            return
        }
        setAssistTouched((prev) => (prev[accountId] ? prev : { ...prev, [accountId]: true }))
        const list = (assistDraft[accountId] ?? []).filter((r) => r.key !== target.key)
        setAssistDraft((prev) => ({ ...prev, [accountId]: list }))
        setSavedTip(false)
    }, [assistDraft])

    /** 打开「＋」弹窗。 */
    const openComboModal = useCallback((row: RowExt) => {
        setComboModalAccount(row)
    }, [])

    /** 弹窗保存：以弹窗返回的本币组合集合为准「增/删」，保留既有数值与外币行、未分配行（含删除保护）。 */
    const onCombosApplied = useCallback((row: RowExt, combos: { assists: AssistRefLocal[]; currencyId: string }[]) => {
        const cur = draftOf(row)
        const comboOf = (a: AssistRefLocal[]) => comboFromAssists(a)
        const wanted = new Set(combos.map((c) => comboOf(c.assists)))

        // 删除保护：弹窗里被移除、但草稿中本币行仍有数据（金额/累计/数量/外币）的，禁止静默删除，整体拒绝。
        const blocked = cur.filter((d) => d.comboKey !== EMPTY_COMBO_KEY && (d.currencyId || ZERO_GUID) === ZERO_GUID
            && !wanted.has(comboOf(d.assists))
            && (d.amount || d.quantity || !d.debitUnknown || !d.creditUnknown || d.foreign?.amount))
        if (blocked.length > 0) {
            setError("弹窗中删除的辅助明细仍有金额/累计/数量，请先在主表清空后再删除。")
            return
        }

        const existingKeys = new Set(cur.map((d) => comboOf(d.assists) + "|" + (d.currencyId || ZERO_GUID)))
        const kept = cur.filter((d) =>
            d.comboKey === EMPTY_COMBO_KEY // 未分配行始终保留
            || (d.currencyId || ZERO_GUID) !== ZERO_GUID // 外币行弹窗不管理，保留
            || wanted.has(comboOf(d.assists))) // 本币：保留仍在集合内的
        const added: AssistDraft[] = []
        for (const c of combos) {
            const k = comboOf(c.assists) + "|" + (c.currencyId || ZERO_GUID)
            if (existingKeys.has(k)) continue
            existingKeys.add(k)
            added.push({
                key: makeKey(), comboKey: comboOf(c.assists), assists: c.assists,
                currencyId: c.currencyId || ZERO_GUID, amount: null, quantity: 0,
                debitAccum: null, debitUnknown: true, creditAccum: null, creditUnknown: true, version: 0,
            })
        }
        const next = [...kept, ...added]
        setAssistDraft((prev) => ({ ...prev, [row.accountId!]: next }))
        setAssistTouched((prev) => (prev[row.accountId!] ? prev : { ...prev, [row.accountId!]: true }))
        setExpandedKeys((prev) => (prev.includes(row.accountId!) ? prev : [...prev, row.accountId!]))
        setComboModalAccount(null)
        setSavedTip(false)
    }, [draftOf])

    // —— 试算：以末级科目有效期初按方向汇总 —— //
    const effectiveBase = useCallback((row: RowExt): number => {
        if (row.isAssistAccounted) {
            const id = row.accountId!
            const list = draftOf(row)
            // 拆分进行中：总额锁定为原额（残差自动补位），避免继续分配使总额虚增。
            if (isSplitting(id, list)) return legacyTotals[id]
            return list.reduce((s, d) => s + (d.amount ?? 0), 0)
        }
        // 普通外币：仅当有外币明细或本轮编辑过外币时才按折算合计；否则保留本币期初（显示=保存，修 P0-2）。
        const ids = row.currencyIds ?? []
        const hasCur = row.isLeaf && ids.length > 0
        const id = row.accountId ?? ""
        const hasForeignData = hasCur && ((row.foreignBalances?.length ?? 0) > 0 || id in foreignEdits)
        if (hasForeignData) {
            let base = 0
            for (const cid of ids) {
                const e = foreignEdits[id]?.[cid]
                const saved = row.foreignBalances?.find((f) => f.currencyId === cid)
                const amount = e?.amount !== undefined ? e.amount : saved?.foreignAmount
                const rate = e?.rate ?? saved?.exchangeRate ?? 0
                const convertType = saved?.convertType ?? 1
                if (amount) base += convertForeign(amount, rate, convertType)
            }
            return Math.round(base * 100) / 100
        }
        return (row.accountId ? edits[row.accountId] : undefined) ?? row.openingBalance ?? 0
    }, [draftOf, legacyTotals, foreignEdits, edits, isSplitting])

    // —— 普通外币科目：原币 + 汇率编辑，折合本币按口径推导（辅助子行本期按本币录入，见文件头说明）—— //
    const resolveForeignCell = useCallback((row: RowExt, currencyId: string) => {
        const edit = row.accountId ? foreignEdits[row.accountId]?.[currencyId] : undefined
        const saved = row.foreignBalances?.find((f) => f.currencyId === currencyId)
        const currency = currencies.find((c) => c.id === currencyId)
        const rate = edit?.rate ?? saved?.exchangeRate ?? currency?.rate ?? 0
        const convertType = currency?.convertType ?? saved?.convertType ?? 1
        const amount = edit && edit.amount !== undefined ? edit.amount : saved?.foreignAmount ?? undefined
        const base = edit?.base !== undefined ? edit.base : amount != null ? convertForeign(amount, rate, convertType) : undefined
        return { amount, rate, convertType, base }
    }, [foreignEdits, currencies])

    const setForeign = useCallback((accountId: string, currencyId: string, patch: ForeignCell) => {
        setForeignEdits((prev) => ({ ...prev, [accountId]: { ...prev[accountId], [currencyId]: { ...prev[accountId]?.[currencyId], ...patch } } }))
        setSavedTip(false)
    }, [])

    const applyForeign = useCallback((row: RowExt, currencyId: string, edited: "foreign" | "rate", value: number | null) => {
        if (!row.accountId) return
        const cell = resolveForeignCell(row, currencyId)
        const amount = edited === "foreign" ? value : cell.amount ?? null
        const rate = edited === "rate" ? value ?? 0 : cell.rate
        const base = amount != null ? convertForeign(amount, rate, cell.convertType) : null
        setForeign(row.accountId, currencyId, { amount, rate, base })
    }, [resolveForeignCell, setForeign])

    const totals = useMemo(() => {
        let debit = 0
        let credit = 0
        let accumDebit = 0
        let accumCredit = 0
        let unassigned = 0
        for (const row of data?.rows ?? []) {
            if (!row.isLeaf || !row.accountId) continue
            const value = effectiveBase(row)
            const net = row.direction === 1 ? value : -value
            if (net > 0) debit += net
            else credit += -net
            // 累计借贷合计（辅助取草稿，普通取编辑/回显值）
            if (row.isAssistAccounted) {
                const list = draftOf(row)
                if (list.some((d) => d.debitUnknown || d.creditUnknown) && !assistTouched[row.accountId]) {
                    // 未展开/未编辑：后端已给出科目级累计
                    accumDebit += row.debitAccum ?? 0
                    accumCredit += row.creditAccum ?? 0
                } else {
                    for (const d of list) { if (!d.debitUnknown) accumDebit += d.debitAccum ?? 0; if (!d.creditUnknown) accumCredit += d.creditAccum ?? 0 }
                }
                if (isSplitting(row.accountId, list) || row.hasUnassigned) unassigned += 1
            } else {
                const acc = accumEdits[row.accountId]
                accumDebit += (acc && acc.debit !== undefined ? acc.debit : row.debitAccum) ?? 0
                accumCredit += (acc && acc.credit !== undefined ? acc.credit : row.creditAccum) ?? 0
            }
        }
        return { debit, credit, accumDebit, accumCredit, unassigned, balanced: Math.abs(debit - credit) < 0.005 }
    }, [data, effectiveBase, draftOf, accumEdits, assistTouched, isSplitting])

    // —— 树数据：辅助科目行挂子行 —— //
    interface UiAssist extends AssistDraft { kind: "assist"; /** 所属科目 accountId（父行） */ aid: string; parentCode: string; parentName: string; /** 非空组合的展示序号（未分配为 0） */ seq: number; direction: number; qtyAccounted: boolean; unit?: string; label: string }
    interface UiAccount extends RowExt { kind: "account"; children?: UiAssist[] }
    type UiRow = UiAccount | UiAssist

    const treeData = useMemo(() => {
        const out: UiAccount[] = []
        for (const row of data?.rows ?? []) {
            if ((row.category ?? 1) !== activeCategory) continue
            if (row.isLeaf && row.isAssistAccounted) {
                const drafts = draftOf(row)
                let seq = 0
                const children: UiAssist[] = drafts.map((d) => {
                    const isEmpty = comboFromAssists(d.assists) === EMPTY_COMBO_KEY
                    if (!isEmpty) seq += 1
                    return {
                        ...d, kind: "assist" as const, aid: row.accountId!, parentCode: row.code ?? "", parentName: row.name ?? "",
                        seq, direction: row.direction ?? 1, qtyAccounted: !!row.isQuantityAccounted, unit: row.unit ?? undefined,
                        label: isEmpty ? "未录入辅助核算" : d.assists.map((a) => ASSIST_TYPE_LABEL[a.type]).join(" / "),
                    }
                })
                // 拆分进行中（残差非零）→ 待分配；否则用后端回传值。
                const liveUnassigned = isSplitting(row.accountId!, drafts) || !!row.hasUnassigned
                out.push({ ...row, kind: "account", children, hasUnassigned: liveUnassigned })
            } else {
                out.push({ ...row, kind: "account" })
            }
        }
        return out
    }, [data, activeCategory, draftOf, legacyTotals, residualOf])

    // 异步补齐子行档案名：加载所有维度档案后回填 label（避免逐行请求）。
    const [itemNames, setItemNames] = useState<Record<string, string>>({})
    useEffect(() => {
        if (!accountSetId) return
        const dims = new Set<number>()
        for (const row of data?.rows ?? []) for (const d of row.assistDims ?? []) dims.add(d.type)
        if (dims.size === 0) return
        let cancelled = false
        const api = new AssistItemsApi(apiConfig(token))
        Promise.all([...dims].map(async (t) => api.accountsetsAccountSetIdAssistItemsGet({ accountSetId, type: t as any })))
            .then((lists) => {
                if (cancelled) return
                const names: Record<string, string> = {}
                for (const list of lists) for (const it of list ?? []) if (it.id) names[it.id] = it.name || it.code || it.id
                setItemNames(names)
            })
            .catch(() => { /* 名称仅展示，失败时回退到维度名 */ })
        return () => { cancelled = true }
    }, [accountSetId, data, token])

    // 名字到位后，重算含档案名的子行标签（科目名_档案名 / 未录入辅助核算）。
    const treeDataLabeled = useMemo(() => {
        const relabel = (list: UiAccount[]): UiAccount[] => list.map((r) => r.children
            ? {
                ...r,
                children: r.children.map((c) => c.assists.length === 0
                    ? { ...c, label: "未录入辅助核算" }
                    : { ...c, label: c.assists.map((a) => itemNames[a.itemId] ?? ASSIST_TYPE_LABEL[a.type]).join(" / ") }),
            }
            : r)
        return relabel(treeData)
    }, [treeData, itemNames])

    // 关键词过滤：命中科目名/编码则整行保留；仅命中子行档案名则带出该科目并只留命中子行。
    const displayRows = useMemo(() => {
        const kw = keyword.trim().toLowerCase()
        if (!kw) return treeDataLabeled
        const out: UiAccount[] = []
        for (const r of treeDataLabeled) {
            const selfHit = ((r.name ?? "") + " " + (r.code ?? "")).toLowerCase().includes(kw)
            if (selfHit) { out.push(r); continue }
            const kids = (r.children ?? []).filter((c) => c.label.toLowerCase().includes(kw))
            if (kids.length > 0) out.push({ ...r, children: kids })
        }
        return out
    }, [treeDataLabeled, keyword])

    // 搜索时自动展开命中科目；另提供「展开/收起所有层次」。
    useEffect(() => {
        if (!keyword.trim()) return
        setExpandedKeys(displayRows.filter((r) => r.children && r.children.length > 0).map((r) => r.accountId!))
    }, [keyword, displayRows])

    const expandAll = useCallback(() => {
        setExpandedKeys((data?.rows ?? [])
            .filter((r) => r.isLeaf && r.isAssistAccounted && r.accountId && (draftOf(r).length > 0))
            .map((r) => r.accountId!))
    }, [data, draftOf])

    // —— 保存 —— //
    const dirty =
        Object.keys(edits).length > 0 || Object.keys(qtyEdits).length > 0 || Object.keys(foreignEdits).length > 0
        || Object.keys(accumEdits).length > 0 || Object.keys(assistTouched).length > 0

    async function save() {
        if (!accountSetId || !dirty) return
        setSaving(true)
        setError(null)
        setSavedTip(false)
        try {
            const items: any[] = []
            for (const row of data?.rows ?? []) {
                const id = row.accountId
                if (!id) continue
                if (row.isLeaf && row.isAssistAccounted) {
                    if (!assistTouched[id]) continue // 未改动不提交，保留原额（P1）
                    const list = assistDraft[id]
                    const splitting = isSplitting(id, list)
                    const residual = splitting ? residualOf(id, list) : null
                    const lines = list.map((d) => {
                        const isResidualRow = d.comboKey === EMPTY_COMBO_KEY && residual !== null
                        return {
                            id: d.id ?? null,
                            currencyId: d.currencyId || ZERO_GUID,
                            assists: d.assists.filter((a) => a.itemId).map((a) => ({ type: a.type, itemId: a.itemId })),
                            amount: isResidualRow ? residual : d.amount ?? 0,
                            quantity: d.quantity ?? 0,
                            debitAccum: d.debitUnknown ? null : d.debitAccum ?? 0,
                            creditAccum: d.creditUnknown ? null : d.creditAccum ?? 0,
                            foreignAmount: d.foreign?.amount ?? null,
                            exchangeRate: d.foreign?.rate ?? null,
                            convertType: d.foreign?.amount ? (d.foreign.convertType ?? 1) : null,
                            expectedVersion: d.id ? d.version : null,
                        }
                    })
                    items.push({ accountId: id, amount: 0, quantity: 0, assistLines: lines })
                    continue
                }
                if (!row.isLeaf) continue
                const dirtyNormal = id in edits || id in qtyEdits || id in foreignEdits || id in accumEdits
                if (!dirtyNormal) continue // 未改动的普通科目不提交，避免误清零/清累计
                const foreign = row.foreignBalances ?? []
                const hasCur = (row.currencyIds?.length ?? 0) > 0
                const acc = accumEdits[id]
                const item: any = { accountId: id, quantity: row.isQuantityAccounted ? (qtyEdits[id] ?? row.openingQuantity ?? 0) : 0 }
                if (hasCur && (id in foreignEdits || foreign.length > 0)) {
                    // 用户实际编辑过外币（或已有外币明细）才按各币折算；否则不动，避免把已有本币期初清成 0。
                    let base = 0
                    const fb = (row.currencyIds ?? []).map((cid) => {
                        const e = foreignEdits[id]?.[cid]
                        const saved = foreign.find((f) => f.currencyId === cid)
                        const amount = e?.amount !== undefined ? e.amount : saved?.foreignAmount
                        const rate = e?.rate ?? saved?.exchangeRate ?? 0
                        const convertType = saved?.convertType ?? 1
                        if (amount) { base += convertForeign(amount, rate, convertType); return { currencyId: cid, foreignAmount: amount, exchangeRate: rate, convertType } }
                        return null
                    }).filter(Boolean)
                    item.amount = Math.round(base * 100) / 100
                    item.foreignBalances = fb
                } else {
                    item.amount = edits[id] ?? row.openingBalance ?? 0
                }
                // 累计：编辑过取编辑值（含显式 null=待补录），未编辑回填当前值，避免单边编辑把另一边清成 null（P0）。
                item.debitAccum = acc && acc.debit !== undefined ? acc.debit : row.debitAccum ?? null
                item.creditAccum = acc && acc.credit !== undefined ? acc.credit : row.creditAccum ?? null
                items.push(item)
            }
            const res = await fetch(`/api/accountsets/${accountSetId}/Accounts/opening-balances`, {
                method: "PUT",
                headers: { Authorization: `Bearer ${token}`, "Content-Type": "application/json" },
                body: JSON.stringify({ items }),
            })
            if (!res.ok) {
                setError(await apiErrorMessage(res, "保存期初余额失败，请重试。"))
                return
            }
            applyDto(await res.json())
            setSavedTip(true)
        } catch (err) {
            setError(await apiErrorMessage(err, "保存期初余额失败，请重试。"))
        } finally {
            setSaving(false)
        }
    }

    const exportTemplate = useCallback(async () => {
        if (!token || !accountSetId) return
        const res = await fetch(`/api/accountsets/${accountSetId}/Accounts/opening-balances/template`, { headers: { Authorization: `Bearer ${token}` } })
        if (!res.ok) return
        const url = URL.createObjectURL(await res.blob())
        const a = document.createElement("a")
        a.href = url; a.download = "期初余额导入模板.xlsx"; document.body.appendChild(a); a.click(); a.remove()
        URL.revokeObjectURL(url)
    }, [token, accountSetId])

    const importFile = useCallback(async (file: File | null) => {
        if (!file || !token || !accountSetId) return
        setImporting(true)
        try {
            const body = new FormData(); body.append("file", file)
            const res = await fetch(`/api/accountsets/${accountSetId}/Accounts/opening-balances/import`, { method: "POST", headers: { Authorization: `Bearer ${token}` }, body })
            if (!res.ok) setError(await apiErrorMessage(res, "导入失败，请检查模板格式。"))
            else { await load(); setSavedTip(true) }
        } finally {
            setImporting(false)
            if (importInputRef.current) importInputRef.current.value = ""
        }
    }, [token, accountSetId, load])

    // —— 列定义（account / assist 两种节点共用列）—— //
    const columns: TableColumnsType<UiRow> = useMemo(() => {
        const renderOpening = (_: unknown, row: UiRow) => {
            if (row.kind === "assist") {
                if (row.comboKey === EMPTY_COMBO_KEY && isSplitting(row.aid, draftOf({ accountId: row.aid } as RowExt))) {
                    // 拆分进行中：未分配为只读残差（原额 − 已分配）。
                    const residual = residualOf(row.aid, draftOf({ accountId: row.aid } as RowExt)) ?? 0
                    return <span className="tabular-nums text-(--muted-foreground)" title="拆分期间自动承接，全部确认后转正常录入">{fmtAmount(residual)}</span>
                }
                return <NumberField className="w-40" precision={2} value={row.amount ?? undefined} placeholder="0.00"
                    onChange={(v) => patchAssist(row.aid, row.key, { amount: v ?? null })} />
            }
            if (!row.isLeaf || !row.accountId) return <span className="text-(--muted-foreground)">{fmtAmount(row.openingBalance)}</span>
            if (row.isAssistAccounted) return <span className="tabular-nums text-(--muted-foreground)">{fmtAmount(effectiveBase(row))}</span>
            if ((row.currencyIds?.length ?? 0) > 0) return <span className="tabular-nums text-(--muted-foreground)">{fmtAmount(effectiveBase(row))}</span>
            return <NumberField className="w-40" precision={2} value={edits[row.accountId] ?? row.openingBalance ?? 0}
                onChange={(v) => { setEdits((p) => ({ ...p, [row.accountId!]: v ?? 0 })); setSavedTip(false) }} />
        }
        const renderForeign = (_: unknown, row: UiRow) => {
            if (row.kind === "assist") return <span className="text-(--muted-foreground)">—</span>
            const ids = row.currencyIds ?? []
            if (!row.isLeaf || !row.accountId || ids.length === 0) return <span className="text-(--muted-foreground)">—</span>
            return (
                <div className="flex flex-col gap-1.5">
                    {ids.map((cid) => {
                        const cell = resolveForeignCell(row, cid)
                        const currency = currencies.find((c) => c.id === cid)
                        if (!currency) return <span key={cid}>币别档案不可用，请刷新</span>
                        const label = currency.name || currency.code
                        return (
                            <div key={cid} className="flex flex-wrap items-center gap-1.5">
                                <span className="w-16 truncate text-[12px] text-(--muted-foreground)" title={label}>{label}</span>
                                <NumberField className="w-28" precision={2} value={cell.amount ?? 0} onChange={(v) => applyForeign(row, cid, "foreign", v ?? null)} />
                                <span>{cell.convertType === 2 ? "÷" : "×"}</span>
                                <NumberField className="w-24" precision={8} value={cell.rate} onChange={(v) => applyForeign(row, cid, "rate", v ?? null)} />
                                <span className="text-[12px] text-(--muted-foreground)">=</span>
                                <span className="tabular-nums text-[12px]">{fmtAmount(cell.base ?? 0)}</span>
                            </div>
                        )
                    })}
                </div>
            )
        }
        const renderQuantity = (_: unknown, row: UiRow) => {
            if (row.kind === "assist") {
                if (!row.qtyAccounted) return <span className="text-(--muted-foreground)">—</span>
                return (
                    <div className="flex items-center justify-end gap-1">
                        <NumberField className="w-28" precision={4} value={row.quantity ?? 0}
                            onChange={(v) => patchAssist(row.aid, row.key, { quantity: v ?? 0 })} />
                        {row.unit ? <span className="text-[12px] text-(--muted-foreground)">{row.unit}</span> : null}
                    </div>
                )
            }
            if (!row.isQuantityAccounted || !row.isLeaf || !row.accountId) {
                return row.isQuantityAccounted && !row.isLeaf
                    ? <span className="text-(--muted-foreground)">{row.openingQuantity ?? ""}</span>
                    : <span className="text-(--muted-foreground)">—</span>
            }
            if (row.isAssistAccounted) return <span className="tabular-nums text-(--muted-foreground)">{draftOf(row).reduce((s, d) => s + (d.quantity ?? 0), 0)}</span>
            const id = row.accountId
            return (
                <div className="flex items-center justify-end gap-1">
                    <NumberField className="w-28" precision={4} value={qtyEdits[id] ?? row.openingQuantity ?? 0}
                        onChange={(v) => { setQtyEdits((p) => ({ ...p, [id]: v ?? 0 })); setSavedTip(false) }} />
                    {row.unit ? <span className="text-[12px] text-(--muted-foreground)">{row.unit}</span> : null}
                </div>
            )
        }
        const renderDebitAccum = (_: unknown, row: UiRow) => {
            if (row.kind === "assist") {
                return row.debitUnknown
                    ? <NumberField className="w-32" precision={2} placeholder="待补录" value={undefined}
                        onChange={(v) => patchAssist(row.aid, row.key, { debitAccum: v ?? 0, debitUnknown: false })} />
                    : <NumberField className="w-32" precision={2} value={row.debitAccum ?? 0}
                        onChange={(v) => patchAssist(row.aid, row.key, { debitAccum: v ?? 0 })} />
            }
            if (!row.isLeaf) return <span className="text-(--muted-foreground)">—</span>
            if (row.isAssistAccounted) return <span className="tabular-nums text-(--muted-foreground)">—</span>
            const cur = accumEdits[row.accountId!]?.debit ?? row.debitAccum
            return <NumberField className="w-32" precision={2} placeholder="待补录" value={cur ?? undefined}
                onChange={(v) => { setAccumEdits((p) => ({ ...p, [row.accountId!]: { ...p[row.accountId!], debit: v ?? null } })); setSavedTip(false) }} />
        }
        const renderCreditAccum = (_: unknown, row: UiRow) => {
            if (row.kind === "assist") {
                return row.creditUnknown
                    ? <NumberField className="w-32" precision={2} placeholder="待补录" value={undefined}
                        onChange={(v) => patchAssist(row.aid, row.key, { creditAccum: v ?? 0, creditUnknown: false })} />
                    : <NumberField className="w-32" precision={2} value={row.creditAccum ?? 0}
                        onChange={(v) => patchAssist(row.aid, row.key, { creditAccum: v ?? 0 })} />
            }
            if (!row.isLeaf) return <span className="text-(--muted-foreground)">—</span>
            if (row.isAssistAccounted) return <span className="tabular-nums text-(--muted-foreground)">—</span>
            const cur = accumEdits[row.accountId!]?.credit ?? row.creditAccum
            return <NumberField className="w-32" precision={2} placeholder="待补录" value={cur ?? undefined}
                onChange={(v) => { setAccumEdits((p) => ({ ...p, [row.accountId!]: { ...p[row.accountId!], credit: v ?? null } })); setSavedTip(false) }} />
        }
        const renderYear = (_: unknown, row: UiRow) => {
            if (row.kind === "assist") {
                const splitting = row.comboKey === EMPTY_COMBO_KEY && isSplitting(row.aid, draftOf({ accountId: row.aid } as RowExt))
                const amt = splitting ? (residualOf(row.aid, draftOf({ accountId: row.aid } as RowExt)) ?? 0) : (row.amount ?? 0)
                const y = computeYear(row.direction, amt, row.debitUnknown ? null : row.debitAccum ?? 0, row.creditUnknown ? null : row.creditAccum ?? 0)
                return y === null ? <span className="text-(--muted-foreground)">待补录</span> : <span className="tabular-nums">{fmtAmount(y)}</span>
            }
            if (row.isLeaf && row.isAssistAccounted) {
                const list = draftOf(row)
                const opening = isSplitting(row.accountId!, list) ? legacyTotals[row.accountId!] : list.reduce((s, d) => s + (d.amount ?? 0), 0)
                const anyUnknown = list.length === 0 || list.some((d) => d.debitUnknown || d.creditUnknown)
                const dsum = anyUnknown ? null : list.reduce((s, d) => s + (d.debitAccum ?? 0), 0)
                const csum = anyUnknown ? null : list.reduce((s, d) => s + (d.creditAccum ?? 0), 0)
                const y = computeYear(row.direction ?? 1, opening, dsum, csum)
                return y === null ? <span className="text-(--muted-foreground)">待补录</span> : <span className="tabular-nums">{fmtAmount(y)}</span>
            }
            if (row.isLeaf) {
                const acc = accumEdits[row.accountId!]
                const d = acc && "debit" in acc ? acc.debit ?? null : row.debitAccum ?? null
                const c = acc && "credit" in acc ? acc.credit ?? null : row.creditAccum ?? null
                const base = edits[row.accountId!] ?? row.openingBalance ?? 0
                const y = computeYear(row.direction ?? 1, base, d, c)
                return y === null ? <span className="text-(--muted-foreground)">待补录</span> : <span className="tabular-nums">{fmtAmount(y)}</span>
            }
            return <span className="tabular-nums">{fmtAmount(row.yearOpeningBalance)}</span>
        }
        return [
            {
                title: "科目编码", dataIndex: "code", className: "whitespace-nowrap",
                render: (_, row: UiRow) => row.kind === "assist"
                    ? <span className="pl-8 text-(--muted-foreground) tabular-nums">{row.parentCode}_{row.seq === 0 ? "" : String(row.seq).padStart(3, "0")}</span>
                    : <span className={indentFor(row.level)}>{row.code}</span>,
            },
            {
                title: "科目名称", dataIndex: "name",
                render: (_, row: UiRow) => row.kind === "assist"
                    ? (
                        <div className="flex items-center gap-2">
                            <span className="truncate" title={`${row.parentName}_${row.label}`}>{row.parentName}_{row.label}</span>
                            <button type="button" title="删除明细" className="text-(--muted-foreground) hover:text-(--danger)"
                                onClick={() => removeAssist(row.aid, row)}>
                                <RemoveIcon />
                            </button>
                        </div>
                    )
                    : (
                        <div className={cn("flex items-center gap-2 truncate", !row.isLeaf && "font-medium")}>
                            <span className="truncate">{row.name}</span>
                            {row.isLeaf && row.isAssistAccounted ? (
                                <button type="button" title="增加明细" className="text-(--primary) hover:opacity-80" onClick={() => openComboModal(row)}>
                                    <AddIcon />
                                </button>
                            ) : null}
                            {row.hasUnassigned ? <StatusPill tone="amber">待分配</StatusPill> : null}
                        </div>
                    ),
            },
            {
                title: "方向", dataIndex: "direction", align: "center",
                render: (_, row: UiRow) => <StatusPill tone={row.direction === 1 ? "blue" : "purple"}>{row.direction === 1 ? "借" : "贷"}</StatusPill>,
            },
            { title: "期初余额", dataIndex: "openingBalance", align: "right", render: renderOpening },
            { title: "币别 / 原币 / 汇率 / 折合本币", dataIndex: "currencyIds", render: renderForeign },
            { title: "期初数量", dataIndex: "openingQuantity", align: "right", render: renderQuantity },
            { title: "借方累计", dataIndex: "debitAccum", align: "right", render: renderDebitAccum },
            { title: "贷方累计", dataIndex: "creditAccum", align: "right", render: renderCreditAccum },
            { title: "年初余额", dataIndex: "yearOpeningBalance", align: "right", render: renderYear },
        ]
    }, [edits, qtyEdits, accumEdits, effectiveBase, draftOf, patchAssist, removeAssist, openComboModal, resolveForeignCell, applyForeign, currencies, isSplitting, residualOf, legacyTotals])

    const trialTip = useMemo(() => {
        const parts: string[] = []
        parts.push(totals.balanced
            ? `期初试算平衡：借 ${fmtAmount(totals.debit, true)}＝贷 ${fmtAmount(totals.credit, true)}`
            : `期初不平衡：借 ${fmtAmount(totals.debit, true)}，贷 ${fmtAmount(totals.credit, true)}，差 ${fmtAmount(Math.abs(totals.debit - totals.credit))}`)
        if (Math.abs(totals.accumDebit - totals.accumCredit) >= 0.005) {
            parts.push(`累计借贷差 ${fmtAmount(Math.abs(totals.accumDebit - totals.accumCredit))}`)
        }
        if (totals.unassigned > 0) parts.push(`${totals.unassigned} 个科目存在待分配辅助余额`)
        return parts.join("；") + "。"
    }, [totals])

    return (
        <div className="flex w-full flex-col gap-5">
            {error && <Alert type="error" showIcon title={error} closable onClose={() => setError(null)} />}

            {savedTip && !dirty && (
                <Alert type="success" showIcon title="期初余额已保存。"
                    action={<Button type="text" title="关闭" icon={<CloseIcon />} onClick={() => setSavedTip(false)} />} />
            )}

            <SectionCard
                bodyClassName="flex flex-col gap-4"
                action={
                    <div className="flex flex-wrap items-center justify-end gap-2">
                        <Input.Search allowClear placeholder="搜索科目 / 辅助档案" className="w-56" value={keyword}
                            onChange={(e) => setKeyword(e.target.value)} onSearch={(v) => setKeyword(v)} />
                        <Button onClick={expandAll}>展开所有层次</Button>
                        <Button icon={<DownloadIcon />} onClick={() => void exportTemplate()} disabled={!accountSetId}>导出</Button>
                        <Button icon={<UploadIcon />} onClick={() => importInputRef.current?.click()} disabled={!accountSetId || importing}>导入</Button>
                        <Button icon={<CalculatorIcon />} onClick={() => setCheckMessage(trialTip)}>试算平衡</Button>
                        <input ref={importInputRef} type="file" accept=".xlsx" className="hidden" onChange={(e) => void importFile(e.target.files?.[0] ?? null)} />
                        <Button icon={<RefreshIcon className={loading ? "animate-spin" : ""} />} disabled={loading} onClick={() => void load()}>刷新</Button>
                        <Button type="primary" icon={<SaveIcon className={saving ? "animate-spin" : ""} />} disabled={!dirty || saving} onClick={() => void save()}>保存</Button>
                    </div>
                }
            >
                <div className={cn("flex flex-wrap items-center gap-2 rounded-xl border px-4 py-2.5 text-[12.5px]",
                    totals.balanced ? "border-(--border) bg-muted text-(--muted-foreground)" : "border-(--danger-border) bg-(--table-neg-bg) text-(--danger)")}>
                    {checkMessage && <span className="sr-only">{checkMessage}</span>}
                    {totals.balanced ? <CheckCircleIcon className="text-[16px]" /> : <ErrorTriangleFilledIcon className="text-[16px]" />}
                    <span>{trialTip}</span>
                </div>

                {loading && !data ? (
                    <div className="flex justify-center py-10"><Spin /></div>
                ) : (
                    <>
                        <Tabs activeKey={String(activeCategory)} onChange={(key) => setActiveCategory(Number(key))}
                            items={CATEGORY_TABS.map((t) => ({ key: String(t.value), label: t.label }))} />
                        <Table<UiRow>
                            columns={columns}
                            dataSource={displayRows}
                            rowKey={(row) => row.kind === "assist" ? row.key : row.accountId ?? row.code ?? ""}
                            expandable={{
                                expandedRowKeys: expandedKeys,
                                onExpandedRowsChange: (keys) => setExpandedKeys([...keys] as string[]),
                                rowExpandable: (row) => row.kind === "account" && !!row.children && row.children.length > 0,
                            }}
                            pagination={false}
                            locale={{ emptyText: <Empty description="该类别暂无科目" /> }}
                        />
                    </>
                )}
            </SectionCard>

            {comboModalAccount && (
                <AssistCombosModal
                    open
                    account={comboModalAccount.name ?? ""}
                    accountCode={comboModalAccount.code ?? ""}
                    dims={(comboModalAccount.assistDims ?? []).map<AssistDim>((d) => ({ type: d.type, isRequired: d.isRequired }))}
                    current={draftOf(comboModalAccount).map((d) => ({ assists: d.assists, currencyId: d.currencyId }))}
                    accountSetId={accountSetId ?? ""}
                    token={token ?? ""}
                    onCancel={() => setComboModalAccount(null)}
                    onApply={(combos) => onCombosApplied(comboModalAccount, combos)}
                />
            )}
        </div>
    )
}
