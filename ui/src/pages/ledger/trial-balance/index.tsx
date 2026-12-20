import { useEffect, useMemo, useRef, useState } from "react"
import { useNavigate } from "react-router"
import { DownloadIcon, PrintIcon } from "tdesign-icons-react";
import { Button, Alert, Table } from "antd";
import type { TableColumnsType, TableColumnType } from "antd"

import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext"
import { useDefaultAccountingPeriod } from "@/accountSets/useCurrentAccountSet"
import { useAuth } from "@/auth/AuthContext"
import { ReportsApi, type TrialBalanceRowDto } from "@/apis-gen"
import { apiConfig, apiErrorMessage } from "@/lib/api-client"
import { fmtAmount } from "@/lib/format"
import { printPdf } from "@/lib/print-pdf"
import { AMOUNT_COL } from "@/components/page/styles"
import { LedgerTable } from "@/components/ledger/LedgerTable"
import { SectionCard } from "@/components/page/section"
import { TrialBalanceFilter } from "@/components/ledger/TrialBalanceFilter"
import { useAccounts, useCurrencies } from "@/components/ledger/useLedgerOptions"
import type { LedgerConditions } from "@/components/ledger/types"
import { setPath } from "@/accountSets/url-id"

/** 科目余额表进入页面时的默认查询条件：查账套当前会计期间，其余不做任何裁剪。 */
function defaultConditions(base?: { startDate?: string; endDate?: string }): LedgerConditions {
    return {
        startDate: base?.startDate,
        endDate: base?.endDate,
        accountFrom: undefined,
        accountTo: undefined,
        minLevel: 1,
        maxLevel: undefined,
        showAssist: false,
        // 默认不裁剪：结转后余额归零、但本期有发生额的科目（如所得税费用）一旦隐藏，
        // 本期发生额合计就会少计，与账簿对不上。
        hideZeroBalance: false,
        hideNoActivity: false,
        currencyId: undefined,
    }
}

/** 金额列数据键：本位币四组（期初/本期/本年累计/期末各借/贷）+ 外币口径下的原币四组。 */
const LOCAL_KEYS = [
    "openingDebit",
    "openingCredit",
    "periodDebit",
    "periodCredit",
    "yearDebit",
    "yearCredit",
    "endingDebit",
    "endingCredit",
] as const

const FOREIGN_KEYS = [
    "openingDebitForeign",
    "openingCreditForeign",
    "periodDebitForeign",
    "periodCreditForeign",
    "yearDebitForeign",
    "yearCreditForeign",
    "endingDebitForeign",
    "endingCreditForeign",
] as const

type AmountKey = (typeof LOCAL_KEYS)[number] | (typeof FOREIGN_KEYS)[number]

/** 四组金额的组名与中文标题（顺序即表头分组顺序）。 */
const AMOUNT_GROUPS = [
    { prefix: "opening", title: "期初余额" },
    { prefix: "period", title: "本期发生额" },
    { prefix: "year", title: "本年累计发生额" },
    { prefix: "ending", title: "期末余额" },
] as const

/** 树形行：后端给出 level / parentCode，这里按 parentCode 把平表挂成 children。 */
type TreeRow = TrialBalanceRowDto & { children?: TreeRow[] }

/** 金额列（借贷方向）右对齐并使用等宽数字，表头与单元格一致。 */
const amount = (dataIndex: AmountKey, title: string): TableColumnType<TreeRow> => ({
    title,
    dataIndex,
    render: (v) => fmtAmount(v ?? 0),
    ...AMOUNT_COL,
})

/** 数量金额式数量列（仅数量核算科目有值，其余留白）。 */
const QTY_KEYS = ["openingQty", "periodInQty", "periodOutQty", "endingQty"] as const
type QtyKey = (typeof QTY_KEYS)[number]

const qtyCol = (dataIndex: QtyKey, title: string): TableColumnType<TreeRow> => ({
    title,
    dataIndex,
    render: (v) => (v ? fmtAmount(v) : ""),
    ...AMOUNT_COL,
})

