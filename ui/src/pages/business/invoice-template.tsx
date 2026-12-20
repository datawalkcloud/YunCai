/**
 * 发票凭证模板（对应「发票 → 凭证模板」）。
 *
 * 布局：工具行（输入名称 + 查询｜新增 / 刷新）；表格列 名称 / 适用方向 / 商品·客户·种类关键字 /
 * 三档科目 / 优先级 / 启用状态（开关）/ 操作（编辑·删除）；新增与编辑弹窗配置匹配关键字与三档科目。
 * 命中模板的发票在「生成凭证」时自动按模板科目出凭证；未命中或该档留空则回落系统默认编码。
 */
import { useCallback, useEffect, useMemo, useState } from "react"
import type { ReactNode } from "react"
import { App, Button, Card, Input, Modal, Select, Space, Switch, Table, Tooltip, Typography, InputNumber } from "antd"
import type { TableColumnsType } from "antd"
import { RefreshIcon, SearchIcon } from "tdesign-icons-react"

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
    type InvoiceVoucherTemplateDto,
    type TemplateDirection,
} from "@/api/invoice-templates"

/** 清除某档科目的哨兵值（后端 Guid.Empty = 清除）。 */
const CLEAR_ACCOUNT = "00000000-0000-0000-0000-000000000000"

interface TemplateForm {
    name: string
    direction: TemplateDirection
    goodsKeywords: string
    partnerKeywords: string
    typeKeywords: string
    counterAccountId: string
    subjectAccountId: string
    taxAccountId: string
    priority: number
}

const emptyForm: TemplateForm = {
    name: "",
    direction: 0,
    goodsKeywords: "",
    partnerKeywords: "",
    typeKeywords: "",
    counterAccountId: "",
    subjectAccountId: "",
    taxAccountId: "",
    priority: 100,
}

const DIRECTION_OPTIONS: { value: TemplateDirection; label: string }[] = [
    { value: 0, label: "不限" },
    { value: 1, label: "仅销项" },
    { value: 2, label: "仅进项" },
]

