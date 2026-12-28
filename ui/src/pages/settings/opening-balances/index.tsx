import { useCallback, useEffect, useMemo, useRef, useState } from "react"
import { Alert, Button, Empty, Input, Modal, Spin, Table, Tabs } from "antd"
import type { TableColumnsType } from "antd"
import { Link, useBeforeUnload, useBlocker, useSearchParams } from "react-router"
import {
    AddIcon,
    CalculatorIcon,
    CheckCircleIcon,
    CloseIcon,
    DeleteIcon,
    DownloadIcon,
    RefreshIcon,
    UploadIcon,
    ErrorTriangleFilledIcon,
} from "tdesign-icons-react";

import { useAuth } from "@/auth/AuthContext"
import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext"
import { useCurrentAccountSet } from "@/accountSets/useCurrentAccountSet"
import { setPath } from "@/accountSets/url-id"
import {
    CurrenciesApi,
    ResponseError,
    SaveOpeningBalancesRequestToJSON,
    type CurrencyDto,
    type OpeningAssistLineInput,
    type OpeningBalanceItem,
    type OpeningBalanceRowDto,
} from "@/apis-gen"
import { apiConfig, apiErrorMessage } from "@/lib/api-client"
import { fmtAmount } from "@/lib/format"
import { convertForeign } from "@/lib/foreign-currency"
import { assistLabel } from "@/components/assist/constants"
import { fetchAssistItems, useAssistCategories } from "@/components/assist/assist-store"
import { cn } from "@/lib/utils"
import { SectionCard } from "@/components/page/section"
import { ImportDialog } from "@/components/import-dialog"
import { StatusPill } from "@/components/page/status-pill"
import { NumberField } from "@/components/fields/number-field"
import { AssistCombosModal, type AssistComboInput } from "./assist-combos-modal"
import { comboFromAssists, type AssistRefLocal } from "./assist-combo"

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

/** 科目层级缩进。 */
const LEVEL_INDENT = ["", "pl-4", "pl-8", "pl-12", "pl-16", "pl-20", "pl-24", "pl-28", "pl-32", "pl-36"]
function indentFor(level?: number): string {
    return LEVEL_INDENT[Math.max(0, Math.min(LEVEL_INDENT.length - 1, (level ?? 1) - 1))]
}

type ForeignEdit = { amount: number | null; rate: number }
type ForeignCell = { amount?: number | null; rate?: number; convertType?: number }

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
    /** 累计是否留空：true=未填写（后端存 null，按 0 参与年初反算）；false=按 debitAccum 具体值（含 0）。 */
    debitUnknown: boolean
    creditAccum: number | null
    creditUnknown: boolean
    foreign?: ForeignCell
    version: number
}

const EMPTY_COMBO_KEY = ""

/** 已确认删除、尚未随请求成功发送的落库明细行（删除指令需带原始 id/版本）。 */

/** 辅助分配状态（由实时草稿推导，供顶部汇总 / 科目标签 / 子行文案共用）：
 *  pending=待分配（空组合仍含未归属到具体组合的余额，金额可选展示）；none=无提示。 */
type AssistAllocStatus = { kind: "none" } | { kind: "pending"; amount: number | null }

function makeKey(): string {
    return typeof crypto !== "undefined" && crypto.randomUUID ? crypto.randomUUID() : `k-${Math.random().toString(36).slice(2)}`
}

/** 年初余额反算：借方科目＝期初＋贷方累计－借方累计；贷方科目＝期初＋借方累计－贷方累计。累计留空按 0 计。 */
function computeYear(direction: number, opening: number, debit: number | null, credit: number | null): number {
    const d = debit ?? 0
    const c = credit ?? 0
    return direction === 1 ? opening - d + c : opening + d - c
}

/** 辅助分配状态标签：待分配琥珀色（有金额残差时带金额）。 */
function AssistStatusPill({ status }: { status?: AssistAllocStatus }) {
    if (!status || status.kind === "none") return null
    return <StatusPill tone="amber">{status.amount != null ? `待分配 ${fmtAmount(status.amount)}` : "待分配"}</StatusPill>
}

export default function OpeningBalancesPage() {
    const accountSetId = useCurrentAccountSetId()
    return <OpeningBalancesEditor key={accountSetId} accountSetId={accountSetId} />
}

function remainingEdits<T>(current: Record<string, T>, sent: Record<string, T>): Record<string, T> {
    return Object.fromEntries(Object.entries(current).filter(([id, value]) => !(id in sent) || sent[id] !== value))
}

