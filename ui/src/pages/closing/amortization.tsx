/**
 * 预提 / 摊销计划（对应「期末结转 → 预提摊销」）。
 *
 * 布局：顶部说明 + 新增 / 刷新；计划列表表格（名称 / 方向 / 借贷科目 / 总额 / 期数 / 起算~末期 /
 * 每期金额 / 进度 / 剩余 / 操作）；每行「分期明细」打开抽屉，逐期展示金额与已生成凭证，未生成的期间可一键生成。
 * 口径与后端一致：每期等额、末期取余；已结账或已结转损益的期间拒绝生成。
 */
import { useCallback, useEffect, useMemo, useState } from "react"
import {
    Alert,
    App,
    Button,
    DatePicker,
    Drawer,
    Empty,
    Form,
    Input,
    Modal,
    Select,
    Space,
    Spin,
    Table,
    Tag,
} from "antd"
import type { TableColumnsType } from "antd"
import dayjs from "dayjs"
import { AddIcon, DeleteIcon, EditIcon, RefreshIcon } from "tdesign-icons-react"

import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext"
import { useAuth } from "@/auth/AuthContext"
import {
    AccountsApi,
    ClosingApi,
    type AccountDto,
    type AmortizationPeriodDto,
    type AmortizationPlanDto,
    type SaveAmortizationPlanRequest,
} from "@/apis-gen"
import { apiConfig, apiErrorMessage } from "@/lib/api-client"
import { NumberField } from "@/components/fields/number-field"
import { PageHeader } from "@/components/page/page-header"

const KIND_OPTIONS = [
    { value: 1, label: "待摊费用摊销" },
    { value: 2, label: "预提费用计提" },
]

