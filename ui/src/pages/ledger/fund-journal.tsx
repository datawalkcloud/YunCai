/**
 * 会计账簿的现金日记账 / 银行存款日记账（只读）：
 * 由已过账凭证自动派生（库存现金 1001 / 银行存款 1002 及明细），随凭证过账、反过账自动更新；
 * 与「资金 → 现金流水/银行流水（出纳台账，流水 → 生成凭证）」是两套不同的账，不在此处手工登记。
 */
import { useEffect, useMemo, useRef, useState } from "react"
import { Link } from "react-router"
import dayjs from "dayjs"
import { Alert, Button, DatePicker, Select, Space, Spin, Table, Tooltip } from "antd"
import type { TableColumnsType } from "antd"
import { DownloadIcon, PrintIcon, RefreshIcon, SearchIcon } from "tdesign-icons-react"

import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext"
import { useDefaultAccountingPeriod } from "@/accountSets/useCurrentAccountSet"
import { setPath } from "@/accountSets/url-id"
import { useAuth } from "@/auth/AuthContext"
import {
    JournalsApi,
    ReportsApi,
    type CashJournalDto,
    type CashJournalRowDto,
    type JournalDuplicateCheckDto,
} from "@/apis-gen"
import { apiConfig, apiErrorMessage } from "@/lib/api-client"
import { fmtAmount } from "@/lib/format"
import { printPdf } from "@/lib/print-pdf"
import { AMOUNT_COL } from "@/components/page/styles"
import { SectionCard } from "@/components/page/section"

export type FundJournalKind = "cash" | "bank"

interface BookRow extends CashJournalRowDto {
    key: string
    balance: number
}

const KIND_META: Record<
    FundJournalKind,
    { title: string; allAccountsLabel: string; manualPath: string; manualLabel: string; emptyText: string }
> = {
    cash: {
        title: "现金日记账",
        allAccountsLabel: "全部库存现金科目（合并列示）",
        manualPath: "/funds/cash-journal",
        manualLabel: "现金流水（出纳）",
        emptyText: "所选期间内暂无已过账的库存现金凭证流水。",
    },
    bank: {
        title: "银行存款日记账",
        allAccountsLabel: "全部银行存款科目（合并列示）",
        manualPath: "/funds/deposit-journal",
        manualLabel: "银行流水（出纳）",
        emptyText: "所选期间内暂无已过账的银行存款凭证流水。",
    },
}