export default function InvoiceTemplatePage() {
    const { message } = App.useApp()
    const { token } = useAuth()
    const accountSetId = useCurrentAccountSetId() ?? ""

    const [all, setAll] = useState<InvoiceVoucherTemplateDto[]>([])
    const [accounts, setAccounts] = useState<AccountDto[]>([])
    const [loading, setLoading] = useState(false)
    const [error, setError] = useState<string | null>(null)
    const [keyword, setKeyword] = useState("")
    const [applied, setApplied] = useState("")

    const [formOpen, setFormOpen] = useState(false)
    const [editing, setEditing] = useState<InvoiceVoucherTemplateDto | null>(null)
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

    /** 末级科目下拉（供三档科目选择）。 */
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
        setForm(emptyForm)
        setFormOpen(true)
    }

    const openEdit = (row: InvoiceVoucherTemplateDto) => {
        setEditing(row)
        setForm({
            name: row.name ?? "",
            direction: (row.direction ?? 0) as TemplateDirection,
            goodsKeywords: row.goodsKeywords ?? "",
            partnerKeywords: row.partnerKeywords ?? "",
            typeKeywords: row.typeKeywords ?? "",
            counterAccountId: row.counterAccountId ?? "",
            subjectAccountId: row.subjectAccountId ?? "",
            taxAccountId: row.taxAccountId ?? "",
            priority: row.priority ?? 100,
        })
        setFormOpen(true)
    }

    const submitForm = async () => {
        if (!accountSetId) return
        if (!form.name.trim()) {
            message.warning("请输入模板名称。")
            return
        }

        setSaving(true)
        try {
            if (editing?.id) {
                await updateTemplate(
                    accountSetId,
                    editing.id,
                    {
                        name: form.name.trim(),
                        direction: form.direction,
                        goodsKeywords: form.goodsKeywords,
                        partnerKeywords: form.partnerKeywords,
                        typeKeywords: form.typeKeywords,
                        counterAccountId: form.counterAccountId || CLEAR_ACCOUNT,
                        subjectAccountId: form.subjectAccountId || CLEAR_ACCOUNT,
                        taxAccountId: form.taxAccountId || CLEAR_ACCOUNT,
                        priority: form.priority,
                    },
                    token,
                )
                message.success("模板已保存")
            } else {
                await createTemplate(
                    accountSetId,
                    {
                        name: form.name.trim(),
                        direction: form.direction,
                        goodsKeywords: form.goodsKeywords || undefined,
                        partnerKeywords: form.partnerKeywords || undefined,
                        typeKeywords: form.typeKeywords || undefined,
                        counterAccountId: form.counterAccountId || undefined,
                        subjectAccountId: form.subjectAccountId || undefined,
                        taxAccountId: form.taxAccountId || undefined,
                        priority: form.priority,
                    },
                    token,
                )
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

    const removeTemplate = (row: InvoiceVoucherTemplateDto) => {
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

    const toggleEnabled = async (row: InvoiceVoucherTemplateDto, enabled: boolean) => {
        if (!row.id) return
        try {
            await setTemplateEnabled(accountSetId, row.id, enabled, token)
            setAll((prev) => prev.map((t) => (t.id === row.id ? { ...t, isEnabled: enabled } : t)))
            message.success(enabled ? "已启用" : "已停用")
        } catch (err) {
            message.error(await apiErrorMessage(err, "切换启用状态失败，请重试。"))
        }
    }

    const accountText = (code?: string | null, name?: string | null) =>
        code ? `${code} ${name ?? ""}`.trim() : <span className="text-(--muted-foreground)">默认</span>

    const columns: TableColumnsType<InvoiceVoucherTemplateDto> = [
        { title: "名称", dataIndex: "name", render: (_, r) => <span className="font-medium text-(--foreground)">{r.name}</span> },
        { title: "适用方向", dataIndex: "directionText", width: 90, align: "center" },
        {
            title: (
                <Tooltip title="命中发票明细行的商品名称；多个关键字用逗号隔开，取最长命中。">
                    <span className="border-b border-dashed border-(--border)">商品关键字</span>
                </Tooltip>
            ),
            dataIndex: "goodsKeywords",
            render: (_, r) => r.goodsKeywords || <span className="text-(--muted-foreground)">—</span>,
        },
        { title: "客户关键字", dataIndex: "partnerKeywords", render: (_, r) => r.partnerKeywords || <span className="text-(--muted-foreground)">—</span> },
        { title: "种类关键字", dataIndex: "typeKeywords", render: (_, r) => r.typeKeywords || <span className="text-(--muted-foreground)">—</span> },
        { title: "对方科目", width: 140, render: (_, r) => accountText(r.counterAccountCode, r.counterAccountName) },
        { title: "收入/商品科目", width: 150, render: (_, r) => accountText(r.subjectAccountCode, r.subjectAccountName) },
        { title: "税额科目", width: 140, render: (_, r) => accountText(r.taxAccountCode, r.taxAccountName) },
        { title: "优先级", dataIndex: "priority", width: 80, align: "center" },
        {
            title: "启用状态",
            dataIndex: "isEnabled",
            width: 100,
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
                        scroll={{ x: 1100 }}
                        locale={{ emptyText: <div className="py-10 text-[13px] text-(--muted-foreground)">暂无凭证模板，点「新增」创建一条关键字匹配规则</div> }}
                    />
                </div>
            </Card>

            <Modal
                open={formOpen}
                title={editing ? "编辑凭证模板" : "新增凭证模板"}
                width={560}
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
                    <FieldRow label="模板名称" required>
                        <Input value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} maxLength={50} />
                    </FieldRow>
                    <FieldRow label="适用方向">
                        <Select className="w-full" value={form.direction} options={DIRECTION_OPTIONS} onChange={(v) => setForm({ ...form, direction: v })} />
                    </FieldRow>
                    <FieldRow label="商品关键字">
                        <Input.TextArea
                            rows={2}
                            placeholder="如：运费,运输服务"
                            value={form.goodsKeywords}
                            maxLength={200}
                            onChange={(e) => setForm({ ...form, goodsKeywords: e.target.value })}
                        />
                    </FieldRow>
                    <FieldRow label="客户关键字">
                        <Input.TextArea
                            rows={2}
                            placeholder="命中客户 / 供应商名称"
                            value={form.partnerKeywords}
                            maxLength={200}
                            onChange={(e) => setForm({ ...form, partnerKeywords: e.target.value })}
                        />
                    </FieldRow>
                    <FieldRow label="种类关键字">
                        <Input.TextArea
                            rows={2}
                            placeholder="命中发票种类 / 业务类型"
                            value={form.typeKeywords}
                            maxLength={200}
                            onChange={(e) => setForm({ ...form, typeKeywords: e.target.value })}
                        />
                    </FieldRow>
                    <FieldRow label="对方科目">
                        <Select
                            className="w-full"
                            allowClear
                            showSearch
                            optionFilterProp="label"
                            placeholder="留空则按方向取默认（应收 / 应付）"
                            value={form.counterAccountId || undefined}
                            options={accountOptions}
                            onChange={(v) => setForm({ ...form, counterAccountId: v ?? "" })}
                        />
                    </FieldRow>
                    <FieldRow label="收入/商品科目">
                        <Select
                            className="w-full"
                            allowClear
                            showSearch
                            optionFilterProp="label"
                            placeholder="留空则按方向取默认（收入 / 库存商品）"
                            value={form.subjectAccountId || undefined}
                            options={accountOptions}
                            onChange={(v) => setForm({ ...form, subjectAccountId: v ?? "" })}
                        />
                    </FieldRow>
                    <FieldRow label="税额科目">
                        <Select
                            className="w-full"
                            allowClear
                            showSearch
                            optionFilterProp="label"
                            placeholder="留空则按方向取默认（销项 / 进项税额）"
                            value={form.taxAccountId || undefined}
                            options={accountOptions}
                            onChange={(v) => setForm({ ...form, taxAccountId: v ?? "" })}
                        />
                    </FieldRow>
                    <FieldRow label="优先级">
                        <InputNumber
                            className="w-full"
                            value={form.priority}
                            onChange={(v) => setForm({ ...form, priority: typeof v === "number" ? v : 100 })}
                        />
                    </FieldRow>
                    <ul className="pl-5 text-[12px] leading-6 text-(--warn-text)">
                        <li>生成凭证时，发票的商品名称 / 客户 / 种类命中任一关键字即匹配本模板，用模板科目替代默认；多张命中时优先级数值小者优先。</li>
                        <li>关键字之间用逗号隔开；某档科目留空则该档回落系统默认编码。</li>
                    </ul>
                </div>
            </Modal>
        </div>
    )
}

/** 弹窗里的一行「标签 + 控件」。 */
function FieldRow({ label, required, children }: { label: string; required?: boolean; children: ReactNode }) {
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
