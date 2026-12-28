import { useMemo, useRef, useState, type ReactNode } from "react"
import dayjs from "dayjs"
import { BookIcon, RefreshIcon, SearchIcon } from "tdesign-icons-react";
import { Button, Checkbox, DatePicker, Input, InputNumber, Modal, Popover, Radio, Select, Spin } from "antd"

import type { AccountDto, CurrencyDto } from "@/apis-gen"
import { cn } from "@/lib/utils"
import { FilterTriggerButton } from "@/components/page/filter-trigger-button"
import { SORT_BY_OPTIONS, SWITCH_LABELS, type LedgerConditions, type LedgerSwitch } from "./types"

/** 明细账筛选面板专用的复选框顺序。 */
const SWITCH_ORDER: readonly LedgerSwitch[] = [
    "showAssist",
    "showOnlyLeaf",
    "showCounterAccount",
    "showQtyAmount",
    "hideZeroBalance",
    "hideNoActivity",
    "hideTotalsNoActivity",
]

interface SubsidiaryLedgerFilterProps {
    value: LedgerConditions
    /** 局部更新条件；immediate 为真时同时提交并立即重查。 */
    onChange: (patch: Partial<LedgerConditions>, immediate?: boolean) => void
    /** 提交当前草稿条件并重查。 */
    onQuery: () => void
    /** 丢弃未提交的编辑，回到已提交条件。 */
    onCancel: () => void
    /** 回到进入页面时的初始条件并重查。 */
    onReset: () => void
    /** 科目候选（起始 / 结束科目选择用）。 */
    accounts: AccountDto[]
    /** 币别候选（币种下拉用）；为空时币种下拉只留「综合本位币」。 */
    currencies: CurrencyDto[]
    loading?: boolean
    disabled?: boolean
    /** 账页自补的额外操作（导出 / 打印）。 */
    extra?: ReactNode
    /** 收起条上、期间之后的科目说明（如「科目：1001 库存现金」）。 */
    caption?: ReactNode
    className?: string
}

/** 科目选择弹窗：在科目列表里点选一个编码回填起始 / 结束科目。 */
export function AccountPicker({
    open,
    accounts,
    onPick,
    onClose,
}: {
    open: boolean
    accounts: AccountDto[]
    onPick: (code: string) => void
    onClose: () => void
}) {
    const [keyword, setKeyword] = useState("")
    const list = useMemo(() => {
        const k = keyword.trim().toLowerCase()
        const sorted = [...accounts].sort((a, b) => (a.code ?? "").localeCompare(b.code ?? ""))
        if (!k) return sorted
        return sorted.filter(
            (a) => (a.code ?? "").toLowerCase().includes(k) || (a.name ?? "").toLowerCase().includes(k),
        )
    }, [accounts, keyword])

    return (
        <Modal
            title="选择科目"
            open={open}
            onCancel={onClose}
            footer={null}
            width={420}
            destroyOnHidden
        >
            <Input
                className="mb-2"
                allowClear
                placeholder="输入科目编码或名称筛选"
                value={keyword}
                onChange={(e) => setKeyword(e.target.value)}
            />
            <div className="max-h-[320px] overflow-auto">
                {list.length === 0 ? (
                    <div className="py-6 text-center text-[13px] text-(--muted-foreground)">无匹配科目</div>
                ) : (
                    list.map((a) => (
                        <Button
                            key={a.id ?? a.code}
                            type="text"
                            block
                            className="!h-auto !justify-start gap-2 rounded px-2 py-1.5 text-left text-[13px]"
                            onClick={() => {
                                onPick(a.code ?? "")
                                onClose()
                            }}
                        >
                            <span className="font-mono text-(--muted-foreground)">{a.code}</span>
                            <span className="truncate text-(--foreground)">{a.name}</span>
                        </Button>
                    ))
                )}
            </div>
        </Modal>
    )
}

/**
 * 明细账筛选面板。
 * 收起态只有一行条件摘要，完整表单一律浮层展开、不占首屏；浮层里的条件与原来一项不少。
 */