export default function AmortizationPage() {
    const { message } = App.useApp()
    const { token } = useAuth()
    const accountSetId = useCurrentAccountSetId() ?? ""

    const api = useMemo(() => new ClosingApi(apiConfig(token)), [token])
    const accountsApi = useMemo(() => new AccountsApi(apiConfig(token)), [token])

    const [plans, setPlans] = useState<AmortizationPlanDto[]>([])
    const [accounts, setAccounts] = useState<AccountDto[]>([])
    const [loading, setLoading] = useState(false)
    const [error, setError] = useState<string | null>(null)

    const [editorOpen, setEditorOpen] = useState(false)
    const [editingId, setEditingId] = useState<string | null>(null)
    const [saving, setSaving] = useState(false)
    const [editorError, setEditorError] = useState<string | null>(null)
    const [form] = Form.useForm()

    const [detailPlan, setDetailPlan] = useState<AmortizationPlanDto | null>(null)
    const [generatingPeriod, setGeneratingPeriod] = useState<number | null>(null)

    const accountOptions = useMemo(
        () =>
            accounts
                .filter((a) => a.isLeaf !== false && a.isEnabled !== false)
                .map((a) => ({ value: a.id ?? "", label: `${a.code} ${a.name}` })),
        [accounts],
    )

    const load = useCallback(async () => {
        if (!accountSetId) return
        setLoading(true)
        setError(null)
        try {
            const [list, accountList] = await Promise.all([
                api.accountsetsAccountSetIdClosingAmortizationPlansGet({ accountSetId }),
                accountsApi.accountsetsAccountSetIdAccountsGet({ accountSetId }),
            ])
            setPlans(list)
            setAccounts(accountList)
        } catch (err) {
            setError(await apiErrorMessage(err, "加载预提 / 摊销计划失败，请重试。"))
        } finally {
            setLoading(false)
        }
    }, [accountSetId, api, accountsApi])

    useEffect(() => {
        void load()
    }, [load])

    function openNew() {
        setEditingId(null)
        form.setFieldsValue({
            name: "",
            kind: 1,
            debitAccountId: undefined,
            creditAccountId: undefined,
            totalAmount: undefined,
            periodCount: 1,
            startPeriod: dayjs(),
            summary: "",
        })
        setEditorError(null)
        setEditorOpen(true)
    }

    function openEdit(plan: AmortizationPlanDto) {
        setEditingId(plan.id ?? null)
        const sp = plan.startPeriod ?? 0
        form.setFieldsValue({
            name: plan.name ?? "",
            kind: plan.kind ?? 1,
            debitAccountId: plan.debitAccountId,
            creditAccountId: plan.creditAccountId,
            totalAmount: plan.totalAmount,
            periodCount: plan.periodCount ?? 1,
            startPeriod: sp ? dayjs(`${Math.floor(sp / 100)}-${String(sp % 100).padStart(2, "0")}-01`) : dayjs(),
            summary: plan.summary ?? "",
        })
        setEditorError(null)
        setEditorOpen(true)
    }

    async function save() {
        if (saving) return
        setEditorError(null)
        const v = await form.validateFields().catch(() => null)
        if (!v) return
        const sp = v.startPeriod as dayjs.Dayjs
        const request: SaveAmortizationPlanRequest = {
            name: String(v.name).trim(),
            kind: v.kind,
            debitAccountId: v.debitAccountId,
            creditAccountId: v.creditAccountId,
            totalAmount: Number(v.totalAmount),
            periodCount: Number(v.periodCount),
            startPeriod: sp.year() * 100 + (sp.month() + 1),
            summary: v.summary ? String(v.summary).trim() : null,
        }
        setSaving(true)
        try {
            if (editingId) {
                await api.accountsetsAccountSetIdClosingAmortizationPlansPlanIdPut({
                    accountSetId,
                    planId: editingId,
                    saveAmortizationPlanRequest: request,
                })
            } else {
                await api.accountsetsAccountSetIdClosingAmortizationPlansPost({
                    accountSetId,
                    saveAmortizationPlanRequest: request,
                })
            }
            message.success("已保存计划")
            setEditorOpen(false)
            await load()
        } catch (err) {
            setEditorError(await apiErrorMessage(err, "保存计划失败，请重试。"))
        } finally {
            setSaving(false)
        }
    }

    async function remove(plan: AmortizationPlanDto) {
        if (!plan.id) return
        try {
            await api.accountsetsAccountSetIdClosingAmortizationPlansPlanIdDelete({ accountSetId, planId: plan.id })
            message.success("已删除计划")
            await load()
        } catch (err) {
            message.error(await apiErrorMessage(err, "删除失败，请重试。"))
        }
    }

    async function generate(period: AmortizationPeriodDto) {
        if (!detailPlan?.id || period.period == null) return
        const p = period.period
        setGeneratingPeriod(p)
        try {
            const result = await api.accountsetsAccountSetIdClosingAmortizationPlansGeneratePost({
                accountSetId,
                generateAmortizationRequest: { planId: detailPlan.id, year: Math.floor(p / 100), month: p % 100 },
            })
            message.success(result.message ?? "已生成凭证")
            setDetailPlan(result.plan ?? null)
            await load()
        } catch (err) {
            message.error(await apiErrorMessage(err, "生成凭证失败，请重试。"))
        } finally {
            setGeneratingPeriod(null)
        }
    }

    const columns: TableColumnsType<AmortizationPlanDto> = [
        { title: "名称", dataIndex: "name", width: 160, render: (n: string) => <span className="font-medium">{n}</span> },
        { title: "方向", dataIndex: "kindText", width: 120 },
        {
            title: "借方 / 贷方科目",
            width: 240,
            render: (_, r) => (
                <div className="flex flex-col text-[12.5px]">
                    <span>借 {r.debitAccountCode} {r.debitAccountName}</span>
                    <span>贷 {r.creditAccountCode} {r.creditAccountName}</span>
                </div>
            ),
        },
        { title: "总额", dataIndex: "totalAmount", width: 120, align: "right", render: (v: number) => (v ?? 0).toFixed(2) },
        {
            title: "期数",
            width: 100,
            render: (_, r) => `${r.executedCount ?? 0}/${r.periodCount ?? 0}`,
        },
        { title: "起算~末期", width: 140, render: (_, r) => `${r.startPeriodText} ~ ${r.endPeriodText}` },
        { title: "每期", dataIndex: "amountPerPeriod", width: 100, align: "right", render: (v: number) => (v ?? 0).toFixed(2) },
        {
            title: "剩余",
            dataIndex: "remainingAmount",
            width: 110,
            align: "right",
            render: (v: number, r) => (
                <Space>
                    <span>{(v ?? 0).toFixed(2)}</span>
                    {r.isCompleted && <Tag color="green">已摊完</Tag>}
                </Space>
            ),
        },
        {
            title: "操作",
            width: 220,
            fixed: "right",
            render: (_, r) => (
                <Space size={4}>
                    <Button type="link" size="small" onClick={() => setDetailPlan(r)}>分期明细</Button>
                    <Button type="text" title="编辑" icon={<EditIcon />} onClick={() => openEdit(r)} />
                    <Button type="text" danger title="删除" icon={<DeleteIcon />} onClick={() => void remove(r)} />
                </Space>
            ),
        },
    ]

    return (
        <div className="flex flex-col gap-4">
            <PageHeader
                actions={
                    <Space>
                        <Button icon={<RefreshIcon />} loading={loading} onClick={() => void load()}>刷新</Button>
                        <Button type="primary" icon={<AddIcon />} onClick={openNew}>新增计划</Button>
                    </Space>
                }
            />
            <p className="-mt-2 text-[12.5px] text-(--muted-foreground)">
                把一笔固定总额在若干连续期间内等额分期自动生成凭证，摊完即止；每期生成一张借 / 贷分录并自动过账。
            </p>

            {error && <Alert type="error" showIcon message={error} />}

            <Table<AmortizationPlanDto>
                rowKey={(r) => r.id ?? ""}
                loading={loading && plans.length === 0}
                columns={columns}
                dataSource={plans}
                scroll={{ x: 1200 }}
                pagination={{ pageSize: 20, showSizeChanger: true }}
                locale={{ emptyText: <Empty description="暂无预提 / 摊销计划，点击「新增计划」创建" /> }}
            />

            <Modal
                open={editorOpen}
                title={editingId ? "编辑预提 / 摊销计划" : "新增预提 / 摊销计划"}
                width={560}
                onCancel={() => setEditorOpen(false)}
                onOk={() => void save()}
                okText="保存"
                cancelText="取消"
                confirmLoading={saving}
            >
                <Form form={form} layout="vertical" className="mt-2 flex flex-col gap-1">
                    <Form.Item label="计划名称" name="name" rules={[{ required: true, whitespace: true, message: "请填写计划名称" }]}>
                        <Input placeholder="如：房租待摊、借款利息预提" maxLength={50} />
                    </Form.Item>
                    <Form.Item label="方向" name="kind" rules={[{ required: true }]}>
                        <Select options={KIND_OPTIONS} />
                    </Form.Item>
                    <div className="grid grid-cols-2 gap-3">
                        <Form.Item label="每期借方科目" name="debitAccountId" rules={[{ required: true, message: "请选择借方科目" }]}>
                            <Select showSearch optionFilterProp="label" placeholder="费用 / 资产科目" options={accountOptions} />
                        </Form.Item>
                        <Form.Item label="每期贷方科目" name="creditAccountId" rules={[{ required: true, message: "请选择贷方科目" }]}>
                            <Select showSearch optionFilterProp="label" placeholder="待摊 / 预提科目" options={accountOptions} />
                        </Form.Item>
                    </div>
                    <div className="grid grid-cols-2 gap-3">
                        <Form.Item label="待摊 / 预提总额" name="totalAmount" rules={[{ validator: (_, v) => (Number(v) > 0 ? Promise.resolve() : Promise.reject(new Error("总额须大于 0"))) }]}>
                            <NumberField className="w-full" min={0.01} max={999999999} precision={2} placeholder="0.00" />
                        </Form.Item>
                        <Form.Item label="分摊期数（月）" name="periodCount" rules={[{ validator: (_, v) => (Number(v) >= 1 && Number(v) <= 600 ? Promise.resolve() : Promise.reject(new Error("期数 1~600"))) }]}>
                            <NumberField className="w-full" min={1} max={600} precision={0} placeholder="12" />
                        </Form.Item>
                    </div>
                    <Form.Item label="起算期间" name="startPeriod" rules={[{ required: true, message: "请选择起算月份" }]}>
                        <DatePicker picker="month" className="w-full" />
                    </Form.Item>
                    <Form.Item label="每期摘要（可选）" name="summary">
                        <Input placeholder="留空则按计划名自动生成" maxLength={100} />
                    </Form.Item>
                </Form>
                {editorError && <Alert type="error" showIcon message={editorError} />}
            </Modal>

            <Drawer
                open={!!detailPlan}
                width={620}
                title={detailPlan ? `分期明细 · ${detailPlan.name}` : ""}
                onClose={() => setDetailPlan(null)}
            >
                {detailPlan ? (
                    <Table<AmortizationPeriodDto>
                        rowKey={(r) => String(r.period)}
                        size="small"
                        pagination={false}
                        dataSource={detailPlan.periods ?? []}
                        columns={[
                            { title: "期间", dataIndex: "periodText", width: 110 },
                            { title: "本期金额", dataIndex: "amount", width: 120, align: "right", render: (v: number) => (v ?? 0).toFixed(2) },
                            {
                                title: "状态",
                                width: 160,
                                render: (_, r) =>
                                    r.done ? <Tag color="green">已生成 {r.voucherLabel}</Tag> : <Tag>未生成</Tag>,
                            },
                            {
                                title: "操作", fixed: "right",
                                width: 120,
                                render: (_, r) =>
                                    r.done ? (
                                        <span className="text-[12px] text-(--muted-foreground)">—</span>
                                    ) : (
                                        <Button
                                            type="link"
                                            size="small"
                                            loading={generatingPeriod === r.period}
                                            disabled={detailPlan.isCompleted}
                                            onClick={() => void generate(r)}
                                        >
                                            生成凭证
                                        </Button>
                                    ),
                            },
                        ]}
                    />
                ) : (
                    <Spin />
                )}
            </Drawer>
        </div>
    )
}
