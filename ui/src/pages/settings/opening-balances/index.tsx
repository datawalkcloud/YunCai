import { useCallback, useEffect, useMemo, useRef, useState } from "react"
import { Alert, Button, Spin, Table, Tabs } from "antd"
import type { TableColumnsType } from "antd"
import {
    CalculatorIcon,
    CheckCircleIcon,
    CloseIcon,
    DownloadIcon,
    RefreshIcon,
    SaveIcon,
    UploadIcon,
    ErrorTriangleFilledIcon,
} from "tdesign-icons-react";

import { useAuth } from "@/auth/AuthContext"
import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext"
import {
    AccountsApi,
    CurrenciesApi,
    type CurrencyDto,
    type ForeignBalanceDto,
    type OpeningBalanceItem,
    type OpeningBalanceRowDto,
    type OpeningBalancesDto,
} from "@/apis-gen"
import { apiConfig, apiErrorMessage } from "@/lib/api-client"
import { fmtAmount } from "@/lib/format"
import { convertForeign, fxDerive } from "@/lib/foreign-currency"
import { cn } from "@/lib/utils"
import { SectionCard } from "@/components/page/section"
import { StatusPill } from "@/components/page/status-pill"
import { NumberField } from "@/components/fields/number-field"

/** 科目层级缩进：每级 1rem，等价原来的 paddingLeft: (level - 1) * 16。 */
const LEVEL_INDENT = ["", "pl-4", "pl-8", "pl-12", "pl-16", "pl-20", "pl-24", "pl-28", "pl-32", "pl-36"]

const DEFAULT_CONVERT_TYPE = 1

/** 单个币种格子的本地编辑态（undefined 表示未编辑，null 表示清空原币金额）。
 *  amount=原币、rate=汇率、base=折合本币：三者填其二反推其三，恒保持自洽。 */
type ForeignCellPatch = { amount?: number | null; rate?: number; base?: number | null }

/** 科目类别页签：与「期初」一致（资产/负债/共同/权益/成本/损益）；共同类在云财无对应枚举，暂列空页签。 */
const CATEGORY_TABS = [
    { value: 1, label: "资产" },
    { value: 2, label: "负债" },
    { value: -1, label: "共同" },
    { value: 3, label: "权益" },
    { value: 4, label: "成本" },
    { value: 5, label: "损益" },
]
function indentFor(level?: number): string {
    return LEVEL_INDENT[Math.max(0, Math.min(LEVEL_INDENT.length - 1, (level ?? 1) - 1))]
}

/**
 * 期初余额录入页：末级科目按余额方向录入期初余额（反方向余额用负数），
 * 非末级科目由下级自动汇总，底部实时试算平衡（借方合计 = 贷方合计）。
 */