function JournalBookPage({ kind }: { kind: FundJournalKind }) {
    const meta = KIND_META[kind]
    const { token } = useAuth()
    const accountSetId = useCurrentAccountSetId() ?? ""

    const basePeriod = useDefaultAccountingPeriod()
    const baseRange = useMemo<[string, string]>(
        () => [basePeriod.startDate, basePeriod.endDate],
        [basePeriod.startDate, basePeriod.endDate],
    )

    const [range, setRange] = useState<[string, string]>(baseRange)
    const [accountId, setAccountId] = useState<string | undefined>(undefined)
    const [committed, setCommitted] = useState<{ range: [string, string]; accountId?: string }>({
        range: baseRange,
        accountId: undefined,
    })
    const [data, setData] = useState<CashJournalDto | null>(null)
    const [loading, setLoading] = useState(false)
    const [error, setError] = useState<string | null>(null)
    const [exporting, setExporting] = useState(false)
    const [printing, setPrinting] = useState(false)
    const [duplicates, setDuplicates] = useState<JournalDuplicateCheckDto | null>(null)

    /** 用户手动改过条件后，账套当前期间推进不再覆盖其选择；切账套时重置。 */
    const touchedRef = useRef(false)
    const appliedRangeRef = useRef<[string, string]>(baseRange)
    const prevSetIdRef = useRef(accountSetId)

    useEffect(() => {
        if (prevSetIdRef.current !== accountSetId) {
            prevSetIdRef.current = accountSetId
            touchedRef.current = false
            appliedRangeRef.current = baseRange
            setRange(baseRange)
            setAccountId(undefined)
            setCommitted({ range: baseRange, accountId: undefined })
            return
        }
        if (touchedRef.current) return
        const applied = appliedRangeRef.current
        if (applied[0] === baseRange[0] && applied[1] === baseRange[1]) return
        appliedRangeRef.current = baseRange
        setRange(baseRange)
        setCommitted((cur) => ({ ...cur, range: baseRange }))
    }, [accountSetId, baseRange])

    useEffect(() => {
        if (!accountSetId || !token) {
            setData(null)
            setLoading(false)
            return
        }
        let cancelled = false
        setLoading(true)
        setError(null)
        const api = new ReportsApi(apiConfig(token))
        const req = {
            accountSetId,
            startDate: new Date(committed.range[0]),
            endDate: new Date(committed.range[1]),
            accountId: committed.accountId || undefined,
        }
        const call = kind === "cash"
            ? api.accountsetsAccountSetIdReportsCashJournalGet(req)
            : api.accountsetsAccountSetIdReportsBankJournalGet(req)
        call.then((res) => {
            if (cancelled) return
            setData(res)
        })
            .catch(async (err) => {
                if (cancelled) return
                setData(null)
                setError(await apiErrorMessage(err, `加载${meta.title}失败，请重试。`))
            })
            .finally(() => {
                if (!cancelled) setLoading(false)
            })
        return () => {
            cancelled = true
        }
    }, [accountSetId, token, committed, kind, meta.title])

    // 重复登记提示：查出纳台账中未关联凭证、却与本账簿已过账凭证同日期同科目同金额的流水。
    // 没有资金查看权限或接口异常时不阻塞账页，仅不显示提示。
    useEffect(() => {
        if (!accountSetId || !token || !data) {
            setDuplicates(null)
            return
        }
        let cancelled = false
        new JournalsApi(apiConfig(token))
            .accountsetsAccountSetIdJournalsDuplicateCheckGet({
                accountSetId,
                type: kind === "cash" ? 1 : 2,
                startDate: new Date(data.startDate ?? committed.range[0]),
                endDate: new Date(data.endDate ?? committed.range[1]),
                accountId: data.accountId || undefined,
            })
            .then((res) => {
                if (!cancelled) setDuplicates(res)
            })
            .catch(() => {
                if (!cancelled) setDuplicates(null)
            })
        return () => {
            cancelled = true
        }
    }, [accountSetId, token, data, committed.range, kind])

    function applyQuery() {
        touchedRef.current = true
        setCommitted({ range, accountId })
    }

    function resetQuery() {
        touchedRef.current = false
        appliedRangeRef.current = baseRange
        setRange(baseRange)
        setAccountId(undefined)
        setCommitted({ range: baseRange, accountId: undefined })
    }

    async function exportXlsx() {
        if (!accountSetId || exporting) return
        setExporting(true)
        try {
            const qs = new URLSearchParams({
                startDate: committed.range[0],
                endDate: committed.range[1],
            })
            if (committed.accountId) qs.set("accountId", committed.accountId)
            const res = await fetch(
                `/api/accountsets/${accountSetId}/Reports/${kind}-journal/export?${qs.toString()}`,
                { headers: token ? { Authorization: `Bearer ${token}` } : undefined },
            )
            if (!res.ok) {
                let detail = "导出失败，请重试。"
                try {
                    const body = (await res.json()) as { message?: string }
                    if (body?.message) detail = body.message
                } catch {
                    // 忽略非 JSON 错误体
                }
                throw new Error(detail)
            }
            const blob = await res.blob()
            const disposition = res.headers.get("Content-Disposition") ?? ""
            const match = /filename\*=UTF-8''([^;]+)/i.exec(disposition)
            const fileName = match ? decodeURIComponent(match[1]) : `${meta.title}.xlsx`
            const url = URL.createObjectURL(blob)
            const anchor = document.createElement("a")
            anchor.href = url
            anchor.download = fileName
            anchor.click()
            URL.revokeObjectURL(url)
        } catch (err) {
            setError(err instanceof Error ? err.message : "导出失败，请重试。")
        } finally {
            setExporting(false)
        }
    }

    async function printJournal() {
        if (!accountSetId || printing) return
        setPrinting(true)
        setError(null)
        try {
            const qs = new URLSearchParams({
                kind: `${kind}-journal`,
                startDate: committed.range[0],
                endDate: committed.range[1],
            })
            if (committed.accountId) qs.set("accountId", committed.accountId)
            await printPdf(`/api/accountsets/${accountSetId}/Reports/pdf?${qs.toString()}`, token)
        } catch (err) {
            setError(err instanceof Error ? err.message : "生成打印稿失败，请重试。")
        } finally {
            setPrinting(false)
        }
    }

    /** 逐行余额：以期初余额为起点，按流水顺序累计（分单位计算避免浮点误差）。 */
    const rows = useMemo<BookRow[]>(() => {
        let balanceCents = Math.round((data?.openingBalance ?? 0) * 100)
        return (data?.rows ?? []).map((row, index) => {
            balanceCents += Math.round((row.income ?? 0) * 100) - Math.round((row.expense ?? 0) * 100)
            return {
                ...row,
                key: `${row.voucherId ?? row.voucherNo ?? "row"}-${row.accountCode ?? ""}-${index}`,
                balance: balanceCents / 100,
            }
        })
    }, [data])

    /** 合并列示且本期涉及多个明细科目时补一列「科目」，方便区分各银行账户 / 现金明细。 */
    const showAccountColumn = useMemo(() => {
        if (committed.accountId) return false
        const codes = new Set((data?.rows ?? []).map((r) => r.accountCode).filter(Boolean))
        return codes.size > 1
    }, [committed.accountId, data])

    const columns = useMemo<TableColumnsType<BookRow>>(() => {
        const base: TableColumnsType<BookRow> = [
            { title: "日期", dataIndex: "date", width: 112 },
            { title: "凭证字号", dataIndex: "voucherNo", width: 104 },
        ]
        if (showAccountColumn) {
            base.push({
                title: "科目",
                dataIndex: "accountName",
                width: 160,
                render: (_v, row) => `${row.accountCode ?? ""} ${row.accountName ?? ""}`.trim(),
            })
        }
        base.push(
            { title: "摘要", dataIndex: "summary", ellipsis: true },
            { title: "对方科目", dataIndex: "contraAccount", width: 180, ellipsis: true },
            {
                title: "收入（借方）",
                dataIndex: "income",
                width: 136,
                render: (v?: number) => (v ? fmtAmount(v, true) : ""),
                ...AMOUNT_COL,
            },
            {
                title: "支出（贷方）",
                dataIndex: "expense",
                width: 136,
                render: (v?: number) => (v ? fmtAmount(v, true) : ""),
                ...AMOUNT_COL,
            },
            {
                title: "余额",
                dataIndex: "balance",
                width: 140,
                render: (v?: number) => fmtAmount(v ?? 0, true),
                ...AMOUNT_COL,
            },
        )
        return base
    }, [showAccountColumn])

    const accountOptions = useMemo(
        () => [
            { value: "", label: meta.allAccountsLabel },
            ...(data?.accounts ?? []).map((a) => ({ value: a.id ?? "", label: `${a.code ?? ""} ${a.name ?? ""}`.trim() })),
        ],
        [data?.accounts, meta.allAccountsLabel],
    )

    const opening = data?.openingBalance ?? 0
    const totalIncome = data?.totalIncome ?? 0
    const totalExpense = data?.totalExpense ?? 0
    const closing = data?.closingBalance ?? 0
    const count = data?.rows?.length ?? 0

    return (
        <SectionCard
            action={
                <Space size={8}>
                    <Button
                        icon={<PrintIcon />}
                        loading={printing}
                        disabled={!accountSetId}
                        onClick={() => void printJournal()}
                    >
                        打印
                    </Button>
                    <Button
                        icon={<DownloadIcon />}
                        loading={exporting}
                        disabled={!accountSetId}
                        onClick={() => void exportXlsx()}
                    >
                        导出 Excel
                    </Button>
                </Space>
            }
            bodyClassName="flex flex-col gap-4"
        >
            <Alert
                type="info"
                showIcon
                title={
                    <span>
                        本账簿由<strong>已过账凭证</strong>自动派生，随凭证过账 / 反过账自动更新，无需手工登记。
                        出纳登记的资金流水请到{" "}
                        <Link
                            to={accountSetId ? setPath(accountSetId, meta.manualPath) : "#"}
                            className="font-medium text-(--brand) hover:underline"
                        >
                            {meta.manualLabel}
                        </Link>
                        ，凭证过账后会自动记入本账。
                    </span>
                }
            />

            {duplicates && (duplicates.count ?? 0) > 0 && (
                <Alert
                    type="warning"
                    showIcon
                    title={`发现 ${duplicates.count} 笔出纳流水与本账簿已过账凭证的开户科目、日期、方向及金额一致，可能重复登记`}
                    description={
                        <div className="flex flex-col gap-1">
                            <span>
                                这些流水尚未关联凭证，但账内已有同日期、同科目、同金额的已过账凭证。请到{" "}
                                <Link
                                    to={accountSetId ? setPath(accountSetId, meta.manualPath) : "#"}
                                    className="font-medium text-(--brand) hover:underline"
                                >
                                    {meta.manualLabel}
                                </Link>{" "}
                                核对：若业务已由凭证记账，请为对应流水关联凭证或删除，避免两套账重复。
                            </span>
                            <ul className="list-disc pl-5">
                                {(duplicates.matches ?? []).slice(0, 5).map((m, index) => (
                                    <li key={m.entryId ?? `${m.voucherId ?? "match"}-${index}`}>
                                        {typeof m.date === "string"
                                            ? m.date
                                            : m.date
                                              ? m.date.toISOString().slice(0, 10)
                                              : ""}{" "}
                                        {m.summary ?? ""}{" "}
                                        {m.income
                                            ? `收入 ${fmtAmount(m.income, true)}`
                                            : `支出 ${fmtAmount(m.expense ?? 0, true)}`}{" "}
                                        ↔ 凭证 {m.voucherNo ?? ""}
                                        {m.journalName ? `（${m.journalName}）` : ""}
                                    </li>
                                ))}
                            </ul>
                            {(duplicates.matches?.length ?? 0) > 5 && (
                                <span>另有 {(duplicates.count ?? 0) - 5} 笔，请在出纳台账中核对。</span>
                            )}
                        </div>
                    }
                />
            )}

            <div className="flex flex-wrap items-center gap-x-3 gap-y-2">
                <span className="text-[13px] text-(--muted-foreground)">期间</span>
                <DatePicker.RangePicker
                    value={[range[0] ? dayjs(range[0]) : null, range[1] ? dayjs(range[1]) : null]}
                    allowClear={false}
                    format="YYYY-MM-DD"
                    onChange={(dates) => {
                        const [from, to] = dates ?? []
                        if (!from || !to) return
                        touchedRef.current = true
                        setRange([from.format("YYYY-MM-DD"), to.format("YYYY-MM-DD")])
                    }}
                />
                <span className="text-[13px] text-(--muted-foreground)">科目</span>
                <Select
                    className="w-[240px]"
                    value={accountId ?? ""}
                    options={accountOptions}
                    onChange={(value) => {
                        touchedRef.current = true
                        setAccountId(value || undefined)
                    }}
                />
                <Button type="primary" icon={<SearchIcon />} loading={loading} onClick={applyQuery}>
                    查询
                </Button>
                <Button onClick={resetQuery}>重置</Button>
                <Tooltip title="刷新">
                    <Button
                        icon={<RefreshIcon className={loading ? "animate-spin" : undefined} />}
                        onClick={() => setCommitted((cur) => ({ ...cur }))}
                    />
                </Tooltip>
                <span className="ml-auto text-[12px] text-(--muted-foreground)">
                    {data?.periodText ? `期间：${data.periodText}` : ""}
                </span>
            </div>

            {error && <Alert type="error" showIcon title={error} closable onClose={() => setError(null)} />}

            <div className="flex flex-wrap items-center gap-x-8 gap-y-2 rounded-lg bg-(--table-zebra-bg) px-4 py-2.5 text-[13px]">
                <span className="text-(--muted-foreground)">
                    期初余额{" "}
                    <span className="ml-1 font-medium tabular-nums text-(--foreground)">{fmtAmount(opening, true)}</span>
                </span>
                <span className="text-(--muted-foreground)">
                    收入合计{" "}
                    <span className="ml-1 font-medium tabular-nums text-(--success)">{fmtAmount(totalIncome, true)}</span>
                </span>
                <span className="text-(--muted-foreground)">
                    支出合计{" "}
                    <span className="ml-1 font-medium tabular-nums text-(--danger)">{fmtAmount(totalExpense, true)}</span>
                </span>
                <span className="text-(--muted-foreground)">
                    期末余额{" "}
                    <span className="ml-1 text-[14px] font-semibold tabular-nums text-(--foreground)">
                        {fmtAmount(closing, true)}
                    </span>
                </span>
                <span className="ml-auto text-[12px] text-(--muted-foreground)">共 {count} 笔流水</span>
            </div>

            <Spin spinning={loading}>
                <Table<BookRow>
                    rowKey="key"
                    tableLayout="fixed"
                    columns={columns}
                    dataSource={rows}
                    pagination={false}
                    scroll={{ x: "max-content" }}
                    locale={{ emptyText: accountSetId ? meta.emptyText : "请先选择账套。" }}
                    summary={() => (
                        <Table.Summary.Row>
                            <Table.Summary.Cell index={0} colSpan={columns.length - 3} className="font-medium">
                                本期合计
                            </Table.Summary.Cell>
                            <Table.Summary.Cell index={columns.length - 3} align="right" className="tabular-nums font-medium">
                                {fmtAmount(totalIncome, true)}
                            </Table.Summary.Cell>
                            <Table.Summary.Cell index={columns.length - 2} align="right" className="tabular-nums font-medium">
                                {fmtAmount(totalExpense, true)}
                            </Table.Summary.Cell>
                            <Table.Summary.Cell index={columns.length - 1} align="right" className="tabular-nums font-medium">
                                {fmtAmount(closing, true)}
                            </Table.Summary.Cell>
                        </Table.Summary.Row>
                    )}
                />
            </Spin>

            <Space size={4} className="text-[12px] text-(--muted-foreground)">
                <span>单位：元。账簿仅统计已过账凭证，反过账退回草稿的凭证会自动从本账移除。</span>
            </Space>
        </SectionCard>
    )
}

/** 现金日记账（账簿口径，凭证派生）。 */
export default function CashBookJournalPage() {
    return <JournalBookPage kind="cash" />
}

/** 银行存款日记账（账簿口径，凭证派生）。 */
export function BankBookJournalPage() {
    return <JournalBookPage kind="bank" />
}
