import { useEffect, useState } from "react"
import { Alert, Button, Modal, Select } from "antd"
import { AddIcon, DeleteIcon, RemoveIcon, UploadIcon } from "tdesign-icons-react"

import type { AssistItemDto } from "@/apis-gen"
import { fetchAssistItems } from "@/components/assist/assist-store"
import { apiErrorMessage } from "@/lib/api-client"
import { fmtAmount } from "@/lib/format"
import { ImportDialog } from "@/components/import-dialog"
import { NumberField } from "@/components/fields/number-field"
import { comboFromAssists, type AssistRefLocal } from "./assist-combo"

interface AssistDim { type: number; isRequired: boolean; label: string }

/** 后端辅助期初导入解析结果（不落库，并入草稿后统一保存）。 */
interface AssistImportResult {
    items: { row: number; assists: { type: number; itemId: string }[]; amount: number }[]
    failures: { row: number; reason: string }[]
}

/** 弹窗工作态：一行 = 一条待新增的辅助档案组合（含可选的期初金额）。 */
interface ComboRow {
    key: string
    picks: Record<number, string | undefined> // dimType -> itemId
    amount: number | null
}

/** 弹窗确认输出：一条组合及其期初金额（null=未填写，稍后可在期初表补）。 */
export interface AssistComboInput {
    assists: AssistRefLocal[]
    amount: number | null
}