/**
 * 一个金额组按币种口径展开的子列：综合本位币为「借方 / 贷方」两列；
 * 选具体币种为「借方(原币) / 借方(本位币) / 贷方(原币) / 贷方(本位币)」四列。
 */
function groupChildren(prefix: string, isCurrency: boolean): TableColumnType<TreeRow>[] {
    if (isCurrency) {
        return [
            amount(`${prefix}DebitForeign` as AmountKey, "借方(原币)"),
            amount(`${prefix}Debit` as AmountKey, "借方(本位币)"),
            amount(`${prefix}CreditForeign` as AmountKey, "贷方(原币)"),
            amount(`${prefix}Credit` as AmountKey, "贷方(本位币)"),
        ]
    }
    return [
        amount(`${prefix}Debit` as AmountKey, "借方"),
        amount(`${prefix}Credit` as AmountKey, "贷方"),
    ]
}

/** 表体金额列的数据键顺序（与表头子列一一对应，供合计行复用）。 */
function amountKeysInOrder(isCurrency: boolean): AmountKey[] {
    return AMOUNT_GROUPS.flatMap((g) =>
        isCurrency
            ? [
                  `${g.prefix}DebitForeign`,
                  `${g.prefix}Debit`,
                  `${g.prefix}CreditForeign`,
                  `${g.prefix}Credit`,
              ]
            : [`${g.prefix}Debit`, `${g.prefix}Credit`],
    ) as AmountKey[]
}

/** 多级表头：编码、名称为单层列，四组金额各按币种口径带子列；开启数量金额式再追加「数量」分组四列。 */
function buildColumns(showQty: boolean, isCurrency: boolean): TableColumnsType<TreeRow> {
    const base: TableColumnsType<TreeRow> = [
        { title: "科目编码", dataIndex: "code" },
        { title: "科目名称", dataIndex: "name" },
        ...AMOUNT_GROUPS.map((g) => ({
            key: g.prefix,
            title: g.title,
            children: groupChildren(g.prefix, isCurrency),
        })),
    ]
    if (showQty) {
        base.push({
            key: "qty",
            title: "数量",
            children: [
                qtyCol("openingQty", "期初"),
                qtyCol("periodInQty", "收入"),
                qtyCol("periodOutQty", "发出"),
                qtyCol("endingQty", "结存"),
            ],
        })
    }
    return base
}

