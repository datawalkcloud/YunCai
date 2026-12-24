import { useEffect, useId, useState } from "react"
import { App, Button, Input, Modal, Switch, Tooltip } from "antd"
import { DeleteIcon, AddIcon } from "tdesign-icons-react";

import {
    AssistCategoriesApi,
    type AssistCategoryDto,
    type AssistColumnDto,
} from "@/apis-gen"
import { apiConfig, apiErrorMessage } from "@/lib/api-client"
import { cn } from "@/lib/utils"
import { GripIcon } from "@/components/page/grip-icon"

interface ColumnDraft {
    id?: string
    key?: string
    label: string
    isPreset: boolean
    isEnabled: boolean
}

interface Props {
    open: boolean
    /** null 表示新增自定义类别。 */
    category: AssistCategoryDto | null
    accountSetId: string
    token: string
    onClose: () => void
    onSaved: () => void
}

const presetColumns = (name: string): ColumnDraft[] => [
    { key: "code", label: `${name}编码`, isPreset: true, isEnabled: true },
    { key: "name", label: `${name}名称`, isPreset: true, isEnabled: true },
    { key: "contact", label: "联系资料", isPreset: true, isEnabled: true },
    { key: "remark", label: "备注", isPreset: true, isEnabled: true },
]

/** 辅助核算类别编辑弹窗：改名、层级规则、列显隐与自定义列拖拽排序。 */
export function AssistCategoryEditorModal({ open, category, accountSetId, token, onClose, onSaved }: Props) {
    const { message } = App.useApp()
    const [name, setName] = useState("")
    const [hierarchical, setHierarchical] = useState(false)
    const [columns, setColumns] = useState<ColumnDraft[]>([])
    const [dragIndex, setDragIndex] = useState<number | null>(null)
    const [dragOverIndex, setDragOverIndex] = useState<number | null>(null)
    const [saving, setSaving] = useState(false)
    const nameId = useId()

    useEffect(() => {
        if (!open) return
        setName(category?.name ?? "")
        setHierarchical(category?.hierarchical ?? false)
        setColumns(
            category
                ? (category.columns ?? []).map((c: AssistColumnDto) => ({
                      id: c.id,
                      key: c.key,
                      label: c.label ?? "",
                      isPreset: c.isPreset === true,
                      isEnabled: c.isEnabled !== false,
                  }))
                : presetColumns(""),
        )
        setDragIndex(null)
        setDragOverIndex(null)
    }, [open, category])

    function patchColumn(index: number, patch: Partial<ColumnDraft>) {
        setColumns((prev) => prev.map((c, i) => (i === index ? { ...c, ...patch } : c)))
    }

    function moveColumn(from: number, to: number) {
        if (from === to || from < 0 || to < 0) return
        setColumns((prev) => {
            const next = [...prev]
            const [moved] = next.splice(from, 1)
            next.splice(to, 0, moved)
            return next
        })
    }

    async function save() {
        const trimmed = name.trim()
        if (!trimmed) {
            message.warning("请填写类别名称")
            return
        }
        if (columns.some((c) => !c.label.trim())) {
            message.warning("列标题不能为空")
            return
        }
        setSaving(true)
        try {
            const api = new AssistCategoriesApi(apiConfig(token))
            let type = category?.type
            if (category) {
                await api.accountsetsAccountSetIdAssistCategoriesTypePut({
                    accountSetId,
                    type: category.type as number,
                    updateAssistCategoryRequest: { name: trimmed, hierarchical },
                })
            } else {
                const created = await api.accountsetsAccountSetIdAssistCategoriesPost({
                    accountSetId,
                    createAssistCategoryRequest: { name: trimmed, hierarchical },
                })
                type = created.type
            }
            await api.accountsetsAccountSetIdAssistCategoriesTypeColumnsPut({
                accountSetId,
                type: type as number,
                saveAssistColumnsRequest: {
                    columns: columns.map((c, index) => ({
                        id: c.id,
                        label: c.label.trim(),
                        isEnabled: c.isEnabled,
                        sortOrder: index,
                    })),
                },
            })
            message.success(category ? "辅助核算类别已保存" : "辅助核算类别已新增")
            onSaved()
            onClose()
        } catch (err) {
            message.error(await apiErrorMessage(err, "保存失败，请重试。"))
        } finally {
            setSaving(false)
        }
    }

    return (
        <Modal
            open={open}
            title={category ? `编辑辅助核算类别 - ${category.name}` : "新增辅助核算类别"}
            onCancel={onClose}
            onOk={() => void save()}
            okText="保存"
            cancelText="取消"
            confirmLoading={saving}
            destroyOnHidden
            width={560}
        >
            <div className="flex flex-col gap-6 pt-2">
                {/* 基本信息 */}
                <div className="flex flex-col gap-4">
                    <div className="flex flex-col gap-1.5">
                        <label htmlFor={nameId} className="text-[13px] font-medium text-(--foreground)">
                            <span className="mr-0.5 text-(--danger)">*</span>类别名称
                        </label>
                        <Input
                            id={nameId}
                            value={name}
                            maxLength={50}
                            onChange={(e) => setName(e.target.value)}
                            placeholder="如 客户"
                        />
                    </div>

                    <div className="flex items-center justify-between gap-4 rounded-md border border-(--border) bg-(--muted) px-3 py-2.5">
                        <div className="flex min-w-0 flex-col gap-0.5">
                            <span className="text-[13px] font-medium text-(--foreground)">层级档案</span>
                            <span className="text-[12px] leading-5 text-(--muted-foreground)">
                                开启后可建上下级档案，编码每级 2 位
                            </span>
                        </div>
                        <Switch checked={hierarchical} onChange={setHierarchical} aria-label="层级档案" />
                    </div>
                </div>

                {/* 列设置 */}
                <div className="flex flex-col gap-2.5">
                    <div className="flex items-start justify-between gap-3">
                        <div className="flex min-w-0 flex-col gap-0.5">
                            <span className="text-[13px] font-medium text-(--foreground)">列设置</span>
                            <span className="text-[12px] leading-5 text-(--muted-foreground)">
                                拖拽左侧手柄调整顺序，关闭开关后不在档案列表中显示。
                            </span>
                        </div>
                        <Button
                            size="small"
                            icon={<AddIcon />}
                            onClick={() =>
                                setColumns((prev) => [
                                    ...prev,
                                    {
                                        label: `自定义列${prev.filter((c) => !c.isPreset).length + 1}`,
                                        isPreset: false,
                                        isEnabled: true,
                                    },
                                ])
                            }
                        >
                            添加列
                        </Button>
                    </div>

                    <div className="overflow-hidden rounded-md border border-(--border) bg-(--card)">
                        {columns.map((column, index) => {
                            const dragging = dragIndex === index
                            const dropTarget = dragIndex !== null && dragOverIndex === index && !dragging
                            return (
                                <div
                                    key={column.id ?? `new-${index}`}
                                    draggable
                                    onDragStart={(e) => {
                                        e.dataTransfer.effectAllowed = "move"
                                        setDragIndex(index)
                                    }}
                                    onDragOver={(e) => {
                                        e.preventDefault()
                                        if (dragOverIndex !== index) setDragOverIndex(index)
                                    }}
                                    onDrop={(e) => {
                                        e.preventDefault()
                                        if (dragIndex !== null) moveColumn(dragIndex, index)
                                        setDragIndex(null)
                                        setDragOverIndex(null)
                                    }}
                                    onDragEnd={() => {
                                        setDragIndex(null)
                                        setDragOverIndex(null)
                                    }}
                                    className={cn(
                                        "group flex items-center gap-2 px-2 py-1.5 transition-colors",
                                        index > 0 && "border-t border-(--border)",
                                        dragging ? "bg-(--brand-soft) opacity-60" : "hover:bg-(--muted)",
                                        dropTarget && "shadow-[inset_0_2px_0_var(--brand)]",
                                    )}
                                >
                                    <span
                                        className="flex size-6 shrink-0 cursor-grab items-center justify-center rounded-xs text-(--icon-muted) transition-colors group-hover:text-(--muted-foreground) hover:bg-(--border) hover:text-(--foreground) active:cursor-grabbing"
                                        aria-hidden
                                    >
                                        <GripIcon />
                                    </span>
                                    <Input
                                        variant="borderless"
                                        size="small"
                                        className={cn(
                                            "min-w-0 flex-1 text-[13px]",
                                            !column.isEnabled && "text-(--muted-foreground)",
                                        )}
                                        value={column.label}
                                        maxLength={50}
                                        placeholder="列标题"
                                        aria-label="列标题"
                                        onChange={(e) => patchColumn(index, { label: e.target.value })}
                                    />
                                    <span className="flex w-[64px] shrink-0 items-center justify-end gap-1.5 text-[12px] text-(--muted-foreground)">
                                        {column.isEnabled ? "显示" : "隐藏"}
                                        <Switch
                                            size="small"
                                            checked={column.isEnabled}
                                            onChange={(checked) => patchColumn(index, { isEnabled: checked })}
                                            aria-label={`${column.label} 是否显示`}
                                        />
                                    </span>
                                    <span className="flex w-8 shrink-0 justify-end">
                                        {column.isPreset ? (
                                            <span className="rounded-xs border border-(--border) px-1 py-px text-[11px] leading-4 text-(--muted-foreground)">
                                                预设
                                            </span>
                                        ) : (
                                            <Tooltip title="删除列">
                                                <Button
                                                    type="text"
                                                    size="small"
                                                    danger
                                                    icon={<DeleteIcon />}
                                                    aria-label={`删除列 ${column.label}`}
                                                    onClick={() =>
                                                        setColumns((prev) => prev.filter((_, i) => i !== index))
                                                    }
                                                />
                                            </Tooltip>
                                        )}
                                    </span>
                                </div>
                            )
                        })}
                    </div>
                    <p className="text-[12px] leading-5 text-(--muted-foreground)">
                        预设列不可删除，可改标题或关闭显示；自定义列的值在档案里录入。
                    </p>
                </div>
            </div>
        </Modal>
    )
}