export function SubsidiaryLedgerFilter({
    value,
    onChange,
    onQuery,
    onCancel,
    onReset,
    accounts,
    currencies,
    loading,
    disabled,
    extra,
    caption,
    className,
}: SubsidiaryLedgerFilterProps) {
    const [picker, setPicker] = useState<"accountFrom" | "accountTo" | null>(null)
    const [open, setOpen] = useState(false)
    /** 确定 / 重置会提交条件，关闭浮层时不能再按「取消」回滚。 */
    const submitted = useRef(false)
    const maxLevel = useMemo(
        () => Math.max(...accounts.map((a) => a.level ?? 1), 1),
        [accounts],
    )
    const minLevel = value.minLevel ?? 1
    const levelEnd = value.maxLevel ?? maxLevel

    /** 收起态只留一条期间，其余条件都收在浮层里。 */
    const periodText = value.startDate
        ? `${dayjs(value.startDate).format("YYYY年M月")}—${value.endDate ? dayjs(value.endDate).format("YYYY年M月") : "至今"}`
        : "全部期间"

    const row = (label: string, control: ReactNode, labelWidth = "w-24") => (
        <div className="flex items-center gap-2">
            <span className={cn("shrink-0 text-right text-[13px] text-(--foreground)", labelWidth)}>{label}</span>
            <div className="min-w-0 flex-1">{control}</div>
        </div>
    )

    const accountInput = (field: "accountFrom" | "accountTo", placeholder: string) => (
        <div className="flex items-center gap-1">
            <Input
                className="flex-1"
                placeholder={placeholder}
                value={value[field] ?? ""}
                disabled={disabled}
                onChange={(e) => onChange({ [field]: e.target.value || undefined })}
            />
            <Button
                type="text"
                icon={<BookIcon />}
                disabled={disabled}
                onClick={() => setPicker(field)}
                title="选择科目"
            />
        </div>
    )

    const levelStepper = (
        <div className="flex items-center gap-1.5">
            <InputNumber
                className="w-16"
                min={1}
                max={maxLevel}
                value={minLevel}
                disabled={disabled}
                onChange={(v) =>
                    onChange({ minLevel: typeof v === "number" ? v : 1, maxLevel: levelEnd })
                }
            />
            <span className="text-(--muted-foreground)">至</span>
            <InputNumber
                className="w-16"
                min={minLevel}
                max={maxLevel}
                value={levelEnd}
                disabled={disabled}
                onChange={(v) =>
                    onChange({ minLevel, maxLevel: typeof v === "number" ? v : maxLevel })
                }
            />
        </div>
    )

    const confirm = () => {
        submitted.current = true
        onQuery()
        setOpen(false)
    }

    const close = () => {
        if (!submitted.current) onCancel()
        submitted.current = false
        setOpen(false)
    }

    const form = (
        <form
            className="flex w-[360px] flex-col gap-3"
            onSubmit={(e) => {
                e.preventDefault()
                confirm()
            }}
        >
            {row(
                "会计期间",
                <DatePicker.RangePicker
                    className="w-full"
                    picker="month"
                    format="YYYY年M月"
                    allowEmpty={[true, true]}
                    disabled={disabled}
                    value={[
                        value.startDate ? dayjs(value.startDate) : null,
                        value.endDate ? dayjs(value.endDate) : null,
                    ]}
                    onChange={(dates) => {
                        const [from, to] = dates ?? []
                        onChange({
                            startDate: from ? from.startOf("month").format("YYYY-MM-DD") : undefined,
                            endDate: to ? to.endOf("month").format("YYYY-MM-DD") : undefined,
                        })
                    }}
                />,
            )}

            {row(
                "币种",
                <Select
                    className="w-full"
                    disabled={disabled}
                    value={value.currencyId ?? "base"}
                    onChange={(v) => onChange({ currencyId: v === "base" ? undefined : (v as string) })}
                    options={[
                        { value: "base", label: "综合本位币" },
                        ...currencies.map((c) => ({
                            value: c.id ?? "",
                            label: c.isBase ? `${c.name ?? c.code}（本位币）` : `${c.name ?? c.code}（${c.code ?? ""}）`,
                        })),
                    ]}
                />,
            )}

            {row("起始科目", accountInput("accountFrom", "科目编码"))}
            {row("结束科目", accountInput("accountTo", "科目编码"))}
            {row("科目级别", levelStepper)}
            {row(
                "摘要",
                <Input
                    className="w-full"
                    placeholder="按摘要筛选"
                    value={value.summaryKeyword ?? ""}
                    disabled={disabled}
                    onChange={(e) => onChange({ summaryKeyword: e.target.value || undefined })}
                />,
            )}
            {row(
                "排序方式",
                <Radio.Group
                    disabled={disabled}
                    value={value.sortBy ?? SORT_BY_OPTIONS[0].value}
                    onChange={(e) => onChange({ sortBy: e.target.value })}
                    options={SORT_BY_OPTIONS.map((o) => ({ value: o.value, label: o.label }))}
                />,
            )}

            <div className="flex flex-col gap-1.5 border-t border-(--border) pt-2">
                {SWITCH_ORDER.map((key) => (
                    <Checkbox
                        key={key}
                        className="text-[13px] text-(--foreground)"
                        checked={Boolean(value[key])}
                        disabled={disabled}
                        onChange={(e) => onChange({ [key]: e.target.checked } as Partial<LedgerConditions>)}
                    >
                        {SWITCH_LABELS[key]}
                    </Checkbox>
                ))}
            </div>

            <div className="flex items-center gap-2 border-t border-(--border) pt-3">
                <Button type="primary" htmlType="submit" disabled={disabled} icon={<SearchIcon />}>
                    确定
                </Button>
                <Button type="default" disabled={disabled} onClick={close}>
                    取消
                </Button>
                <Button
                    type="default"
                    disabled={disabled}
                    icon={<RefreshIcon />}
                    onClick={() => {
                        submitted.current = true
                        onReset()
                        setOpen(false)
                    }}
                >
                    重置
                </Button>
            </div>
        </form>
    )

    return (
        <div className={cn("py-1", className)}>
            <div className="flex flex-wrap items-center gap-2">
                <Popover
                    open={open}
                    onOpenChange={(next) => (next ? (submitted.current = false, setOpen(true)) : close())}
                    trigger="click"
                    placement="bottomLeft"
                    arrow={false}
                    content={form}
                >
                    <FilterTriggerButton
                        title="点击编辑查询条件"
                        label={periodText}
                        disabled={disabled}
                    />
                </Popover>

                {caption ? <span className="truncate text-[12.5px] text-(--muted-foreground)">{caption}</span> : null}

                <div className="ml-auto flex items-center gap-2">
                    {loading && <Spin size="small" />}
                    {extra}
                </div>
            </div>

            <AccountPicker
                open={picker !== null}
                accounts={accounts}
                onPick={(code) => picker && onChange({ [picker]: code || undefined })}
                onClose={() => setPicker(null)}
            />
        </div>
    )
}