export default function TrialBalancePage() {
    const { token } = useAuth()
    const accountSetId = useCurrentAccountSetId() ?? ""
    const routeId = useCurrentAccountSetId()
    const navigate = useNavigate()

    const allAccounts = useAccounts(accountSetId, token)
    const currencies = useCurrencies(accountSetId, token)

    // 默认期间取账套当前会计期间；账套信息异步加载，就绪前先兜底自然当月，就绪后跟随修正。
    const basePeriod = useDefaultAccountingPeriod()
    const baseRange = useMemo(
        () => ({ startDate: basePeriod.startDate, endDate: basePeriod.endDate }),
        [basePeriod.startDate, basePeriod.endDate],
    )
    const userTouchedRange = useRef(false)
    const appliedRangeRef = useRef(baseRange)
    const prevSetIdRef = useRef(accountSetId)

    const [committed, setCommitted] = useState<LedgerConditions>(() => defaultConditions(baseRange))
    const [draft, setDraft] = useState<LedgerConditions>(() => defaultConditions(baseRange))
    const [rows, setRows] = useState<TrialBalanceRowDto[]>([])
    const [periodText, setPeriodText] = useState("")
    const [loading, setLoading] = useState(false)
    const [error, setError] = useState<string | null>(null)
    const [expandAll, setExpandAll] = useState(true)
    const [expandedKeys, setExpandedKeys] = useState<string[]>([])
    const [printing, setPrinting] = useState(false)
    const [printError, setPrintError] = useState<string | null>(null)

    const showQty = committed.showQtyAmount ?? false
    // 选中本位币（人民币）走「仅人民币」口径：单栏借/贷、无原币列；只有选具体外币才展开四列。
    const baseCurrencyId = currencies.find((c) => c.isBase)?.id
    const isCurrency = Boolean(committed.currencyId) && committed.currencyId !== baseCurrencyId
    const columns = useMemo(() => buildColumns(showQty, isCurrency), [showQty, isCurrency])
    const amountKeys = useMemo(() => amountKeysInOrder(isCurrency), [isCurrency])

    // 账套当前会计期间就绪或切换账套后：期间仍是代填的默认值时跟随更新并重查；
    // 用户手动改过期间则不再覆盖。
    useEffect(() => {
        if (!accountSetId) return
        if (prevSetIdRef.current !== accountSetId) {
            prevSetIdRef.current = accountSetId
            userTouchedRange.current = false
        }
        if (userTouchedRange.current) return
        const applied = appliedRangeRef.current
        if (applied.startDate === baseRange.startDate && applied.endDate === baseRange.endDate) return
        appliedRangeRef.current = baseRange
        setDraft((d) => ({ ...d, startDate: baseRange.startDate, endDate: baseRange.endDate }))
        setCommitted((c) => ({ ...c, startDate: baseRange.startDate, endDate: baseRange.endDate }))
    }, [accountSetId, baseRange])

    // 提交条件变化时重查；draft 只用于面板内编辑，不影响取数。
    useEffect(() => {
        if (!accountSetId) return
        let cancelled = false
        setLoading(true)
        setError(null)
        new ReportsApi(apiConfig(token))
            .accountsetsAccountSetIdReportsTrialBalanceGet({
                accountSetId,
                startDate: committed.startDate ? new Date(committed.startDate) : undefined,
                endDate: committed.endDate ? new Date(committed.endDate) : undefined,
                accountFrom: committed.accountFrom || undefined,
                accountTo: committed.accountTo || undefined,
                minLevel: committed.minLevel,
                maxLevel: committed.maxLevel,
                hideZeroBalance: committed.hideZeroBalance,
                hideNoActivity: committed.hideNoActivity,
                showQtyAmount: committed.showQtyAmount,
                currencyId: committed.currencyId || undefined,
            })
            .then((res) => {
                if (cancelled) return
                setRows(res.rows ?? [])
                const text = res.periodText ?? ""
                setPeriodText(text)
                // 未指定期间时把后端解析出的区间回填到面板，浮层里不会一片空白。
                const range = text.match(/(\d{4}-\d{2}-\d{2})\s*至\s*(\d{4}-\d{2}-\d{2})/)
                if (range) {
                    setDraft((d) =>
                        d.startDate || d.endDate ? d : { ...d, startDate: range[1], endDate: range[2] },
                    )
                }
            })
            .catch(async (err) => {
                if (cancelled) return
                setError(await apiErrorMessage(err, "加载科目余额表失败，请重试。"))
                setRows([])
            })
            .finally(() => {
                if (!cancelled) setLoading(false)
            })
        return () => {
            cancelled = true
        }
    }, [accountSetId, token, committed])

    // 平表按 parentCode 挂成树；后端已按编码排序，子行天然有序。
    const treeRows = useMemo(() => {
        const nodes = new Map<string, TreeRow>()
        for (const row of rows) nodes.set(row.code ?? "", { ...row })

        const roots: TreeRow[] = []
        for (const node of nodes.values()) {
            const parent = node.parentCode ? nodes.get(node.parentCode) : undefined
            if (parent) {
                ;(parent.children ??= []).push(node)
            } else {
                roots.push(node)
            }
        }
        return roots
    }, [rows])

    const allParentKeys = useMemo(() => {
        const keys: string[] = []
        const walk = (nodes: TreeRow[]) => {
            for (const node of nodes) {
                if (node.children?.length) {
                    keys.push(node.code ?? "")
                    walk(node.children)
                }
            }
        }
        walk(treeRows)
        return keys
    }, [treeRows])

    useEffect(() => {
        if (expandAll) setExpandedKeys(allParentKeys)
    }, [allParentKeys, expandAll])

    // 手动展开/收起后同步勾选态：全部展开才算勾上「展开所有级次」。
    function setExpanded(code: string, expanded: boolean) {
        const next = expanded
            ? expandedKeys.includes(code)
                ? expandedKeys
                : [...expandedKeys, code]
            : expandedKeys.filter((key) => key !== code)
        setExpandedKeys(next)
        setExpandAll(next.length === allParentKeys.length)
    }

    const { totals, balanced } = useMemo(() => {
        const t = Object.fromEntries(amountKeys.map((k) => [k, 0])) as Record<AmountKey, number>
        for (const row of rows) {
            // 上级行已含下级合计，只累加一级科目，避免重复计入。
            if (row.parentCode) continue
            for (const key of amountKeys) t[key] += (row[key] as number | undefined) ?? 0
        }
        // 金额以分为单位比较，规避浮点误差。
        const eq = (a: number, b: number) => Math.round(a * 100) === Math.round(b * 100)
        // 试算平衡只看本位币的期初 / 本期 / 期末（本年累计借贷不一定相等，原币亦然）。
        return {
            totals: t,
            balanced:
                eq(t.openingDebit, t.openingCredit) &&
                eq(t.periodDebit, t.periodCredit) &&
                eq(t.endingDebit, t.endingCredit),
        }
    }, [rows, amountKeys])

    // 点行下钻到该科目明细账，沿用同一日期区间。
    function goSubsidiary(code: string | undefined) {
        if (!code || !routeId) return
        const params = new URLSearchParams({ account: code })
        if (committed.startDate) params.set("startDate", committed.startDate)
        if (committed.endDate) params.set("endDate", committed.endDate)
        navigate(setPath(routeId, `/ledger/subsidiary?${params.toString()}`))
    }

    // 打印：条件与页面取数同一口径，交给后端渲染 PDF 并在新窗口预览（不再有浏览器打印与设置面板）。
    async function print() {
        if (!accountSetId || printing) return
        setPrinting(true)
        setPrintError(null)
        try {
            const params = new URLSearchParams({ kind: "trial-balance" })
            const text = (key: string, value?: string) => {
                if (value) params.set(key, value)
            }
            text("startDate", committed.startDate)
            text("endDate", committed.endDate)
            text("accountFrom", committed.accountFrom)
            text("accountTo", committed.accountTo)
            if (committed.minLevel != null) params.set("minLevel", String(committed.minLevel))
            if (committed.maxLevel != null) params.set("maxLevel", String(committed.maxLevel))
            if (committed.hideZeroBalance != null) params.set("hideZeroBalance", String(committed.hideZeroBalance))
            if (committed.hideNoActivity != null) params.set("hideNoActivity", String(committed.hideNoActivity))
            if (committed.showQtyAmount != null) params.set("showQtyAmount", String(committed.showQtyAmount))
            text("currencyId", committed.currencyId)
            await printPdf(`/api/accountsets/${accountSetId}/Reports/pdf?${params.toString()}`, token)
        } catch (err) {
            setPrintError(err instanceof Error ? err.message : "生成打印稿失败，请重试。")
        } finally {
            setPrinting(false)
        }
    }

    // 导出 Excel：与打印同一口径，带当前「显示数量金额」。科目余额表按年/月导出，取已提交区间的起始月。
    const [exporting, setExporting] = useState(false)
    async function exportXlsx() {
        if (!accountSetId || exporting) return
        setExporting(true)
        try {
            const params = new URLSearchParams({ kind: "trial-balance" })
            const m = committed.startDate?.match(/^(\d{4})-(\d{2})/)
            if (m) {
                params.set("year", m[1])
                params.set("month", String(Number(m[2])))
            }
            if (committed.showQtyAmount) params.set("showQtyAmount", "true")
            if (committed.currencyId) params.set("currencyId", committed.currencyId)
            const res = await fetch(`/api/accountsets/${accountSetId}/Reports/export?${params.toString()}`, {
                headers: token ? { Authorization: `Bearer ${token}` } : undefined,
            })
            if (!res.ok) {
                setError(await apiErrorMessage(res, "导出失败，请重试。"))
                return
            }
            const disposition = res.headers.get("Content-Disposition") ?? ""
            const match = /filename\*=UTF-8''([^;]+)/i.exec(disposition)
            const url = URL.createObjectURL(await res.blob())
            const a = document.createElement("a")
            a.href = url
            a.download = match ? decodeURIComponent(match[1]) : "科目余额表.xlsx"
            a.click()
            URL.revokeObjectURL(url)
        } catch (err) {
            setError(await apiErrorMessage(err, "导出失败，请重试。"))
        } finally {
            setExporting(false)
        }
    }

    return (
        <div className="flex flex-col gap-4">
            <SectionCard bodyClassName="flex flex-col gap-4">
                <TrialBalanceFilter
                    value={draft}
                    onChange={(patch) => {
                        if (patch.startDate !== undefined || patch.endDate !== undefined) {
                            userTouchedRange.current = true
                        }
                        setDraft((d) => ({ ...d, ...patch }))
                    }}
                    onQuery={() => setCommitted(draft)}
                    onCancel={() => setDraft(committed)}
                    onReset={() => {
                        const seed = defaultConditions(baseRange)
                        userTouchedRange.current = false
                        appliedRangeRef.current = baseRange
                        setDraft(seed)
                        setCommitted(seed)
                    }}
                    accounts={allAccounts}
                    currencies={currencies}
                    periodText={periodText}
                    expandAll={expandAll}
                    onExpandAllChange={(checked) => {
                        setExpandAll(checked)
                        setExpandedKeys(checked ? allParentKeys : [])
                    }}
                    loading={loading}
                    disabled={!accountSetId}
                    extra={
                        <>
                            <Button icon={<DownloadIcon />} loading={exporting} disabled={!accountSetId} onClick={() => void exportXlsx()}>
                                导出
                            </Button>
                            <Button icon={<PrintIcon />} loading={printing} disabled={!accountSetId} onClick={() => void print()}>
                                打印
                            </Button>
                        </>
                    }
                />

                {error && <Alert type="error" showIcon title={error} />}
                {printError && <Alert type="error" showIcon title={printError} />}

                <LedgerTable
                    columns={columns}
                    data={treeRows}
                    loading={loading}
                    emptyText={accountSetId ? "该期间暂无科目余额数据。" : "请先选择账套。"}
                    rowKey={(row) => row.code ?? ""}
                    onRowClick={(row) => {
                        // 上级行点行即展开/收起；明细行点行下钻该科目明细账。
                        if (row.children?.length) {
                            setExpanded(row.code ?? "", !expandedKeys.includes(row.code ?? ""))
                        } else {
                            goSubsidiary(row.code)
                        }
                    }}
                    expandable={{
                        expandedRowKeys: expandedKeys,
                        indentSize: 18,
                        onExpand: (expanded, row) => setExpanded(row.code ?? "", expanded),
                    }}
                    footer={
                        <Table.Summary.Row>
                            <Table.Summary.Cell index={0} colSpan={2}>
                                合计
                            </Table.Summary.Cell>
                            {amountKeys.map((key, i) => (
                                <Table.Summary.Cell key={key} index={2 + i} {...AMOUNT_COL}>
                                    {fmtAmount(totals[key], true)}
                                </Table.Summary.Cell>
                            ))}
                            {/* 数量跨科目、跨单位相加无意义，合计行数量列留白。 */}
                            {showQty &&
                                QTY_KEYS.map((key, i) => (
                                    <Table.Summary.Cell key={key} index={2 + amountKeys.length + i} />
                                ))}
                        </Table.Summary.Row>
                    }
                />

                {rows.length > 0 &&
                    (committed.currencyId ? (
                        // 按币种查看（含仅人民币）时，借贷只列该口径、与之配平的另一币种分录被排除，
                        // 合计本就不相等，不能判「试算不平衡」——平衡只在综合本位币下成立。
                        <Alert
                            type="info"
                            showIcon
                            title={`按币种查看：借贷按该币种口径列示，试算平衡仅在「综合本位币」下判定（${periodText}）`}
                        />
                    ) : (
                        <Alert
                            type={balanced ? "success" : "error"}
                            showIcon
                            title={
                                balanced
                                    ? `试算平衡：借方合计 = 贷方合计（${periodText}）`
                                    : "试算不平衡，请核对数据"
                            }
                        />
                    ))}
            </SectionCard>
        </div>
    )
}