export interface AssistCombosModalProps {
    account: string
    accountCode: string
    /** 当前科目主键，用于按该科目的辅助维度生成模板 / 解析导入。 */
    accountId: string
    /** 辅助类别（带账套类别名回退）。 */
    dims: AssistDim[]
    /** 主表已有的本币组合（含金额）：在弹窗中只读展示，并用于新增去重。 */
    existing: { assists: AssistRefLocal[]; amount: number | null }[]
    accountSetId: string
    token: string
    onCancel: () => void
    /** 删除某条已添加组合（按组合键），复用表格删除链路。 */
    onDeleteExisting: (comboKey: string, label: string) => void
    onApply: (combos: AssistComboInput[]) => void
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
 * 「添加辅助明细」弹窗：只做新增。逐条选择档案组合（可「添加一条」多条）并直接填写期初金额；
 * 确认后由主表新增子行。与主表或彼此重复的组合会在下拉中禁用，提交时再兜底跳过。
 */
export function AssistCombosModal(props: AssistCombosModalProps) {
    const { account, accountCode, accountId, dims, existing, accountSetId, token, onCancel, onDeleteExisting, onApply } = props

    const [itemsByType, setItemsByType] = useState<Record<number, AssistItemDto[]>>({})
    const [failedTypes, setFailedTypes] = useState<number[]>([])
    const [rows, setRows] = useState<ComboRow[]>(() => [{ key: makeKey(), picks: {}, amount: null }])
    const [rowErrors, setRowErrors] = useState<Set<string>>(new Set())
    const [notice, setNotice] = useState<string | null>(null)
    const [importing, setImporting] = useState(false)
    const [importOpen, setImportOpen] = useState(false)
    const [preview, setPreview] = useState<{ rows: ComboRow[]; failures: AssistImportResult["failures"] } | null>(null)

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

    const addRow = () => setRows((prev) => [...prev, { key: makeKey(), picks: {}, amount: null }])
    const setPick = (key: string, type: number, itemId?: string) => {
        setNotice(null)
        setRows((prev) => prev.map((r) => (r.key === key ? { ...r, picks: { ...r.picks, [type]: itemId } } : r)))
    }
    const setAmount = (key: string, amount: number | null) => setRows((prev) => prev.map((r) => (r.key === key ? { ...r, amount } : r)))
    const delRow = (key: string) => setRows((prev) => (prev.length > 1 ? prev.filter((r) => r.key !== key) : prev))

    /** 下载按当前科目辅助维度生成的导入模板（文件名带科目编码与名称）。 */
    const downloadTemplate = async () => {
        setNotice(null)
        try {
            const res = await fetch(`/api/accountsets/${accountSetId}/Accounts/opening-balances/assist-template?accountId=${accountId}`,
                { headers: { Authorization: `Bearer ${token}` } })
            if (!res.ok) { setNotice(await apiErrorMessage(res, "模板生成失败，请重试。")); return }
            const url = URL.createObjectURL(await res.blob())
            const safe = (s: string) => s.replace(/[\\/:*?"<>|]/g, "_")
            const a = document.createElement("a")
            a.href = url; a.download = `辅助期初导入模板_${safe(accountCode)}_${safe(account)}.xlsx`; document.body.appendChild(a); a.click(); a.remove()
            URL.revokeObjectURL(url)
        } catch (err) {
            setNotice(await apiErrorMessage(err, "模板生成失败，请重试。"))
        }
    }

    /** 解析上传的 Excel：只做校验与预览，全部合法才允许确认导入（要么全部导入，要么全部不导入）。 */
    const onImportFile = async (file: File | null) => {
        if (!file) return
        setImporting(true)
        setNotice(null)
        setPreview(null)
        try {
            const body = new FormData(); body.append("file", file)
            const res = await fetch(`/api/accountsets/${accountSetId}/Accounts/opening-balances/assist-import?accountId=${accountId}`,
                { method: "POST", headers: { Authorization: `Bearer ${token}` }, body })
            if (!res.ok) { setNotice(await apiErrorMessage(res, "导入失败，请检查模板格式。")); return }
            const data = await res.json() as AssistImportResult
            const rows: ComboRow[] = data.items.map((it) => ({
                key: makeKey(),
                picks: Object.fromEntries(it.assists.map((a) => [a.type, a.itemId])),
                amount: it.amount,
            }))
            const failures = data.failures ?? []
            if (rows.length === 0 && failures.length === 0) { setNotice("文件中没有可导入的数据行。"); return }
            setPreview({ rows, failures })
        } catch (err) {
            setNotice(await apiErrorMessage(err, "导入失败，请重试。"))
        } finally {
            setImporting(false)
        }
    }

    /** 确认导入：仅当预览全部合法时提交，整批走一次保存（原子）。 */
    const confirmImport = () => {
        if (!preview || preview.failures.length > 0 || preview.rows.length === 0) return
        onApply(preview.rows.map((r) => ({ assists: comboFromPicks(dims, r.picks), amount: r.amount })))
    }

    const itemLabel = (type: number, itemId: string) => {
        const it = (itemsByType[type] ?? []).find((x) => x.id === itemId)
        return it ? `${it.code ?? ""} ${it.name ?? ""}`.trim() : itemId
    }
    const comboLabel = (picks: Record<number, string | undefined>) =>
        dims.filter((d) => picks[d.type]).map((d) => itemLabel(d.type, picks[d.type] as string)).join(" / ")
    const assistsLabel = (assists: AssistRefLocal[]) => assists.map((a) => itemLabel(a.type, a.itemId)).join(" / ")

    // 组合签名：仅当该行所有已选维度构成完整组合时才有值，用于重复判定。
    const comboSig = (picks: Record<number, string | undefined>) => {
        const assists = comboFromPicks(dims, picks)
        return assists.length ? comboFromAssists(assists) : ""
    }
    // 主表已占用的组合签名（本币）。
    const baseTaken = new Set(existing.map((e) => comboFromAssists(e.assists)).filter(Boolean))

    const hasAnyPick = rows.some((r) => comboFromPicks(dims, r.picks).length > 0)

    const handleOk = () => {
        const errors = new Set<string>()
        const seen = new Set(baseTaken)
        const added: AssistComboInput[] = []
        for (const r of rows) {
            const assists = comboFromPicks(dims, r.picks)
            if (assists.length === 0) continue
            const missing = dims.filter((d) => d.isRequired && !r.picks[d.type])
            if (missing.length > 0) { errors.add(r.key); continue }
            const sig = comboFromAssists(assists)
            if (seen.has(sig)) continue // 与主表或彼此重复的明细自动跳过（下拉已禁用，此处兜底）
            seen.add(sig)
            added.push({ assists, amount: r.amount })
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
            okText="添加"
            okButtonProps={{ disabled: !hasAnyPick || !!preview }}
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
                    <div className="flex flex-wrap items-center gap-2">
                        <Button size="small" icon={<UploadIcon />} loading={importing} onClick={() => setImportOpen(true)}>导入 Excel</Button>
                        <span className="text-[12.5px] text-(--muted-foreground)">模板按本科目辅助项生成，可批量填写期初后导入。</span>
                    </div>
                    {importOpen && (
                        <ImportDialog
                            title={`导入辅助期初 — ${accountCode} ${account}`}
                            description="模板按本科目辅助项生成，可批量填写期初后导入。导入后先校验并预览，全部合法才可确认导入。"
                            acceptHint="仅支持 .xlsx"
                            busy={importing}
                            onDownloadTemplate={() => void downloadTemplate()}
                            onImport={(file) => {
                                setImportOpen(false)
                                void onImportFile(file)
                            }}
                            onClose={() => setImportOpen(false)}
                        />
                    )}
                    {existing.length > 0 && (
                        <div className="rounded-lg border p-3">
                            <div className="mb-1 text-[12.5px] text-(--muted-foreground)">已添加 {existing.length} 条辅助明细：</div>
                            <ul className="flex flex-col gap-1 text-[12.5px]">
                                {existing.map((e, i) => {
                                    const label = assistsLabel(e.assists)
                                    return (
                                        <li key={i} className="flex items-center gap-2">
                                            <span className="min-w-0 flex-1 truncate">{label}</span>
                                            <span className="shrink-0 tabular-nums text-(--muted-foreground)">{fmtAmount(e.amount ?? 0)}</span>
                                            <button type="button" title="删除该辅助明细" className="shrink-0 rounded-md p-1 text-(--muted-foreground) transition-colors hover:bg-(--table-neg-bg) hover:text-(--danger)"
                                                onClick={() => onDeleteExisting(comboFromAssists(e.assists), label)}>
                                                <DeleteIcon />
                                            </button>
                                        </li>
                                    )
                                })}
                            </ul>
                        </div>
                    )}
                    {preview && (
                        preview.failures.length > 0 ? (
                            <Alert type="error" showIcon className="mb-1"
                                title={`发现 ${preview.failures.length} 行不合法，本次未导入任何数据；请修正文件后重新导入。`}
                                description={<ul className="list-disc pl-5">{preview.failures.slice(0, 12).map((f, i) => <li key={i}>第 {f.row} 行：{f.reason}</li>)}{preview.failures.length > 12 && <li>……另有 {preview.failures.length - 12} 行</li>}</ul>} />
                        ) : (
                            <div className="rounded-lg border border-(--primary) p-3">
                                <div className="mb-2 text-[12.5px]">校验通过，将导入以下 <b>{preview.rows.length}</b> 条辅助期初（全部合法）：</div>
                                <div className="max-h-64 overflow-auto rounded border">
                                    <table className="w-full text-[12.5px]">
                                        <thead className="bg-muted text-(--muted-foreground)"><tr><th className="px-2 py-1 text-left">辅助组合</th><th className="px-2 py-1 text-right">期初余额</th></tr></thead>
                                        <tbody>
                                            {preview.rows.map((r) => (
                                                <tr key={r.key} className="border-t"><td className="px-2 py-1">{comboLabel(r.picks)}</td><td className="px-2 py-1 text-right tabular-nums">{fmtAmount(r.amount ?? 0)}</td></tr>
                                            ))}
                                        </tbody>
                                    </table>
                                </div>
                                <div className="mt-3 flex justify-end gap-2">
                                    <Button onClick={() => setPreview(null)}>取消</Button>
                                    <Button type="primary" onClick={confirmImport}>确认导入 {preview.rows.length} 条</Button>
                                </div>
                            </div>
                        )
                    )}
                    {!preview && (<>
                    {rows.map((row, i) => {
                        const missing = dims.filter((d) => d.isRequired && !row.picks[d.type])
                        // 其它行已占用的组合签名（不含本行，避免禁用本行当前选择）。
                        const taken = new Set(baseTaken)
                        for (const other of rows) {
                            if (other.key === row.key) continue
                            const s = comboSig(other.picks)
                            if (s) taken.add(s)
                        }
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
                                                options={optionsFor(d.type).map((o) => ({ ...o, disabled: taken.has(comboSig({ ...row.picks, [d.type]: o.value })) }))}
                                                onChange={(v) => setPick(row.key, d.type, v)}
                                                notFoundContent={failedTypes.includes(d.type) ? "档案加载失败" : itemsByType[d.type] === undefined ? "加载中…" : "暂无可选档案"}
                                            />
                                        </div>
                                    ))}
                                    <div className="flex items-center gap-2">
                                        <span className="w-28 shrink-0 text-[12.5px]">期初余额</span>
                                        <NumberField className="w-40" precision={2} value={row.amount ?? undefined} placeholder="0.00"
                                            onChange={(v) => setAmount(row.key, v ?? null)} />
                                    </div>
                                </div>
                                {rowErrors.has(row.key) && missing.length > 0 && (
                                    <div role="alert" className="mt-2 text-[12.5px] text-(--danger)">还需选择{missing.map((d) => d.label).join("、")}。</div>
                                )}
                            </div>
                        )
                    })}
                    <Button icon={<AddIcon />} onClick={addRow} block type="dashed">添加一条</Button>

                    <div className="text-[12.5px] text-(--muted-foreground)">选好辅助项目、可填写期初金额后点「添加」；金额也可稍后在期初表修改。</div>
                    </>)}
                </div>
            )}
        </Modal>
    )
}