export default function OpeningBalancesPage() {
    const { token } = useAuth()
    const accountSetId = useCurrentAccountSetId()

    const [data, setData] = useState<OpeningBalancesDto | null>(null)
    const [loading, setLoading] = useState(false)
    const [saving, setSaving] = useState(false)
    const [error, setError] = useState<string | null>(null)
    const [savedTip, setSavedTip] = useState(false)
    /** 试算平衡提示文案（点按钮时刷新）。 */
    const [checkMessage, setCheckMessage] = useState<string | null>(null)
    /** 期初导入：文件选择框与导入中标记。 */
    const importInputRef = useRef<HTMLInputElement>(null)
    const [importing, setImporting] = useState(false)
    // 本地未保存的修改：accountId -> 期初余额 / 期初数量。
    const [edits, setEdits] = useState<Record<string, number>>({})
    const [qtyEdits, setQtyEdits] = useState<Record<string, number>>({})
    /** 当前科目类别页签 */
    const [activeCategory, setActiveCategory] = useState(1)
    /** 币种列表（已过滤本位币），用于外币核算的汇率默认值与展示。 */
    const [currencies, setCurrencies] = useState<CurrencyDto[]>([])
    /** 外币本地未保存修改：accountId -> currencyId -> 编辑态。 */
    const [foreignEdits, setForeignEdits] = useState<Record<string, Record<string, ForeignCellPatch>>>({})

    const load = useCallback(async () => {
        if (!accountSetId) return
        setLoading(true)
        setError(null)
        try {
            const dto = await new AccountsApi(apiConfig(token)).accountsetsAccountSetIdAccountsOpeningBalancesGet({ accountSetId })
            setData(dto)
            setEdits({})
            setQtyEdits({})
            setForeignEdits({})
        } catch (err) {
            setError(await apiErrorMessage(err, "加载期初余额失败，请重试。"))
        } finally {
            setLoading(false)
        }
    }, [token, accountSetId])

    useEffect(() => {
        void load()
    }, [load])

    // 加载币种列表：过滤掉本位币，仅保留可用于外币核算的币种。
    useEffect(() => {
        if (!accountSetId) return
        let cancelled = false
        new CurrenciesApi(apiConfig(token))
            .accountsetsAccountSetIdCurrenciesGet({ accountSetId })
            .then((list) => {
                if (!cancelled) setCurrencies((list ?? []).filter((c) => !c.isBase))
            })
            .catch(() => {
                if (!cancelled) setError("币别档案加载失败，请刷新后重试。")
            })
        return () => {
            cancelled = true
        }
    }, [token, accountSetId])

    /** 解析某科目某币种的当前值：本地编辑优先，其次保存回显，最后取币种默认汇率。 */
    const resolveForeignCell = useCallback(
        (row: OpeningBalanceRowDto, currencyId: string) => {
            const edit = row.accountId ? foreignEdits[row.accountId]?.[currencyId] : undefined
            const saved = row.foreignBalances?.find((f) => f.currencyId === currencyId)
            const currency = currencies.find((c) => c.id === currencyId)
            const defaultRate = currency?.rate ?? 0
            const amount = edit && edit.amount !== undefined ? edit.amount : saved?.foreignAmount ?? undefined
            const rate = edit?.rate ?? saved?.exchangeRate ?? defaultRate
            const convertType = currency?.convertType ?? saved?.convertType ?? DEFAULT_CONVERT_TYPE
            // 折合本币：编辑态优先；否则由原币×汇率推导（保证未编辑时与旧口径一致）。
            const hasAmount = amount !== undefined && amount !== null
            const base = edit?.base !== undefined ? edit.base : hasAmount ? convertForeign(amount as number, rate, convertType) : undefined
            return { amount, rate, convertType, base }
        },
        [foreignEdits, currencies],
    )

    /** 外币折算合计：返回该末级外币科目是否含外币核算、是否有录入的原币、以及折算到本币的合计。 */
    const foreignBaseOf = useCallback(
        (row: OpeningBalanceRowDto): { hasCurrency: boolean; hasInput: boolean; base: number } => {
            const ids = row.currencyIds ?? []
            if (!row.isLeaf || !row.accountId || ids.length === 0) {
                return { hasCurrency: false, hasInput: false, base: 0 }
            }
            let hasInput = false
            let base = 0
            for (const cid of ids) {
                const cell = resolveForeignCell(row, cid)
                const hasAmount = cell.amount !== undefined && cell.amount !== null
                const hasBase = cell.base !== undefined && cell.base !== null
                if (hasAmount || hasBase) {
                    hasInput = true
                    // 有原币按原币×汇率计入（与自洽的折合本币一致）；仅有折合本币时直接取本币值。
                    base += hasAmount ? convertForeign(cell.amount as number, cell.rate, cell.convertType) : (cell.base as number)
                }
            }
            return { hasCurrency: true, hasInput, base: Math.round(base * 100) / 100 }
        },
        [resolveForeignCell],
    )

    /** 本币期初的有效值：有外币录入时取折算合计，否则回退到本币编辑值/原值（未编辑时保留纯本币）。 */
    const effectiveBase = useCallback(
        (row: OpeningBalanceRowDto): number => {
            const { hasCurrency, hasInput, base } = foreignBaseOf(row)
            if (hasCurrency && (hasInput || (row.foreignBalances?.length && row.accountId && foreignEdits[row.accountId]))) return base
            return (row.accountId ? edits[row.accountId] : undefined) ?? row.openingBalance ?? 0
        },
        [foreignBaseOf, edits, foreignEdits],
    )

    const dirty =
        Object.keys(edits).length > 0 ||
        Object.keys(qtyEdits).length > 0 ||
        Object.keys(foreignEdits).length > 0

    // 本地实时试算：以末级科目的有效期初余额（外币折算优先）按方向换算净借方后汇总。
    const totals = useMemo(() => {
        let debit = 0
        let credit = 0
        for (const row of data?.rows ?? []) {
            if (!row.isLeaf || !row.accountId) continue
            const value = effectiveBase(row)
            const netDebit = row.direction === 1 ? value : -value
            if (netDebit > 0) debit += netDebit
            else credit += -netDebit
        }
        return { debit, credit, balanced: Math.abs(debit - credit) < 0.005 }
    }, [data, effectiveBase])

    async function save() {
        if (!accountSetId || !dirty) return
        setSaving(true)
        setError(null)
        setSavedTip(false)
        try {
            const rowsById = new Map((data?.rows ?? []).map((r) => [r.accountId ?? "", r]))
            const changedIds = new Set([
                ...Object.keys(edits),
                ...Object.keys(qtyEdits),
                ...Object.keys(foreignEdits),
            ])
            const items: OpeningBalanceItem[] = [...changedIds]
                .map((accountId): OpeningBalanceItem | null => {
                    const row = rowsById.get(accountId)
                    if (!row) return null
                    // 数量科目回传现值兜底：只改金额时不会被清成 0；非数量科目 quantity 恒 0。
                    const quantity = row.isQuantityAccounted
                        ? (qtyEdits[accountId] ?? row.openingQuantity ?? 0)
                        : 0
                    const { hasCurrency } = foreignBaseOf(row)
                    if (hasCurrency && row.accountId) {
                        // 外币科目：本币金额由各币折算合计，附带 foreignBalances 明细回传。
                        const amount = effectiveBase(row)
                        const foreignBalances: ForeignBalanceDto[] = (row.currencyIds ?? [])
                            .map((cid) => {
                                const cell = resolveForeignCell(row, cid)
                                if (!cell.amount) return null
                                if (!(cell.rate > 0)) throw new Error("请填写有效汇率")
                                return {
                                    currencyId: cid,
                                    foreignAmount: cell.amount,
                                    exchangeRate: cell.rate,
                                    convertType: cell.convertType,
                                } satisfies ForeignBalanceDto
                            })
                            .filter((x): x is ForeignBalanceDto => x !== null)
                        return { accountId, amount, quantity, foreignBalances }
                    }
                    return { accountId, amount: edits[accountId] ?? row.openingBalance ?? 0, quantity }
                })
                .filter((x): x is OpeningBalanceItem => x !== null)
            const dto = await new AccountsApi(apiConfig(token)).accountsetsAccountSetIdAccountsOpeningBalancesPut({
                accountSetId,
                saveOpeningBalancesRequest: { items },
            })
            setData(dto)
            setEdits({})
            setQtyEdits({})
            setForeignEdits({})
            setSavedTip(true)
        } catch (err) {
            setError(await apiErrorMessage(err, "保存期初余额失败，请重试。"))
        } finally {
            setSaving(false)
        }
    }

    /** 写入某科目某币种的外币编辑态。 */
    const setForeign = useCallback((accountId: string, currencyId: string, patch: ForeignCellPatch) => {
        setForeignEdits((prev) => ({
            ...prev,
            [accountId]: { ...prev[accountId], [currencyId]: { ...prev[accountId]?.[currencyId], ...patch } },
        }))
        setSavedTip(false)
    }, [])

    /** 外币三要素互推写入：以 edited 为准反推第三项，把自洽的 原币/汇率/折合本币 一并落到编辑态。 */
    const setForeignFx = useCallback(
        (row: OpeningBalanceRowDto, currencyId: string, edited: "foreign" | "rate" | "base", value: number | null) => {
            if (!row.accountId) return
            const cell = resolveForeignCell(row, currencyId)
            const next = { ...cell }
            if (edited === "foreign") next.amount = value
            else if (edited === "rate") next.rate = value ?? 0
            else next.base = value
            const derived = fxDerive(
                { foreign: next.amount, rate: next.rate, base: next.base, convertType: cell.convertType },
                edited,
            )
            setForeign(row.accountId, currencyId, {
                amount: derived.foreign === 0 ? null : derived.foreign,
                rate: derived.rate,
                base: derived.base === 0 ? null : derived.base,
            })
        },
        [resolveForeignCell, setForeign],
    )

    const columns: TableColumnsType<OpeningBalanceRowDto> = useMemo(
        () => [
            {
                title: "科目编码",
                dataIndex: "code",
                className: "whitespace-nowrap",
                render: (_, row) => <span className={indentFor(row.level)}>{row.code}</span>,
            },
            {
                title: "科目名称",
                dataIndex: "name",
                render: (_, row) => (
                    <div className={cn("truncate", !row.isLeaf && "font-medium")}>{row.name}</div>
                ),
            },
            {
                title: "方向",
                dataIndex: "direction",
                align: "center",
                render: (_, row) => (
                    <StatusPill tone={row.direction === 1 ? "blue" : "purple"}>
                        {row.direction === 1 ? "借" : "贷"}
                    </StatusPill>
                ),
            },
            {
                title: "期初余额",
                dataIndex: "openingBalance",
                align: "right",
                render: (_, row) => {
                    if (!row.isLeaf || !row.accountId) {
                        return <span className="text-(--muted-foreground)">{fmtAmount(row.openingBalance)}</span>
                    }
                    const id = row.accountId
                    const { hasCurrency } = foreignBaseOf(row)
                    // 外币核算科目：本币由各币折算自动汇总，只读展示，不允许直接录入。
                    if (hasCurrency) {
                        return <span className="tabular-nums text-(--muted-foreground)">{fmtAmount(effectiveBase(row))}</span>
                    }
                    return (
                        <NumberField
                            className="w-40"
                            precision={2}
                            value={edits[id] ?? row.openingBalance ?? 0}
                            onChange={(value) => {
                                setEdits((prev) => ({ ...prev, [id]: value ?? 0 }))
                                setSavedTip(false)
                            }}
                        />
                    )
                },
            },
            {
                title: "币别 / 原币 / 汇率 / 折合本币",
                dataIndex: "currencyIds",
                render: (_, row) => {
                    const ids = row.currencyIds ?? []
                    if (!row.isLeaf || !row.accountId || ids.length === 0) {
                        return <span className="text-(--muted-foreground)">—</span>
                    }
                    return (
                        <div className="flex flex-col gap-1.5">
                            {ids.map((cid) => {
                                const cell = resolveForeignCell(row, cid)
                                const currency = currencies.find((c) => c.id === cid)
                                if (!currency) return <span key={cid}>币别档案不可用，请刷新或检查设置</span>
                                const label = currency.name || currency.code
                                const hasValue =
                                    (cell.amount !== undefined && cell.amount !== null) ||
                                    (cell.base !== undefined && cell.base !== null)
                                return (
                                    <div key={cid} className="flex flex-wrap items-center gap-1.5">
                                        <span className="w-16 truncate text-[12px] text-(--muted-foreground)" title={label}>
                                            {label}
                                        </span>
                                        <NumberField
                                            className="w-28"
                                            precision={2}
                                            value={cell.amount ?? 0}
                                            onChange={(value) => setForeignFx(row, cid, "foreign", value ?? null)}
                                        />
                                        <span>{cell.convertType === 2 ? "÷" : "×"}</span>
                                        <NumberField
                                            className="w-24"
                                            precision={8}
                                            value={cell.rate}
                                            onChange={(value) => setForeignFx(row, cid, "rate", value ?? null)}
                                        />
                                        <span className="text-[12px] text-(--muted-foreground)">=</span>
                                        <NumberField
                                            className="w-28"
                                            precision={2}
                                            value={cell.base ?? 0}
                                            onChange={(value) => setForeignFx(row, cid, "base", value ?? null)}
                                        />
                                        {hasValue ? null : <span className="text-[12px] text-(--muted-foreground)">填原币/汇率/本币任两项，自动反推第三项</span>}
                                    </div>
                                )
                            })}
                        </div>
                    )
                },
            },
            {
                title: "期初数量",
                dataIndex: "openingQuantity",
                align: "right",
                render: (_, row) => {
                    // 仅数量核算的末级科目可录期初数量；其余留空。
                    if (!row.isQuantityAccounted || !row.isLeaf || !row.accountId) {
                        return row.isQuantityAccounted && !row.isLeaf
                            ? <span className="text-(--muted-foreground)">{row.openingQuantity ?? ""}</span>
                            : <span className="text-(--muted-foreground)">—</span>
                    }
                    const id = row.accountId
                    return (
                        <div className="flex items-center justify-end gap-1">
                            <NumberField
                                className="w-28"
                                precision={4}
                                value={qtyEdits[id] ?? row.openingQuantity ?? 0}
                                onChange={(value) => {
                                    setQtyEdits((prev) => ({ ...prev, [id]: value ?? 0 }))
                                    setSavedTip(false)
                                }}
                            />
                            {row.unit ? <span className="text-[12px] text-(--muted-foreground)">{row.unit}</span> : null}
                        </div>
                    )
                },
            },
            {
                title: "借方累计",
                dataIndex: "debit",
                align: "right",
                className: "tabular-nums",
                render: (v) => fmtAmount(v),
            },
            {
                title: "贷方累计",
                dataIndex: "credit",
                align: "right",
                className: "tabular-nums",
                render: (v) => fmtAmount(v),
            },
            {
                // 与期初页一致：年初余额 = 期初余额扣掉本年累计发生
                title: "年初余额",
                dataIndex: "yearOpeningBalance",
                align: "right",
                className: "tabular-nums",
                render: (v) => fmtAmount(v),
            },
        ],
        [edits, qtyEdits, currencies, resolveForeignCell, foreignBaseOf, effectiveBase, setForeignFx],
    )

                    /** 导出期初模板（后端生成 xlsx，含科目与期初列）。 */
    const exportTemplate = useCallback(async () => {
        if (!token || !accountSetId) return
        const res = await fetch(`/api/accountsets/${accountSetId}/Accounts/opening-balances/template`, {
            headers: { Authorization: `Bearer ${token}` },
        })
        if (!res.ok) return
        const url = URL.createObjectURL(await res.blob())
        const a = document.createElement("a")
        a.href = url
        a.download = "期初余额导入模板.xlsx"
        document.body.appendChild(a)
        a.click()
        a.remove()
        URL.revokeObjectURL(url)
    }, [token, accountSetId])

    /** 导入期初余额 xlsx 并刷新。 */
    const importFile = useCallback(
        async (file: File | null) => {
            if (!file || !token || !accountSetId) return
            setImporting(true)
            try {
                const body = new FormData()
                body.append("file", file)
                const res = await fetch(`/api/accountsets/${accountSetId}/Accounts/opening-balances/import`, {
                    method: "POST",
                    headers: { Authorization: `Bearer ${token}` },
                    body,
                })
                if (!res.ok) {
                    setError(await apiErrorMessage(res, "导入失败，请检查模板格式。"))
                } else {
                    await load()
                    setSavedTip(true)
                }
            } finally {
                setImporting(false)
                if (importInputRef.current) importInputRef.current.value = ""
            }
        },
        [token, accountSetId, load],
    )

    return (
        <div className="flex w-full flex-col gap-5">
            {error && <Alert type="error" showIcon title={error} />}

            {savedTip && !dirty && (
                <Alert
                    type="success"
                    showIcon
                    title="期初余额已保存。"
                    action={
                        <Button
                            type="text"
                            title="关闭"
                            icon={<CloseIcon />}
                            onClick={() => setSavedTip(false)}
                        />
                    }
                />
            )}

            <SectionCard
                bodyClassName="flex flex-col gap-4"
                action={
                    <div className="flex flex-wrap items-center justify-end gap-2">
                        {/* 与「期初」一致：导出模板 / 导入 / 试算平衡 */}
                        <Button icon={<DownloadIcon />} onClick={() => void exportTemplate()} disabled={!accountSetId}>
                            导出
                        </Button>
                        <Button
                            icon={<UploadIcon />}
                            onClick={() => importInputRef.current?.click()}
                            disabled={!accountSetId || importing}
                        >
                            导入
                        </Button>
                        <Button
                            icon={<CalculatorIcon />}
                            onClick={() =>
                                setCheckMessage(
                                    totals.balanced
                                        ? `试算平衡：借方合计 ${fmtAmount(totals.debit, true)}，贷方合计 ${fmtAmount(totals.credit, true)}。`
                                        : `试算不平衡：借方合计 ${fmtAmount(totals.debit, true)}，贷方合计 ${fmtAmount(totals.credit, true)}，差额 ${fmtAmount(Math.abs(totals.debit - totals.credit))}。`,
                                )
                            }
                        >
                            试算平衡
                        </Button>
                        <input
                            ref={importInputRef}
                            type="file"
                            accept=".xlsx"
                            className="hidden"
                            onChange={(e) => void importFile(e.target.files?.[0] ?? null)}
                        />
                        <Button
                            icon={loading ? <RefreshIcon className="animate-spin" /> : <RefreshIcon />}
                            disabled={loading}
                            onClick={() => void load()}
                        >
                            刷新
                        </Button>
                        <Button
                            type="primary"
                            icon={saving ? <SaveIcon className="animate-spin" /> : <SaveIcon />}
                            disabled={!dirty || saving}
                            onClick={() => void save()}
                        >
                            保存
                        </Button>
                    </div>
                }
            >
                <div
                    className={cn(
                        "flex flex-wrap items-center gap-2 rounded-xl border px-4 py-2.5 text-[12.5px]",
                        totals.balanced
                            ? "border-(--border) bg-muted text-(--muted-foreground)"
                            : "border-(--danger-border) bg-(--table-neg-bg) text-(--danger)",
                    )}
                >
                    {checkMessage && <span className="sr-only">{checkMessage}</span>}
                {totals.balanced ? (
                        <CheckCircleIcon className="text-[16px]" />
                    ) : (
                        <ErrorTriangleFilledIcon className="text-[16px]" />
                    )}
                    <span>
                        {totals.balanced
                            ? `试算平衡：借方合计 ${fmtAmount(totals.debit, true)}，贷方合计 ${fmtAmount(totals.credit, true)}。`
                            : `试算不平衡：借方合计 ${fmtAmount(totals.debit, true)}，贷方合计 ${fmtAmount(totals.credit, true)}，差额 ${fmtAmount(Math.abs(totals.debit - totals.credit))}。`}
                    </span>
                </div>

                {loading && !data ? (
                    <div className="flex justify-center py-10">
                        <Spin />
                    </div>
                ) : (
                    <>
                        {/* 科目类别页签：与「期初」一致（资产/负债/共同/权益/成本/损益） */}
                        <Tabs
                            activeKey={String(activeCategory)}
                            onChange={(key) => setActiveCategory(Number(key))}
                            items={CATEGORY_TABS.map((t) => ({ key: String(t.value), label: t.label }))}
                        />
                        <Table
                            columns={columns}
                            dataSource={(data?.rows ?? []).filter((row) => (row.category ?? 1) === activeCategory)}
                            rowKey={(row) => row.accountId ?? row.code ?? ""}
                            pagination={false}
                        />
                    </>
                )}
            </SectionCard>
        </div>
    )
}
