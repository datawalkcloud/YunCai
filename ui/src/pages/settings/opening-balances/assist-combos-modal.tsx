import { useEffect, useState } from "react"
import { Alert, Button, Modal, Select } from "antd"
import { AddIcon, RemoveIcon } from "tdesign-icons-react"

import type { AssistItemDto } from "@/apis-gen"
import { fetchAssistItems } from "@/components/assist/assist-store"
import { comboFromAssists, type AssistRefLocal } from "./assist-combo"

interface AssistDim { type: number; isRequired: boolean; label: string }

/** 弹窗工作态：一行 = 一条待新增的辅助档案组合。 */
interface ComboRow {
    key: string
    picks: Record<number, string | undefined> // dimType -> itemId
}

export interface AssistCombosModalProps {
    account: string
    accountCode: string
    /** 辅助类别（带账套类别名回退）。 */
    dims: AssistDim[]
    /** 主表已有的本币组合，仅用于新增去重，不回填为待编辑行。 */
    current: AssistRefLocal[][]
    accountSetId: string
    token: string
    onCancel: () => void
    onApply: (combos: AssistRefLocal[][]) => void
}

function makeKey(): string {
    return typeof crypto !== "undefined" && crypto.randomUUID ? crypto.randomUUID() : `k-${Math.random().toString(36).slice(2)}`
}

function comboFromPicks(dims: AssistDim[], picks: Record<number, string | undefined>): AssistRefLocal[] {
    return dims.flatMap(({ type }) => {
        const itemId = picks[type]
        return itemId ? [{ type, itemId }] : []
    })
}

/**
 * 「添加辅助明细」弹窗：只做新增。逐条选择档案组合（可「添加一条」多条），或经「批量添加」
 * 以第 1 条为基准在一个类别上多选批量生成；确认后由主表新增子行并填写余额。
 * 已有组合只用于去重。
 */
