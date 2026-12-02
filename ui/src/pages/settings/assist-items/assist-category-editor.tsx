import { useEffect, useState } from "react"
import { App, Button, Input, Modal, Switch, Tooltip } from "antd"
import { DeleteOutlined, DragOutlined, PlusOutlined } from "@ant-design/icons"

import {
    AssistCategoriesApi,
    type AssistCategoryDto,
    type AssistColumnDto,
} from "@/apis-gen"
import { apiConfig, apiErrorMessage } from "@/lib/api-client"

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
    const [saving, setSaving] = useState(false)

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
            width={620}
        >
            <div className="flex flex-col gap-5 pt-2">
                <div className="flex items-center gap-3">
                    <label className="w-[92px] shrink-0 text-right text-[13px] text-(--foreground)">
                        <span className="mr-0.5 text-(--danger)">*</span>类别名称：
                    </label>
                    <Input
                        className="max-w-[320px]"
                        value={name}
                        maxLength={50}
                        onChange={(e) => setName(e.target.value)}
                        placeholder="如 客户"
                    />
                </div>
                <div className="flex items-center gap-3">
                    <label className="w-[92px] shrink-0 text-right text-[13px] text-(--foreground)">层级档案：</label>
                    <Switch checked={hierarchical} onChange={setHierarchical} />
                    <span className="text-[12.5px] text-(--muted-foreground)">
                        开启后可建上下级档案，编码每级 2 位
                    </span>
                </div>

                <div className="flex flex-col gap-2">
                    <div className="flex items-center justify-between">
                        <span className="text-[13px] font-medium text-(--foreground)">列设置</span>
                        <Tooltip title="按住拖拽可调整列顺序">
                            <Button
                                type="primary"
                                size="small"
                                icon={<PlusOutlined />}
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
                        </Tooltip>
                    </div>
                    <div className="flex flex-col gap-2">
                        {columns.map((column, index) => (
                            <div
                                key={column.id ?? `new-${index}`}
                                draggable
                                onDragStart={() => setDragIndex(index)}
                                onDragOver={(e) => e.preventDefault()}
                                onDrop={() => {
                                    if (dragIndex !== null) moveColumn(dragIndex, index)
                                    setDragIndex(null)
                                }}
                                className="flex items-center gap-3 border border-(--border) p-2"
                            >
                                <DragOutlined className="cursor-move text-(--muted-foreground)" />
                                <Input
                                    size="small"
                                    className="min-w-0 flex-1"
                                    value={column.label}
                                    maxLength={50}
                                    onChange={(e) => patchColumn(index, { label: e.target.value })}
                                />
                                <span className="flex shrink-0 items-center gap-1 text-[12px] text-(--muted-foreground)">
                                    <Switch
                                        size="small"
                                        checked={column.isEnabled}
                                        onChange={(checked) => patchColumn(index, { isEnabled: checked })}
                                    />
                                    显示
                                </span>
                                {!column.isPreset && (
                                    <Button
                                        type="text"
                                        size="small"
                                        danger
                                        icon={<DeleteOutlined />}
                                        onClick={() => setColumns((prev) => prev.filter((_, i) => i !== index))}
                                    />
                                )}
                            </div>
                        ))}
                    </div>
                    <p className="text-[12px] text-(--muted-foreground)">
                        预设列不可删除，可改标题或关闭显示；自定义列的值在档案里录入。拖拽行可调整顺序。
                    </p>
                </div>
            </div>
        </Modal>
    )
}
