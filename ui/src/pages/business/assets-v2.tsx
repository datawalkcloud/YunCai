/**
 * 资产管理重构 v2 页面：月末工作台、资产初始化向导、单据中心、凭证中心。
 * 全部读写走生成的 FixedAssetsV2Api；请求键包含账套与期间，切换账套自动清理选中与令牌。
 */
import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from "react"
import { Link } from "react-router"
import { faV2Api, faV2Date, faV2Error, faV2IdempotencyKey, faV2MonthEnd } from "@/api/fixed-assets-v2"
import { AccountsApi, AssistItemsApi, FixedAssetsApi } from "@/apis-gen"
import type {
    AccountDto,
    AssistItemDto,
    FaV2AccountMapping,
    FaV2BalanceLineDto,
    FaV2GlPreviewDto,
    FaV2GlProposalDto,
    FaV2ImportPreviewDto,
    FaV2InventoryDetailDto,
    FaV2InventoryLineDto,
    FaV2InventoryResolveRequest,
    FaV2OpeningCardInput,
    FaV2OpeningPreviewDto,
    FaV2OpeningValidateDto,
    FixedAssetCategoryDto,
} from "@/apis-gen"
import { useAuth } from "@/auth/AuthContext"
import { usePermissions } from "@/accountSets/PermissionsContext"
import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext"
import { setPath } from "@/accountSets/url-id"
import { usePeriodStepper } from "./components/usePeriodStepper"
import { Btn, CheckBox, Page, PeriodStepper, StateBar, Table, ToolRow, Toast } from "./components/ui"
import { fmtAmount } from "@/lib/format"
import { apiConfig } from "@/lib/api-client"
import type { Col, Row } from "./components/ui"

function useV2() {
    const accountSetId = useCurrentAccountSetId() ?? ""
    const { token } = useAuth()
    const { period, stepper } = usePeriodStepper()
    const periodKey = period.year * 100 + period.month
    const api = useMemo(() => faV2Api(token), [token])
    return { accountSetId, periodKey, stepper, api }
}

/** 按页面持有提示条，避免全局 Toast 弹窗实例互相覆盖。 */
function useToast() {
    const [state, setState] = useState<{ text: string; type: "success" | "error" | "warning" } | null>(null)
    return {
        notify: (text: string, type: "success" | "error" | "warning" = "warning") => setState({ text, type }),
        node: state ? <Toast text={state.text} type={state.type} onClose={() => setState(null)} /> : null,
    }
}

/** 由 loader 的返回类型自动推导 data，避免空初值推断成 never。 */
function useAsync<T>(loader: () => Promise<T>, deps: unknown[]) {
    const [data, setData] = useState<T | null>(null)
    const [loading, setLoading] = useState(false)
    const [error, setError] = useState<string | null>(null)
    const [nonce, setNonce] = useState(0)
    const sequence = useRef(0)
    const run = useCallback(async () => {
        const current = ++sequence.current
        setData(null)
        setLoading(true)
        setError(null)
        try {
            const result = await loader()
            if (current === sequence.current) setData(result)
        } catch (err) {
            const message = await faV2Error(err)
            if (current === sequence.current) setError(message)
        } finally {
            if (current === sequence.current) setLoading(false)
        }
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [...deps, nonce])
    useEffect(() => { void run() }, [run])
    return { data, loading, error, retry: () => setNonce((n) => n + 1) }
}

/** 月末工作台：待办逐项显示数量与金额，主按钮为下一步可执行动作。 */
export function AssetWorkbench({ legacyContent, tabs, activeTab, onTabChange }: {
    legacyContent?: ReactNode
    tabs?: string[]
    activeTab?: number
    onTabChange?: (index: number) => void
} = {}) {
    const embedded = Boolean(tabs)
    const { has } = usePermissions()
    const { accountSetId, periodKey, stepper, api } = useV2()
    const [busy, setBusy] = useState(false)
    const toast = useToast()
    const state = useAsync(async () => {
        if (!accountSetId) return null
        const workbench = await api.accountsetsAccountSetIdFixedassetsV2WorkbenchGet({ accountSetId, period: periodKey })
        if (!workbench.openingConfirmed) return { workbench, reconciliation: null, preview: null }
        const [reconciliation, preview] = await Promise.all([
            api.accountsetsAccountSetIdFixedassetsV2PeriodsPeriodReconciliationGet({ accountSetId, period: periodKey }),
            api.accountsetsAccountSetIdFixedassetsV2PeriodsPeriodPreviewGet({ accountSetId, period: periodKey }),
        ])
        return { workbench, reconciliation, preview }
    }, [accountSetId, periodKey])

    async function act(label: string, action: () => Promise<void>) {
        if (!window.confirm(`确认执行「${label}」？`)) return
        setBusy(true)
        try {
            await action()
            toast.notify(`${label}成功`, "success")
            state.retry()
        } catch (err) {
            toast.notify(await faV2Error(err), "error")
        } finally {
            setBusy(false)
        }
    }

    const [quantities, setQuantities] = useState<Record<string, string>>({})
    useEffect(() => setQuantities({}), [accountSetId, periodKey, state.data])
    const wb = state.data?.workbench
    const rec = state.data?.reconciliation
    const preview = state.data?.preview
    const todos: { label: string; value: string; to: string }[] = [
        { label: "期初未平项", value: String(rec?.differences.length ?? 0), to: "/assets/manage?tab=opening" },
        { label: "待处理单据", value: String(wb?.pendingDocumentCount ?? 0), to: "/assets/documents" },
        { label: "应计提卡片", value: String(preview?.expectedCount ?? 0), to: "/assets/depreciation" },
        { label: "缺工作量 / 异常", value: String(preview?.blockingErrors.length ?? 0), to: "/assets/workbench" },
        { label: "待制证金额", value: fmtAmount(rec?.unpostedAmount ?? 0), to: "/assets/posting" },
        { label: "总账核对差异", value: String(rec?.differences.length ?? 0), to: "/assets/check" },
    ]

    if (embedded && wb && !wb.openingConfirmed) {
        return <Page tabs={tabs} active={activeTab} onTabChange={onTabChange}>{legacyContent}</Page>
    }

    return (
        <Page tabs={tabs} active={activeTab} onTabChange={onTabChange}
            header={embedded ? undefined : <div className="flex items-center justify-between"><span className="font-semibold">月末工作台</span><PeriodStepper {...stepper} /></div>}>
            <StateBar loading={state.loading || busy} error={state.error} />
            {toast.node}
            {state.error && <div className="mb-3"><Btn onClick={state.retry}>重试</Btn></div>}
            {embedded ? (
                <ToolRow left={<PeriodStepper {...stepper} />} right={wb && <span className="text-sm">
                    {wb.lastCalculatedAt ? "已计提" : "尚未计提"} · 本期折旧 {fmtAmount(preview?.totalCharge ?? 0)}
                </span>} />
            ) : <>
                <div className="mb-4 rounded border border-slate-200 bg-slate-50 p-3 text-sm">
                    <div className="flex flex-wrap gap-6">
                        <span>账套状态：{wb?.moduleEnabled ? "已启用" : "未启用"}</span>
                        <span>期初：{wb?.openingConfirmed ? `已确认（启用月 ${wb.openingStartPeriod}）` : "未确认"}</span>
                        <span>最近计算：{wb?.lastCalculatedAt ? new Date(wb.lastCalculatedAt).toLocaleString("zh-CN") : "尚未计提"}</span>
                    </div>
                    <div className="mt-2 font-medium text-(--brand)">下一步：{wb?.nextAction ?? "初始化资产"}</div>
                </div>
                <div className="mb-4 grid grid-cols-2 gap-3 md:grid-cols-3 lg:grid-cols-6">
                    {todos.map((t) => (
                        <Link key={t.label} to={setPath(accountSetId, t.to)} className="rounded border border-slate-200 p-3 hover:border-(--brand)">
                            <div className="text-xs text-slate-500">{t.label}</div>
                            <div className="mt-1 text-lg font-semibold">{t.value}</div>
                        </Link>
                    ))}
                </div>
                {wb && !wb.openingConfirmed && <Link className="text-blue-700 underline" to={setPath(accountSetId, "/assets/manage?tab=opening")}>进入资产期初</Link>}
            </>}
            {preview && preview.workloads.length > 0 && (
                <section className="mb-3 space-y-2 rounded border p-3 text-sm">
                    <div>本月工作量（填 0 表示本月未使用，留空表示待补）</div>
                    {preview.workloads.map((item) => (
                        <label key={item.assetId} className="flex items-center gap-2">
                            <span>{item.label}</span>
                            <input className="w-32 border p-1" type="number" min="0" step="any" disabled={busy || !has("assets.edit") || !!wb?.lastCalculatedAt}
                                value={quantities[item.assetId] ?? item.quantity ?? ""}
                                onChange={(e) => setQuantities({ ...quantities, [item.assetId]: e.target.value })} />
                            <span>{item.unit}</span>
                        </label>
                    ))}
                    <Btn disabled={busy || !has("assets.edit") || !Object.keys(quantities).length} onClick={() => void act("保存工作量", async () => {
                        await api.accountsetsAccountSetIdFixedassetsV2PeriodsPeriodWorkloadsPut({
                            accountSetId, period: periodKey,
                            faV2SaveWorkloadsRequest: {
                                period: periodKey, inputRevision: preview.inputRevision,
                                items: preview.workloads.filter((w) => quantities[w.assetId] != null).map((w) => ({
                                    assetId: w.assetId, quantity: quantities[w.assetId] === "" ? null : Number(quantities[w.assetId]), unit: w.unit,
                                })),
                            },
                        })
                    })}>保存工作量并重新试算</Btn>
                </section>
            )}
            <ToolRow right={
                <div className="flex gap-2">
                    <Btn onClick={state.retry}>刷新</Btn>
                    <Btn variant="primary" disabled={busy || !has("assets.calculate") || !!wb?.lastCalculatedAt || Object.keys(quantities).length > 0 || !wb?.openingConfirmed || !preview || preview.blockingErrors.length > 0}
                        onClick={() => void act("确认计提", async () => {
                            if (!preview) return
                            await api.accountsetsAccountSetIdFixedassetsV2PeriodsPeriodConfirmPost({
                                accountSetId, period: periodKey,
                                faV2PeriodConfirmRequest: { period: periodKey, inputRevision: preview.inputRevision },
                            }, { headers: { "Idempotency-Key": faV2IdempotencyKey("fa-confirm") } })
                        })}>确认计提</Btn>
                    <Btn disabled={busy || !has("assets.post") || !has("vouchers.edit") || !rec || rec.unpostedAmount === 0}
                        onClick={() => void act("生成凭证", async () => {
                            await api.accountsetsAccountSetIdFixedassetsV2PostingsGeneratePost({
                                accountSetId,
                                faV2GeneratePostingRequest: { period: periodKey, word: "记", date: faV2Date(faV2MonthEnd(periodKey)) },
                            }, { headers: { "Idempotency-Key": faV2IdempotencyKey("fa-post") } })
                        })}>生成凭证</Btn>
                    <Btn disabled={busy || !has("assets.seal") || !rec || rec.differences.length > 0 || rec.unpostedAmount !== 0}
                        onClick={() => void act("封存期间", async () => {
                            await api.accountsetsAccountSetIdFixedassetsV2PeriodsPeriodSealPost({
                                accountSetId, period: periodKey, faV2PeriodSealRequest: { period: periodKey },
                            })
                        })}>{embedded ? "完成本月核算" : "封存期间"}</Btn>
                </div>
            } />
            {preview && preview.blockingErrors.length > 0 && (
                <div className="mt-3 rounded border border-amber-300 bg-amber-50 p-3 text-sm text-amber-900">
                    <div className="font-medium">计提阻断项（{preview.blockingErrors.length}）</div>
                    {preview.blockingErrors.slice(0, 10).map((e, i) => <div key={i}>· {e.message}</div>)}
                </div>
            )}
            {rec && (
                <div className="mt-4 text-sm text-slate-600">
                    期末原值 {fmtAmount(rec.closingCost)} · 期末累计 {fmtAmount(rec.closingAccum)} · 期末减值 {fmtAmount(rec.closingImpair)} ·
                    应处理 {rec.expectedCardCount} 卡 / 实际 {rec.actualCardCount} 卡
                </div>
            )}
        </Page>
    )
}

/** 卡片费用分摊行：按百分比拆分借方科目，合计需为 100。 */
type OpeningAllocationDraft = {
    debitAccountId: string; percent: number; deptId: string | null; projectId: string | null;
}

type OpeningCardDraft = {
    code: string; name: string; categoryId: string; startDate: string; originValue: number;
    accumulated: number; impairment: number; ytdCharge: number; usedMonths: number;
    totalMonths: number | null; residualRate: number | null; method: number; debitAccountId: string | null;
    usedQty: number; totalQty: number | null; allocations: OpeningAllocationDraft[];
    location?: string | null; manager?: string | null; occupant?: string | null;
    deptId?: string | null; projectId?: string | null; sourceRef?: string | null; excelRow?: number;
}

const emptyCard = (): OpeningCardDraft => ({
    code: "", name: "", categoryId: "", startDate: "", originValue: 0, accumulated: 0,
    impairment: 0, ytdCharge: 0, usedMonths: 0, totalMonths: null, residualRate: null,
    method: 1, debitAccountId: null, usedQty: 0, totalQty: null, allocations: [],
})

function toDateText(value: Date | string | null | undefined): string {
    if (!value) return ""
    if (typeof value === "string") {
        const m = /^(\d{4}-\d{2}-\d{2})/.exec(value)
        return m ? m[1] : value.slice(0, 10)
    }
    const d = new Date(value)
    return Number.isNaN(d.getTime()) ? "" : d.toISOString().slice(0, 10)
}

function fromCardInput(card: FaV2OpeningCardInput): OpeningCardDraft {
    return {
        code: card.code ?? "", name: card.name ?? "", categoryId: card.categoryId ?? "",
        startDate: toDateText(card.startDate), originValue: Number(card.originValue ?? 0),
        accumulated: Number(card.accumulated ?? 0), impairment: Number(card.impairment ?? 0),
        ytdCharge: Number(card.ytdCharge ?? 0), usedMonths: Number(card.usedMonths ?? 0),
        totalMonths: card.totalMonths ?? null, residualRate: card.residualRate ?? null,
        method: card.method ?? 1, debitAccountId: card.debitAccountId ?? null,
        usedQty: Number(card.usedQty ?? 0), totalQty: card.totalQty ?? null,
        allocations: (card.allocations ?? []).map((a) => ({
            debitAccountId: a.debitAccountId ?? "", percent: Number(a.percent ?? 0),
            deptId: a.deptId ?? null, projectId: a.projectId ?? null,
        })),
        location: card.location ?? null, manager: card.manager ?? null, occupant: card.occupant ?? null,
        deptId: card.deptId ?? null, projectId: card.projectId ?? null, sourceRef: card.sourceRef ?? null,
        excelRow: card.excelRow,
    }
}

const OPENING_ROLE_LABELS: Record<number, string> = {
    1: "固定资产原值",
    2: "累计折旧",
    3: "固定资产减值准备",
    4: "无形资产原值",
    5: "累计摊销",
    6: "无形资产减值准备",
    7: "长期待摊费用",
}

const OPENING_METHODS: Array<{ value: number; label: string }> = [
    { value: 1, label: "平均年限法" },
    { value: 2, label: "工作量法" },
    { value: 3, label: "双倍余额递减法" },
    { value: 4, label: "年数总和法" },
]

function periodToMonth(period: number): string {
    if (!period) return ""
    return `${Math.floor(period / 100)}-${String(period % 100).padStart(2, "0")}`
}

function monthToPeriod(value: string): number | null {
    const m = /^(\d{4})-(\d{1,2})$/.exec(value)
    if (!m) return null
    const month = Number(m[2])
    if (month < 1 || month > 12) return null
    return Number(m[1]) * 100 + month
}

function calcCard(card: OpeningCardDraft) {
    const origin = Number(card.originValue) || 0
    const accum = Number(card.accumulated) || 0
    const impair = Number(card.impairment) || 0
    const rate = card.residualRate ?? 0
    const residual = Math.round((origin * rate / 100) * 100) / 100
    const remainingBase = Math.max(0, origin - accum - impair - residual)
    const total = card.totalMonths ?? 0
    const used = Number(card.usedMonths) || 0
    const remainingMonths = Math.max(0, total - used)
    const firstMonth = total > 0 && used < total && remainingMonths > 0
        ? Math.min(Math.round((remainingBase / remainingMonths) * 100) / 100, remainingBase)
        : 0
    return { residual, remainingBase, remainingMonths, firstMonth }
}

async function downloadOpeningFile(url: string, token: string | null, fallbackName: string): Promise<string | null> {
    const res = await fetch(url, { headers: token ? { Authorization: `Bearer ${token}` } : undefined })
    if (!res.ok) {
        const body = await res.json().catch(() => null)
        const message = body && typeof body === "object" && "message" in body ? String((body as { message?: unknown }).message ?? "") : ""
        return message || `下载失败（HTTP ${res.status}）`
    }
    const disposition = res.headers.get("Content-Disposition") ?? ""
    const star = /filename\*=UTF-8''([^;\n]+)/i.exec(disposition)
    const plain = /filename="?([^";\n]+)"?/i.exec(disposition)
    const name = star ? decodeURIComponent(star[1]) : plain?.[1] ?? fallbackName
    const href = URL.createObjectURL(await res.blob())
    const a = document.createElement("a")
    a.href = href
    a.download = name
    a.click()
    URL.revokeObjectURL(href)
    return null
}

