import { Alert, App, Button, Modal, Space, Table, Tag } from "antd"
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
    const [preview, setPreview] = useState<Preview | null>(null)
    const [queryInfo, setQueryInfo] = useState<BankConnectionInfo | null>(null)
    const [error, setError] = useState("")
    const running = useRef(false)
    const id = journal?.id ?? ""
    const alive = useRef(true)
    useEffect(() => { alive.current = true; return () => { alive.current = false } }, [])

    async function start() {
        if (!token || !accountSetId || !id || running.current) return
        if (!journal?.bankCode) { message.warning("请先在资金账户设置中选择银行并填写完整账号。"); return }
        if (journal.bankCode !== HANGZHOU_BANK_CODE) { message.info(BANK_SUPPORT_HINT); return }
        running.current = true
        setBusy(true)
        setError(""); setPreview(null); setQueryInfo(null)
        try {
            const api = new JournalsApi(apiConfig(token))
            const info = await api.accountsetsAccountSetIdJournalsIdBankConnectionGet({ accountSetId, id })
            if (!await gate.ensureConnected()) return
            if (!alive.current) return
            setOpen(true); setQueryInfo(info)
            const rows = await readBankStatementsViaPlugin(info)
            const planned = await api.accountsetsAccountSetIdJournalsIdBankConnectionPreviewPost({ accountSetId, id,
                bankImportRequest: { bankCode: info.bankCode, accountNo: info.accountNo, rows } })
            if (!alive.current) return
            setPreview({ info, rows: planned })
        } catch (err) {
            const text = await apiErrorMessage(err, "银行流水查询失败，请重试。")
            setError(text); message.error(text)
        } finally { setBusy(false); running.current = false }
    }

    async function confirm() {
        if (!token || !preview || running.current || !id || !alive.current) return
        const rows = preview.rows.filter(p => !p.alreadyImported).map(p => p.row)
        if (!rows.length) return
        running.current = true; setImporting(true); setError("")
        try {
            const result = await new JournalsApi(apiConfig(token)).accountsetsAccountSetIdJournalsIdBankConnectionImportPost({ accountSetId, id,
                bankImportRequest: { bankCode: preview.info.bankCode, accountNo: preview.info.accountNo, rows } })
            message.success(`已导入 ${result.imported} 笔流水${result.skipped ? `，跳过重复 ${result.skipped} 笔` : ""}。`)
            setPreview(null); setOpen(false); onImported(id)
        } catch (err) { setError(await apiErrorMessage(err, "导入失败，本次未完成，请重试。")) }
        finally { setImporting(false); running.current = false }
    }
    const count = preview?.rows.filter(p => !p.alreadyImported).length ?? 0
    const close = () => { setOpen(false); setPreview(null); setQueryInfo(null); setError("") }
    return <>
        <Button type="primary" loading={busy} disabled={!id || journal?.isEnabled === false} onClick={() => void start()}>银企互联</Button>
        {gate.installModal}
        <Modal title="银企互联 · 银行流水确认" open={open} width={1000} onCancel={close}
            closable={!busy && !importing} maskClosable={false} keyboard={!busy && !importing}
            footer={<Space><Button disabled={busy || importing} onClick={close}>取消</Button><Button type="primary" disabled={busy || !count} loading={importing} onClick={() => void confirm()}>确认导入 {count} 笔</Button></Space>}>
            {queryInfo && <Alert type="info" showIcon className="mb-3" message={`杭州银行 · ${journal?.name ?? ""}（尾号 ${queryInfo.accountNo.slice(-4)}）`}
                description={`${toISODate(queryInfo.from)} 至 ${toISODate(queryInfo.to)}，按自然月自动查询；只登记日记账，不自动生成凭证。`} />}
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