function OpeningBalancesEditor({ accountSetId }: { accountSetId: ReturnType<typeof useCurrentAccountSetId> }) {
    const { token } = useAuth()
    const accountSet = useCurrentAccountSet()
    /** 年初启用（1 月）的账套没有「年初至启用月前」的累计发生额：累计锁定为零，年初余额即期初余额。 */
    const yearStartLocked = accountSet?.startMonth === 1

    const [data, setData] = useState<{ rows: RowExt[]; totalDebit?: number; totalCredit?: number; balanced?: boolean } | null>(null)
    const [loading, setLoading] = useState(false)
    const [saving, setSaving] = useState(false)
    const [confirmingDelete, setConfirmingDelete] = useState(false)
    const [modal, modalContext] = Modal.useModal()
    const [error, setError] = useState<string | null>(null)

    const [retryAvailable, setRetryAvailable] = useState(false)
    const [savedTip, setSavedTip] = useState(false)
    const [checkMessage, setCheckMessage] = useState<string | null>(null)
    const [importOpen, setImportOpen] = useState(false)
    const [importing, setImporting] = useState(false)

    const [activeCategory, setActiveCategory] = useState(1)
    const [currencies, setCurrencies] = useState<CurrencyDto[]>([])
    /** 关键词搜索：命中科目名/编码或子行档案名时带出并自动展开。 */
    const [keyword, setKeyword] = useState("")

    /** 普通科目：accountId -> 期初余额 / 数量 / 外币。 */
    const [edits, setEdits] = useState<Record<string, number>>({})
    const [qtyEdits, setQtyEdits] = useState<Record<string, number>>({})
    const [foreignEdits, setForeignEdits] = useState<Record<string, Record<string, ForeignEdit>>>({})
    const [accumEdits, setAccumEdits] = useState<Record<string, { debit?: number | null; credit?: number | null }>>({})

    /** 辅助科目草稿：accountId -> 子行列表（权威集合）。加载时按回显预置，编辑/增删直接读写它。 */
    const [assistDraft, setAssistDraft] = useState<Record<string, AssistDraft[]>>({})
    /** 最近一次读取或保存的明细，用于比较草稿并识别显式删除。 */
    const [savedAssistDraft, setSavedAssistDraft] = useState<Record<string, AssistDraft[]>>({})
    /** 弹窗：当前编辑辅助组合的科目行。 */
    const [comboModalAccount, setComboModalAccount] = useState<RowExt | null>(null)
    /** 受控展开的行键。 */
    const [expandedKeys, setExpandedKeys] = useState<string[]>([])
    /** 弹窗新增后待定位聚焦的首条子行键（渲染后 useEffect 消费）。 */
    const pendingFocusKeyRef = useRef<string | null>(null)

    const savingRef = useRef(false)
    const [saveImmediately, setSaveImmediately] = useState(false)
    const dirty = Object.keys(assistDraft).some((id) => assistDraft[id] !== savedAssistDraft[id])
        || Object.keys(edits).length > 0 || Object.keys(qtyEdits).length > 0
        || Object.keys(foreignEdits).length > 0 || Object.keys(accumEdits).length > 0

    /** 仅当由资产管理提示跳转进入（?from=asset-opening）且账套有效时，提供「返回资产初始化」入口。 */
    const [searchParams] = useSearchParams()
    const backToAssetVisible = searchParams.get("from") === "asset-opening" && !!accountSetId
    const backToAssetDisabled = loading || saving || importing || dirty

    const navigation = useBlocker(dirty)
    useEffect(() => {
        if (navigation.state === "blocked" && !dirty) navigation.proceed()
    }, [navigation, dirty])
    useBeforeUnload(useCallback((event) => {
        if (dirty) event.preventDefault()
    }, [dirty]))

    const markEdited = useCallback(() => {
        setSavedTip(false)
        setRetryAvailable(false)
    }, [])

    const applyDto = useCallback((dto: { rows?: RowExt[] }, sentDraft?: Record<string, AssistDraft[]>, sentAccounts?: Set<string>) => {
        const rows = dto.rows ?? []
        setData({ rows })
        const saved: Record<string, AssistDraft[]> = {}
        for (const row of rows) {
            const accountId = row.accountId
            if (!row.isLeaf || !row.isAssistAccounted || !accountId) continue
            saved[accountId] = (row.assistRows ?? []).map((a) => {
                const id = a.id && a.id !== ZERO_GUID ? a.id : undefined
                const comboKey = a.comboKey ?? ""
                const currencyId = a.currencyId || ZERO_GUID
                const previous = sentDraft?.[accountId]?.find((d) => d.comboKey === comboKey && d.currencyId === currencyId)
                return {
                    key: previous?.key ?? id ?? makeKey(),
                    id, comboKey, currencyId,
                    assists: a.assists ?? [],
                    amount: a.openingBalance ?? 0,
                    quantity: a.openingQuantity ?? 0,
                    debitAccum: a.debitAccum ?? null,
                    debitUnknown: a.debitAccum == null,
                    creditAccum: a.creditAccum ?? null,
                    creditUnknown: a.creditAccum == null,
                    foreign: a.foreignAmount ? { amount: a.foreignAmount, rate: a.exchangeRate, convertType: a.convertType } : undefined,
                    version: a.version ?? 0,
                }
            })
        }
        setSavedAssistDraft(saved)
        if (!sentDraft) {
            setAssistDraft(saved)
            setEdits({})
            setQtyEdits({})
            setForeignEdits({})
            setAccumEdits({})
            return
        }
        // 保留保存期间的新输入，并接上服务端返回的行标识和版本。
        setAssistDraft((current) => {
            const merged = { ...saved }
            for (const [accountId, list] of Object.entries(current)) {
                if (list === sentDraft[accountId]) continue
                if (!sentAccounts?.has(accountId)) {
                    merged[accountId] = list
                    continue
                }
                merged[accountId] = (saved[accountId] ?? []).map((server) => {
                    const draft = list.find((row) => row.key === server.key)
                    const sent = sentDraft[accountId]?.find((row) => row.key === server.key)
                    return draft && draft !== sent ? { ...draft, id: server.id, version: server.version } : server
                })
            }
            return merged
        })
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
            setRetryAvailable(false)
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
    const draftOf = useCallback((row: Pick<RowExt, "accountId">): AssistDraft[] => assistDraft[row.accountId!] ?? [], [assistDraft])

    // 辅助类别名：优先当前账套的档案名，回退 assistLabel 内置名，再兜底「辅助类别（编号 N）」。
    const { categories } = useAssistCategories(accountSetId ?? "", token)
    const dimLabel = useCallback((type: number) => {
        const name = categories.find((category) => category.type === type)?.name?.trim()
        return name || assistLabel(type) || `辅助类别（编号 ${type}）`
    }, [categories])
    const modalDims = useMemo(() => (comboModalAccount?.assistDims ?? []).map((d) => ({
        ...d, label: dimLabel(d.type),
    })), [comboModalAccount, dimLabel])

    const assistAllocStatus = useCallback((_id: string, list: AssistDraft[]): AssistAllocStatus => {
        // 空组合行是已有的未录入数据（保留原始值）：仍持有金额时即待分配；新添加的空值草稿不算。
        const hasPendingDraft = list.some((d) => d.comboKey === EMPTY_COMBO_KEY && d.id === undefined
            && (d.amount != null || d.quantity !== 0 || d.debitAccum != null || d.creditAccum != null || d.foreign?.amount))
        const unassigned = Math.round(list.filter((d) => d.comboKey === EMPTY_COMBO_KEY && d.id !== undefined)
            .reduce((sum, d) => sum + (d.amount ?? 0), 0) * 100) / 100
        if (unassigned !== 0 || hasPendingDraft) return { kind: "pending", amount: unassigned !== 0 ? unassigned : null }
        return { kind: "none" }
    }, [])

    const patchAssist = useCallback((accountId: string, key: string, patch: Partial<AssistDraft>) => {
        setAssistDraft((prev) => ({
            ...prev,
            [accountId]: (prev[accountId] ?? []).map((r) => r.key === key ? { ...r, ...patch } : r),
        }))
        markEdited()
    }, [markEdited])

    const removeAssist = useCallback((accountId: string, target: AssistDraft, label: string) => {
        const remove = () => {
            setAssistDraft((prev) => ({
                ...prev,
                [accountId]: (prev[accountId] ?? []).filter((r) => r.key !== target.key),
            }))
            markEdited()
            setSaveImmediately(true)
        }
        if (target.amount || target.quantity || target.debitAccum || target.creditAccum || target.foreign?.amount) {
            setConfirmingDelete(true)
            modal.confirm({
                title: "删除该条辅助明细？",
                content: `将删除「${label}」的期初数据（余额 ${fmtAmount(target.amount ?? 0)}）。科目余额按剩余明细重新汇总。`,
                okText: "删除",
                okButtonProps: { danger: true },
                cancelText: "取消",
                onOk: remove,
                afterClose: () => setConfirmingDelete(false),
            })
            return
        }
        remove()
    }, [modal, markEdited])

    /** 打开「添加辅助明细」弹窗（只做新增）。 */
    const openComboModal = useCallback((row: RowExt) => {
        setComboModalAccount(row)
    }, [])

    /** 弹窗确认（只做新增）：仅把合法新行附加到草稿末尾，不删除、不覆盖任何已有子行，也不凭空添加空组合；
     *  新行金额取弹窗填写值（null=未录入），确认后立即提交组合。 */
    const onCombosApplied = useCallback((row: RowExt, combos: AssistComboInput[]) => {
        const accountId = row.accountId
        if (!accountId) return
        const cur = draftOf(row)
        const existingKeys = new Set(cur.filter((d) => (d.currencyId || ZERO_GUID) === ZERO_GUID).map((d) => comboFromAssists(d.assists)))
        const added: AssistDraft[] = []
        for (const { assists, amount } of combos) {
            const comboKey = comboFromAssists(assists)
            if (existingKeys.has(comboKey)) continue
            existingKeys.add(comboKey)
            added.push({
                key: makeKey(), comboKey, assists,
                currencyId: ZERO_GUID, amount, quantity: 0,
                debitAccum: null, debitUnknown: true, creditAccum: null, creditUnknown: true, version: 0,
            })
        }
        if (added.length > 0) {
            setAssistDraft((prev) => ({ ...prev, [accountId]: [...(prev[accountId] ?? []), ...added] }))
            pendingFocusKeyRef.current = added[0].key
            markEdited()
            setSaveImmediately(true)
        }
        setExpandedKeys((prev) => (prev.includes(accountId) ? prev : [...prev, accountId]))
        setComboModalAccount(null)
    }, [draftOf, markEdited])

    /** 弹窗内删除某条已添加组合：按组合键定位草稿行，复用表格删除逻辑（有数据先确认、随后整批保存）。 */
    const onDeleteExistingCombo = useCallback((row: RowExt, comboKey: string, label: string) => {
        const target = draftOf(row).find((d) => comboFromAssists(d.assists) === comboKey)
        if (target) removeAssist(row.accountId!, target, label)
    }, [draftOf, removeAssist])

    // 新增后定位第一条新增行的金额框并聚焦；搜索过滤把新增行隐藏时先清筛选词再试。
    useEffect(() => {
        const key = pendingFocusKeyRef.current
        if (!key) return
        const el = document.getElementById(`assist-amount-${key}`)
        if (el) {
            pendingFocusKeyRef.current = null
            el.focus()
        } else if (keyword.trim()) {
            setKeyword("")
        } else {
            pendingFocusKeyRef.current = null
        }
    }, [assistDraft, expandedKeys, keyword])

    // —— 普通外币科目：原币 + 汇率编辑，折合本币按口径推导（带原币的辅助子行本币由后端折算，只读展示）—— //
    /** 外币单元格唯一口径：展示、有效期初合计与保存提交都必须经此解析，convertType 优先取币别档案，保证首次录入「÷」等场景三处一致。 */
    const resolveForeignCell = useCallback((row: RowExt, currencyId: string) => {
        const edit = row.accountId ? foreignEdits[row.accountId]?.[currencyId] : undefined
        const saved = row.foreignBalances?.find((f) => f.currencyId === currencyId)
        const currency = currencies.find((c) => c.id === currencyId)
        const rate = edit?.rate ?? saved?.exchangeRate ?? currency?.rate ?? 0
        const convertType = currency?.convertType ?? saved?.convertType ?? 1
        const amount = edit && edit.amount !== undefined ? edit.amount : saved?.foreignAmount ?? undefined
        const base = amount != null ? convertForeign(amount, rate, convertType) : undefined
        return { amount, rate, convertType, base }
    }, [foreignEdits, currencies])

    // —— 试算：以末级科目有效期初按方向汇总 —— //
    const effectiveBase = useCallback((row: RowExt): number => {
        if (row.isAssistAccounted) {
            // 辅助科目合计永远是实际明细行之和（不再按原额锁残差）。
            return draftOf(row).reduce((s, d) => s + (d.amount ?? 0), 0)
        }
        // 普通外币：仅当有外币明细或本轮编辑过外币时才按折算合计；否则保留本币期初（显示=保存，修 P0-2）。
        const ids = row.currencyIds ?? []
        const hasCur = row.isLeaf && ids.length > 0
        const id = row.accountId ?? ""
        const hasForeignData = hasCur && ((row.foreignBalances?.length ?? 0) > 0 || id in foreignEdits)
        if (hasForeignData) {
            let base = 0
            for (const cid of ids) {
                const cell = resolveForeignCell(row, cid)
                base += cell.base ?? 0
            }
            return Math.round(base * 100) / 100
        }
        return (row.accountId ? edits[row.accountId] : undefined) ?? row.openingBalance ?? 0
    }, [draftOf, foreignEdits, edits, resolveForeignCell])

    const setForeign = useCallback((accountId: string, currencyId: string, patch: ForeignEdit) => {
        setForeignEdits((prev) => ({ ...prev, [accountId]: { ...prev[accountId], [currencyId]: { ...prev[accountId]?.[currencyId], ...patch } } }))
        markEdited()
    }, [markEdited])

    const applyForeign = useCallback((row: RowExt, currencyId: string, edited: "foreign" | "rate", value: number | null) => {
        if (!row.accountId) return
        const cell = resolveForeignCell(row, currencyId)
        const amount = edited === "foreign" ? value : cell.amount ?? null
        const rate = edited === "rate" ? value ?? 0 : cell.rate
        setForeign(row.accountId, currencyId, { amount, rate })
    }, [resolveForeignCell, setForeign])

    const totals = useMemo(() => {
        let debit = 0
        let credit = 0
        let accumDebit = 0
        let accumCredit = 0
        let pendingAssist = 0
        for (const row of data?.rows ?? []) {
            if (!row.isLeaf || !row.accountId) continue
            const value = effectiveBase(row)
            const net = row.direction === 1 ? value : -value
            if (net > 0) debit += net
            else credit += -net
            // 累计借贷合计（辅助取草稿，普通取编辑/回显值；留空按 0 计，年初启用时整体锁为零）
            if (row.isAssistAccounted) {
                const list = draftOf(row)
                if (!yearStartLocked) {
                    if (list.length === 0) {
                        accumDebit += row.debitAccum ?? 0
                        accumCredit += row.creditAccum ?? 0
                    } else {
                        for (const d of list) {
                            accumDebit += d.debitUnknown ? 0 : d.debitAccum ?? 0
                            accumCredit += d.creditUnknown ? 0 : d.creditAccum ?? 0
                        }
                    }
                }
                if (assistAllocStatus(row.accountId, list).kind === "pending") pendingAssist += 1
            } else if (!yearStartLocked) {
                const acc = accumEdits[row.accountId]
                accumDebit += (acc && acc.debit !== undefined ? acc.debit : row.debitAccum) ?? 0
                accumCredit += (acc && acc.credit !== undefined ? acc.credit : row.creditAccum) ?? 0
            }
        }
        return { debit, credit, accumDebit, accumCredit, pendingAssist, balanced: Math.abs(debit - credit) < 0.005 }
    }, [data, effectiveBase, draftOf, accumEdits, yearStartLocked, assistAllocStatus])

    // —— 树数据：辅助科目行挂子行 —— //
    interface UiAssist extends AssistDraft { kind: "assist"; /** 所属科目 accountId（父行） */ aid: string; parentCode: string; parentName: string; /** 非空组合的展示序号（未分配为 0） */ seq: number; direction: number; qtyAccounted: boolean; unit?: string; label: string }
    interface UiAccount extends RowExt { kind: "account"; children?: UiAssist[]; assistStatus?: AssistAllocStatus }
    type UiRow = UiAccount | UiAssist

    const treeData = useMemo(() => {
        const out: UiAccount[] = []
        for (const row of data?.rows ?? []) {
            if ((row.category ?? 1) !== activeCategory) continue
            if (row.isLeaf && row.isAssistAccounted) {
                const drafts = draftOf(row)
                const assistStatus = assistAllocStatus(row.accountId!, drafts)
                let seq = 0
                const children: UiAssist[] = drafts.map((d) => {
                    const isEmpty = comboFromAssists(d.assists) === EMPTY_COMBO_KEY
                    if (!isEmpty) seq += 1
                    return {
                        ...d, kind: "assist" as const, aid: row.accountId!, parentCode: row.code ?? "", parentName: row.name ?? "",
                        seq, direction: row.direction ?? 1, qtyAccounted: !!row.isQuantityAccounted, unit: row.unit ?? undefined,
                        label: isEmpty ? "未录入辅助核算" : d.assists.map((a) => dimLabel(a.type)).join(" / "),
                    }
                })
                // 分配状态一律由实时草稿推导，不采信后端旧快照 hasUnassigned。
                out.push({ ...row, kind: "account", children, assistStatus })
            } else {
                out.push({ ...row, kind: "account" })
            }
        }
        return out
    }, [data, activeCategory, draftOf, dimLabel, assistAllocStatus])

    // 异步补齐子行档案名，与新增弹窗共用档案请求。
    const [itemNames, setItemNames] = useState<Record<string, string>>({})
    useEffect(() => {
        if (!accountSetId) return
        const dims = new Set<number>()
        for (const row of data?.rows ?? []) for (const d of row.assistDims ?? []) dims.add(d.type)
        if (dims.size === 0) return
        let cancelled = false
        Promise.allSettled([...dims].map((t) => fetchAssistItems(accountSetId, t, token)))
            .then((results) => {
                if (cancelled) return
                const names: Record<string, string> = {}
                for (const result of results) {
                    if (result.status !== "fulfilled") continue
                    for (const it of result.value) if (it.id) names[it.id] = it.name || it.code || it.id
                }
                setItemNames(names)
            })
        return () => { cancelled = true }
    }, [accountSetId, data, token])

    // 名字到位后，重算含档案名的子行标签（科目名_档案名 / 未录入辅助核算）。
    const treeDataLabeled = useMemo(() => {
        const relabel = (list: UiAccount[]): UiAccount[] => list.map((r) => r.children
            ? {
                ...r,
                children: r.children.map((c) => c.assists.length === 0
                    ? c // 空组合（未录入辅助核算）标签已在 treeData 生成，此处不再覆盖
                    : { ...c, label: c.assists.map((a) => itemNames[a.itemId] ?? dimLabel(a.type)).join(" / ") }),
            }
            : r)
        return relabel(treeData)
    }, [treeData, itemNames, dimLabel])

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

    const save = useCallback(async () => {
        if (!accountSetId || !token || savingRef.current || !dirty) return
        const items: OpeningBalanceItem[] = []
        for (const row of data?.rows ?? []) {
            const id = row.accountId
            if (!id || !row.isLeaf) continue
            if (row.isAssistAccounted) {
                if (assistDraft[id] === savedAssistDraft[id]) continue
                const list = assistDraft[id] ?? []
                const lines: OpeningAssistLineInput[] = list.map((d) => ({
                    id: d.id ?? null,
                    currencyId: d.currencyId,
                    assists: d.assists.map(({ type, itemId }) => ({ type, itemId })),
                    amount: d.amount ?? 0,
                    quantity: d.quantity,
                    debitAccum: yearStartLocked || d.debitUnknown ? null : d.debitAccum ?? 0,
                    creditAccum: yearStartLocked || d.creditUnknown ? null : d.creditAccum ?? 0,
                    foreignAmount: d.foreign?.amount ?? null,
                    exchangeRate: d.foreign?.rate ?? null,
                    convertType: d.foreign?.convertType ?? null,
                    expectedVersion: d.id ? d.version : null,
                }))
                const retained = new Set(list.map((d) => d.key))
                for (const d of savedAssistDraft[id] ?? []) {
                    if (d.id && !retained.has(d.key)) lines.push({ id: d.id, expectedVersion: d.version, _delete: true })
                }
                items.push({ accountId: id, assistLines: lines })
                continue
            }

            if (!(id in edits || id in qtyEdits || id in foreignEdits || id in accumEdits)) continue
            const accumulated = accumEdits[id]
            const item: OpeningBalanceItem = {
                accountId: id,
                amount: effectiveBase(row),
                quantity: row.isQuantityAccounted ? qtyEdits[id] ?? row.openingQuantity ?? 0 : 0,
                debitAccum: yearStartLocked ? null : accumulated?.debit === undefined ? row.debitAccum ?? null : accumulated.debit,
                creditAccum: yearStartLocked ? null : accumulated?.credit === undefined ? row.creditAccum ?? null : accumulated.credit,
            }
            if (id in foreignEdits || (row.foreignBalances?.length ?? 0) > 0) {
                item.foreignBalances = (row.currencyIds ?? []).flatMap((currencyId) => {
                    const cell = resolveForeignCell(row, currencyId)
                    return cell.amount ? [{ currencyId, foreignAmount: cell.amount, exchangeRate: cell.rate, convertType: cell.convertType }] : []
                })
            }
            items.push(item)
        }
        if (items.length === 0) return

        savingRef.current = true
        setSaving(true)
        setSaveImmediately(false)
        setError(null)
        try {
            const response = await fetch(`/api/accountsets/${accountSetId}/Accounts/opening-balances`, {
                method: "PUT",
                headers: { Authorization: `Bearer ${token}`, "Content-Type": "application/json" },
                body: JSON.stringify(SaveOpeningBalancesRequestToJSON({ items })),
            })
            if (!response.ok) {
                setError(await apiErrorMessage(new ResponseError(response), "自动保存失败，请重试。"))
                setRetryAvailable(true)
                return
            }

            applyDto(await response.json(), assistDraft, new Set(items.flatMap((item) => item.accountId ? [item.accountId] : [])))
            setEdits((current) => remainingEdits(current, edits))
            setQtyEdits((current) => remainingEdits(current, qtyEdits))
            setForeignEdits((current) => remainingEdits(current, foreignEdits))
            setAccumEdits((current) => remainingEdits(current, accumEdits))
            setRetryAvailable(false)
            setSavedTip(true)
        } catch (err) {
            setError(await apiErrorMessage(err, "自动保存失败，请重试。"))
            setRetryAvailable(true)
        } finally {
            savingRef.current = false
            setSaving(false)
        }
    }, [accountSetId, token, dirty, data, assistDraft, savedAssistDraft, yearStartLocked, edits, qtyEdits, foreignEdits, accumEdits,
        effectiveBase, resolveForeignCell, applyDto])

    useEffect(() => {
        if (!dirty || loading || importing || saving || retryAvailable || comboModalAccount || confirmingDelete) return
        const timer = setTimeout(() => void save(), saveImmediately ? 0 : 500)
        return () => clearTimeout(timer)
    }, [dirty, loading, importing, saving, retryAvailable, comboModalAccount, confirmingDelete, save, saveImmediately])

    const reload = useCallback(() => {
        if (!dirty) {
            void load()
            return
        }
        modal.confirm({
            title: "放弃尚未保存的修改并刷新？",
            okText: "刷新",
            cancelText: "取消",
            onOk: load,
        })
    }, [dirty, load, modal])

    // —— 导出 / 导入 —— //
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
        if (!file || !token || !accountSetId || dirty || savingRef.current) return
        setImporting(true)
        try {
            const body = new FormData(); body.append("file", file)
            const res = await fetch(`/api/accountsets/${accountSetId}/Accounts/opening-balances/import`, { method: "POST", headers: { Authorization: `Bearer ${token}` }, body })
            if (!res.ok) setError(await apiErrorMessage(res, "导入失败，请检查模板格式。"))
            else { await load(); setSavedTip(true) }
        } catch (err) {
            setError(await apiErrorMessage(err, "导入失败，请重试。"))
        } finally {
            setImporting(false)
        }
    }, [token, accountSetId, load, dirty])

    // —— 列定义（account / assist 两种节点共用列）—— //
    const columns: TableColumnsType<UiRow> = useMemo(() => {
        const renderOpening = (_: unknown, row: UiRow) => {
            if (row.kind === "assist") {
                if (row.foreign?.amount) {
                    // 带原币的辅助行：本币金额由后端按原币×/÷汇率折算，禁止直接编辑，悬停可见原币/汇率/折合口径。
                    const symbol = (row.foreign.convertType ?? 1) === 2 ? "÷" : "×"
                    return <span className="tabular-nums text-(--muted-foreground)"
                        title={`原币 ${fmtAmount(row.foreign.amount)} ${symbol} 汇率 ${row.foreign.rate ?? 0}，折合本币由后端计算，不可直接编辑`}>{fmtAmount(row.amount ?? 0, true)}</span>
                }
                return <NumberField id={`assist-amount-${row.key}`} className="w-40" precision={2} value={row.amount ?? undefined} placeholder="0.00"
                    onChange={(v) => patchAssist(row.aid, row.key, { amount: v ?? null })} />
            }
            if (!row.isLeaf || !row.accountId) return <span className="text-(--muted-foreground)">{fmtAmount(row.openingBalance)}</span>
            if (row.isAssistAccounted) return <span className="tabular-nums text-(--muted-foreground)">{fmtAmount(effectiveBase(row))}</span>
            if ((row.currencyIds?.length ?? 0) > 0) return <span className="tabular-nums text-(--muted-foreground)">{fmtAmount(effectiveBase(row))}</span>
            return <NumberField className="w-40" precision={2} value={edits[row.accountId] ?? row.openingBalance ?? 0}
                onChange={(v) => { const id = row.accountId!; setEdits((p) => ({ ...p, [id]: v ?? 0 })); markEdited() }} />
        }
        const renderForeign = (_: unknown, row: UiRow) => {
            if (row.kind === "assist") {
                if (!row.foreign?.amount) return <span className="text-(--muted-foreground)">—</span>
                const currency = currencies.find((c) => c.id === row.currencyId)
                const symbol = row.foreign.convertType === 2 ? "÷" : "×"
                return <span className="tabular-nums">{currency?.name ?? currency?.code ?? "外币"} {fmtAmount(row.foreign.amount)} {symbol} {row.foreign.rate} = {fmtAmount(row.amount, true)}</span>
            }
            const ids = row.currencyIds ?? []
            if (!row.isLeaf || !row.accountId || row.isAssistAccounted || ids.length === 0) return <span className="text-(--muted-foreground)">—</span>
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
                        onChange={(v) => { setQtyEdits((p) => ({ ...p, [id]: v ?? 0 })); markEdited() }} />
                    {row.unit ? <span className="text-[12px] text-(--muted-foreground)">{row.unit}</span> : null}
                </div>
            )
        }
        const renderDebitAccum = (_: unknown, row: UiRow) => {
            if (yearStartLocked) return <span className="tabular-nums text-(--muted-foreground)">{fmtAmount(0)}</span>
            if (row.kind === "assist") {
                return row.debitUnknown
                    ? <NumberField className="w-32" precision={2} placeholder="0.00" value={undefined}
                        onChange={(v) => patchAssist(row.aid, row.key, { debitAccum: v ?? 0, debitUnknown: false })} />
                    : <NumberField className="w-32" precision={2} value={row.debitAccum ?? 0}
                        onChange={(v) => patchAssist(row.aid, row.key, { debitAccum: v ?? 0 })} />
            }
            if (!row.isLeaf) return <span className="text-(--muted-foreground)">—</span>
            if (row.isAssistAccounted) return <span className="tabular-nums text-(--muted-foreground)">—</span>
            const accId = row.accountId!
            const cur = accumEdits[accId]?.debit ?? row.debitAccum
            return <NumberField className="w-32" precision={2} placeholder="0.00" value={cur ?? undefined}
                onChange={(v) => { setAccumEdits((p) => ({ ...p, [accId]: { ...p[accId], debit: v ?? null } })); markEdited() }} />
        }
        const renderCreditAccum = (_: unknown, row: UiRow) => {
            if (yearStartLocked) return <span className="tabular-nums text-(--muted-foreground)">{fmtAmount(0)}</span>
            if (row.kind === "assist") {
                return row.creditUnknown
                    ? <NumberField className="w-32" precision={2} placeholder="0.00" value={undefined}
                        onChange={(v) => patchAssist(row.aid, row.key, { creditAccum: v ?? 0, creditUnknown: false })} />
                    : <NumberField className="w-32" precision={2} value={row.creditAccum ?? 0}
                        onChange={(v) => patchAssist(row.aid, row.key, { creditAccum: v ?? 0 })} />
            }
            if (!row.isLeaf) return <span className="text-(--muted-foreground)">—</span>
            if (row.isAssistAccounted) return <span className="tabular-nums text-(--muted-foreground)">—</span>
            const accId = row.accountId!
            const cur = accumEdits[accId]?.credit ?? row.creditAccum
            return <NumberField className="w-32" precision={2} placeholder="0.00" value={cur ?? undefined}
                onChange={(v) => { setAccumEdits((p) => ({ ...p, [accId]: { ...p[accId], credit: v ?? null } })); markEdited() }} />
        }
        const renderYear = (_: unknown, row: UiRow) => {
            if (row.kind === "assist") {
                const amt = row.amount ?? 0
                const d = yearStartLocked ? 0 : row.debitUnknown ? null : row.debitAccum
                const c = yearStartLocked ? 0 : row.creditUnknown ? null : row.creditAccum
                return <span className="tabular-nums">{fmtAmount(computeYear(row.direction, amt, d, c))}</span>
            }
            if (row.isLeaf && row.isAssistAccounted) {
                const list = draftOf(row)
                const opening = effectiveBase(row)
                const dsum = yearStartLocked ? 0 : list.reduce((s, d) => s + (d.debitUnknown ? 0 : d.debitAccum ?? 0), 0)
                const csum = yearStartLocked ? 0 : list.reduce((s, d) => s + (d.creditUnknown ? 0 : d.creditAccum ?? 0), 0)
                return <span className="tabular-nums">{fmtAmount(computeYear(row.direction ?? 1, opening, dsum, csum))}</span>
            }
            if (row.isLeaf) {
                const acc = accumEdits[row.accountId!]
                const d = yearStartLocked ? 0 : acc && "debit" in acc ? acc.debit ?? null : row.debitAccum ?? null
                const c = yearStartLocked ? 0 : acc && "credit" in acc ? acc.credit ?? null : row.creditAccum ?? null
                const base = edits[row.accountId!] ?? row.openingBalance ?? 0
                return <span className="tabular-nums">{fmtAmount(computeYear(row.direction ?? 1, base, d, c))}</span>
            }
            return <span className="tabular-nums">{fmtAmount(row.yearOpeningBalance)}</span>
        }
        return [
            {
                title: "科目编码", dataIndex: "code", className: "whitespace-nowrap",
                render: (_, row: UiRow) => row.kind === "assist"
                    ? <span className="pl-8 text-(--muted-foreground) tabular-nums">{row.parentCode}_{row.seq === 0 ? "" : String(row.seq).padStart(4, "0")}</span>
                    : <span className={indentFor(row.level)}>{row.code}</span>,
            },
            {
                title: "科目名称", dataIndex: "name",
                render: (_, row: UiRow) => row.kind === "assist"
                    ? (
                        <div className="flex items-center gap-2">
                            <span className="truncate" title={`${row.parentName}_${row.label}`}>{row.parentName}_{row.label}</span>
                            <button type="button" title="删除明细" disabled={saving} className="shrink-0 rounded-md p-1 text-(--muted-foreground) transition-colors hover:bg-(--table-neg-bg) hover:text-(--danger) disabled:pointer-events-none disabled:opacity-40"
                                onClick={() => removeAssist(row.aid, row, `${row.parentName}_${row.label}`)}>
                                <DeleteIcon />
                            </button>
                        </div>
                    )
                    : (
                        <div className={cn("flex items-center gap-2 truncate", !row.isLeaf && "font-medium")}>
                            <span className="truncate">{row.name}</span>
                            {row.isLeaf && row.isAssistAccounted ? (
                                <button type="button" className="flex shrink-0 items-center gap-1 rounded-md px-2 py-1 text-[12.5px] text-(--primary) transition-colors hover:bg-(--brand-soft) disabled:opacity-40" disabled={saving} onClick={() => openComboModal(row)}>
                                    <AddIcon /> 添加辅助明细
                                </button>
                            ) : null}
                            <AssistStatusPill status={row.assistStatus} />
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
    }, [edits, qtyEdits, accumEdits, effectiveBase, draftOf, patchAssist, removeAssist, openComboModal, resolveForeignCell, applyForeign, currencies, yearStartLocked, saving, markEdited])

    // 借贷平衡与辅助分配信息分开成段：顶部横幅分段渲染，试算按钮仍输出完整文案。
    const trialInfo = useMemo(() => {
        const balance = totals.balanced
            ? `期初试算平衡：借 ${fmtAmount(totals.debit, true)}＝贷 ${fmtAmount(totals.credit, true)}`
            : `期初不平衡：借 ${fmtAmount(totals.debit, true)}，贷 ${fmtAmount(totals.credit, true)}，差 ${fmtAmount(Math.abs(totals.debit - totals.credit))}`
        const accum = Math.abs(totals.accumDebit - totals.accumCredit) >= 0.005
            ? `累计借贷差 ${fmtAmount(Math.abs(totals.accumDebit - totals.accumCredit))}`
            : null
        const pending = totals.pendingAssist > 0 ? `${totals.pendingAssist} 个科目有待分配辅助余额` : null
        const text = [balance, accum, pending].filter(Boolean).join("；") + "。"
        return { balance, accum, pending, text }
    }, [totals])

    return (
        <div className="flex w-full flex-col gap-5">
            {modalContext}
            {error && <Alert type="error" showIcon title={error} closable={!retryAvailable} onClose={() => setError(null)}
                action={retryAvailable
                    ? <Button size="small" disabled={saving || loading} onClick={() => void save()}>重试</Button>
                    : undefined} />}

            {savedTip && !dirty && !saving && (
                <Alert type="success" showIcon title="期初余额已自动保存。"
                    action={<Button type="text" title="关闭" icon={<CloseIcon />} onClick={() => setSavedTip(false)} />} />
            )}

            {/* 保存请求期间冻结刷新/导入与删除入口；数字编辑保持可用，改动进入队列，当前请求返回后自动续存 */}
            <fieldset disabled={loading || importing} className="m-0 min-w-0 border-0 p-0">
                <SectionCard bodyClassName="flex flex-col gap-4">
                    <div className="flex flex-wrap items-center gap-2">
                        <div className="w-64 max-w-full shrink-0">
                            <Input.Search allowClear placeholder="搜索科目 / 辅助档案" value={keyword}
                                onChange={(e) => setKeyword(e.target.value)} onSearch={(v) => setKeyword(v)} />
                        </div>
                        <div className="ml-auto flex flex-wrap items-center justify-end gap-2">
                            <Button onClick={expandAll}>展开所有层次</Button>
                            <Button icon={<DownloadIcon />} onClick={() => void exportTemplate()} disabled={!accountSetId}>导出</Button>
                            <Button icon={<UploadIcon />} onClick={() => setImportOpen(true)} disabled={!accountSetId || dirty || loading || importing || saving}>导入</Button>
                            <Button icon={<CalculatorIcon />} onClick={() => setCheckMessage(trialInfo.text)}>试算平衡</Button>
                            <Button icon={<RefreshIcon className={loading ? "animate-spin" : ""} />} disabled={loading || saving || importing || (dirty && !retryAvailable)} onClick={reload}>刷新</Button>
                            {saving && <span className="text-[12.5px] text-(--muted-foreground)">自动保存中…</span>}
                            {backToAssetVisible && accountSetId && (
                                <div className="flex flex-wrap items-center justify-end gap-2">
                                    <span className="text-[12.5px] text-(--muted-foreground)">录入资产原值、累计折旧等科目余额后，返回资产初始化核对卡片</span>
                                    <Link aria-disabled={backToAssetDisabled || undefined}
                                        tabIndex={backToAssetDisabled ? -1 : undefined}
                                        title={backToAssetDisabled ? "数据加载、保存或导入期间暂不可返回" : undefined}
                                        onClick={backToAssetDisabled ? (e) => e.preventDefault() : undefined}
                                        className={cn("text-[12.5px] text-(--primary) hover:underline",
                                            backToAssetDisabled && "pointer-events-none opacity-40")}
                                        to={setPath(accountSetId, "/assets/manage?tab=opening")}>返回资产初始化</Link>
                                </div>
                            )}
                        </div>
                    </div>
                    <div className={cn("flex flex-wrap items-center gap-2 rounded-xl border px-4 py-2.5 text-[12.5px]",
                        totals.balanced ? "border-(--border) bg-muted text-(--muted-foreground)" : "border-(--danger-border) bg-(--table-neg-bg) text-(--danger)")}>
                        {checkMessage && <span className="sr-only">{checkMessage}</span>}
                        {totals.balanced ? <CheckCircleIcon className="text-[16px]" /> : <ErrorTriangleFilledIcon className="text-[16px]" />}
                        <span>{trialInfo.balance}</span>
                        {trialInfo.accum && <span className="text-(--muted-foreground)">{trialInfo.accum}</span>}
                        {trialInfo.pending && <StatusPill tone="amber">{trialInfo.pending}</StatusPill>}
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
            </fieldset>

            {importOpen && (
                <ImportDialog
                    title="导入期初余额"
                    description="按科目编码导入期初余额（支持借贷余额列或单列余额 + 方向）。导入前请先保存当前修改。"
                    busy={importing}
                    onDownloadTemplate={() => void exportTemplate()}
                    onImport={(file) => {
                        setImportOpen(false)
                        void importFile(file)
                    }}
                    onClose={() => setImportOpen(false)}
                />
            )}
            {comboModalAccount && (
                <AssistCombosModal
                    account={comboModalAccount.name ?? ""}
                    accountCode={comboModalAccount.code ?? ""}
                    accountId={comboModalAccount.accountId ?? ""}
                    dims={modalDims}
                    existing={draftOf(comboModalAccount)
                        .filter((d) => (d.currencyId || ZERO_GUID) === ZERO_GUID && d.assists.length > 0)
                        .map((d) => ({ assists: d.assists, amount: d.amount }))}
                    accountSetId={accountSetId ?? ""}
                    token={token ?? ""}
                    onCancel={() => setComboModalAccount(null)}
                    onDeleteExisting={(comboKey, label) => onDeleteExistingCombo(comboModalAccount, comboKey, label)}
                    onApply={(combos) => onCombosApplied(comboModalAccount, combos)}
                />
            )}
        </div>
    )
}