export function AssistCombosModal(props: AssistCombosModalProps) {
    const { account, accountCode, dims, current, accountSetId, token, onCancel, onApply } = props

    const [itemsByType, setItemsByType] = useState<Record<number, AssistItemDto[]>>({})
    const [failedTypes, setFailedTypes] = useState<number[]>([])
    const [rows, setRows] = useState<ComboRow[]>(() => [{ key: makeKey(), picks: {} }])
    const [rowErrors, setRowErrors] = useState<Set<string>>(new Set())
    const [notice, setNotice] = useState<string | null>(null)
    const [batchOpen, setBatchOpen] = useState(false)
    const [batchDim, setBatchDim] = useState<number | undefined>(dims[0]?.type)
    const [batchItems, setBatchItems] = useState<string[]>([])

    // 拉取每个类别的可选档案；失败要显式提示，不静默按空档案处理。
    useEffect(() => {
        if (dims.length === 0) return
        let cancelled = false
        Promise.allSettled(dims.map((d) => fetchAssistItems(accountSetId, d.type, token)))
            .then((results) => {
                if (cancelled) return
                const map: Record<number, AssistItemDto[]> = {}
                const failed: number[] = []
                results.forEach((result, i) => {
                    const type = dims[i].type
                    if (result.status === "fulfilled") map[type] = result.value
                    else failed.push(type)
                })
                setItemsByType(map)
                setFailedTypes(failed)
            })
        return () => { cancelled = true }
    }, [dims, accountSetId, token])

    const optionsFor = (type: number) => (itemsByType[type] ?? [])
        .flatMap(({ id, code, name, isEnabled }) => id && isEnabled !== false
            ? [{ label: `${code ?? ""} ${name ?? id}`.trim(), value: id }]
            : [])
    const emptyRequired = dims.filter((d) => d.isRequired && itemsByType[d.type] && optionsFor(d.type).length === 0)

    const addRow = () => setRows((prev) => [...prev, { key: makeKey(), picks: {} }])
    const setPick = (key: string, type: number, itemId?: string) => {
        setNotice(null)
        setRows((prev) => prev.map((r) => (r.key === key ? { ...r, picks: { ...r.picks, [type]: itemId } } : r)))
    }
    const delRow = (key: string) => setRows((prev) => (prev.length > 1 ? prev.filter((r) => r.key !== key) : prev))

    /** 批量添加：以第 1 条已填写的明细为基准，在一个类别上多选，其余类别沿用其选择。 */
    const doBatch = () => {
        if (batchDim === undefined || batchItems.length === 0) return
        const template = rows[0].picks
        const missing = dims.filter((d) => d.type !== batchDim && d.isRequired && !template[d.type])
        if (missing.length > 0) {
            setNotice(`请先在第 1 条选择${missing.map((d) => d.label).join("、")}。`)
            return
        }
        const generated: ComboRow[] = batchItems.map((itemId) => ({ key: makeKey(), picks: { ...template, [batchDim]: itemId } }))
        const [first, ...rest] = rows
        setRows(template[batchDim] ? [first, ...generated, ...rest] : [...generated, ...rest])
        setBatchOpen(false)
        setBatchItems([])
        setNotice(null)
    }

    const hasAnyPick = rows.some((r) => comboFromPicks(dims, r.picks).length > 0)

    const handleOk = () => {
        const errors = new Set<string>()
        const seen = new Set(current.map(comboFromAssists))
        const added: AssistRefLocal[][] = []
        for (const r of rows) {
            const assists = comboFromPicks(dims, r.picks)
            if (assists.length === 0) continue
            const missing = dims.filter((d) => d.isRequired && !r.picks[d.type])
            if (missing.length > 0) { errors.add(r.key); continue }
            const sig = comboFromAssists(assists)
            if (seen.has(sig)) continue // 与主表或彼此重复的明细自动跳过
            seen.add(sig)
            added.push(assists)
        }
        setRowErrors(errors)
        if (errors.size > 0) { setNotice(null); return }
        if (added.length === 0) {
            setNotice("这些辅助明细已存在，请选择其他项目。")
            return
        }
        onApply(added)
    }

    return (
        <Modal
            open
            title={`添加辅助期初明细 — ${accountCode} ${account}`}
            width={640}
            onCancel={onCancel}
            onOk={handleOk}
            okText="添加并填写金额"
            okButtonProps={{ disabled: !hasAnyPick }}
            cancelText="取消"
        >
            {failedTypes.length > 0 && (
                <Alert type="error" showIcon title={`${dims.filter((d) => failedTypes.includes(d.type)).map((d) => d.label).join("、")}档案加载失败，请关闭弹窗后重试。`} className="mb-3" />
            )}
            {emptyRequired.length > 0 && (
                <Alert type="warning" showIcon title={`${emptyRequired.map((d) => d.label).join("、")}暂无可选档案，请先在「辅助核算」中添加或启用档案。`} className="mb-3" />
            )}
            {notice && <Alert type="warning" showIcon title={notice} className="mb-3" />}
            {dims.length === 0 ? (
                <Alert type="info" showIcon title="该科目未配置辅助核算类别。" />
            ) : (
                <div className="flex flex-col gap-3">
                    {rows.map((row, i) => {
                        const missing = dims.filter((d) => d.isRequired && !row.picks[d.type])
                        return (
                            <div key={row.key} className="rounded-lg border p-3">
                                {rows.length > 1 && (
                                    <div className="mb-2 flex items-center justify-between">
                                        <span className="text-[12.5px] text-(--muted-foreground)">{`明细 ${i + 1}`}</span>
                                        <button type="button" className="flex items-center gap-1 text-[12.5px] text-(--muted-foreground) hover:text-(--danger)" onClick={() => delRow(row.key)}>
                                            <RemoveIcon /> 移除
                                        </button>
                                    </div>
                                )}
                                <div className="flex flex-col gap-2">
                                    {dims.map((d) => (
                                        <div key={d.type} className="flex items-center gap-2">
                                            <span className="w-28 shrink-0 break-words text-[12.5px]">
                                                {d.label}{d.isRequired && <span className="ml-1 text-(--danger)">*</span>}
                                            </span>
                                            <Select
                                                showSearch
                                                allowClear
                                                optionFilterProp="label"
                                                className="flex-1"
                                                aria-label={d.label}
                                                aria-required={d.isRequired}
                                                status={rowErrors.has(row.key) && d.isRequired && !row.picks[d.type] ? "error" : undefined}
                                                placeholder={`选择${d.label}`}
                                                value={row.picks[d.type]}
                                                options={optionsFor(d.type)}
                                                onChange={(v) => setPick(row.key, d.type, v)}
                                                notFoundContent={failedTypes.includes(d.type) ? "档案加载失败" : itemsByType[d.type] === undefined ? "加载中…" : "暂无可选档案"}
                                            />
                                        </div>
                                    ))}
                                </div>
                                {rowErrors.has(row.key) && missing.length > 0 && (
                                    <div role="alert" className="mt-2 text-[12.5px] text-(--danger)">还需选择{missing.map((d) => d.label).join("、")}。</div>
                                )}
                            </div>
                        )
                    })}
                    <Button icon={<AddIcon />} onClick={addRow} block type="dashed">添加一条</Button>

                    <div className="rounded-lg border border-dashed px-3 py-2">
                        <button type="button" aria-expanded={batchOpen} className="text-[12.5px] text-(--primary) hover:opacity-80" onClick={() => setBatchOpen((v) => !v)}>
                            批量添加
                        </button>
                        {batchOpen && (
                            <div className="mt-2 flex flex-col gap-2">
                                <div className="text-[12.5px] text-(--muted-foreground)">以第 1 条明细为基准，选择一个类别一次添加多个项目；其余类别沿用第 1 条的选择。</div>
                                <div className="flex flex-wrap items-center gap-2">
                                    <Select
                                        className="w-40 shrink-0"
                                        aria-label="批量添加的类别"
                                        value={batchDim}
                                        placeholder="选择类别"
                                        options={dims.map((d) => ({ label: d.label, value: d.type }))}
                                        onChange={(v) => { setBatchDim(v); setBatchItems([]) }}
                                    />
                                    <Select
                                        mode="multiple"
                                        className="flex-1"
                                        aria-label="批量添加的项目"
                                        allowClear
                                        showSearch={{ optionFilterProp: "label" }}
                                        maxTagCount="responsive"
                                        placeholder="选择多个项目"
                                        options={batchDim !== undefined ? optionsFor(batchDim) : []}
                                        value={batchItems}
                                        onChange={setBatchItems}
                                    />
                                    <Button onClick={doBatch} disabled={batchDim === undefined || batchItems.length === 0}>加入待添加明细</Button>
                                </div>
                            </div>
                        )}
                    </div>

                    <div className="text-[12.5px] text-(--muted-foreground)">选好辅助项目后，点「添加并填写金额」，在期初表填写余额。</div>
                </div>
            )}
        </Modal>
    )
}
