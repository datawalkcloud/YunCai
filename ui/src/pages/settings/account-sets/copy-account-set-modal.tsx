import { useCallback, useEffect, useRef, useState } from "react"
import { Alert, App, Button, Checkbox, Input, Modal, Progress, Radio, Spin } from "antd"
import type { AccountSetDto } from "@/apis-gen"
import { useAuth } from "@/auth/AuthContext"
import { useStepUp } from "@/lib/step-up"
import { apiErrorMessage } from "@/lib/api-client"
import { PeriodField, parseDate } from "@/components/fields/date-fields"
import {
    getCopyJob,
    previewCopyAccountSet,
    retryCopyJob,
    submitCopyJob,
    type AccountSetCopyMode,
    type CopyAccountSetRequest,
    type CopyJob,
} from "@/api/accountSets"

const MODES: { value: AccountSetCopyMode; label: string; hint: string }[] = [
    { value: 1, label: "基础资料复制", hint: "复制科目、模板、核算配置等，不含期初与业务数据" },
    { value: 2, label: "带期初复制", hint: "复制基础资料及科目 / 资金期初余额，沿用源账套启用期间" },
    { value: 3, label: "完整复制", hint: "复制历史凭证、附件、资金流水、发票、资产等全部业务数据与结账状态" },
]

const POLL_MS = 1000

export interface CopyAccountSetModalProps {
    open: boolean
    accountSet: AccountSetDto | null
    onClose: () => void
    /** 复制成功：父组件刷新列表；openAfter 为真时进入新账套。 */
    onCreated: (targetAccountSetId: string, openAfter: boolean) => void
}