function balanceLabel(line: FaV2BalanceLineDto): string {
    return line.assistLabels && line.assistLabels !== line.accountLabel ? `${line.accountLabel} / ${line.assistLabels}` : line.accountLabel
}

function proposalLabel(p: FaV2GlProposalDto): string {
    return p.assistLabels && p.assistLabels !== p.accountLabel ? `${p.accountLabel} / ${p.assistLabels}` : p.accountLabel
}

/** 资产期初：设置期间和科目，录入卡片，核对后启用。 */
export function AssetOpening({ tabs, activeTab, onTabChange }: {
    tabs: string[]
    activeTab: number
    onTabChange: (index: number) => void
}) {
    const { has } = usePermissions()
    const { accountSetId, api } = useV2()
    const { token } = useAuth()
    const [step, setStep] = useState(0)
    const [noAssets, setNoAssets] = useState(false)
    const [preview, setPreview] = useState<FaV2OpeningPreviewDto | null>(null)
    const [cards, replaceCards] = useState<OpeningCardDraft[]>([])
    const [dirty, setDirty] = useState(false)
    function markEdited() {
        setDirty(true)
        setValidate(null)
        setGlPreview(null)
    }
    function setCards(next: Parameters<typeof replaceCards>[0]) {
        markEdited()
        replaceCards(next)
    }
    const [categories, setCategories] = useState<FixedAssetCategoryDto[]>([])
    const [accounts, setAccounts] = useState<AccountDto[]>([])
    const [roleAccounts, setRoleAccounts] = useState<Record<number, string>>({})
    const [startPeriodInput, setStartPeriodInput] = useState(0)
    const [baseStartPeriod, setBaseStartPeriod] = useState<number | null>(null)
    const [selectedRowKeys, setSelectedRowKeys] = useState<string[]>([])
    const [onlyFillEmpty, setOnlyFillEmpty] = useState(true)
    const [batchMonths, setBatchMonths] = useState("")
    const [batchResidual, setBatchResidual] = useState("")
    const [batchDebit, setBatchDebit] = useState("")
    const fileInputRef = useRef<HTMLInputElement | null>(null)
    const [importText, setImportText] = useState("")
    const [importResult, setImportResult] = useState<FaV2ImportPreviewDto | null>(null)
    const [validate, setValidate] = useState<FaV2OpeningValidateDto | null>(null)
    const [glPreview, setGlPreview] = useState<FaV2GlPreviewDto | null>(null)
    const [noAssetsConfirmed, setNoAssetsConfirmed] = useState(false)
    const [activated, setActivated] = useState<{ batchId: string; revision: number } | null>(null)
    const [error, setError] = useState<string | null>(null)
    const [busy, setBusy] = useState(false)
    const toast = useToast()
    // 保持用户选中的中途启用月，避免保存/重载后被后端草稿期间覆盖；用 ref 绕过 fetchPreview 闭包。
    const startPeriodRef = useRef(0)
    // 递增请求序号 + 当前账套快照，丢弃过期或跨账套的旧响应，防止互相覆盖。
    const reqSeqRef = useRef(0)
    const activeAccountSetRef = useRef(accountSetId)
    useEffect(() => { activeAccountSetRef.current = accountSetId }, [accountSetId])

    const confirmed = preview?.confirmed ?? false
    const readOnly = confirmed || !has("assets.configure") || !has("accounts.view")

    const [assistItems, setAssistItems] = useState<AssistItemDto[]>([])
    function setStartPeriod(value: number) {
        startPeriodRef.current = value
        setStartPeriodInput(value)
    }

    useEffect(() => {
        if (!accountSetId) return
        let active = true
        setAssistItems([])
        setCategories([])
        setAccounts([])
        const config = apiConfig(token)
        void new FixedAssetsApi(config).accountsetsAccountSetIdFixedassetsCategoriesGet({ accountSetId })
            .then((list) => { if (active) setCategories(list ?? []) }).catch(() => {})
        void new AccountsApi(config).accountsetsAccountSetIdAccountsGet({ accountSetId, leafOnly: true })
            .then((list) => { if (active) setAccounts(list ?? []) }).catch(() => {})
        const itemsApi = new AssistItemsApi(config)
        void Promise.all([4, 5].map((type) => itemsApi.accountsetsAccountSetIdAssistItemsGet({ accountSetId, type })))
            .then((lists) => { if (active) setAssistItems(lists.flat().filter((a) => a.isEnabled)) }).catch(() => {})
        return () => { active = false }
    }, [accountSetId, token])

    const fetchPreview = useCallback(async (options?: {
        startPeriod?: number
        mappings?: FaV2AccountMapping[] | null
        syncCards?: boolean
    }) => {
        if (!accountSetId) return null
        const reqId = ++reqSeqRef.current
        const requestedStart = options?.startPeriod ?? (startPeriodRef.current || undefined)
        setBusy(true); setError(null)
        try {
            const res = await api.accountsetsAccountSetIdFixedassetsV2OpeningsPreviewPost({
                accountSetId,
                faV2OpeningPreviewRequest: {
                    startPeriod: requestedStart ?? null,
                    mappings: options?.mappings ?? null,
                },
            })
            // 丢弃被更新的请求取代、或账套已切换的过期响应，避免跨账套覆盖当前视图。
            if (reqId !== reqSeqRef.current || activeAccountSetRef.current !== accountSetId) return null
            setPreview(res)
            setStartPeriod(res.startPeriod)
            // 基础月取账套启用月（accountSetStartPeriod）；未返回时退回落回期间。
            setBaseStartPeriod((prev) => prev ?? (res.accountSetStartPeriod || res.startPeriod))
            // 用户已选的 roleAccounts 作为首选默认科目，仅用后端派生值补齐未映射角色，不覆盖用户选择。
            const nextMap: Record<number, string> = {}
            for (const line of res.lines) {
                if (line.scope === 1 && line.role > 0 && !line.assistKey) nextMap[line.role] = line.accountId
            }
            setRoleAccounts((prev) => ({ ...nextMap, ...prev }))
            if (options?.syncCards !== false) {
                replaceCards((res.cards ?? []).map(fromCardInput))
                setDirty(false)
            }
            setGlPreview(null)
            setValidate(null)
            setSelectedRowKeys([])
            // 刷新后已确认批次恢复只读核对详情。
            if (res.confirmed) setStep(2)
            return res
        } catch (err) {
            if (reqId === reqSeqRef.current && activeAccountSetRef.current === accountSetId) setError(await faV2Error(err))
            return null
        } finally {
            if (reqId === reqSeqRef.current && activeAccountSetRef.current === accountSetId) setBusy(false)
        }
    }, [accountSetId, api])

    useEffect(() => {
        setNoAssets(false); setStep(0); setPreview(null); replaceCards([]); setDirty(false); setImportResult(null)
        setValidate(null); setGlPreview(null); setRoleAccounts({}); setSelectedRowKeys([])
        setNoAssetsConfirmed(false); setActivated(null); setBaseStartPeriod(null)
        setStartPeriod(0); setError(null); setImportText("")
        void fetchPreview({ syncCards: true })
    }, [fetchPreview])

    const batchId = preview?.batchId ?? null
    const revision = preview?.revision ?? 0
    const sourceToken = preview?.sourceToken ?? ""

    function mappingsFrom(map: Record<number, string>): FaV2AccountMapping[] {
        return Object.entries(map)
            .filter(([, accountId]) => Boolean(accountId))
            .map(([role, accountId]) => ({ accountId, role: Number(role), assistKey: "" }))
    }

    function changeMapping(role: number, accountId: string) {
        const next = { ...roleAccounts }
        if (accountId) next[role] = accountId
        else delete next[role]
        markEdited()
        setRoleAccounts(next)
        void fetchPreview({
            startPeriod: startPeriodInput || undefined,
            mappings: mappingsFrom(next),
            syncCards: false,
        })
    }

    function changeStartPeriod(value: string) {
        const period = monthToPeriod(value)
        if (!period) return
        markEdited()
        setStartPeriod(period)
        void fetchPreview({
            startPeriod: period,
            mappings: mappingsFrom(roleAccounts),
            syncCards: false,
        })
    }

    function toCardInput(card: OpeningCardDraft): FaV2OpeningCardInput {
        const allocations = card.allocations.filter((a) => a.debitAccountId)
        const hasAllocations = allocations.length > 0
        return {
            code: card.code.trim(),
            name: card.name.trim(),
            categoryId: card.categoryId || "00000000-0000-0000-0000-000000000000",
            startDate: faV2Date(card.startDate),
            originValue: Number(card.originValue) || 0,
            accumulated: Number(card.accumulated) || 0,
            impairment: Number(card.impairment) || 0,
            ytdCharge: Number(card.ytdCharge) || 0,
            usedMonths: Number(card.usedMonths) || 0,
            usedQty: Number(card.usedQty) || 0,
            totalQty: card.totalQty == null ? null : Number(card.totalQty),
            totalMonths: card.totalMonths == null ? null : Number(card.totalMonths),
            residualRate: card.residualRate == null ? null : Number(card.residualRate),
            method: Number(card.method) || 1,
            // 存在分摊行时主借方置 null，由分摊行决定费用归属。
            debitAccountId: hasAllocations ? null : (card.debitAccountId || null),
            allocations: hasAllocations
                ? allocations.map((a) => ({
                    debitAccountId: a.debitAccountId,
                    percent: Number(a.percent) || 0,
                    deptId: a.deptId ?? null,
                    projectId: a.projectId ?? null,
                }))
                : null,
            deptId: card.deptId ?? null,
            projectId: card.projectId ?? null,
            location: card.location ?? null,
            manager: card.manager ?? null,
            occupant: card.occupant ?? null,
            sourceRef: card.sourceRef ?? null,
            excelRow: card.excelRow,
        }
    }

    function allocationSum(card: OpeningCardDraft): number {
        return card.allocations.reduce((sum, a) => sum + (Number(a.percent) || 0), 0)
    }

    function updateAllocation(index: number, ai: number, key: keyof OpeningAllocationDraft, value: unknown) {
        setCards((prev) => prev.map((c, i) => {
            if (i !== index) return c
            const allocations = c.allocations.map((a, j) => j === ai ? { ...a, [key]: value } : a)
            return { ...c, allocations }
        }))
        setValidate(null); setGlPreview(null)
    }

    function addAllocation(index: number) {
        setCards((prev) => prev.map((c, i) => i === index
            ? { ...c, allocations: [...c.allocations, { debitAccountId: "", percent: 0, deptId: null, projectId: null }] }
            : c))
        setValidate(null); setGlPreview(null)
    }

    function removeAllocation(index: number, ai: number) {
        setCards((prev) => prev.map((c, i) => {
            if (i !== index) return c
            const allocations = c.allocations.filter((_, j) => j !== ai)
            return { ...c, allocations }
        }))
        setValidate(null); setGlPreview(null)
    }

    async function persistDraft() {
        if (!preview) return null
        return await api.accountsetsAccountSetIdFixedassetsV2OpeningsDraftPut({
            accountSetId,
            faV2SaveOpeningDraftRequest: {
                startPeriod: preview.startPeriod,
                expectedRevision: revision,
                sourceToken,
                mappings: mappingsFrom(roleAccounts),
                cards: cards.map(toCardInput),
                noAssets,
            },
        }, { headers: { "Idempotency-Key": faV2IdempotencyKey("fa-opening-draft") } })
    }

    async function saveDraft(advance = true) {
        if (!preview) return
        if (readOnly) {
            toast.notify("期初已确认启用，处于只读核对状态；如需修改请先撤销启用。", "warning")
            return
        }
        if (noAssets && cards.length > 0) {
            toast.notify("当前已有期初卡片，不能按「无期初资产」保存；请清理卡片或改用其他场景。", "warning")
            return
        }
        const badAlloc = cards.find((c) => c.allocations.length > 0 && (c.allocations.some((a) => !a.debitAccountId || a.percent <= 0) || Math.abs(allocationSum(c) - 100) > 0.000001))
        if (badAlloc) {
            toast.notify(`卡片「${badAlloc.code || badAlloc.name || "未命名"}」的费用分摊百分比合计须为 100，请修正后再保存。`, "error")
            return
        }
        setBusy(true); setError(null)
        try {
            const res = await persistDraft()
            if (!res) return
            setValidate(null)
            toast.notify(`期初草稿已保存（${res.cardCount} 张卡片，尚未启用，不生成凭证）`, "success")
            if (!await fetchPreview({ syncCards: true }) || !advance) return
            if (noAssets) {
                setStep(3)
                return
            }
            try {
                const v = await api.accountsetsAccountSetIdFixedassetsV2OpeningsValidatePost({
                    accountSetId,
                    faV2OpeningValidateRequest: {
                        batchId: res.batchId,
                        revision: res.revision,
                        sourceToken: res.sourceToken ?? sourceToken,
                    },
                })
                setValidate(v)
            } catch (err) {
                setError(await faV2Error(err))
            }
            setStep(2)
        } catch (err) {
            setError(await faV2Error(err))
        } finally {
            setBusy(false)
        }
    }

    function applyImportResult(res: FaV2ImportPreviewDto) {
        setImportResult(res)
        const incoming = (res.cards ?? []).map(fromCardInput)
        if (incoming.length === 0) return
        const actionByCode = new Map<string, string>()
        for (const row of res.rows) actionByCode.set(row.code.trim().toUpperCase(), row.action)
        setCards((prev) => {
            const byCode = new Map(prev.map((c) => [c.code.trim().toUpperCase(), c]))
            for (const card of incoming) {
                const key = card.code.trim().toUpperCase()
                const action = actionByCode.get(key) ?? "新增"
                if (action === "异常" || action === "冲突" || action === "相同") continue
                byCode.set(key, card)
            }
            return Array.from(byCode.values())
        })
        setValidate(null); setGlPreview(null)
    }

    async function uploadExcel(file: File) {
        setBusy(true); setError(null)
        try {
            const res = await api.accountsetsAccountSetIdFixedassetsV2OpeningsImportPost({
                accountSetId,
                file,
                batchId: batchId ?? undefined,
                expectedRevision: revision,
                startPeriod: preview?.startPeriod ?? startPeriodInput,
            })
            applyImportResult(res)
            toast.notify(
                `导入预检完成：新增/变更 ${res.added}，相同 ${res.unchanged}，冲突 ${res.conflicted}，待补 ${res.incomplete}，异常 ${res.errors.length}`,
                res.errors.length > 0 || res.conflicted > 0 ? "warning" : "success",
            )
        } catch (err) {
            setError(await faV2Error(err))
        } finally {
            setBusy(false)
        }
    }

    async function runTextImportPreview() {
        const resolveCategory = (text: string) => {
            const lower = text.toLowerCase()
            return categories.find((c) => c.id === text || (c.code ?? "").toLowerCase() === lower || c.name === text)?.id ?? text
        }
        const resolveAccount = (text: string) => {
            const lower = text.toLowerCase()
            return accounts.find((a) => a.id === text || (a.code ?? "").toLowerCase() === lower || a.name === text)?.id ?? text
        }
        const rows: OpeningCardDraft[] = importText.split(/\r?\n/).filter((l) => l.trim()).map((line, i) => {
            const [code = "", name = "", categoryText = "", startDate = "", originValue = "0", accumulated = "0",
                totalMonths = "", residualRate = "", usedMonths = "0", debitText = ""] = line.split(",").map((s) => s.trim())
            return {
                ...emptyCard(), code, name, categoryId: resolveCategory(categoryText), startDate,
                originValue: Number(originValue), accumulated: Number(accumulated),
                totalMonths: totalMonths ? Number(totalMonths) : null,
                residualRate: residualRate ? Number(residualRate) : null,
                usedMonths: Number(usedMonths), debitAccountId: debitText ? resolveAccount(debitText) : null,
                impairment: 0, ytdCharge: 0, method: 1, excelRow: i + 1,
            }
        })
        setBusy(true); setError(null)
        try {
            const res = await api.accountsetsAccountSetIdFixedassetsV2OpeningsImportPreviewPost({
                accountSetId,
                faV2ImportPreviewRequest: {
                    batchId,
                    expectedRevision: revision,
                    startPeriod: preview?.startPeriod ?? 0,
                    rows: rows.map(toCardInput),
                },
            })
            applyImportResult(res)
        } catch (err) {
            setError(await faV2Error(err))
        } finally {
            setBusy(false)
        }
    }

    async function runValidate() {
        if (!batchId) return
        setBusy(true); setError(null)
        try {
            setValidate(await api.accountsetsAccountSetIdFixedassetsV2OpeningsValidatePost({
                accountSetId, faV2OpeningValidateRequest: { batchId, revision, sourceToken },
            }))
        } catch (err) {
            setError(await faV2Error(err))
        } finally {
            setBusy(false)
        }
    }

    // 刷新后已确认批次：自动拉取核对结果，恢复只读核对详情。
    useEffect(() => {
        if (confirmed && batchId && validate === null) void runValidate()
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [confirmed, batchId])

    async function runGlPreview() {
        if (!batchId) return
        setBusy(true); setError(null)
        try {
            setGlPreview(await api.accountsetsAccountSetIdFixedassetsV2OpeningsGlPreviewPost({
                accountSetId, batchId, revision,
            }))
        } catch (err) {
            setError(await faV2Error(err))
        } finally {
            setBusy(false)
        }
    }

    async function runGlApply() {
        if (!batchId || !glPreview) return
        if (!window.confirm("确认仅写入预览中「可写入」的空白科目期初？不会生成凭证，也不会启用资产。")) return
        setBusy(true); setError(null)
        try {
            const res = await api.accountsetsAccountSetIdFixedassetsV2OpeningsGlApplyPost({
                accountSetId,
                faV2GlApplyRequest: {
                    batchId, revision, proposalToken: glPreview.proposalToken,
                    confirmedAccountIds: glPreview.proposals
                        .filter((p) => p.action === "可写入")
                        .map((p) => p.accountId),
                },
            }, { headers: { "Idempotency-Key": faV2IdempotencyKey("fa-gl-apply") } })
            toast.notify(`已写入 ${res.writtenCount} 个科目期初；资产启用仍需单独确认`, "success")
            await fetchPreview({ syncCards: false })
        } catch (err) {
            setError(await faV2Error(err))
        } finally {
            setBusy(false)
        }
    }

    async function activate() {
        if (readOnly) {
            toast.notify("期初已确认启用，如需重新启用请先撤销。", "warning")
            return
        }
        if (noAssets && !noAssetsConfirmed) {
            toast.notify("请先勾选确认「无期初资产」后再启用。", "error")
            return
        }
        if (noAssets && cards.length > 0) {
            toast.notify("当前存在期初卡片，不能按「无期初资产」启用；请清理卡片或改用其他场景。", "error")
            return
        }
        if (!noAssets && !validate?.ready) {
            toast.notify("请先完成并通过「逐项核对与首月试算」。", "error")
            return
        }
        if (!batchId) {
            toast.notify("请先保存期初草稿后再确认启用。", "error")
            return
        }
        const prompt = noAssets
            ? "确认相关资产科目无余额且无期初资产，并启用资产模块？"
            : "确认冻结资产期初并启用？只登记资产期初，不生成购入或折旧凭证。"
        if (!window.confirm(prompt)) return
        setBusy(true); setError(null)
        try {
            const res = await api.accountsetsAccountSetIdFixedassetsV2OpeningsActivatePost({
                accountSetId,
                faV2OpeningActivateRequest: {
                    batchId, revision, sourceToken,
                    noAssets,
                },
            }, { headers: { "Idempotency-Key": faV2IdempotencyKey("fa-opening-activate") } })
            setActivated({ batchId: res.batchId, revision })
            toast.notify(noAssets ? "已按「无期初资产」启用" : "资产初始化已启用", "success")
            await fetchPreview({ syncCards: false })
        } catch (err) {
            setError(await faV2Error(err))
        } finally {
            setBusy(false)
        }
    }

    async function reopen() {
        const targetBatchId = activated?.batchId ?? batchId
        if (!targetBatchId) return
        const reason = window.prompt("撤销启用不会自动回滚总账期初，请填写撤销原因：", "资产期初需要重新核对")
        if (!reason) return
        setBusy(true); setError(null)
        try {
            await api.accountsetsAccountSetIdFixedassetsV2OpeningsReopenPost({
                accountSetId,
                faV2OpeningReopenRequest: { batchId: targetBatchId, revision: activated?.revision ?? revision, reason },
            })
            setActivated(null)
            toast.notify("已撤销资产启用，草稿卡片已恢复，可继续编辑并重新启用", "success")
            if (await fetchPreview({ syncCards: true })) setStep(noAssets ? 3 : 1)
        } catch (err) {
            setError(await faV2Error(err))
        } finally {
            setBusy(false)
        }
    }

    function updateCard(index: number, key: keyof OpeningCardDraft, value: unknown) {
        if (readOnly) return
        setCards((prev) => prev.map((c, i) => i === index ? { ...c, [key]: value } : c))
        setValidate(null); setGlPreview(null)
    }

    function removeCard(index: number) {
        if (readOnly) return
        setCards((prev) => prev.filter((_, i) => i !== index))
        setSelectedRowKeys([]); setValidate(null); setGlPreview(null)
    }

    function isFieldEmpty(card: OpeningCardDraft, field: "totalMonths" | "residualRate" | "debitAccountId") {
        if (field === "totalMonths") return card.totalMonths == null
        if (field === "residualRate") return card.residualRate == null
        return !card.debitAccountId
    }

    function applyBatch(field: "totalMonths" | "residualRate" | "debitAccountId") {
        const indexes = selectedRowKeys.map(Number).filter((n) => Number.isInteger(n) && n >= 0 && n < cards.length)
        if (indexes.length === 0) {
            toast.notify("请先勾选要批量修改的行", "warning")
            return
        }
        let value: number | string | null
        if (field === "totalMonths") {
            const n = Number(batchMonths)
            if (!batchMonths || !Number.isFinite(n) || n <= 0) {
                toast.notify("请输入大于 0 的预计总月数", "error")
                return
            }
            value = Math.round(n)
        } else if (field === "residualRate") {
            const n = Number(batchResidual)
            if (batchResidual === "" || !Number.isFinite(n) || n < 0 || n > 100) {
                toast.notify("请输入 0-100 的净残值率", "error")
                return
            }
            value = n
        } else {
            if (!batchDebit) {
                toast.notify("请选择折旧（摊销）对应科目", "error")
                return
            }
            value = batchDebit
        }
        const targets = onlyFillEmpty ? indexes.filter((i) => isFieldEmpty(cards[i], field)) : indexes
        if (targets.length === 0) {
            toast.notify("选中行均已填写；如需覆盖请取消「仅补未填项」", "warning")
            return
        }
        const overwrite = targets.filter((i) => !isFieldEmpty(cards[i], field)).length
        if (overwrite > 0 && !window.confirm(`将覆盖 ${overwrite} 行已填值，确认继续？`)) return
        setCards((prev) => prev.map((c, i) => targets.includes(i) ? { ...c, [field]: value } : c))
        setSelectedRowKeys([]); setValidate(null); setGlPreview(null)
        toast.notify(`已批量设置 ${targets.length} 行`, "success")
    }

    const selectedIndexes = selectedRowKeys.map(Number).filter((n) => Number.isInteger(n) && n >= 0 && n < cards.length)
    const batchEmptyCount = (field: "totalMonths" | "residualRate" | "debitAccountId") =>
        selectedIndexes.filter((i) => isFieldEmpty(cards[i], field)).length
    const batchImpactText = (field: "totalMonths" | "residualRate" | "debitAccountId") => {
        if (selectedIndexes.length === 0) return "请先勾选行"
        const empty = batchEmptyCount(field)
        if (onlyFillEmpty) return `将影响 ${empty} 行`
        return `将影响 ${selectedIndexes.length} 行${selectedIndexes.length - empty > 0 ? `（覆盖 ${selectedIndexes.length - empty} 行已填）` : ""}`
    }

    const cols: Col[] = [
        { title: "科目 / 辅助组合", key: "label", render: (r: Row) => balanceLabel(r as unknown as FaV2BalanceLineDto) },
        { title: "角色", key: "role", render: (r: Row) => OPENING_ROLE_LABELS[Number(r.role)] ?? (Number(r.scope) === 2 ? "辅助组合" : "—") },
        { title: "总账应有余额", key: "gl", align: "right", render: (r: Row) => fmtAmount(Number(r.glAmount ?? 0)) },
        { title: "卡片合计", key: "card", align: "right", render: (r: Row) => fmtAmount(Number(r.cardAmount ?? 0)) },
        { title: "差额（总账－卡片）", key: "diff", align: "right", render: (r: Row) => {
            const v = Number(r.difference ?? 0)
            return <span className={v === 0 ? "text-emerald-700" : "font-semibold text-red-600"}>{fmtAmount(v)}</span>
        } },
    ]

    function dimensions(row: OpeningAllocationDraft | OpeningCardDraft, idx: number, ai?: number) {
        return (["deptId", "projectId"] as const).map((key) => {
            const label = key === "deptId" ? "部门" : "项目"
            const items = assistItems.filter((a) => a.type === (key === "deptId" ? 4 : 5))
            return <select key={key} disabled={readOnly} aria-label={label} className="w-24 border p-1 text-xs"
                value={row[key] ?? ""} onChange={(e) => ai == null ? updateCard(idx, key, e.target.value || null)
                    : updateAllocation(idx, ai, key, e.target.value || null)}>
                <option value="">{label}</option>
                {row[key] && !items.some((a) => a.id === row[key]) && <option value={row[key]!}>待核对{label}</option>}
                {items.map((a) => <option key={a.id} value={a.id}>{a.code} {a.name}</option>)}
            </select>
        })
    }

    const cardCols: Col[] = [
        { title: "使用部门 / 项目", key: "dimensions", width: "205px", render: (r: Row) => dimensions(cards[Number(r.__rowKey)], Number(r.__rowKey)) },
        { title: "资产编号", key: "code", width: "120px", render: (r: Row) => <input disabled={readOnly} className="w-full border p-1 text-xs disabled:bg-slate-100" value={String(r.code ?? "")} onChange={(e) => updateCard(Number(r.__rowKey), "code", e.target.value)} /> },
        { title: "名称", key: "name", width: "150px", render: (r: Row) => <input disabled={readOnly} className="w-full border p-1 text-xs disabled:bg-slate-100" value={String(r.name ?? "")} onChange={(e) => updateCard(Number(r.__rowKey), "name", e.target.value)} /> },
        { title: "资产类别", key: "categoryId", width: "190px", render: (r: Row) => (
            <select disabled={readOnly} className="w-full border p-1 text-xs disabled:bg-slate-100" value={String(r.categoryId ?? "")} onChange={(e) => updateCard(Number(r.__rowKey), "categoryId", e.target.value)}>
                <option value="">请选择类别</option>
                {categories.map((c) => <option key={c.id} value={c.id ?? ""}>{c.code} {c.name}</option>)}
            </select>
        ) },
        { title: "开始使用日", key: "startDate", width: "140px", render: (r: Row) => <input type="date" disabled={readOnly} className="w-full border p-1 text-xs disabled:bg-slate-100" value={String(r.startDate ?? "")} onChange={(e) => updateCard(Number(r.__rowKey), "startDate", e.target.value)} /> },
        { title: "原值", key: "originValue", align: "right", width: "110px", render: (r: Row) => <input type="number" disabled={readOnly} className="w-full border p-1 text-right text-xs disabled:bg-slate-100" value={Number(r.originValue ?? 0)} onChange={(e) => updateCard(Number(r.__rowKey), "originValue", Number(e.target.value))} /> },
        { title: "期初累计", key: "accumulated", align: "right", width: "110px", render: (r: Row) => <input type="number" disabled={readOnly} className="w-full border p-1 text-right text-xs disabled:bg-slate-100" value={Number(r.accumulated ?? 0)} onChange={(e) => updateCard(Number(r.__rowKey), "accumulated", Number(e.target.value))} /> },
        { title: "减值准备", key: "impairment", align: "right", width: "100px", render: (r: Row) => <input type="number" disabled={readOnly} className="w-full border p-1 text-right text-xs disabled:bg-slate-100" value={Number(r.impairment ?? 0)} onChange={(e) => updateCard(Number(r.__rowKey), "impairment", Number(e.target.value))} /> },
        { title: "当年已提", key: "ytdCharge", align: "right", width: "100px", render: (r: Row) => <input type="number" disabled={readOnly} className="w-full border p-1 text-right text-xs disabled:bg-slate-100" value={Number(r.ytdCharge ?? 0)} onChange={(e) => updateCard(Number(r.__rowKey), "ytdCharge", Number(e.target.value))} /> },
        { title: "总月数", key: "totalMonths", align: "right", width: "90px", render: (r: Row) => <input type="number" disabled={readOnly} className="w-full border p-1 text-right text-xs disabled:bg-slate-100" value={r.totalMonths == null ? "" : Number(r.totalMonths)} onChange={(e) => updateCard(Number(r.__rowKey), "totalMonths", e.target.value ? Number(e.target.value) : null)} /> },
        { title: "残值率%", key: "residualRate", align: "right", width: "90px", render: (r: Row) => <input type="number" disabled={readOnly} className="w-full border p-1 text-right text-xs disabled:bg-slate-100" value={r.residualRate == null ? "" : Number(r.residualRate)} onChange={(e) => updateCard(Number(r.__rowKey), "residualRate", e.target.value ? Number(e.target.value) : null)} /> },
        { title: "已提月数", key: "usedMonths", align: "right", width: "90px", render: (r: Row) => <input type="number" disabled={readOnly} className="w-full border p-1 text-right text-xs disabled:bg-slate-100" value={Number(r.usedMonths ?? 0)} onChange={(e) => updateCard(Number(r.__rowKey), "usedMonths", Number(e.target.value))} /> },
        { title: "工作量总量", key: "totalQty", align: "right", width: "100px", render: (r: Row) => <input type="number" disabled={readOnly} placeholder="工作量法" className="w-full border p-1 text-right text-xs disabled:bg-slate-100" value={r.totalQty == null ? "" : Number(r.totalQty)} onChange={(e) => updateCard(Number(r.__rowKey), "totalQty", e.target.value ? Number(e.target.value) : null)} /> },
        { title: "已用量", key: "usedQty", align: "right", width: "90px", render: (r: Row) => <input type="number" disabled={readOnly} placeholder="工作量法" className="w-full border p-1 text-right text-xs disabled:bg-slate-100" value={Number(r.usedQty ?? 0)} onChange={(e) => updateCard(Number(r.__rowKey), "usedQty", Number(e.target.value))} /> },
        { title: "折旧方法", key: "method", width: "135px", render: (r: Row) => (
            <select disabled={readOnly} className="w-full border p-1 text-xs disabled:bg-slate-100" value={String(Number(r.method ?? 1))} onChange={(e) => updateCard(Number(r.__rowKey), "method", Number(e.target.value))}>
                {OPENING_METHODS.map((m) => <option key={m.value} value={m.value}>{m.label}</option>)}
            </select>
        ) },
        { title: "折旧对应科目", key: "debitAccountId", width: "190px", render: (r: Row) => {
            const card = r as unknown as OpeningCardDraft
            if (card.allocations.length > 0) return <span className="text-xs text-slate-500">由费用分摊决定（主科目留空）</span>
            return (
                <select disabled={readOnly} className="w-full border p-1 text-xs disabled:bg-slate-100" value={String(r.debitAccountId ?? "")} onChange={(e) => updateCard(Number(r.__rowKey), "debitAccountId", e.target.value || null)}>
                    <option value="">请选择科目</option>
                    {accounts.map((a) => <option key={a.id} value={a.id ?? ""}>{a.code} {a.name}</option>)}
                </select>
            )
        } },
        { title: "费用分摊", key: "allocations", width: "260px", render: (r: Row) => {
            const idx = Number(r.__rowKey)
            const card = r as unknown as OpeningCardDraft
            const sum = allocationSum(card)
            const balanced = Math.abs(sum - 100) <= 0.01
            if (readOnly && card.allocations.length === 0) return <span className="text-xs text-slate-400">—</span>
            return (
                <div className="space-y-1 text-xs">
                    {card.allocations.length > 0 && (
                        <div className={balanced ? "text-emerald-700" : "font-medium text-red-600"}>合计 {sum}%{balanced ? "" : "（须为 100）"}</div>
                    )}
                    {card.allocations.map((a, ai) => (
                        <div key={ai} className="flex flex-wrap items-center gap-1">
                            <select disabled={readOnly} className="min-w-0 flex-1 border p-1 text-xs disabled:bg-slate-100" value={a.debitAccountId}
                                onChange={(e) => updateAllocation(idx, ai, "debitAccountId", e.target.value)}>
                                <option value="">选择借方科目</option>
                                {accounts.map((ac) => <option key={ac.id} value={ac.id ?? ""}>{ac.code} {ac.name}</option>)}
                            </select>
                            <input type="number" disabled={readOnly} className="w-14 border p-1 text-right text-xs disabled:bg-slate-100" value={a.percent}
                                onChange={(e) => updateAllocation(idx, ai, "percent", Number(e.target.value))} />
                            <span className="text-slate-400">%</span>
                            {!readOnly && <Btn variant="link" onClick={() => removeAllocation(idx, ai)}>删</Btn>}
                            {dimensions(a, idx, ai)}
                        </div>
                    ))}
                    {!readOnly && <Btn variant="link" onClick={() => addAllocation(idx)}>+ 添加分摊</Btn>}
                </div>
            )
        } },
        { title: "残值", key: "residual", align: "right", width: "95px", render: (r: Row) => fmtAmount(calcCard(r as unknown as OpeningCardDraft).residual) },
        { title: "剩余可提额", key: "remainingBase", align: "right", width: "110px", render: (r: Row) => fmtAmount(calcCard(r as unknown as OpeningCardDraft).remainingBase) },
        { title: "剩余月数", key: "remainingMonths", align: "right", width: "90px", render: (r: Row) => String(calcCard(r as unknown as OpeningCardDraft).remainingMonths) },
        { title: "首月试算", key: "firstMonth", align: "right", width: "105px", render: (r: Row) => fmtAmount(calcCard(r as unknown as OpeningCardDraft).firstMonth) },
        { title: "操作", key: "op", width: "70px", render: (r: Row) => readOnly ? <span className="text-xs text-slate-400">只读</span> : <Btn variant="link" onClick={() => removeCard(Number(r.__rowKey))}>删除</Btn> },
    ]

    const midStartNote = baseStartPeriod != null && startPeriodInput > baseStartPeriod

    return (
        <Page tabs={tabs} active={activeTab} onTabChange={(index) => {
            if (busy || (dirty && !window.confirm("期初有未保存的修改，确定离开资产初始化吗？"))) return
            onTabChange(index)
        }}>
            <StateBar loading={busy} error={error} />
            {toast.node}
            <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
                <span className="text-sm text-slate-600">启用月以前已在用的资产在这里录入，原值和累计折旧需与总账核对。</span>
                {!readOnly && (noAssets
                    ? <Btn disabled={busy} onClick={() => { markEdited(); setNoAssets(false); setNoAssetsConfirmed(false); setStep(1) }}>返回录入卡片</Btn>
                    : <Btn disabled={busy || cards.length > 0} onClick={() => { markEdited(); setNoAssets(true); setStep(3) }}>无期初资产</Btn>)}
            </div>
            <div className="mb-3 flex flex-wrap items-center gap-4 rounded border border-slate-200 p-2 text-xs">
                <label className="flex items-center gap-2">资产启用月
                    <input type="month" disabled={readOnly} className="border p-1 text-xs disabled:bg-slate-100" value={periodToMonth(startPeriodInput)} onChange={(e) => changeStartPeriod(e.target.value)} />
                </label>
                <span>账套启用月：{baseStartPeriod != null ? periodToMonth(baseStartPeriod) : "—"}</span>
                <span>截止日：{preview ? toDateText(preview.asOfDate) : "—"}</span>
                {midStartNote && <span className="font-medium text-amber-700">中途启用：只读取得截至上月末余额，禁止反写建账期初。</span>}
            </div>
            {confirmed && (
                <div className="mb-3 flex flex-wrap items-center justify-between gap-2 rounded border border-emerald-300 bg-emerald-50 p-2 text-xs text-emerald-900">
                    <span>期初已确认启用（{preview?.cardCount ?? 0} 张卡片），当前为只读核对详情；不支持保存草稿或反写科目期初。</span>
                    <div className="flex gap-2">
                        <Btn disabled={busy || !has("assets.export")} onClick={() => {
                            const query = batchId ? `?batchId=${batchId}` : ""
                            const err = downloadOpeningFile(`/api/accountsets/${accountSetId}/fixedassets/v2/openings/export${query}`, token, "资产期初卡片.xlsx")
                            void err.then((msg) => { if (msg) toast.notify(msg, "error") })
                        }}>导出期初卡片</Btn>
                        <Btn disabled={busy || !has("assets.reverse") || !batchId} onClick={() => void reopen()}>撤销启用</Btn>
                    </div>
                </div>
            )}
            {preview?.batchId && !confirmed && (
                <div className="mb-3 flex items-center justify-between rounded border border-blue-200 bg-blue-50 p-2 text-xs text-blue-900">
                    <span>检测到已保存的期初草稿（{preview.cardCount} 张卡片），已回填可继续编辑。</span>
                    <Btn onClick={() => setStep(1)}>继续编辑草稿</Btn>
                </div>
            )}
            <div className="mb-4 flex flex-wrap gap-2 text-sm">
                {["期间与科目", "期初卡片", "核对与启用"].map((s, i) => (
                    <button key={s} disabled={busy || (noAssets && i === 1)} onClick={() => setStep(noAssets && i === 2 ? 3 : i)} className={`rounded border px-3 py-1 ${Math.min(step, 2) === i ? "border-(--brand) bg-(--brand) text-white" : "border-slate-200"}`}>{s}</button>
                ))}
            </div>
            {dirty && step >= 2 && !readOnly && (
                <div className="mb-3 flex items-center gap-2 rounded border border-amber-300 bg-amber-50 p-2 text-xs">
                    卡片、期间或科目已变更，请先保存再核对。
                    <Btn disabled={busy} onClick={() => void saveDraft()}>保存并重新核对</Btn>
                </div>
            )}
            {step === 0 && (
                <div className="space-y-3">
                    <ToolRow left={<Btn variant="primary" disabled={busy || readOnly} onClick={() => void fetchPreview({ startPeriod: startPeriodInput || undefined, mappings: mappingsFrom(roleAccounts), syncCards: false })}>从总账获取期初</Btn>}
                        right={<Btn onClick={() => setStep(noAssets ? 3 : 1)}>{noAssets ? "核对与启用" : "下一步：期初卡片"}</Btn>} />
                    <div className="rounded border border-slate-200 p-3">
                        <div className="mb-2 text-xs font-medium text-slate-600">控制科目映射（按账套实际末级科目选择；修改后立即重算差额；所选为默认科目，额外类别原值科目由后端自动补齐，不覆盖你的选择）</div>
                        <div className="grid gap-2 md:grid-cols-2 xl:grid-cols-3">
                            {[1, 2, 3, 4, 5, 6, 7].map((role) => (
                                <label key={role} className="flex items-center gap-2 text-xs">
                                    <span className="w-32 shrink-0 text-slate-500">{OPENING_ROLE_LABELS[role]}</span>
                                    <select disabled={readOnly} className="min-w-0 flex-1 border p-1 text-xs disabled:bg-slate-100" value={roleAccounts[role] ?? ""} onChange={(e) => changeMapping(role, e.target.value)}>
                                        <option value="">未映射</option>
                                        {accounts.map((a) => <option key={a.id} value={a.id ?? ""}>{a.code} {a.name}</option>)}
                                    </select>
                                </label>
                            ))}
                        </div>
                    </div>
                    <Table cols={cols} rows={(preview?.lines ?? []) as unknown as Row[]} empty="暂无总账取数结果" />
                    <div className="text-xs text-slate-500">只读获取：不修改总账、不自动建卡、不生成凭证。{preview?.canWriteGl ? "当前仍处建账阶段（与账套同月启用且未记账），可由卡片生成科目期初建议。" : "当前账套已记账或非建账阶段，不支持从资产端反写科目期初。"}</div>
                    {preview && preview.anomalies.length > 0 && (
                        <div className="rounded border border-amber-300 bg-amber-50 p-2 text-xs text-amber-900">
                            取数异常 {preview.anomalies.length} 项：{preview.anomalies.slice(0, 5).map((e) => `第 ${e.row} 行 ${e.message}`).join("；")}
                        </div>
                    )}
                </div>
            )}
            {step === 1 && (
                <div className="space-y-3">
                    <ToolRow left={
                        <div className="flex flex-wrap gap-2">
                            <Btn disabled={readOnly} onClick={() => setCards([...cards, emptyCard()])}>手工录卡</Btn>
                            <Btn disabled={busy || !has("assets.import")} onClick={() => {
                                const err = downloadOpeningFile(`/api/accountsets/${accountSetId}/fixedassets/v2/openings/template`, token, "资产初始化导入模板.xlsx")
                                void err.then((msg) => { if (msg) toast.notify(msg, "error") })
                            }}>下载导入模板</Btn>
                            <Btn disabled={busy || !has("assets.export")} onClick={() => {
                                const query = batchId ? `?batchId=${batchId}` : ""
                                const err = downloadOpeningFile(`/api/accountsets/${accountSetId}/fixedassets/v2/openings/export${query}`, token, "资产期初卡片.xlsx")
                                void err.then((msg) => { if (msg) toast.notify(msg, "error") })
                            }}>导出当前草稿</Btn>
                            <Btn disabled={busy || readOnly || !has("assets.import")} onClick={() => fileInputRef.current?.click()}>导入 Excel</Btn>
                            <input ref={fileInputRef} type="file" accept=".xlsx" className="hidden"
                                onChange={(e) => {
                                    const file = e.target.files?.[0] ?? null
                                    if (file) void uploadExcel(file)
                                    e.target.value = ""
                                }} />
                        </div>
                    } right={<Btn disabled={busy} onClick={() => dirty ? void saveDraft() : setStep(2)}>下一步：核对与试算</Btn>} />
                    {!readOnly && (
                    <div className="rounded border border-slate-200 p-2 text-xs">
                        <div className="mb-2 flex flex-wrap items-center gap-2">
                            <CheckBox label="仅补未填项（不覆盖已有值）" checked={onlyFillEmpty} onChange={setOnlyFillEmpty} />
                            <span className="text-slate-500">已勾选 {selectedIndexes.length} 行</span>
                            <input type="number" className="w-24 border p-1 text-xs" placeholder="总月数" value={batchMonths} onChange={(e) => setBatchMonths(e.target.value)} />
                            <Btn disabled={busy || selectedIndexes.length === 0} onClick={() => applyBatch("totalMonths")}>批量设总月数</Btn>
                            <span className="text-slate-500">{batchImpactText("totalMonths")}</span>
                            <input type="number" className="w-24 border p-1 text-xs" placeholder="残值率%" value={batchResidual} onChange={(e) => setBatchResidual(e.target.value)} />
                            <Btn disabled={busy || selectedIndexes.length === 0} onClick={() => applyBatch("residualRate")}>批量设残值率</Btn>
                            <span className="text-slate-500">{batchImpactText("residualRate")}</span>
                            <select className="w-48 border p-1 text-xs" value={batchDebit} onChange={(e) => setBatchDebit(e.target.value)}>
                                <option value="">选择折旧对应科目</option>
                                {accounts.map((a) => <option key={a.id} value={a.id ?? ""}>{a.code} {a.name}</option>)}
                            </select>
                            <Btn disabled={busy || selectedIndexes.length === 0} onClick={() => applyBatch("debitAccountId")}>批量设对应科目</Btn>
                            <span className="text-slate-500">{batchImpactText("debitAccountId")}</span>
                        </div>
                        <div className="text-slate-500">Excel 支持编码或名称匹配类别/科目；导出文件可直接修改后回导。计算列（残值、剩余可提额、剩余月数、首月试算）只读展示。</div>
                    </div>
                    )}
                    {importResult && (
                        <div className="rounded border border-slate-200 p-2 text-xs">
                            新增/变更 {importResult.added} · 相同 {importResult.unchanged} · 冲突 {importResult.conflicted} · 待补 {importResult.incomplete} · 异常 {importResult.errors.length}
                            {importResult.rows.some((r) => r.action !== "相同" && r.action !== "新增") && (
                                <div className="mt-1 space-y-0.5 text-slate-600">
                                    {importResult.rows.filter((r) => r.action !== "相同" && r.action !== "新增").slice(0, 10).map((r) => (
                                        <div key={`${r.row}-${r.code}`}>第 {r.row} 行 {r.code}：{r.action}{r.message ? `（${r.message}）` : ""}</div>
                                    ))}
                                </div>
                            )}
                        </div>
                    )}
                    <Table selectable selectedRowKeys={selectedRowKeys} onSelectedRowsChange={setSelectedRowKeys}
                        cols={cardCols} rows={cards.map((c, i) => ({ ...c, __rowKey: String(i) }))} empty="尚未录入期初卡片" />
                    {!readOnly && (
                        <details className="rounded border border-slate-200 p-2 text-xs">
                            <summary className="cursor-pointer text-slate-600">可选：粘贴逗号分隔明细预检（资产编号,名称,类别编码或名称,开始使用日期,原值,期初累计,总月数,残值率,已提月数,折旧对应科目编码或名称）</summary>
                            <textarea value={importText} onChange={(e) => setImportText(e.target.value)} rows={3}
                                className="mt-2 w-full rounded border border-slate-300 p-2 text-xs" />
                            <Btn className="mt-2" onClick={() => void runTextImportPreview()} disabled={!has("assets.import") || !importText.trim() || busy}>解析粘贴内容</Btn>
                        </details>
                    )}
                    {!readOnly && (
                        <ToolRow right={<div className="flex gap-2"><Btn disabled={busy} onClick={() => void saveDraft(false)}>保存草稿</Btn><Btn variant="primary" disabled={busy} onClick={() => void saveDraft()}>保存并进入核对</Btn></div>} />
                    )}
                </div>
            )}
            {step === 2 && (
                <div className="space-y-3">
                    <ToolRow left={<div className="flex gap-2">
                        <Btn onClick={() => void runValidate()} disabled={busy || dirty || !batchId}>逐项核对与首月试算</Btn>
                        <Btn onClick={() => void runGlPreview()} disabled={busy || dirty || !batchId || !preview?.canWriteGl || readOnly}>生成科目期初建议</Btn>
                    </div>} right={readOnly ? <span className="self-center text-xs text-emerald-700">{confirmed ? "已确认启用 · 只读核对，如需修改请撤销启用" : "当前没有资产期初配置权限"}</span> : null} />
                    <Table cols={cols} rows={(validate?.lines ?? preview?.lines ?? []) as unknown as Row[]} empty="暂无核对明细" />
                    {cards.some((c) => c.method === 2) && <div className="text-xs text-amber-800">工作量法待月末录入实际工作量后计算，未计入首月预计金额。</div>}
                    {validate && (
                        <div className={`rounded border p-3 text-sm ${validate.ready ? "border-emerald-300 bg-emerald-50" : "border-red-300 bg-red-50"}`}>
                            核对结论：{validate.ready ? "通过" : "未通过"} · 差额 {fmtAmount(validate.differenceTotal)} ·
                            全账套试算 借 {fmtAmount(validate.trialDebit)} / 贷 {fmtAmount(validate.trialCredit)} ·
                            首月预计折旧 {fmtAmount(validate.firstMonthCharge)}
                            {validate.rowErrors.map((e, i) => <div key={i} className="mt-1">· 第 {e.row} 行 {e.column}：{e.message}</div>)}
                        </div>
                    )}
                    {glPreview && (
                        <div className="space-y-2">
                            <Table cols={[
                                { title: "目标科目", key: "label", render: (r: Row) => proposalLabel(r as unknown as FaV2GlProposalDto) },
                                { title: "现有余额", key: "current", align: "right", render: (r: Row) => fmtAmount(Number(r.currentAmount ?? 0)) },
                                { title: "目标余额", key: "target", align: "right", render: (r: Row) => fmtAmount(Number(r.targetAmount ?? 0)) },
                                { title: "动作", key: "action", render: (r: Row) => String(r.action ?? "") },
                            ]} rows={glPreview.proposals as unknown as Row[]} empty="无可建议写入的空白科目" />
                            <div className="flex gap-2">
                                <Btn variant="primary" disabled={busy || !has("accounts.edit") || dirty || readOnly || !glPreview.proposals.length || glPreview.proposals.some((p) => p.action !== "可写入") || glPreview.trialDifference !== 0}
                                    onClick={() => void runGlApply()}>确认写入科目期初</Btn>
                                <span className="self-center text-xs text-slate-500">全账套试算：借 {fmtAmount(glPreview.trialDebit)} / 贷 {fmtAmount(glPreview.trialCredit)}（差额 {fmtAmount(glPreview.trialDifference)}）</span>
                            </div>
                        </div>
                    )}
                </div>
            )}
            {(step === 3 || (step === 2 && !readOnly)) && (
                <div className="space-y-3">
                    {noAssets ? (
                        <div className="rounded border border-amber-300 bg-amber-50 p-3 text-sm text-amber-900">
                            <div className="font-medium">无期初资产启用</div>
                            <div className="mt-1 text-xs">将检查总账相关资产科目（固定资产、累计折旧、无形资产、累计摊销、长期待摊、减值准备）余额及在账卡片；任一非零会被拒绝。首月购入走日常新增。</div>
                            {cards.length > 0 && <div className="mt-2 text-xs font-medium text-red-700">当前草稿仍有 {cards.length} 张卡片，不能按无期初资产启用。</div>}
                            <div className="mt-2">
                                <CheckBox label="我已核对总账与资产卡片，确认无期初资产" checked={noAssetsConfirmed} onChange={setNoAssetsConfirmed} />
                            </div>
                        </div>
                    ) : (
                        <p className="mt-3 text-xs text-slate-600">启用后锁定期初数据。</p>
                    )}
                    <ToolRow left={<div className="flex gap-2">
                        {!readOnly && !batchId && <Btn disabled={busy} onClick={() => void saveDraft()}>保存草稿</Btn>}
                    </div>} right={<div className="flex gap-2">
                        {!readOnly && <Btn variant="primary" disabled={busy || dirty || !batchId || (noAssets ? !noAssetsConfirmed || cards.length > 0 : !validate?.ready)}
                            onClick={() => void activate()}>确认启用</Btn>}
                    </div>} />
                </div>
            )}
        </Page>
    )
}

/** 单据中心：按单号 / 类型 / 状态 / 期间查单，发起与撤回、生效、冲销。 */
export function AssetDocuments() {
    const { accountSetId, periodKey, api } = useV2()
    const [kind, setKind] = useState("2")
    const [assetId, setAssetId] = useState("")
    const [costDelta, setCostDelta] = useState("0")
    const [reason, setReason] = useState("")
    const [busy, setBusy] = useState(false)
    const toast = useToast()
    const state = useAsync(async () => {
        if (!accountSetId) return null
        return await api.accountsetsAccountSetIdFixedassetsV2DocumentsGet({ accountSetId, period: periodKey, pageSize: 100 })
    }, [accountSetId, periodKey])

    async function create() {
        if (!assetId.trim()) { toast.notify("请填写卡片 ID", "error"); return }
        setBusy(true)
        try {
            await api.accountsetsAccountSetIdFixedassetsV2DocumentsPost({
                accountSetId,
                faV2CreateDocumentRequest: {
                    kind: Number(kind), way: "业务单据",
                    docDate: faV2Date(`${String(periodKey).slice(0, 4)}-${String(periodKey).slice(4, 6)}-01`),
                    period: periodKey, reason: reason || "业务变动",
                    lines: [{ assetId: assetId.trim(), costDelta: Number(costDelta), accumDelta: 0, proceedsExTax: 0, outputTax: 0, fee: 0, inputTax: 0 }],
                },
            }, { headers: { "Idempotency-Key": faV2IdempotencyKey("fa-doc") } })
            toast.notify("单据已创建", "success")
            setReason(""); setAssetId(""); setCostDelta("0")
            state.retry()
        } catch (err) {
            toast.notify(await faV2Error(err), "error")
        } finally {
            setBusy(false)
        }
    }

    async function action(id: string, op: "apply" | "withdraw" | "reverse") {
        setBusy(true)
        try {
            if (op === "apply") await api.accountsetsAccountSetIdFixedassetsV2DocumentsDocumentIdApplyPost({ accountSetId, documentId: id })
            if (op === "withdraw") await api.accountsetsAccountSetIdFixedassetsV2DocumentsDocumentIdWithdrawPost({ accountSetId, documentId: id })
            if (op === "reverse") await api.accountsetsAccountSetIdFixedassetsV2DocumentsDocumentIdReversePost({
                accountSetId, documentId: id, faV2ReverseReasonRequest: { reason: "资产端冲销" },
            })
            toast.notify("操作成功", "success")
            state.retry()
        } catch (err) {
            toast.notify(await faV2Error(err), "error")
        } finally {
            setBusy(false)
        }
    }

    const statusText: Record<number, string> = { 1: "草稿", 2: "待执行", 3: "已生效", 4: "已冲销", 5: "已作废" }
    return (
        <Page>
            <StateBar loading={state.loading || busy} error={state.error} />
            {toast.node}
            {state.error && <div className="mb-3"><Btn onClick={state.retry}>重试</Btn></div>}
            <div className="mb-4 flex flex-wrap items-end gap-2 rounded border border-slate-200 p-3 text-xs">
                <label>类型<select className="ml-1 border p-1" value={kind} onChange={(e) => setKind(e.target.value)}>
                    <option value="2">购入</option><option value="3">调拨</option><option value="4">价值调整</option>
                    <option value="5">估计变更</option><option value="8">处置</option><option value="11">更正</option>
                </select></label>
                <label>卡片ID<input className="ml-1 w-64 border p-1" value={assetId} onChange={(e) => setAssetId(e.target.value)} placeholder="资产卡片 ID" /></label>
                <label>原值差额<input className="ml-1 w-28 border p-1 text-right" type="number" value={costDelta} onChange={(e) => setCostDelta(e.target.value)} /></label>
                <label>原因<input className="ml-1 w-48 border p-1" value={reason} onChange={(e) => setReason(e.target.value)} /></label>
                <Btn variant="primary" disabled={busy} onClick={() => void create()}>发起单据</Btn>
            </div>
            <Table cols={[
                { title: "单号", key: "docNo" },
                { title: "类型", key: "kind", render: (r: Row) => String(r.kind ?? "") },
                { title: "状态", key: "status", render: (r: Row) => statusText[Number(r.status)] ?? String(r.status ?? "") },
                { title: "期间", key: "period" },
                { title: "影响金额", key: "impact", align: "right", render: (r: Row) => fmtAmount(Number(r.impactAmount ?? 0)) },
                { title: "操作", key: "op", render: (r: Row) => (
                    <div className="flex gap-1">
                        <Btn variant="link" disabled={busy} onClick={() => void action(String(r.id), "apply")}>生效</Btn>
                        <Btn variant="link" disabled={busy} onClick={() => void action(String(r.id), "withdraw")}>撤回</Btn>
                        <Btn variant="link" disabled={busy} onClick={() => void action(String(r.id), "reverse")}>冲销</Btn>
                    </div>
                ) },
            ]} rows={(state.data?.items ?? []).map((d) => ({ ...d, __rowKey: d.id }))} empty="暂无单据" />
        </Page>
    )
}

/** 凭证中心：待制证预览、生成凭证，并对账总账口径。 */
export function AssetPosting() {
    const { has } = usePermissions()
    const { accountSetId, periodKey, stepper, api } = useV2()
    const [busy, setBusy] = useState(false)
    const toast = useToast()
    const state = useAsync(async () => {
        if (!accountSetId) return null
        const [preview, rec] = await Promise.all([
            api.accountsetsAccountSetIdFixedassetsV2PostingsPreviewGet({ accountSetId, period: periodKey }),
            api.accountsetsAccountSetIdFixedassetsV2PeriodsPeriodReconciliationGet({ accountSetId, period: periodKey }),
        ])
        return { preview, rec }
    }, [accountSetId, periodKey])

    async function generate() {
        setBusy(true)
        try {
            const res = await api.accountsetsAccountSetIdFixedassetsV2PostingsGeneratePost({
                accountSetId,
                faV2GeneratePostingRequest: { period: periodKey, word: "记", date: faV2Date(faV2MonthEnd(periodKey)) },
            }, { headers: { "Idempotency-Key": faV2IdempotencyKey("fa-posting") } })
            toast.notify(`已生成凭证 ${res.voucherRef}，来源 ${res.sourceCount} 条`, "success")
            state.retry()
        } catch (err) {
            toast.notify(await faV2Error(err), "error")
        } finally {
            setBusy(false)
        }
    }

    return (
        <Page header={<PeriodStepper {...stepper} />}>
            <StateBar loading={state.loading || busy} error={state.error} />
            {toast.node}
            {state.error && <div className="mb-3"><Btn onClick={state.retry}>重试</Btn></div>}
            <ToolRow right={<Btn variant="primary" disabled={busy || !has("assets.post") || !has("vouchers.edit") || !state.data?.preview.sources.length} onClick={() => void generate()}>生成凭证</Btn>} />
            <div className="my-3 grid grid-cols-2 gap-3 text-sm md:grid-cols-4">
                <div className="rounded border p-3">借方合计<div className="font-semibold">{fmtAmount(state.data?.preview.totalDebit ?? 0)}</div></div>
                <div className="rounded border p-3">贷方合计<div className="font-semibold">{fmtAmount(state.data?.preview.totalCredit ?? 0)}</div></div>
                <div className="rounded border p-3">未制证金额<div className="font-semibold">{fmtAmount(state.data?.rec.unpostedAmount ?? 0)}</div></div>
                <div className="rounded border p-3">核对差异<div className="font-semibold">{state.data?.rec.differences.length ?? 0}</div></div>
            </div>
            <Table cols={[
                { title: "来源", key: "movement", render: (r: Row) => String(r.movementId ?? "").slice(0, 8) },
                { title: "卡片", key: "asset", render: (r: Row) => String(r.assetId ?? "").slice(0, 8) },
                { title: "方向", key: "side", render: (r: Row) => Number(r.side) === 1 ? "借" : "贷" },
                { title: "金额", key: "amount", align: "right", render: (r: Row) => fmtAmount(Number(r.amount ?? 0)) },
                { title: "摘要", key: "summary" },
            ]} rows={(state.data?.preview.sources ?? []).map((s, i) => ({ ...s, __rowKey: String(i) }))}
                empty={state.data?.preview.blockingErrors.length ? state.data.preview.blockingErrors.map((e) => e.message).join("；") : "暂无待制证来源"} />
        </Page>
    )
}

type PhysicalDraft = { actualLocation: string; actualOccupant: string; result: string; note: string }
type ReviewDraft = { decision: string; reason: string }

const inventoryStatusText: Record<number, string> = { 1: "盘点中", 2: "已完成" }
const inventoryResultText: Record<number, string> = { 1: "未盘", 2: "正常", 3: "盘亏", 4: "盘盈" }

/** 资产盘点 v2：冻结清单 → 录入实盘 → 复核 → 差异处理（调拨/盘亏/盘盈）→ 完成。 */
export function AssetInventory() {
    const { accountSetId, periodKey, stepper, api } = useV2()
    const [busy, setBusy] = useState(false)
    const toast = useToast()
    const [title, setTitle] = useState("")
    const [deptFilter, setDeptFilter] = useState("")
    const [locationFilter, setLocationFilter] = useState("")
    const [detail, setDetail] = useState<FaV2InventoryDetailDto | null>(null)
    const [gainName, setGainName] = useState("")
    const [gainCode, setGainCode] = useState("")
    const [gainLocation, setGainLocation] = useState("")
    const [physical, setPhysical] = useState<Record<string, PhysicalDraft>>({})
    const [review, setReview] = useState<Record<string, ReviewDraft>>({})
    const [handling, setHandling] = useState<Record<string, string>>({})

    const list = useAsync(async () => {
        if (!accountSetId) return null
        return await api.accountsetsAccountSetIdFixedassetsV2InventoriesGet({
            accountSetId, period: periodKey, pageSize: 100,
        })
    }, [accountSetId, periodKey])

    useEffect(() => {
        setDetail(null)
        setPhysical({})
        setReview({})
        setHandling({})
    }, [accountSetId, periodKey])

    async function refreshDetail() {
        if (!detail) return
        const next = await api.accountsetsAccountSetIdFixedassetsV2InventoriesInventoryIdGet({
            accountSetId, inventoryId: detail.id,
        })
        setDetail(next)
    }

    async function run(label: string, action: () => Promise<void>) {
        setBusy(true)
        try {
            await action()
            toast.notify(`${label}成功`, "success")
        } catch (err) {
            toast.notify(await faV2Error(err), "error")
        } finally {
            setBusy(false)
        }
    }

    async function openDetail(inventoryId: string) {
        setBusy(true)
        try {
            setDetail(await api.accountsetsAccountSetIdFixedassetsV2InventoriesInventoryIdGet({ accountSetId, inventoryId }))
            setPhysical({})
            setReview({})
            setHandling({})
        } catch (err) {
            toast.notify(await faV2Error(err), "error")
        } finally {
            setBusy(false)
        }
    }

    async function createInventory() {
        if (!title.trim()) { toast.notify("请填写盘点单标题", "error"); return }
        setBusy(true)
        try {
            const created = await api.accountsetsAccountSetIdFixedassetsV2InventoriesPost({
                accountSetId,
                faV2InventoryCreateRequest: {
                    title: title.trim(),
                    period: periodKey,
                    deptFilter: deptFilter.trim() || null,
                    locationFilter: locationFilter.trim() || null,
                    remark: null,
                },
            })
            toast.notify("盘点单已创建并冻结清单", "success")
            setTitle("")
            list.retry()
            await openDetail(created.id)
        } catch (err) {
            toast.notify(await faV2Error(err), "error")
        } finally {
            setBusy(false)
        }
    }

    async function addGainLine() {
        if (!detail) return
        if (!gainName.trim()) { toast.notify("请填写盘盈资产名称", "error"); return }
        await run("登记盘盈候选", async () => {
            await api.accountsetsAccountSetIdFixedassetsV2InventoriesInventoryIdLinesPost({
                accountSetId,
                inventoryId: detail.id,
                faV2InventoryGainLineRequest: {
                    name: gainName.trim(),
                    code: gainCode.trim() || null,
                    location: gainLocation.trim() || null,
                },
            })
            setGainName(""); setGainCode(""); setGainLocation("")
            await refreshDetail()
        })
    }

    function physicalDraft(line: FaV2InventoryLineDto): PhysicalDraft {
        return physical[line.id] ?? {
            actualLocation: line.actualLocation ?? line.location ?? "",
            actualOccupant: line.actualOccupant ?? "",
            result: line.result === 1 ? "2" : String(line.result),
            note: line.note ?? "",
        }
    }

    async function savePhysical(line: FaV2InventoryLineDto) {
        if (!detail) return
        const draft = physicalDraft(line)
        await run("保存实盘结果", async () => {
            await api.accountsetsAccountSetIdFixedassetsV2InventoriesInventoryIdLinesLineIdPut({
                accountSetId,
                inventoryId: detail.id,
                lineId: line.id,
                faV2InventoryRecordLineRequest: {
                    result: Number(draft.result),
                    note: draft.note.trim() || null,
                    actualLocation: draft.actualLocation.trim() || null,
                    actualOccupant: draft.actualOccupant.trim() || null,
                    expectedRevision: line.revision,
                },
            })
            setPhysical({})
            await refreshDetail()
        })
    }

    async function submitReview(line: FaV2InventoryLineDto) {
        if (!detail) return
        const draft = review[line.id] ?? { decision: "2", reason: "" }
        if (Number(draft.decision) === 3 && !draft.reason.trim()) {
            toast.notify("驳回必须填写理由", "error")
            return
        }
        await run("复核", async () => {
            const next = await api.accountsetsAccountSetIdFixedassetsV2InventoriesInventoryIdReviewPost({
                accountSetId,
                inventoryId: detail.id,
                faV2InventoryReviewRequest: {
                    items: [{
                        lineId: line.id,
                        expectedRevision: line.revision,
                        decision: Number(draft.decision),
                        reason: draft.reason.trim() || null,
                    }],
                },
            })
            setReview({})
            setDetail(next)
        })
    }

    async function resolveLine(line: FaV2InventoryLineDto) {
        if (!detail) return
        const mode = handling[line.id] ?? (line.assetId ? (line.result === 3 ? "loss" : "confirm") : "gain")
        const payload: FaV2InventoryResolveRequest = {
            lineId: line.id,
            handling: mode,
            expectedRevision: line.revision,
        }
        if (mode === "transfer") {
            const location = window.prompt("目标存放地点", line.actualLocation ?? line.location ?? "")
            if (location === null) return
            const occupant = window.prompt("目标使用人", line.actualOccupant ?? "")
            if (occupant === null) return
            payload.targetLocation = location
            payload.targetOccupant = occupant
        } else if (mode === "loss") {
            const counter = window.prompt("清理科目（对方科目）ID")
            if (!counter) return
            payload.counterAccountId = counter.trim()
        } else if (mode === "gain") {
            const categoryId = window.prompt("资产类别 ID")
            if (!categoryId) return
            const cost = window.prompt("盘盈估值原值", String(line.revision > 0 ? 0 : 0))
            if (!cost) return
            const counter = window.prompt("待处理财产损溢科目 ID")
            if (!counter) return
            payload.categoryId = categoryId.trim()
            payload.cost = Number(cost)
            payload.counterAccountId = counter.trim()
            payload.code = line.code ?? undefined
            payload.name = line.name
        }
        await run("差异处理", async () => {
            const res = await api.accountsetsAccountSetIdFixedassetsV2InventoriesInventoryIdResolvePost({
                accountSetId, inventoryId: detail.id, faV2InventoryResolveRequest: payload,
            })
            toast.notify(res.message || "差异已处理", "success")
            await refreshDetail()
            list.retry()
        })
    }

    async function completeInventory() {
        if (!detail) return
        if (!window.confirm("确认完成盘点？完成后不可再修改明细。")) return
        await run("完成盘点", async () => {
            setDetail(await api.accountsetsAccountSetIdFixedassetsV2InventoriesInventoryIdCompletePost({
                accountSetId, inventoryId: detail.id,
            }))
            list.retry()
        })
    }

    const editing = detail?.status === 1
    return (
        <Page header={<div className="flex items-center justify-between"><span className="font-semibold">资产盘点</span><PeriodStepper {...stepper} /></div>}>
            <StateBar loading={list.loading || busy} error={list.error} />
            {toast.node}
            {list.error && <div className="mb-3"><Btn onClick={list.retry}>重试</Btn></div>}
            <div className="mb-4 flex flex-wrap items-end gap-2 rounded border border-slate-200 p-3 text-xs">
                <label>盘点单标题<input className="ml-1 w-52 border p-1" value={title} onChange={(e) => setTitle(e.target.value)} placeholder="如：年度固定资产盘点" /></label>
                <label>部门筛选<input className="ml-1 w-32 border p-1" value={deptFilter} onChange={(e) => setDeptFilter(e.target.value)} /></label>
                <label>地点筛选<input className="ml-1 w-32 border p-1" value={locationFilter} onChange={(e) => setLocationFilter(e.target.value)} /></label>
                <Btn variant="primary" disabled={busy} onClick={() => void createInventory()}>新建盘点并冻结清单</Btn>
                <span className="self-center text-slate-500">期间 {periodKey}，冻结后卡片版本变化将要求复盘</span>
            </div>
            <Table cols={[
                { title: "盘点单", key: "title" },
                { title: "期间", key: "period" },
                { title: "状态", key: "status", render: (r: Row) => inventoryStatusText[Number(r.status)] ?? String(r.status ?? "") },
                { title: "明细行", key: "lineCount", align: "right" },
                { title: "差异行", key: "differenceCount", align: "right" },
                { title: "待复核", key: "pendingReviewCount", align: "right" },
                { title: "操作", key: "op", render: (r: Row) => (
                    <Btn variant="link" disabled={busy} onClick={() => void openDetail(String(r.id))}>查看</Btn>
                ) },
            ]} rows={((list.data?.items ?? []) as unknown as Row[]).map((r) => ({ ...r, __rowKey: String(r.id) }))} empty="暂无盘点单" />
            {detail && (
                <div className="mt-5 space-y-3">
                    <div className="flex flex-wrap items-center justify-between gap-2 rounded border border-(--brand)/30 bg-slate-50 p-3 text-sm">
                        <div>
                            <span className="font-semibold">{detail.title}</span>
                            <span className="ml-2 text-slate-500">期间 {detail.period} · {inventoryStatusText[detail.status] ?? detail.status}</span>
                            {detail.reviewedAt && <span className="ml-2 text-xs text-slate-500">复核于 {new Date(detail.reviewedAt).toLocaleString("zh-CN")}</span>}
                        </div>
                        {editing && <Btn variant="primary" disabled={busy} onClick={() => void completeInventory()}>完成盘点</Btn>}
                    </div>
                    {editing && (
                        <div className="flex flex-wrap items-end gap-2 rounded border border-slate-200 p-3 text-xs">
                            <label>盘盈名称<input className="ml-1 w-40 border p-1" value={gainName} onChange={(e) => setGainName(e.target.value)} /></label>
                            <label>资产编号<input className="ml-1 w-32 border p-1" value={gainCode} onChange={(e) => setGainCode(e.target.value)} /></label>
                            <label>地点<input className="ml-1 w-28 border p-1" value={gainLocation} onChange={(e) => setGainLocation(e.target.value)} /></label>
                            <Btn disabled={busy} onClick={() => void addGainLine()}>登记盘盈候选</Btn>
                            <span className="self-center text-slate-500">盘盈候选不自动建卡，需经复核后在建卡处理中补充估值依据</span>
                        </div>
                    )}
                    <Table cols={[
                        { title: "资产", key: "code", render: (r: Row) => {
                            const line = r as unknown as FaV2InventoryLineDto
                            return <div><div>{line.code || "（待建卡）"} {line.name}</div>
                                <div className="text-xs text-slate-500">{line.dept || "-"} · {line.location || "-"} · 账面：{line.bookStatusText}</div></div>
                        } },
                        { title: "实盘结果", key: "result", render: (r: Row) => {
                            const line = r as unknown as FaV2InventoryLineDto
                            const draft = physicalDraft(line)
                            return (
                                <div className="flex flex-col gap-1">
                                    <select className="border p-1 text-xs" disabled={!editing || line.processed} value={draft.result}
                                        onChange={(e) => setPhysical((p) => ({ ...p, [line.id]: { ...draft, result: e.target.value } }))}>
                                        <option value="2">正常</option>
                                        <option value="3">盘亏</option>
                                        {!line.assetId && <option value="4">盘盈</option>}
                                    </select>
                                    <input className="w-28 border p-1 text-xs" placeholder="实盘地点" disabled={!editing || line.processed} value={draft.actualLocation}
                                        onChange={(e) => setPhysical((p) => ({ ...p, [line.id]: { ...draft, actualLocation: e.target.value } }))} />
                                    <input className="w-24 border p-1 text-xs" placeholder="使用人" disabled={!editing || line.processed} value={draft.actualOccupant}
                                        onChange={(e) => setPhysical((p) => ({ ...p, [line.id]: { ...draft, actualOccupant: e.target.value } }))} />
                                    <input className="w-32 border p-1 text-xs" placeholder="备注" disabled={!editing || line.processed} value={draft.note}
                                        onChange={(e) => setPhysical((p) => ({ ...p, [line.id]: { ...draft, note: e.target.value } }))} />
                                    <Btn variant="link" disabled={busy || !editing || line.processed} onClick={() => void savePhysical(line)}>保存实盘</Btn>
                                </div>
                            )
                        } },
                        { title: "现状", key: "progress", render: (r: Row) => {
                            const line = r as unknown as FaV2InventoryLineDto
                            const reviewDraft = review[line.id] ?? { decision: "2", reason: "" }
                            return (
                                <div className="flex flex-col gap-1">
                                    <span>{inventoryResultText[line.result] ?? line.result}</span>
                                    <span className="text-xs text-slate-500">{line.processed ? "已处理" : "未处理"}
                                        {line.decision != null ? ` · 复核：${line.decision === 2 ? "确认" : line.decision === 3 ? "驳回" : line.decision === 4 ? "要求复盘" : "待复核"}` : " · 未复核"}</span>
                                    {editing && !line.processed && (
                                        <>
                                            <select className="border p-1 text-xs" value={reviewDraft.decision}
                                                onChange={(e) => setReview((p) => ({ ...p, [line.id]: { ...reviewDraft, decision: e.target.value } }))}>
                                                <option value="2">确认</option>
                                                <option value="3">驳回</option>
                                                <option value="4">要求复盘</option>
                                            </select>
                                            <input className="w-28 border p-1 text-xs" placeholder="复核理由" value={reviewDraft.reason}
                                                onChange={(e) => setReview((p) => ({ ...p, [line.id]: { ...reviewDraft, reason: e.target.value } }))} />
                                            <Btn variant="link" disabled={busy} onClick={() => void submitReview(line)}>提交复核</Btn>
                                        </>
                                    )}
                                </div>
                            )
                        } },
                        { title: "差异处理", key: "handling", render: (r: Row) => {
                            const line = r as unknown as FaV2InventoryLineDto
                            if (!editing || line.processed || line.decision !== 2) return <span className="text-xs text-slate-400">—</span>
                            const defaultMode = line.assetId ? (line.result === 3 ? "loss" : "confirm") : "gain"
                            return (
                                <div className="flex flex-col gap-1">
                                    <select className="border p-1 text-xs" value={handling[line.id] ?? defaultMode}
                                        onChange={(e) => setHandling((p) => ({ ...p, [line.id]: e.target.value }))}>
                                        <option value="confirm">确认核实</option>
                                        {line.assetId && <option value="transfer">错位调拨</option>}
                                        {line.assetId && <option value="loss">盘亏处置</option>}
                                        {!line.assetId && <option value="gain">盘盈建卡</option>}
                                    </select>
                                    <Btn variant="link" disabled={busy} onClick={() => void resolveLine(line)}>执行处理</Btn>
                                </div>
                            )
                        } },
                    ]} rows={detail.lines.map((l) => ({ ...l, __rowKey: l.id })) as unknown as Row[]} empty="暂无盘点明细" />
                </div>
            )}
        </Page>
    )
}

const reportKinds: { value: string; label: string }[] = [
    { value: "summary", label: "资产汇总表" },
    { value: "depreciation", label: "折旧摊销明细表" },
    { value: "dep-summary", label: "折旧汇总表" },
    { value: "change-ledger", label: "资产变动表" },
    { value: "check", label: "逐期核对表" },
]

/** 资产报表中心：五类报表统一切换，按起止期间 / 部门 / 科目过滤，聚合下推由后端完成。 */
export function AssetReports() {
    const { accountSetId, periodKey, stepper, api } = useV2()
    const [kind, setKind] = useState("summary")
    const [fromInput, setFromInput] = useState(String(periodKey))
    const [toInput, setToInput] = useState(String(periodKey))
    const [deptInput, setDeptInput] = useState("")
    const [accountInput, setAccountInput] = useState("")
    const [query, setQuery] = useState({ from: periodKey, to: periodKey, dept: "", accountId: "" })

    useEffect(() => {
        setFromInput(String(periodKey))
        setToInput(String(periodKey))
        setDeptInput("")
        setAccountInput("")
        setQuery({ from: periodKey, to: periodKey, dept: "", accountId: "" })
    }, [accountSetId, periodKey])

    const state = useAsync(async () => {
        if (!accountSetId) return null
        return await api.accountsetsAccountSetIdFixedassetsV2ReportsKindGet({
            accountSetId,
            kind,
            fromPeriod: query.from,
            toPeriod: query.to,
            dept: query.dept || undefined,
            accountId: query.accountId || undefined,
        })
    }, [accountSetId, kind, query])

    const report = state.data
    return (
        <Page header={<div className="flex items-center justify-between"><span className="font-semibold">资产报表</span><PeriodStepper {...stepper} /></div>}>
            <StateBar loading={state.loading} error={state.error} />
            {state.error && <div className="mb-3"><Btn onClick={state.retry}>重试</Btn></div>}
            <div className="mb-4 flex flex-wrap gap-2">
                {reportKinds.map((k) => (
                    <button key={k.value} onClick={() => setKind(k.value)}
                        className={`rounded border px-3 py-1 text-sm ${kind === k.value ? "border-(--brand) bg-(--brand) text-white" : "border-slate-200"}`}>
                        {k.label}
                    </button>
                ))}
            </div>
            <div className="mb-4 flex flex-wrap items-end gap-2 rounded border border-slate-200 p-3 text-xs">
                <label>起始期间<input className="ml-1 w-24 border p-1" value={fromInput} onChange={(e) => setFromInput(e.target.value.replace(/\D/g, "").slice(0, 6))} placeholder="yyyyMM" /></label>
                <label>结束期间<input className="ml-1 w-24 border p-1" value={toInput} onChange={(e) => setToInput(e.target.value.replace(/\D/g, "").slice(0, 6))} placeholder="yyyyMM" /></label>
                <label>部门<input className="ml-1 w-28 border p-1" value={deptInput} onChange={(e) => setDeptInput(e.target.value)} /></label>
                <label>费用科目ID<input className="ml-1 w-64 border p-1" value={accountInput} onChange={(e) => setAccountInput(e.target.value)} /></label>
                <Btn variant="primary" disabled={!fromInput || !toInput} onClick={() => setQuery({
                    from: Number(fromInput), to: Number(toInput),
                    dept: deptInput.trim(), accountId: accountInput.trim(),
                })}>查询</Btn>
                <span className="self-center text-slate-500">合计金额 {fmtAmount(report?.totalAmount ?? 0)} · 行数 {report?.rowCount ?? 0}</span>
            </div>
            <Table cols={[
                { title: "项目", key: "label" },
                { title: "期间", key: "period", render: (r: Row) => (r.period == null ? "-" : String(r.period)) },
                { title: "期初原值", key: "openingCost", align: "right", render: (r: Row) => fmtAmount(Number(r.openingCost ?? 0)) },
                { title: "原值变动", key: "costChange", align: "right", render: (r: Row) => fmtAmount(Number(r.costChange ?? 0)) },
                { title: "折旧/摊销", key: "depreciation", align: "right", render: (r: Row) => fmtAmount(Number(r.depreciation ?? 0)) },
                { title: "本期转出", key: "outCost", align: "right", render: (r: Row) => fmtAmount(Number(r.outCost ?? 0)) },
                { title: "期末原值", key: "closingCost", align: "right", render: (r: Row) => fmtAmount(Number(r.closingCost ?? 0)) },
                { title: "期末累计", key: "closingAccum", align: "right", render: (r: Row) => fmtAmount(Number(r.closingAccum ?? 0)) },
                { title: "期末减值", key: "closingImpair", align: "right", render: (r: Row) => fmtAmount(Number(r.closingImpair ?? 0)) },
                { title: "金额", key: "amount", align: "right", render: (r: Row) => <span className="font-medium">{fmtAmount(Number(r.amount ?? 0))}</span> },
            ]} rows={((report?.rows ?? []) as unknown as Row[]).map((r, i) => ({ ...r, __rowKey: String(i) }))} empty="所选期间暂无报表数据" />
        </Page>
    )
}
