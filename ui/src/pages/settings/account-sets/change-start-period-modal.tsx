import { useEffect, useMemo, useRef, useState } from "react"
import { Alert, App, Button, Modal, Spin } from "antd"
import {
    CheckCircleFilledIcon,
    CloseCircleFilledIcon,
    ErrorCircleFilledIcon,
} from "tdesign-icons-react";
import type { AccountSetDto } from "@/apis-gen"
import { useAuth } from "@/auth/AuthContext"
import { useStepUp } from "@/lib/step-up"
import { apiErrorMessage } from "@/lib/api-client"
import { PeriodField, parseDate } from "@/components/fields/date-fields"
import {
    changeStartPeriod,
    previewStartPeriod,
    type StartPeriodCheck,
    type StartPeriodPreview,
} from "@/api/accountSets"

/** 检查状态图标：0 通过 / 1 需确认 / 2 阻断。 */
function CheckIcon({ status }: { status: number }) {
    if (status === 2) return <CloseCircleFilledIcon className="mt-0.5 shrink-0 text-[14px] text-(--danger)" />
    if (status === 1) return <ErrorCircleFilledIcon className="mt-0.5 shrink-0 text-[14px] text-(--warn-icon)" />
    return <CheckCircleFilledIcon className="mt-0.5 shrink-0 text-[14px] text-(--success)" />
}

function statusTextClass(status: number): string {
    if (status === 2) return "text-(--danger)"
    if (status === 1) return "text-(--foreground)"
    return "text-(--muted-foreground)"
}

export interface ChangeStartPeriodModalProps {
    open: boolean
    accountSet: AccountSetDto | null
    onClose: () => void
    /** 修改成功后回调（父组件刷新列表与账套上下文）。 */
    onSaved: (updated: AccountSetDto) => void
}

