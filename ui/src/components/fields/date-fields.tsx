import dayjs from "dayjs"
import { DatePicker } from "antd"
import { datePresets, rangePresets, type DatePresetKey, type RangePresetKey } from "@/components/fields/date-presets"

/** 日期区间；两端均可缺省，沿用调用方既有的形状。 */
export interface DateRange {
    from?: Date
    to?: Date
}

interface FieldProps {
    /** 当前值；undefined 表示未选择。对外统一用 Date，页面无需感知 dayjs。 */
    value?: Date
    /** 选择回调，清除时回传 undefined。 */
    onChange?: (value?: Date) => void
    placeholder?: string
    disabled?: boolean
    allowClear?: boolean
    className?: string
    /** 会计快捷日期；不传则不显示快捷项。 */
    presetKeys?: DatePresetKey[]
}

/** 单个日期选择器。 */
export function DateField({
    value,
    onChange,
    placeholder = "请选择日期",
    disabled,
    allowClear,
    className,
    presetKeys,
}: FieldProps) {
    return (
        <DatePicker
            className={className}
            placeholder={placeholder}
            disabled={disabled}
            allowClear={allowClear}
            presets={presetKeys ? datePresets(presetKeys) : undefined}
            value={value ? dayjs(value) : null}
            onChange={(d) => onChange?.(d ? d.toDate() : undefined)}
        />
    )
}

interface PeriodFieldProps extends FieldProps {
    /** 可选期间下界（含），按年月比较。 */
    min?: Date
    /** 可选期间上界（含），按年月比较。 */
    max?: Date
}

/** 期间（年 + 月）选择器；落值归一到当月 1 日，只取年月。 */
export function PeriodField({
    value,
    onChange,
    placeholder = "请选择期间",
    disabled,
    allowClear,
    className,
    min,
    max,
    presetKeys,
}: PeriodFieldProps) {
    return (
        <DatePicker
            className={className}
            picker="month"
            format="YYYY年M月"
            placeholder={placeholder}
            disabled={disabled}
            allowClear={allowClear}
            presets={
                presetKeys
                    ? datePresets(presetKeys, { monthStart: "本月", lastMonthStart: "上月" })
                    : undefined
            }
            value={value ? dayjs(value) : null}
            onChange={(d) => onChange?.(d ? d.startOf("month").toDate() : undefined)}
            disabledDate={(d) =>
                (min != null && d.isBefore(dayjs(min), "month")) || (max != null && d.isAfter(dayjs(max), "month"))
            }
        />
    )
}

/** 日期区间选择器。 */
export function DateRangeField({
    value,
    onChange,
    placeholder,
    disabled,
    allowClear = true,
    className,
    presetKeys,
}: {
    value?: DateRange
    onChange?: (value?: DateRange) => void
    placeholder?: string
    disabled?: boolean
    allowClear?: boolean
    className?: string
    presetKeys?: RangePresetKey[]
}) {
    return (
        <DatePicker.RangePicker
            className={className}
            placeholder={placeholder ? [placeholder, placeholder] : ["开始日期", "结束日期"]}
            disabled={disabled}
            allowClear={allowClear}
            presets={presetKeys ? rangePresets(presetKeys) : undefined}
            value={[value?.from ? dayjs(value.from) : null, value?.to ? dayjs(value.to) : null]}
            onChange={(dates) => {
                const [from, to] = dates ?? []
                if (!from && !to) {
                    onChange?.(undefined)
                    return
                }
                onChange?.({ from: from?.toDate(), to: to?.toDate() })
            }}
        />
    )
}

/** 把 yyyy-MM-dd 之类字符串解析为 Date，非法值返回 undefined。 */
export function parseDate(input?: string | null): Date | undefined {
    if (!input) return undefined
    const d = dayjs(input)
    return d.isValid() ? d.toDate() : undefined
}
