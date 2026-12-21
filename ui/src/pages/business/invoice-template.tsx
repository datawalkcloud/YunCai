/**
 * 统一凭证模板管理（对应「凭证模板」）。
 *
 * 一张模板同时服务日记账与发票的智能出票：
 * - 日记账按「摘要 + 备注」命中「摘要关键字」；
 * - 发票按「商品名称 / 客户 / 种类」命中对应关键字组，方向可限定销项 / 进项；
 * - 命中后按模板行（科目 / 方向 / 取值来源 / 比例）自动生成分录。
 * 布局：工具行（名称查询｜新增 / 刷新）；表格列 名称 / 类型 / 方向 / 关键字 / 分录 / 优先级 / 启用 / 操作。
 */
import { useCallback, useEffect, useMemo, useState } from "react"
import type { ReactNode } from "react"
import { App, Button, Card, Input, Modal, Select, Space, Switch, Table, Tooltip, Typography, InputNumber } from "antd"
import type { TableColumnsType } from "antd"
import { AddIcon, DeleteIcon, RefreshIcon, SearchIcon } from "tdesign-icons-react"

import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext"
import { useAuth } from "@/auth/AuthContext"
import { AccountsApi, type AccountDto } from "@/apis-gen"
import { apiConfig, apiErrorMessage } from "@/lib/api-client"
import {
    createTemplate,
    deleteTemplate,
    listTemplates,
    setTemplateEnabled,
    updateTemplate,
    type SaveVoucherTemplateRequest,
    type TemplateDirection,
    type TemplateValueSource,
    type VoucherTemplateDto,
} from "@/api/invoice-templates"

const TYPE_OPTIONS: { value: number; label: string }[] = [
    { value: 1, label: "日常支出" },
    { value: 2, label: "采购" },
    { value: 3, label: "销售" },
    { value: 4, label: "其他" },
]

const DIRECTION_OPTIONS: { value: TemplateDirection; label: string }[] = [
    { value: 0, label: "不限" },
    { value: 1, label: "仅销项" },
    { value: 2, label: "仅进项" },
]

const VALUE_SOURCE_OPTIONS: { value: TemplateValueSource; label: string }[] = [
    { value: 1, label: "流水金额" },
    { value: 2, label: "发票金额" },
    { value: 3, label: "税额" },
    { value: 4, label: "价税合计" },
]

interface LineForm {
    key: number
    summary: string
    accountId: string
    isDebit: boolean
    valueSource: TemplateValueSource
    ratio: number
}

interface TemplateForm {
    name: string
    type: number
    summary: string
    direction: TemplateDirection
    summaryKeywords: string
    goodsKeywords: string
    partnerKeywords: string
    typeKeywords: string
    priority: number
    isEnabled: boolean
    lines: LineForm[]
}

let lineSeq = 1
const newLine = (): LineForm => ({
    key: lineSeq++,
    summary: "",
    accountId: "",
    isDebit: true,
    valueSource: 1,
    ratio: 100,
})

const emptyForm: TemplateForm = {
    name: "",
    type: 1,
    summary: "",
    direction: 0,
    summaryKeywords: "",
    goodsKeywords: "",
    partnerKeywords: "",
    typeKeywords: "",
    priority: 100,
    isEnabled: true,
    lines: [newLine()],
}

