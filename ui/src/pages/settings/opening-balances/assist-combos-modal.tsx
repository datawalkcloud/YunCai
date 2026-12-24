import { useEffect, useMemo, useState } from "react"
import { Alert, Button, Modal, Select, Table, Space } from "antd"
import type { TableColumnsType } from "antd"
import { AddIcon, RemoveIcon } from "tdesign-icons-react"

import { AssistItemsApi, type AssistItemDto } from "@/apis-gen"
import { apiConfig } from "@/lib/api-client"

export interface AssistRefLocal { type: number; itemId: string }
export interface AssistDim { type: number; isRequired: boolean }

const ASSIST_TYPE_LABEL: Record<number, string> = {
    1: "客户", 2: "供应商", 3: "职员", 4: "部门", 5: "项目", 6: "存货", 7: "现金流",
}

/** 组合（弹窗工作态）：一行 = 一个辅助档案组合（暂按本币录入）。 */
interface ComboRow {
    key: string
    picks: Record<number, string | undefined> // dimType -> itemId
}

export interface AssistCombosModalProps {
    open: boolean
    account: string
    accountCode: string
    dims: AssistDim[]
    /** 已有组合（回显，仅取档案维度）。 */
    current: { assists: AssistRefLocal[]; currencyId: string }[]
    accountSetId: string
    token: string
    onCancel: () => void
    onApply: (combos: { assists: AssistRefLocal[]; currencyId: string }[]) => void
}

function makeKey(): string {
    return typeof crypto !== "undefined" && crypto.randomUUID ? crypto.randomUUID() : `k-${Math.random().toString(36).slice(2)}`
}

function comboFromPicks(dims: AssistDim[], picks: Record<number, string | undefined>): AssistRefLocal[] {
    return dims.map((d) => ({ type: d.type, itemId: picks[d.type] })).filter((r) => r.itemId) as AssistRefLocal[]
}

function normalizeAssists(assists: AssistRefLocal[]): string {
    return [...assists]
        .filter((a) => a.itemId)
        .sort((x, y) => x.type - y.type || x.itemId.localeCompare(y.itemId))
        .map((a) => `${a.type}:${a.itemId.toLowerCase()}`)
        .join("|")
}

/**
 * 「＋」辅助期初弹窗：仅选档案组合、不录金额。支持单行选择与「批量新增」（在某维度多选，
 * 其余维度固定，预览后一键并入草稿）。已存在的组合去重跳过。见《设计-辅助核算期初》第 2 节。
 */
