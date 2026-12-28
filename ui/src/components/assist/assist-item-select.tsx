import { useMemo } from "react"

import { LoadingIcon } from "tdesign-icons-react";
import { Button, Select } from "antd"

import type { AssistItemDto } from "@/apis-gen"
import { cn } from "@/lib/utils"

import { assistSupportsHierarchy, assistItemSelectable } from "./constants"
import { useAssistItems } from "./assist-store"

/** 层级型档案按级次缩进，下拉里也能一眼看出上下级关系（全角空格占位）。 */
function optionLabel(item: AssistItemDto, hierarchical: boolean): string {
    const pad = hierarchical && (item.level ?? 1) > 1 ? "　".repeat((item.level ?? 1) - 1) : ""
    return `${pad}${item.code} ${item.name}`
}

/**
 * 单个辅助核算维度的档案选择器：凭证分录、科目设置等处共用。
 * 只列出「启用中的末级档案」（平铺类别本身就是末级），非末级与已停用档案不可选用。
 * 档案加载失败时在下拉内明示并支持重试，且保留最近一次成功的选项与已选回显，与正常空数据区分。
 */
export function AssistItemSelect({
    accountSetId,
    type,
    value,
    onChange,
    token,
    disabled,
    className,
    hierarchical: hierarchicalProp,
}: {
    accountSetId: string
    /** 辅助核算类别枚举值：内置 1–7，自定义类别从 8 起。 */
    type: number
    /** 已选档案 id，空串表示未选择。 */
    value: string
    onChange: (itemId: string) => void
    token?: string | null
    disabled?: boolean
    className?: string
    /**
     * 该类别是否支持层级档案。自定义类别（type ≥ 8）不在内置映射内，
     * 调用方应传入类别元数据的真实层级标记；缺省时回退到内置 1–7 的判断。
     */
    hierarchical?: boolean
}) {
    const hierarchical = hierarchicalProp ?? assistSupportsHierarchy(type)
    const { items, loading, error, reload } = useAssistItems(accountSetId, type, token)

    const options = useMemo(() => {
        const selectable = items.filter((i) => assistItemSelectable(i, hierarchical))
        // 编辑历史凭证时，已选档案可能已被停用或变成非末级，补一个禁用项保住回显。
        const stale =
            value && !selectable.some((i) => i.id === value) ? items.filter((i) => i.id === value) : []
        return [
            ...stale.map((i) => ({
                value: i.id ?? "",
                label: `${optionLabel(i, hierarchical)}（当前不可用）`,
                disabled: true,
            })),
            ...selectable.map((i) => ({ value: i.id ?? "", label: optionLabel(i, hierarchical) })),
        ]
    }, [items, hierarchical, value])

    return (
        <Select
            className={cn("w-44", className)}
            aria-label="选择核算项目"
            placeholder="选择核算项目"
            disabled={disabled}
            allowClear
            showSearch
            optionFilterProp="label"
            suffixIcon={loading ? <LoadingIcon className="animate-spin" /> : undefined}
            value={value || undefined}
            onChange={(id) => onChange((id as string) ?? "")}
            options={options}
            notFoundContent={
                loading ? (
                    <span className="text-[12px] text-(--muted-foreground)">加载中…</span>
                ) : error ? (
                    <span className="text-[12px] text-(--danger)">档案加载失败</span>
                ) : (
                    <span className="text-[12px] text-(--muted-foreground)">暂无可选档案</span>
                )
            }
            popupRender={(menu) => (
                <div>
                    {error && (
                        <div
                            className="flex items-center justify-between gap-2 border-b border-(--border) px-2 py-1 text-[12px] text-(--danger)"
                            onMouseDown={(e) => e.preventDefault()}
                        >
                            <span>辅助档案加载失败</span>
                            <Button
                                type="link"
                                size="small"
                                className="!h-auto shrink-0 !p-0 underline"
                                disabled={loading}
                                onClick={() => void reload(true)}
                            >
                                {loading ? "重试中…" : "重试"}
                            </Button>
                        </div>
                    )}
                    {menu}
                </div>
            )}
        />
    )
}