export default function VoucherTemplatePage() {
    const { message } = App.useApp()
    const { token } = useAuth()
    const accountSetId = useCurrentAccountSetId() ?? ""

    const [all, setAll] = useState<VoucherTemplateDto[]>([])
    const [accounts, setAccounts] = useState<AccountDto[]>([])
    const [loading, setLoading] = useState(false)
    const [error, setError] = useState<string | null>(null)
    const [keyword, setKeyword] = useState("")
    const [applied, setApplied] = useState("")

    const [formOpen, setFormOpen] = useState(false)
    const [editing, setEditing] = useState<VoucherTemplateDto | null>(null)
    const [form, setForm] = useState<TemplateForm>(emptyForm)
    const [saving, setSaving] = useState(false)

    const load = useCallback(async () => {
        if (!accountSetId) return
        setLoading(true)
        setError(null)
        try {
            setAll((await listTemplates(accountSetId, token)) ?? [])
        } catch (err) {
            setError(await apiErrorMessage(err, "加载凭证模板失败，请重试。"))
            setAll([])
        } finally {
            setLoading(false)
        }
    }, [accountSetId, token])

    useEffect(() => {
        void load()
    }, [load])

    /** 末级科目下拉（供模板行选择）。 */
    useEffect(() => {
        if (!accountSetId) return
        void (async () => {
            try {
                const list = await new AccountsApi(apiConfig(token)).accountsetsAccountSetIdAccountsGet({
                    accountSetId,
                    leafOnly: true,
                })
                setAccounts(list ?? [])
            } catch {
                // 科目加载失败不阻断页面：仍可编辑关键字与方向。
            }
        })()
    }, [accountSetId, token])

    const accountOptions = useMemo(
        () => accounts.map((a) => ({ value: a.id ?? "", label: `${a.code} ${a.name}` })),
        [accounts],
    )

    const filtered = useMemo(() => {
        const term = applied.trim()
        if (!term) return all
        return all.filter((t) => (t.name ?? "").includes(term))
    }, [all, applied])

    const openCreate = () => {
        setEditing(null)
        setForm({ ...emptyForm, lines: [newLine()] })
        setFormOpen(true)
    }

    const openEdit = (row: VoucherTemplateDto) => {
        setEditing(row)
        setForm({
            name: row.name ?? "",
            type: row.type ?? 1,
            summary: row.summary ?? "",
            direction: (row.direction ?? 0) as TemplateDirection,
            summaryKeywords: row.summaryKeywords ?? "",
            goodsKeywords: row.goodsKeywords ?? "",
            partnerKeywords: row.partnerKeywords ?? "",
            typeKeywords: row.typeKeywords ?? "",
            priority: row.priority ?? 100,
            isEnabled: row.isEnabled ?? true,
            lines: (row.lines ?? []).map((l) => ({
                key: lineSeq++,
                summary: l.summary ?? "",
                accountId: l.accountId ?? "",
                isDebit: l.isDebit,
                valueSource: (l.valueSource ?? 1) as TemplateValueSource,
                ratio: l.ratio ?? 100,
            })),
        })
        setFormOpen(true)
    }

    const patchLine = (key: number, patch: Partial<LineForm>) =>
        setForm((f) => ({ ...f, lines: f.lines.map((l) => (l.key === key ? { ...l, ...patch } : l)) }))

    const addLine = () => setForm((f) => ({ ...f, lines: [...f.lines, newLine()] }))

    const removeLine = (key: number) =>
        setForm((f) => ({ ...f, lines: f.lines.length > 1 ? f.lines.filter((l) => l.key !== key) : f.lines }))

    const submitForm = async () => {
        if (!accountSetId) return
        if (!form.name.trim()) {
            message.warning("请输入模板名称。")
            return
        }
        if (form.lines.some((l) => !l.accountId)) {
            message.warning("每一行分录都必须选择会计科目。")
            return
        }

        const payload: SaveVoucherTemplateRequest = {
            name: form.name.trim(),
            type: form.type,
            summary: form.summary.trim() || null,
            direction: form.direction,
            summaryKeywords: form.summaryKeywords.trim() || null,
            goodsKeywords: form.goodsKeywords.trim() || null,
            partnerKeywords: form.partnerKeywords.trim() || null,
            typeKeywords: form.typeKeywords.trim() || null,
            priority: form.priority,
            isEnabled: form.isEnabled,
            lines: form.lines.map((l) => ({
                summary: l.summary.trim() || "模板分录",
                accountId: l.accountId,
                isDebit: l.isDebit,
                valueSource: l.valueSource,
                ratio: l.ratio,
            })),
        }

        setSaving(true)
        try {
            if (editing?.id) {
                await updateTemplate(accountSetId, editing.id, payload, token)
                message.success("模板已保存")
            } else {
                await createTemplate(accountSetId, payload, token)
                message.success("模板已新增")
            }
            setFormOpen(false)
            await load()
        } catch (err) {
            message.error(await apiErrorMessage(err, "保存模板失败，请重试。"))
        } finally {
            setSaving(false)
        }
    }

    const removeTemplate = (row: VoucherTemplateDto) => {
        if (!row.id) return
        Modal.confirm({
            title: "删除确认",
            content: `确定删除凭证模板「${row.name}」吗？删除后该模板不再参与匹配，已生成的凭证不受影响。`,
            okText: "确定",
            cancelText: "取消",
            onOk: async () => {
                try {
                    await deleteTemplate(accountSetId, row.id!, token)
                    message.success("模板已删除")
                    await load()
                } catch (err) {
                    message.error(await apiErrorMessage(err, "删除模板失败，请重试。"))
                }
            },
        })
    }

    const toggleEnabled = async (row: VoucherTemplateDto, enabled: boolean) => {
        if (!row.id) return
        try {
            await setTemplateEnabled(accountSetId, row.id, enabled, token)
            setAll((prev) => prev.map((t) => (t.id === row.id ? { ...t, isEnabled: enabled } : t)))
            message.success(enabled ? "已启用" : "已停用")
        } catch (err) {
            message.error(await apiErrorMessage(err, "切换启用状态失败，请重试。"))
        }
    }

    const columns: TableColumnsType<VoucherTemplateDto> = [
        { title: "名称", dataIndex: "name", width: 150, render: (_, r) => <span className="font-medium text-(--foreground)">{r.name}</span> },
        { title: "类型", dataIndex: "typeText", width: 90, align: "center" },
        { title: "适用方向", dataIndex: "directionText", width: 90, align: "center" },
        {
            title: (
                <Tooltip title="命中日记账流水的「摘要 + 备注」；多个关键字用逗号隔开，取最长命中。">
                    <span className="border-b border-dashed border-(--border)">摘要关键字</span>
                </Tooltip>
            ),
            dataIndex: "summaryKeywords",
            render: (_, r) => r.summaryKeywords || <span className="text-(--muted-foreground)">—</span>,
        },
        {
            title: (
                <Tooltip title="命中发票明细行的商品名称；多个关键字用逗号隔开，取最长命中。">
                    <span className="border-b border-dashed border-(--border)">商品关键字</span>
                </Tooltip>
            ),
            dataIndex: "goodsKeywords",
            render: (_, r) => r.goodsKeywords || <span className="text(--muted-foreground)">—</span>,
        },
        { title: "客户关键字", dataIndex: "partnerKeywords", render: (_, r) => r.partnerKeywords || <span className="text-(--muted-foreground)">—</span> },
        { title: "种类关键字", dataIndex: "typeKeywords", render: (_, r) => r.typeKeywords || <span className="text-(--muted-foreground)">—</span> },
        {
            title: "分录",
            width: 90,
            align: "center",
            render: (_, r) => `${r.lines?.length ?? 0} 行`,
        },
        { title: "优先级", dataIndex: "priority", width: 80, align: "center" },
        {
            title: "启用",
            dataIndex: "isEnabled",
            width: 80,
            align: "center",
            render: (_, r) => <Switch checked={r.isEnabled} onChange={(v) => void toggleEnabled(r, v)} />,
        },
        {
            title: "操作", fixed: "right",
            width: 130,
            render: (_, r) => (
                <Space size={10}>
                    <Typography.Link className="text-[13px]" onClick={() => openEdit(r)}>
                        编辑
                    </Typography.Link>
                    <Typography.Link className="text-[13px] text-(--danger)" onClick={() => removeTemplate(r)}>
                        删除
                    </Typography.Link>
                </Space>
            ),
        },
    ]

    return (
        <div className="flex flex-col gap-3">
            {error && (
                <div className="rounded border border-(--danger-border) bg-(--table-neg-bg) px-3 py-2 text-[13px] text-(--danger)">{error}</div>
            )}

            <Card>
                <div className="flex min-h-[56px] flex-wrap items-center justify-between gap-3 px-4 py-2.5" style={{ marginBottom: 16 }}>
                    <Space size={8} wrap>
                        <span className="text-[13px] text-(--foreground)">输入模板名称：</span>
                        <Input
                            allowClear
                            className="w-[220px]"
                            value={keyword}
                            prefix={<SearchIcon className="text-(--muted-foreground)" />}
                            onChange={(e) => setKeyword(e.target.value)}
                            onPressEnter={() => setApplied(keyword)}
                        />
                        <Button type="primary" autoInsertSpace={false} onClick={() => setApplied(keyword)}>
                            查询
                        </Button>
                    </Space>
                    <Space size={8} wrap>
                        <Button type="primary" autoInsertSpace={false} onClick={openCreate}>
                            新增
                        </Button>
                        <Tooltip title="刷新">
                            <Button icon={<RefreshIcon className={loading ? "animate-spin" : undefined} />} onClick={() => void load()} />
                        </Tooltip>
                    </Space>
                </div>

                <div className="p-3">
                    <Table
                        columns={columns}
                        dataSource={filtered}
                        rowKey={(r) => r.id ?? ""}
                        pagination={false}
                        loading={loading}
                        size="middle"
                        scroll={{ x: 1200 }}
                        locale={{ emptyText: <div className="py-10 text-[13px] text-(--muted-foreground)">暂无凭证模板，点「新增」创建一条关键字匹配规则</div> }}
                    />
                </div>
            </Card>

            <Modal
                open={formOpen}
                title={editing ? "编辑凭证模板" : "新增凭证模板"}
                width={760}
                onCancel={() => setFormOpen(false)}
                footer={
                    <Space>
                        <Button autoInsertSpace={false} onClick={() => setFormOpen(false)}>
                            取消
                        </Button>
                        <Button type="primary" autoInsertSpace={false} loading={saving} onClick={() => void submitForm()}>
                            保存
                        </Button>
                    </Space>
                }
            >
                <div className="flex flex-col gap-3 py-2">
                    <div className="grid grid-cols-2 gap-3">
                        <FieldRow label="模板名称" required>
                            <Input value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} maxLength={100} />
                        </FieldRow>
                        <FieldRow label="模板类型">
                            <Select className="w-full" value={form.type} options={TYPE_OPTIONS} onChange={(v) => setForm({ ...form, type: v })} />
                        </FieldRow>
                        <FieldRow label="适用方向">
                            <Select className="w-full" value={form.direction} options={DIRECTION_OPTIONS} onChange={(v) => setForm({ ...form, direction: v })} />
                        </FieldRow>
                        <FieldRow label="优先级">
                            <InputNumber className="w-full" value={form.priority} onChange={(v) => setForm({ ...form, priority: typeof v === "number" ? v : 100 })} />
                        </FieldRow>
                    </div>

                    <FieldRow label="模板摘要">
                        <Input
                            placeholder="命中自动出票时作为凭证摘要"
                            value={form.summary}
                            maxLength={200}
                            onChange={(e) => setForm({ ...form, summary: e.target.value })}
                        />
                    </FieldRow>

                    <FieldRow label="摘要关键字">
                        <Input.TextArea
                            rows={2}
                            placeholder="命中日记账「摘要 + 备注」，如：回收,手续费"
                            value={form.summaryKeywords}
                            maxLength={200}
                            onChange={(e) => setForm({ ...form, summaryKeywords: e.target.value })}
                        />
                    </FieldRow>

                    <div className="grid grid-cols-3 gap-3">
                        <FieldRow label="商品关键字" inline>
                            <Input.TextArea
                                rows={2}
                                placeholder="命中发票商品名称"
                                value={form.goodsKeywords}
                                maxLength={200}
                                onChange={(e) => setForm({ ...form, goodsKeywords: e.target.value })}
                            />
                        </FieldRow>
                        <FieldRow label="客户关键字" inline>
                            <Input.TextArea
                                rows={2}
                                placeholder="命中客户 / 供应商"
                                value={form.partnerKeywords}
                                maxLength={200}
                                onChange={(e) => setForm({ ...form, partnerKeywords: e.target.value })}
                            />
                        </FieldRow>
                        <FieldRow label="种类关键字" inline>
                            <Input.TextArea
                                rows={2}
                                placeholder="命中发票种类 / 业务类型"
                                value={form.typeKeywords}
                                maxLength={200}
                                onChange={(e) => setForm({ ...form, typeKeywords: e.target.value })}
                            />
                        </FieldRow>
                    </div>

                    <div>
                        <div className="mb-2 flex items-center justify-between">
                            <span className="text-[13px] font-medium text-(--foreground)">分录行</span>
                            <Button size="small" icon={<AddIcon />} onClick={addLine} autoInsertSpace={false}>
                                增加行
                            </Button>
                        </div>
                        <div className="flex flex-col gap-2">
                            {form.lines.map((l, idx) => (
                                <div key={l.key} className="flex items-center gap-2">
                                    <span className="w-5 shrink-0 text-center text-[12px] text-(--muted-foreground)">{idx + 1}</span>
                                    <Input
                                        className="flex-1"
                                        placeholder="行摘要"
                                        value={l.summary}
                                        maxLength={200}
                                        onChange={(e) => patchLine(l.key, { summary: e.target.value })}
                                    />
                                    <Select
                                        className="w-[180px]"
                                        showSearch
                                        optionFilterProp="label"
                                        placeholder="会计科目"
                                        value={l.accountId || undefined}
                                        options={accountOptions}
                                        onChange={(v) => patchLine(l.key, { accountId: v ?? "" })}
                                    />
                                    <Select
                                        className="w-[72px]"
                                        value={l.isDebit ? "借" : "贷"}
                                        options={[{ value: "借", label: "借" }, { value: "贷", label: "贷" }]}
                                        onChange={(v) => patchLine(l.key, { isDebit: v === "借" })}
                                    />
                                    <Select
                                        className="w-[110px]"
                                        value={l.valueSource}
                                        options={VALUE_SOURCE_OPTIONS}
                                        onChange={(v) => patchLine(l.key, { valueSource: v })}
                                    />
                                    <InputNumber
                                        className="w-[90px]"
                                        min={0}
                                        max={100}
                                        value={l.ratio}
                                        formatter={(v) => `${v}%`}
                                        parser={(v) => Number((v ?? "").replace("%", ""))}
                                        onChange={(v) => patchLine(l.key, { ratio: typeof v === "number" ? v : 100 })}
                                    />
                                    <Button
                                        size="small"
                                        danger
                                        type="text"
                                        icon={<DeleteIcon />}
                                        disabled={form.lines.length <= 1}
                                        onClick={() => removeLine(l.key)}
                                    />
                                </div>
                            ))}
                        </div>
                    </div>

                    <ul className="pl-5 text-[12px] leading-6 text-(--warn-text)">
                        <li>日记账按「摘要 + 备注」命中摘要关键字；发票按商品 / 客户 / 种类命中关键字，方向可限定销项 / 进项。多张命中时优先级数值小者优先。</li>
                        <li>取值来源：日记账流水用「流水金额」，发票三档用「价税合计（对方）/ 发票金额（收入或商品）/ 税额」。</li>
                    </ul>
                </div>
            </Modal>
        </div>
    )
}

/** 弹窗里的一行「标签 + 控件」。inline＝标签在上、控件在下（用于三列并排的关键字）。 */
function FieldRow({ label, required, inline, children }: { label: string; required?: boolean; inline?: boolean; children: ReactNode }) {
    if (inline) {
        return (
            <div className="flex flex-col gap-1">
                <span className="text-[13px] text-(--foreground)">
                    {required && <span className="mr-1 text-(--danger)">*</span>}
                    {label}
                </span>
                <div className="min-w-0">{children}</div>
            </div>
        )
    }
    return (
        <div className="flex items-start gap-3">
            <span className="w-[104px] shrink-0 pt-1.5 text-right text-[13px] text-(--foreground)">
                {required && <span className="mr-1 text-(--danger)">*</span>}
                {label}
            </span>
            <div className="min-w-0 flex-1">{children}</div>
        </div>
    )
}