/** 修改账套启用期间弹窗：选目标年月 → 展示数据检查 → 二次确认提交。 */
export function ChangeStartPeriodModal({ open, accountSet, onClose, onSaved }: ChangeStartPeriodModalProps) {
    const { token } = useAuth()
    const { run: withStepUp } = useStepUp()
    const { message } = App.useApp()

    const current = useMemo(() => (accountSet?.startPeriod ? parseDate(accountSet.startPeriod) : undefined), [accountSet])
    const [target, setTarget] = useState<Date | undefined>(current)
    const [preview, setPreview] = useState<StartPeriodPreview | null>(null)
    const [checking, setChecking] = useState(false)
    const [previewError, setPreviewError] = useState<string | null>(null)
    const [submitting, setSubmitting] = useState(false)
    const seq = useRef(0)

    // 打开时以当前启用年月为初值。
    useEffect(() => {
        if (open) {
            setTarget(current)
            setPreview(null)
            setPreviewError(null)
        }
    }, [open, current])

    const year = target?.getFullYear() ?? 0
    const month = target ? target.getMonth() + 1 : 0
    const changed = !!target && !!current && (target.getFullYear() !== current.getFullYear() || target.getMonth() !== current.getMonth())

    // 年月变化后拉取数据检查（带请求序号防竞态）。
    useEffect(() => {
        if (!open || !accountSet?.id || !changed) {
            setPreview(null)
            setPreviewError(null)
            return
        }
        const id = accountSet.id
        const currentSeq = ++seq.current
        setChecking(true)
        setPreviewError(null)
        const timer = window.setTimeout(() => {
            previewStartPeriod(token, id, year, month)
                .then((result) => {
                    if (seq.current === currentSeq) setPreview(result)
                })
                .catch(async (err) => {
                    if (seq.current === currentSeq) setPreviewError(await apiErrorMessage(err, "数据检查失败，请重试。"))
                })
                .finally(() => {
                    if (seq.current === currentSeq) setChecking(false)
                })
        }, 300)
        return () => window.clearTimeout(timer)
    }, [open, accountSet?.id, token, year, month, changed])

    async function submit() {
        if (!accountSet?.id || !target || !preview?.allowed) return
        setSubmitting(true)
        try {
            const updated = await withStepUp((headers) =>
                changeStartPeriod(token, accountSet.id!, target.getFullYear(), target.getMonth() + 1, headers),
            )
            message.success(`启用期间已调整为 ${updated.startPeriod}`)
            onSaved(updated)
            onClose()
        } catch (err) {
            message.error(await apiErrorMessage(err, "修改启用期间失败，请重试。"))
        } finally {
            setSubmitting(false)
        }
    }

    const checks: StartPeriodCheck[] = preview?.checks ?? []
    const canSubmit = !!changed && !!preview?.allowed && !checking && !submitting

    return (
        <Modal
            open={open}
            title="修改账套启用期间"
            onCancel={onClose}
            destroyOnHidden
            footer={
                <div className="flex justify-end gap-2">
                    <Button onClick={onClose}>取消</Button>
                    <Button
                        type="primary"
                        danger
                        loading={submitting}
                        disabled={!canSubmit}
                        onClick={() => void submit()}
                    >
                        确认修改
                    </Button>
                </div>
            }
        >
            <div className="flex flex-col gap-4 pt-1">
                <div className="flex items-center gap-3">
                    <span className="w-[88px] shrink-0 text-right text-[13px] text-(--muted-foreground)">账套名称</span>
                    <span className="text-[13px] text-(--foreground)">{accountSet?.name}</span>
                </div>
                <div className="flex items-center gap-3">
                    <span className="w-[88px] shrink-0 text-right text-[13px] text-(--muted-foreground)">当前期间</span>
                    <span className="text-[13px] text-(--foreground)">{accountSet?.startPeriod ?? "—"}</span>
                </div>
                <div className="flex items-center gap-3">
                    <span className="w-[88px] shrink-0 text-right text-[13px] text-(--muted-foreground)">启用期间</span>
                    <PeriodField
                        value={target}
                        onChange={setTarget}
                        allowClear={false}
                        className="w-[220px]"
                        presetKeys={["monthStart", "lastMonthStart", "yearStart"]}
                    />
                </div>

                {accountSet?.closedPeriod || accountSet?.carriedPeriod ? (
                    <Alert
                        type="error"
                        showIcon
                        title={`该账套${accountSet.closedPeriod ? `已结账至 ${accountSet.closedPeriod}` : `已结转至 ${accountSet.carriedPeriod}`}，请先在「期末」反结账、撤销结转后再修改启用期间。`}
                    />
                ) : null}

                {!changed ? (
                    <p className="text-[12.5px] text-(--muted-foreground)">请选择与当前不同的启用年月。</p>
                ) : previewError ? (
                    <Alert type="warning" showIcon title={previewError} />
                ) : checking ? (
                    <div className="flex items-center gap-2 py-2 text-[12.5px] text-(--muted-foreground)">
                        <Spin size="small" /> 正在检查数据影响…
                    </div>
                ) : preview ? (
                    <div className="flex flex-col gap-2">
                        <div className="text-[13px] font-medium text-(--foreground)">数据检查</div>
                        <ul className="flex flex-col gap-2">
                            {checks.map((check) => (
                                <li key={check.key} className="flex items-start gap-2 text-[12.5px]">
                                    <CheckIcon status={check.status} />
                                    <div className="flex min-w-0 flex-col">
                                        <span className={statusTextClass(check.status)}>{check.label}</span>
                                        <span className="text-(--muted-foreground)">{check.detail}</span>
                                    </div>
                                </li>
                            ))}
                        </ul>
                        {preview.hasWarning && preview.allowed && (
                            <Alert type="warning" showIcon title="修改后请重新核对科目期初余额与新启用期间的口径是否一致。" />
                        )}
                        {!preview.allowed && (
                            <Alert type="error" showIcon title={preview.blockingReason ?? "当前不满足修改启用期间的条件。"} />
                        )}
                    </div>
                ) : null}
            </div>
        </Modal>
    )
}