export function AssistCombosModal(props: AssistCombosModalProps) {
    const { open, account, accountCode, dims, current, accountSetId, token, onCancel, onApply } = props

    const [itemsByType, setItemsByType] = useState<Record<number, AssistItemDto[]>>({})
    const [rows, setRows] = useState<ComboRow[]>([])
    const [batchDim, setBatchDim] = useState<number | undefined>(dims[0]?.type)
    const [batchItems, setBatchItems] = useState<string[]>([])
    const [error, setError] = useState<string | null>(null)

    // 拉取每个维度的档案。
    useEffect(() => {
        if (!open || dims.length === 0) return
        let cancelled = false
        const api = new AssistItemsApi(apiConfig(token))
        Promise.all(dims.map((d) => api.accountsetsAccountSetIdAssistItemsGet({ accountSetId, type: d.type as any })))
            .then((lists) => {
                if (cancelled) return
                const map: Record<number, AssistItemDto[]> = {}
                dims.forEach((d, i) => { map[d.type] = lists[i] ?? [] })
                setItemsByType(map)
            })
            .catch(() => { if (!cancelled) setItemsByType({}) })
        return () => { cancelled = true }
    }, [open, dims, accountSetId, token])

    // 打开时把已有组合回填为可编辑行；无则给一条空白行（选择后自动补一行）。
    useEffect(() => {
        if (!open) return
        setError(null)
        setBatchItems([])
        const existing: ComboRow[] = current
            .filter((c) => c.assists.length > 0)
            .map((c) => ({ key: makeKey(), picks: Object.fromEntries(c.assists.map((a) => [a.type, a.itemId])) }))
        setRows(existing.length > 0 ? [...existing, { key: makeKey(), picks: {} }] : [{ key: makeKey(), picks: {} }])
    }, [open, current])

    const optionsFor = (type: number) => (itemsByType[type] ?? [])
        .filter((it) => it.isEnabled !== false)
        .map((it) => ({ label: `${it.code ? it.code + " " : ""}${it.name ?? it.id}`, value: it.id! }))

    const addRow = () => setRows((prev) => [...prev, { key: makeKey(), picks: {} }])
    const setPick = (key: string, type: number, itemId?: string) =>
        setRows((prev) => prev.map((r) => (r.key === key ? { ...r, picks: { ...r.picks, [type]: itemId } } : r)))
    const delRow = (key: string) => setRows((prev) => prev.filter((r) => r.key !== key))

    /** 批量新增：在选定维度多选，其余维度取模板行，展开成多组合并入。 */
    const doBatch = () => {
        if (batchDim === undefined || batchItems.length === 0) return
        const template = rows.find((r) => comboFromPicks(dims, r.picks).length > 0)?.picks ?? {}
        const generated: ComboRow[] = batchItems.map((itemId) => ({ key: makeKey(), picks: { ...template, [batchDim]: itemId } }))
        setRows((prev) => [...prev.filter((r) => comboFromPicks(dims, r.picks).length > 0), ...generated, { key: makeKey(), picks: {} }])
        setBatchItems([])
    }

    const columns: TableColumnsType<ComboRow> = useMemo(() => {
        const cols: TableColumnsType<ComboRow> = [
            { title: "序号", width: 56, align: "center", render: (_, __, i) => i + 1 },
            ...dims.map<TableColumnsType<ComboRow>[number]>((d) => ({
                title: ASSIST_TYPE_LABEL[d.type] ?? `维度${d.type}`,
                render: (_, row) => (
                    <Select
                        showSearch
                        allowClear
                        optionFilterProp="label"
                        className="w-full"
                        placeholder={d.isRequired ? "必选" : "请选择"}
                        value={row.picks[d.type]}
                        options={optionsFor(d.type)}
                        onChange={(v) => setPick(row.key, d.type, v)}
                    />
                ),
            })),
            {
                title: "操作", width: 56, align: "center",
                render: (_, row) => (
                    <button type="button" title="移除该行" className="text-(--muted-foreground) hover:text-(--danger)" onClick={() => delRow(row.key)}>
                        <RemoveIcon />
                    </button>
                ),
            },
        ]
        return cols
    }, [dims, itemsByType])

    const handleApply = () => {
        // 去重：非空组合去重；空组合丢弃（外层始终补「未录入辅助核算」）。
        const seen = new Set<string>()
        const combos: { assists: AssistRefLocal[]; currencyId: string }[] = []
        for (const r of rows) {
            const assists = comboFromPicks(dims, r.picks)
            if (assists.length === 0) continue
            // 必填维度缺失则拦截。
            const missing = dims.filter((d) => d.isRequired && !assists.some((a) => a.type === d.type))
            if (missing.length > 0) {
                setError("缺少必填维度：" + missing.map((d) => ASSIST_TYPE_LABEL[d.type]).join("、"))
                return
            }
            const sig = normalizeAssists(assists)
            if (seen.has(sig)) continue
            seen.add(sig)
            combos.push({ assists, currencyId: "00000000-0000-0000-0000-000000000000" })
        }
        onApply(combos)
    }

    return (
        <Modal
            open={open}
            title={`增加辅助明细 — ${accountCode} ${account}`}
            width={720}
            onCancel={onCancel}
            onOk={handleApply}
            okText="应用到主表"
            cancelText="取消"
        >
            {error && <Alert type="error" showIcon message={error} className="mb-3" />}
            {dims.length === 0 ? (
                <Alert type="info" showIcon message="该科目未配置辅助核算维度。" />
            ) : (
                <div className="flex flex-col gap-3">
                    <Table<ComboRow>
                        size="small"
                        rowKey="key"
                        columns={columns}
                        dataSource={rows}
                        pagination={false}
                        locale={{ emptyText: "尚无组合，点下方新增行" }}
                    />
                    <Button icon={<AddIcon />} onClick={addRow} block type="dashed">新增一行</Button>

                    <div className="rounded-lg border p-3">
                        <div className="mb-2 text-[12.5px] text-(--muted-foreground)">批量新增：固定其余维度，在一个维度多选，一次生成多条组合</div>
                        <Space.Compact className="w-full">
                            <Select
                                className="w-40"
                                value={batchDim}
                                placeholder="选择维度"
                                options={dims.map((d) => ({ label: ASSIST_TYPE_LABEL[d.type], value: d.type }))}
                                onChange={(v) => { setBatchDim(v); setBatchItems([]) }}
                            />
                            <Select
                                mode="multiple"
                                className="flex-1"
                                allowClear
                                maxTagCount="responsive"
                                placeholder={batchDim !== undefined ? `批量选择${ASSIST_TYPE_LABEL[batchDim] ?? ""}（可多选）` : "先选维度"}
                                options={batchDim !== undefined ? optionsFor(batchDim) : []}
                                value={batchItems}
                                onChange={setBatchItems}
                            />
                            <Button onClick={doBatch} disabled={batchDim === undefined || batchItems.length === 0}>生成</Button>
                        </Space.Compact>
                    </div>

                    <div className="flex flex-wrap items-center gap-1 text-[12.5px] text-(--muted-foreground)">
                        将生成 {rows.filter((r) => comboFromPicks(dims, r.picks).length > 0).length} 个组合，重复自动跳过；未分配余额由「未录入辅助核算」行承接。
                    </div>
                </div>
            )}
        </Modal>
    )
}
