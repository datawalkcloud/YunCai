import { Alert, App, Button, DatePicker, Modal, Space, Table, Tag } from "antd"
import dayjs from "dayjs"
import { useEffect, useRef, useState } from "react"
import { JournalsApi, type BankConnectionInfo, type BankPreviewRow, type JournalListItemDto } from "@/apis-gen"
import { useAuth } from "@/auth/AuthContext"
import { useTaxAssistantGate } from "@/hooks/useTaxAssistantGate"
import { apiConfig, apiErrorMessage } from "@/lib/api-client"
import { fmtAmount, toISODate } from "@/lib/format"
import { readBankStatementsViaPlugin } from "@/lib/plugin-bridge"
import { BANK_SUPPORT_HINT, HANGZHOU_BANK_CODE } from "@/components/funds-bank-select"

interface Preview {
    info: BankConnectionInfo
    rows: BankPreviewRow[]
}

/** DateOnly 由后端序列化为 yyyy-MM-dd，按 UTC 解析，回显取 ISO 前缀避免本地时区偏移。 */
const iso = (d: Date) => d.toISOString().slice(0, 10)

/** 查询结果只保留在当前弹窗中，确认前不登记任何流水。 */
export function BankConnectionButton({ accountSetId, journal, onImported }: {
    accountSetId: string; journal?: JournalListItemDto; onImported: (id: string) => void
}) {
    const { token } = useAuth()
    const { message } = App.useApp()
    const gate = useTaxAssistantGate({ requiredCapability: "bankStatements" })
    const [busy, setBusy] = useState(false)
    const [open, setOpen] = useState(false)
    const [importing, setImporting] = useState(false)
    const [bounds, setBounds] = useState<BankConnectionInfo | null>(null)
    const [range, setRange] = useState<[string, string] | null>(null)
    const [preview, setPreview] = useState<Preview | null>(null)
    const [error, setError] = useState("")
    const running = useRef(false)
    const id = journal?.id ?? ""
    const alive = useRef(true)
    useEffect(() => { alive.current = true; return () => { alive.current = false } }, [])

    async function openDialog() {
        if (!token || !accountSetId || !id || running.current) return
        if (!journal?.bankCode) { message.warning("请先在资金账户设置中选择银行并填写完整账号。"); return }
        if (journal.bankCode !== HANGZHOU_BANK_CODE) { message.info(BANK_SUPPORT_HINT); return }
        running.current = true
        setBusy(true)
        setError("")
        try {
            const api = new JournalsApi(apiConfig(token))
            const info = await api.accountsetsAccountSetIdJournalsIdBankConnectionGet({ accountSetId, id })
            if (!await gate.ensureConnected()) return
            if (!alive.current) return
            const minFrom = iso(info.from), maxTo = iso(info.to)
            const monthStart = dayjs(maxTo).startOf("month").format("YYYY-MM-DD")
            setBounds(info)
            setRange([monthStart < minFrom ? minFrom : monthStart, maxTo])
            setPreview(null)
            setOpen(true)
        } catch (err) {
            const text = await apiErrorMessage(err, "银行连接信息获取失败，请重试。")
            message.error(text)
        } finally { setBusy(false); running.current = false }
    }

    async function query() {
        if (!token || !bounds || !range || running.current || !alive.current) return
        const [from, to] = range
        if (!from || !to || from > to) { message.warning("请选择正确的查询起止日期。"); return }
        running.current = true
        setBusy(true)
        setError("")
        setPreview(null)
        try {
            const api = new JournalsApi(apiConfig(token))
            const info = await api.accountsetsAccountSetIdJournalsIdBankConnectionGet({
                accountSetId, id, from: new Date(from), to: new Date(to),
            })
            if (!alive.current) return
            const rows = await readBankStatementsViaPlugin(info)
            const planned = await api.accountsetsAccountSetIdJournalsIdBankConnectionPreviewPost({ accountSetId, id,
                bankImportRequest: { bankCode: info.bankCode, accountNo: info.accountNo, rows, from: info.from, to: info.to } })
            if (!alive.current) return
            setPreview({ info, rows: planned })
        } catch (err) {
            const text = await apiErrorMessage(err, "银行流水查询失败，请重试。")
            if (alive.current) setError(text)
            message.error(text)
        } finally { setBusy(false); running.current = false }
    }

    async function confirm() {
        if (!token || !preview || running.current || !id || !alive.current) return
        const rows = preview.rows.filter(p => !p.alreadyImported).map(p => p.row)
        if (!rows.length) return
        running.current = true; setImporting(true); setError("")
        try {
            const result = await new JournalsApi(apiConfig(token)).accountsetsAccountSetIdJournalsIdBankConnectionImportPost({ accountSetId, id,
                bankImportRequest: { bankCode: preview.info.bankCode, accountNo: preview.info.accountNo, rows,
                    from: preview.info.from, to: preview.info.to } })
            message.success(`已导入 ${result.imported} 笔流水${result.skipped ? `，跳过重复 ${result.skipped} 笔` : ""}。`)
            setPreview(null); setOpen(false); onImported(id)
        } catch (err) { setError(await apiErrorMessage(err, "导入失败，本次未完成，请重试。")) }
        finally { setImporting(false); running.current = false }
    }
    const count = preview?.rows.filter(p => !p.alreadyImported).length ?? 0
    const close = () => { setOpen(false); setPreview(null); setRange(null); setBounds(null); setError("") }
    return <>
        <Button type="primary" loading={busy} disabled={!id || journal?.isEnabled === false} onClick={() => void openDialog()}>银企互联</Button>
        {gate.installModal}
        <Modal title="银企互联 · 银行流水确认" open={open} width={1000} onCancel={close}
            closable={!busy && !importing} maskClosable={false} keyboard={!busy && !importing}
            footer={<div className="flex items-center justify-between">
                <Button loading={busy} disabled={!range?.[0] || !range?.[1] || importing} onClick={() => void query()}>
                    {preview ? "重新查询" : "查询流水"}
                </Button>
                <Space>
                    <Button disabled={busy || importing} onClick={close}>取消</Button>
                    <Button type="primary" disabled={busy || !count} loading={importing} onClick={() => void confirm()}>确认导入 {count} 笔</Button>
                </Space>
            </div>}>
            {bounds && <>
                <Alert type="info" showIcon className="mb-3" message={`杭州银行 · ${journal?.name ?? ""}（尾号 ${bounds.accountNo.slice(-4)}）`}
                    description={`可选范围 ${iso(bounds.from)} 至 ${iso(bounds.to)}；按自然月自动查询；只登记日记账，不自动生成凭证。`} />
                <div className="mb-3 flex items-center gap-3">
                    <span className="shrink-0 text-sm">查询日期</span>
                    <DatePicker.RangePicker
                        allowClear={false}
                        value={range?.[0] && range?.[1] ? [dayjs(range[0]), dayjs(range[1])] : null}
                        disabled={busy || importing}
                        disabledDate={(current) => {
                            const day = current.format("YYYY-MM-DD")
                            return day < iso(bounds.from) || day > iso(bounds.to)
                        }}
                        onChange={(dates) => {
                            setRange(dates?.[0] && dates?.[1] ? [dates[0].format("YYYY-MM-DD"), dates[1].format("YYYY-MM-DD")] : null)
                            setPreview(null)
                            setError("")
                        }}
                    />
                    <span className="text-xs opacity-70">选择日期后点击「查询流水」拉取网银数据</span>
                </div>
            </>}
            {busy && <Alert type="info" showIcon message="正在从已登录网银读取流水，请不要关闭或操作银行标签页。" />}
            {error && <Alert type="error" className="mb-3" showIcon message={error} />}
            {preview && <>
                <Alert className="mb-3" type={count ? "success" : "info"} message={`查询到 ${preview.rows.length} 笔，待导入 ${count} 笔，已登记 ${preview.rows.length - count} 笔。请核对后确认。`} />
                <Table<BankPreviewRow> size="small" rowKey={p => p.row.serial} scroll={{ x: 880, y: 380 }} dataSource={preview.rows} pagination={{ pageSize: 20 }} columns={[
                    { title: "日期", render: (_, p) => toISODate(p.row.date), width: 105 },
                    { title: "银行流水号", render: (_, p) => p.row.serial, width: 165 },
                    { title: "摘要", render: (_, p) => p.row.summary },
                    { title: "往来单位", render: (_, p) => p.row.counterparty },
                    { title: "收入", align: "right", render: (_, p) => fmtAmount(p.row.income), width: 100 },
                    { title: "支出", align: "right", render: (_, p) => fmtAmount(p.row.expense), width: 100 },
                    { title: "备注", render: (_, p) => p.row.remark },
                    { title: "状态", render: (_, p) => p.alreadyImported ? <Tag>已登记</Tag> : <Tag color="green">待导入</Tag>, width: 96 },
                ]} />
            </>}
        </Modal>
    </>
}
