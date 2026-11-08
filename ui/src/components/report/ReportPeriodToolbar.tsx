import { useCallback } from "react"
import type { ReactNode } from "react"

import dayjs from "dayjs"
import { DatePicker } from "antd"

import { PeriodStepper } from "@/pages/legacy/components/ui"

/** 报表期间（年 + 月）。 */
export interface ReportPeriod {
    year: number
    month: number
}

export interface ReportPeriodToolbarProps {
    /** 当前期间；后端首次解析出期间之前为 null。 */
    value: ReportPeriod | null
    /** 可选期间下界（含），通常为账套启用期间。 */
    min?: Date
    /** 可选期间上界（含），通常为当前自然月。 */
    max: Date
    onChange: (value: ReportPeriod) => void
    /** 右侧操作按钮区（打印 / 导出 / 刷新等）。 */
    actions?: ReactNode
    /** 工具条下方的元信息（编制单位、期间、金额单位等）。 */
    meta?: ReactNode
    disabled?: boolean
}

const toMonthStart = (p: ReportPeriod | null) =>
    p ? dayjs(`${p.year}-${String(p.month).padStart(2, "0")}-01`) : null

/**
 * 报表页顶部期间工具条：左侧「◀ 年月 ▶」步进器（点期间文字弹出月份面板，范围限制在
 * 账套启用期间 ~ 当前自然月），右侧放页面自己的操作按钮，下方一行元信息。
 * 资产负债表与利润表共用同一套排布。
 */
export function ReportPeriodToolbar({
    value,
    min,
    max,
    onChange,
    actions,
    meta,
    disabled,
}: ReportPeriodToolbarProps) {
    const current = toMonthStart(value)
    const canPrev = current != null && (min == null || current.isAfter(dayjs(min), "month"))
    const canNext = current != null && current.isBefore(dayjs(max), "month")
    const step = useCallback(
        (delta: number) => {
            if (current == null) return
            const next = current.add(delta, "month")
            onChange({ year: next.year(), month: next.month() + 1 })
        },
        [current, onChange],
    )

    return (
        <div className="flex flex-col gap-2">
            <div className="flex flex-wrap items-center justify-between gap-2">
                <PeriodStepper
                    text={value ? `${value.year}年${value.month}月` : "——"}
                    onPrev={canPrev ? () => step(-1) : undefined}
                    onNext={canNext ? () => step(1) : undefined}
                >
                    {/* 透明月选择器盖在期间文字上：点文字弹出面板 */}
                    <DatePicker
                        picker="month"
                        format="YYYY年M月"
                        value={current}
                        onChange={(d) => d && onChange({ year: d.year(), month: d.month() + 1 })}
                        disabledDate={(d) =>
                            (min != null && d.isBefore(dayjs(min), "month")) || d.isAfter(dayjs(max), "month")
                        }
                        allowClear={false}
                        inputReadOnly
                        disabled={disabled}
                        style={{
                            position: "absolute",
                            inset: 0,
                            width: "100%",
                            height: "100%",
                            padding: 0,
                            opacity: 0,
                        }}
                    />
                </PeriodStepper>
                {actions && <div className="flex flex-wrap items-center gap-2">{actions}</div>}
            </div>
            {meta && (
                <div className="flex flex-wrap items-center gap-x-4 gap-y-1 text-[12.5px] text-(--muted-foreground)">{meta}</div>
            )}
        </div>
    )
}