/** 复制账套弹窗：选模式与内容 → 预览规模 → 提交后台作业并轮询进度，支持失败重试。 */
export function CopyAccountSetModal({ open, accountSet, onClose, onCreated }: CopyAccountSetModalProps) {
    const { token } = useAuth()
    const { run: withStepUp } = useStepUp()
    const { message } = App.useApp()

    const [name, setName] = useState("")
    const [company, setCompany] = useState("")
    const [mode, setMode] = useState<AccountSetCopyMode>(1)
    const [period, setPeriod] = useState<Date | undefined>(undefined)
    const [includePartners, setIncludePartners] = useState(false)
    const [includeEmployees, setIncludeEmployees] = useState(false)
    const [openAfter, setOpenAfter] = useState(false)

    const [preview, setPreview] = useState<Awaited<ReturnType<typeof previewCopyAccountSet>> | null>(null)
    const [counting, setCounting] = useState(false)
    const [job, setJob] = useState<CopyJob | null>(null)
    const [submitting, setSubmitting] = useState(false)
    const seq = useRef(0)
    const pollTimer = useRef<number | null>(null)

    const sourceId = accountSet?.id

    const buildRequest = useCallback((): CopyAccountSetRequest => ({
        name: name.trim(),
        companyName: company.trim() || undefined,
        mode,
        startYear: mode === 1 ? period?.getFullYear() : undefined,
        startMonth: mode === 1 && period ? period.getMonth() + 1 : undefined,
        includePartners,
        includeEmployees,
    }), [name, company, mode, period, includePartners, includeEmployees])

    // 打开时预填。
    useEffect(() => {
        if (!open || !accountSet) return
        setName(`${accountSet.name ?? ""}（副本）`)
        setCompany(accountSet.companyName ?? "")
        setMode(1)
        setIncludePartners(false)
        setIncludeEmployees(false)
        setOpenAfter(false)
        setPreview(null)
        setJob(null)
        setPeriod(accountSet.startPeriod ? parseDate(accountSet.startPeriod) : undefined)
    }, [open, accountSet])

    // 关闭时停轮询。
    useEffect(() => () => { if (pollTimer.current) window.clearInterval(pollTimer.current) }, [])

    // 模式 / 内容变化后刷新规模预览（作业进行中不重复预览）。
    const runPreview = useCallback(() => {
        if (!open || !sourceId || job) return
        const current = ++seq.current
        setCounting(true)
        const timer = window.setTimeout(() => {
            previewCopyAccountSet(token, sourceId, buildRequest())
                .then((result) => { if (seq.current === current) setPreview(result) })
                .catch(async (err) => {
                    if (seq.current === current) message.error(await apiErrorMessage(err, "预览复制规模失败。"))
                })
                .finally(() => { if (seq.current === current) setCounting(false) })
        }, 400)
        return () => window.clearTimeout(timer)
    }, [open, sourceId, job, buildRequest, token, message])

    useEffect(() => runPreview(), [runPreview])

    function startPolling(jobId: string) {
        if (pollTimer.current) window.clearInterval(pollTimer.current)
        pollTimer.current = window.setInterval(async () => {
            if (!sourceId) return
            try {
                const snapshot = await getCopyJob(token, sourceId, jobId)
                setJob(snapshot)
                if (snapshot.status !== "running" && pollTimer.current) {
                    window.clearInterval(pollTimer.current)
                    pollTimer.current = null
                    if (snapshot.status === "succeeded" && snapshot.targetAccountSetId) {
                        message.success(`已复制生成新账套，共 ${snapshot.totalRows} 行`)
                        onCreated(snapshot.targetAccountSetId, openAfter)
                        onClose()
                    } else if (snapshot.status === "failed") {
                        message.error(snapshot.message ?? "复制失败，请重试。")
                    }
                }
            } catch (err) {
                if (pollTimer.current) {
                    window.clearInterval(pollTimer.current)
                    pollTimer.current = null
                }
                const msg = await apiErrorMessage(err, "查询复制进度失败。")
                setJob((prev) => ({ ...(prev ?? { jobId, status: "running" as const, totalTables: 0, doneTables: 0, totalRows: 0 }), jobId, status: "failed", message: msg }))
            }
        }, POLL_MS)
    }

    async function submit() {
        if (!sourceId) return
        if (!name.trim()) {
            message.warning("请填写新账套名称")
            return
        }
        setSubmitting(true)
        setJob(null)
        try {
            const snapshot = await withStepUp((headers) => submitCopyJob(token, sourceId, buildRequest(), headers))
            setJob(snapshot)
            startPolling(snapshot.jobId)
        } catch (err) {
            message.error(await apiErrorMessage(err, "提交复制任务失败，请重试。"))
        } finally {
            setSubmitting(false)
        }
    }

    async function retry() {
        if (!sourceId || !job) return
        setSubmitting(true)
        try {
            const snapshot = await withStepUp((headers) => retryCopyJob(token, sourceId, job.jobId, headers))
            setJob(snapshot)
            startPolling(snapshot.jobId)
        } catch (err) {
            message.error(await apiErrorMessage(err, "重试失败，请重新发起复制。"))
        } finally {
            setSubmitting(false)
        }
    }

    const running = job?.status === "running"
    const failed = job?.status === "failed"
    const busy = submitting || running
    const lockedPeriod = mode !== 1
    const percent = job && job.totalTables > 0 ? Math.round((job.doneTables / job.totalTables) * 100) : 0

    return (
        <Modal
            open={open}
            title="复制账套"
            width={560}
            onCancel={busy ? undefined : onClose}
            maskClosable={!busy}
            closable={!busy}
            destroyOnHidden
            footer={
                <div className="flex justify-end gap-2">
                    <Button onClick={onClose} disabled={running}>{failed ? "关闭" : "取消"}</Button>
                    {failed ? (
                        <Button onClick={() => void retry()} loading={submitting}>重试</Button>
                    ) : null}
                    <Button type="primary" loading={busy} disabled={!name.trim() || busy} onClick={() => void submit()}>
                        {running ? "复制中…" : "开始复制"}
                    </Button>
                </div>
            }
        >
            <div className="flex flex-col gap-4 pt-1">
                <div className="flex items-center gap-3">
                    <span className="w-[88px] shrink-0 text-right text-[13px] text-(--muted-foreground)">来源账套</span>
                    <span className="text-[13px] text-(--foreground)">
                        {accountSet?.name}（启用 {accountSet?.startPeriod}）
                    </span>
                </div>

                <div className="flex items-center gap-3">
                    <span className="w-[88px] shrink-0 text-right text-[13px] text-(--foreground)">
                        <span className="mr-0.5 text-(--danger)">*</span>新账套名称
                    </span>
                    <Input value={name} onChange={(e) => setName(e.target.value)} maxLength={100} disabled={busy} placeholder="如 示例科技有限公司（副本）" />
                </div>

                <div className="flex items-center gap-3">
                    <span className="w-[88px] shrink-0 text-right text-[13px] text-(--foreground)">公司名称</span>
                    <Input value={company} onChange={(e) => setCompany(e.target.value)} maxLength={100} disabled={busy} placeholder="留空沿用来源账套" />
                </div>

                <div className="flex items-center gap-3">
                    <span className="w-[88px] shrink-0 text-right text-[13px] text-(--foreground)">复制方式</span>
                    <div className="flex flex-col gap-1">
                        {MODES.map((m) => (
                            <label key={m.value} className={`flex items-start gap-2 ${busy ? "cursor-default" : "cursor-pointer"}`}>
                                <Radio checked={mode === m.value} disabled={busy} onChange={() => setMode(m.value)} />
                                <span className="flex flex-col">
                                    <span className="text-[13px] text-(--foreground)">{m.label}</span>
                                    <span className="text-[12px] text-(--muted-foreground)">{m.hint}</span>
                                </span>
                            </label>
                        ))}
                    </div>
                </div>

                <div className="flex items-center gap-3">
                    <span className="w-[88px] shrink-0 text-right text-[13px] text-(--foreground)">启用期间</span>
                    <PeriodField value={period} onChange={setPeriod} disabled={lockedPeriod || busy} allowClear={false} className="w-[220px]" />
                    {lockedPeriod && <span className="text-[12px] text-(--muted-foreground)">带期初 / 完整复制沿用源启用期间</span>}
                </div>

                {mode !== 3 && !busy && (
                    <div className="flex items-start gap-3">
                        <span className="w-[88px] shrink-0 pt-1 text-right text-[13px] text-(--muted-foreground)">可选内容</span>
                        <div className="flex flex-col gap-1">
                            <Checkbox checked={includePartners} onChange={(e) => setIncludePartners(e.target.checked)}>客户及供应商档案</Checkbox>
                            <Checkbox checked={includeEmployees} onChange={(e) => setIncludeEmployees(e.target.checked)}>人员档案</Checkbox>
                        </div>
                    </div>
                )}

                {!job && (
                    <div className="flex items-center gap-2 pl-[100px] text-[12.5px] text-(--muted-foreground)">
                        {counting ? (
                            <><Spin size="small" /> 正在统计复制规模…</>
                        ) : preview ? (
                            <>预计复制 <span className="text-(--foreground)">{Object.values(preview.counts).reduce((s, n) => s + n, 0)}</span> 行（科目 <span className="text-(--foreground)">{preview.counts.accounts ?? 0}</span> 个）</>
                        ) : (
                            <>预计复制规模加载中</>
                        )}
                    </div>
                )}

                {job && (
                    <div className="flex flex-col gap-2">
                        {running && <Progress percent={percent} status="active" />}
                        {running && (
                            <span className="text-[12.5px] text-(--muted-foreground)">
                                已复制 {job.doneTables}/{job.totalTables} 张表 · {job.totalRows} 行{job.currentTable ? ` · 正在处理 ${job.currentTable}` : ""}
                            </span>
                        )}
                        {failed && <Alert type="error" showIcon title={job.message ?? "复制失败。"} />}
                    </div>
                )}

                {!busy && (
                    <Checkbox checked={openAfter} onChange={(e) => setOpenAfter(e.target.checked)}>复制完成后进入新账套</Checkbox>
                )}
                <p className="text-[12px] leading-normal text-(--muted-foreground)">
                    副本默认只有你一人可访问，其他成员需重新邀请；税局登录凭据与操作日志不会被复制。
                </p>
            </div>
        </Modal>
    )
}
