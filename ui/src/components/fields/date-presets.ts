/**
 * 会计常用的快捷时间选项（antd DatePicker / RangePicker 的 presets）。
 *
 * 只提供「怎么算某个快捷区间」的公共能力，不在全站堆同一份清单：
 * 各页面按自己的业务语义（凭证、账簿、出纳、税期、票据……）挑选用得到的键，
 * 避免把「近 7 天」塞进凭证查询这种只按会计期间取数的场景。
 *
 * 取值都在调用时按当前日期现算，不用模块级常量，防止跨天/跨月后快捷项指向旧日期。
 */
import dayjs, { type Dayjs } from "dayjs"

/** 日期区间快捷键（RangePicker 用）。 */
export type RangePresetKey =
    | "today"
    | "yesterday"
    | "last7Days"
    | "last30Days"
    | "last90Days"
    | "thisMonth"
    | "lastMonth"
    | "thisQuarter"
    | "lastQuarter"
    | "thisYear"
    | "lastYear"

/** 单个日期快捷键（DatePicker 用；月/季/年粒度同样取对应区间的起点）。 */
export type DatePresetKey =
    | "today"
    | "yesterday"
    | "last7DaysStart"
    | "last30DaysStart"
    | "monthStart"
    | "monthEnd"
    | "lastMonthStart"
    | "lastMonthEnd"
    | "nextMonthStart"
    | "quarterStart"
    | "quarterEnd"
    | "lastQuarterStart"
    | "lastQuarterEnd"
    | "yearStart"
    | "yearEnd"
    | "lastYearStart"
    | "lastYearEnd"
    | "in30Days"
    | "in90Days"
    | "in180Days"
    | "longTerm"

export interface RangePreset {
    label: string
    value: [Dayjs, Dayjs]
}

export interface DatePreset {
    label: string
    value: Dayjs
}

const RANGE_LABELS: Record<RangePresetKey, string> = {
    today: "今天",
    yesterday: "昨天",
    last7Days: "近 7 天",
    last30Days: "近 30 天",
    last90Days: "近 90 天",
    thisMonth: "本月",
    lastMonth: "上月",
    thisQuarter: "本季度",
    lastQuarter: "上季度",
    thisYear: "本年",
    lastYear: "上年",
}

const DATE_LABELS: Record<DatePresetKey, string> = {
    today: "今天",
    yesterday: "昨天",
    last7DaysStart: "近 7 天",
    last30DaysStart: "近 30 天",
    monthStart: "本月初",
    monthEnd: "本月末",
    lastMonthStart: "上月初",
    lastMonthEnd: "上月末",
    nextMonthStart: "下月初",
    quarterStart: "本季度初",
    quarterEnd: "本季度末",
    lastQuarterStart: "上季度初",
    lastQuarterEnd: "上季度末",
    yearStart: "年初",
    yearEnd: "年末",
    lastYearStart: "上年",
    lastYearEnd: "上年末",
    in30Days: "30 天后",
    in90Days: "90 天后",
    in180Days: "180 天后",
    longTerm: "长期有效",
}

/** dayjs 核心不带 quarter，按月份向下取整到 3 的倍数自己算。 */
function startOfQuarter(now: Dayjs, offset = 0): Dayjs {
    return now.month(Math.floor(now.month() / 3) * 3 + offset * 3).startOf("month")
}

function endOfQuarter(now: Dayjs, offset = 0): Dayjs {
    return startOfQuarter(now, offset + 1).subtract(1, "day").endOf("day")
}

function buildRange(key: RangePresetKey, now: Dayjs): [Dayjs, Dayjs] {
    switch (key) {
        case "today":
            return [now.startOf("day"), now.endOf("day")]
        case "yesterday":
            return [now.subtract(1, "day").startOf("day"), now.subtract(1, "day").endOf("day")]
        case "last7Days":
            return [now.subtract(6, "day").startOf("day"), now.endOf("day")]
        case "last30Days":
            return [now.subtract(29, "day").startOf("day"), now.endOf("day")]
        case "last90Days":
            return [now.subtract(89, "day").startOf("day"), now.endOf("day")]
        case "thisMonth":
            return [now.startOf("month"), now.endOf("month")]
        case "lastMonth":
            return [now.subtract(1, "month").startOf("month"), now.subtract(1, "month").endOf("month")]
        case "thisQuarter":
            return [startOfQuarter(now), endOfQuarter(now)]
        case "lastQuarter":
            return [startOfQuarter(now, -1), endOfQuarter(now, -1)]
        case "thisYear":
            return [now.startOf("year"), now.endOf("year")]
        case "lastYear":
            return [now.subtract(1, "year").startOf("year"), now.subtract(1, "year").endOf("year")]
    }
}

function buildDate(key: DatePresetKey, now: Dayjs): Dayjs {
    switch (key) {
        case "today":
            return now.startOf("day")
        case "yesterday":
            return now.subtract(1, "day").startOf("day")
        case "last7DaysStart":
            return now.subtract(6, "day").startOf("day")
        case "last30DaysStart":
            return now.subtract(29, "day").startOf("day")
        case "monthStart":
            return now.startOf("month")
        case "monthEnd":
            return now.endOf("month")
        case "lastMonthStart":
            return now.subtract(1, "month").startOf("month")
        case "lastMonthEnd":
            return now.subtract(1, "month").endOf("month")
        case "nextMonthStart":
            return now.add(1, "month").startOf("month")
        case "quarterStart":
            return startOfQuarter(now)
        case "quarterEnd":
            return endOfQuarter(now)
        case "lastQuarterStart":
            return startOfQuarter(now, -1)
        case "lastQuarterEnd":
            return endOfQuarter(now, -1)
        case "yearStart":
            return now.startOf("year")
        case "yearEnd":
            return now.endOf("year")
        case "lastYearStart":
            return now.subtract(1, "year").startOf("year")
        case "lastYearEnd":
            return now.subtract(1, "year").endOf("year")
        case "in30Days":
            return now.add(30, "day")
        case "in90Days":
            return now.add(90, "day")
        case "in180Days":
            return now.add(180, "day")
        case "longTerm":
            return dayjs("9999-12-31")
    }
}

/** 按给定顺序生成日期区间快捷项；labels 可覆盖个别文案（如期间面板里把「本月初」写作「本月」）。 */
export function rangePresets(
    keys: RangePresetKey[],
    labels: Partial<Record<RangePresetKey, string>> = {},
): RangePreset[] {
    const now = dayjs()
    return keys.map((key) => ({
        label: labels[key] ?? RANGE_LABELS[key],
        value: buildRange(key, now),
    }))
}

/** 按给定顺序生成单个日期快捷项；labels 可覆盖个别文案。 */
export function datePresets(
    keys: DatePresetKey[],
    labels: Partial<Record<DatePresetKey, string>> = {},
): DatePreset[] {
    const now = dayjs()
    return keys.map((key) => ({
        label: labels[key] ?? DATE_LABELS[key],
        value: buildDate(key, now),
    }))
}

/**
 * 账簿、报表、税务查询最通用的会计区间：本月 / 上月 / 本季度 / 上季度 / 本年 / 上年。
 * 按自然月归一，跨季、跨年都不依赖 dayjs 插件。
 */
export function accountingRangePresets(): RangePreset[] {
    return rangePresets(["thisMonth", "lastMonth", "thisQuarter", "lastQuarter", "thisYear", "lastYear"])
}
