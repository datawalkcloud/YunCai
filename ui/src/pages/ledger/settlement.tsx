/**
 * 往来核销（对应「账簿 → 往来核销」）。
 *
 * 页签一「未核销往来」：切换客户 / 供应商 → 各单位未核销余额列表 → 进入某单位查看其应收 / 应付来源分录，
 * 勾选并填写本次核销金额 → 生成核销单（不改凭证，只建台账）。
 * 页签二「核销记录」：列出已建核销单，可展开查看分摊明细与删除。
 * 口径：客户以应收（借方挂账）分录为来源、供应商以应付（贷方挂账）分录为来源；单笔分摊不得超过该分录未核销余额。
 */
import { useCallback, useEffect, useMemo, useState } from "react"
import {
    Alert,
    App,
    Button,
    DatePicker,
    Drawer,
    Empty,
    Input,
    Segmented,
    Space,
    Table,
    Tabs,
    Tag,
} from "antd"
import type { TableColumnsType } from "antd"
import dayjs from "dayjs"
import { DeleteIcon, RefreshIcon, SearchIcon } from "tdesign-icons-react"

import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext"
import { useAuth } from "@/auth/AuthContext"
import {
    SettlementApi,
    type CounterpartyDto,
    type OutstandingEntryDto,
    type OutstandingListDto,
    type SaveSettlementRequest,
    type SettlementAllocationDto,
    type SettlementRecordDto,
} from "@/apis-gen"
import { apiConfig, apiErrorMessage } from "@/lib/api-client"
import { NumberField } from "@/components/fields/number-field"
import { PageHeader } from "@/components/page/page-header"

const fmtDate = (d?: Date | string | null) => (d ? new Date(d).toISOString().substring(0, 10) : "")

export default function SettlementPage() {
    const { message } = App.useApp()
    const { token } = useAuth()
    const accountSetId = useCurrentAccountSetId() ?? ""
    const api = useMemo(() => new SettlementApi(apiConfig(token)), [token])

    const [assistType, setAssistType] = useState<number>(1) // 1 客户 / 2 供应商
    const [counterparties, setCounterparties] = useState<CounterpartyDto[]>([])
    const [records, setRecords] = useState<SettlementRecordDto[]>([])
    const [loading, setLoading] = useState(false)
    const [error, setError] = useState<string | null>(null)

    const [drawerItem, setDrawerItem] = useState<CounterpartyDto | null>(null)
    const [outstanding, setOutstanding] = useState<OutstandingListDto | null>(null)
    const [drawerLoading, setDrawerLoading] = useState(false)
    const [amounts, setAmounts] = useState<Record<string, number | undefined>>({})
    const [settleDate, setSettleDate] = useState<dayjs.Dayjs>(dayjs())
    const [memo, setMemo] = useState("")
    const [submitting, setSubmitting] = useState(false)

    const load = useCallback(async () => {
        if (!accountSetId) return
        setLoading(true)
        setError(null)
        try {
            const [cp, rec] = await Promise.all([
                api.accountsetsAccountSetIdSettlementsCounterpartiesGet({ accountSetId, assistType }),
                api.accountsetsAccountSetIdSettlementsGet({ accountSetId }),
            ])
            setCounterparties(cp)
            setRecords(rec)
        } catch (err) {
            setError(await apiErrorMessage(err, "加载往来数据失败，请重试。"))
        } finally {
            setLoading(false)
        }
    }, [accountSetId, api, assistType])

    useEffect(() => {
        void load()
    }, [load])

    async function openItem(item: CounterpartyDto) {
        setDrawerItem(item)
        setAmounts({})
        setMemo("")
        setSettleDate(dayjs())
        setDrawerLoading(true)
        setOutstanding(null)
        try {
            const list = await api.accountsetsAccountSetIdSettlementsOutstandingGet({
                accountSetId,
                assistType,
                assistItemId: item.id,
            })
            setOutstanding(list)
        } catch (err) {
            message.error(await apiErrorMessage(err, "加载未核销分录失败。"))
        } finally {
            setDrawerLoading(false)
        }
    }

    async function submitSettlement() {
        if (!drawerItem) return
        const allocations = Object.entries(amounts)
            .filter(([, v]) => Number(v) > 0)
            .map(([entryId, v]) => ({ voucherEntryId: entryId, amount: Number(v) }))
        if (allocations.length === 0) {
            message.warning("请至少为一条分录填写核销金额。")
            return
        }
        const request: SaveSettlementRequest = {
            assistType,
            assistItemId: drawerItem.id,
            date: new Date(settleDate.format("YYYY-MM-DD")),
            memo: memo.trim() || null,
            allocations,
        }
        setSubmitting(true)
        try {
            const record = await api.accountsetsAccountSetIdSettlementsPost({ accountSetId, saveSettlementRequest: request })
            message.success(`已核销 ${record.totalAmount?.toFixed(2)} 元`)
            setDrawerItem(null)
            await load()
        } catch (err) {
            message.error(await apiErrorMessage(err, "核销失败，请重试。"))
        } finally {
            setSubmitting(false)
        }
    }

    async function deleteRecord(record: SettlementRecordDto) {
        if (!record.id) return
        try {
            await api.accountsetsAccountSetIdSettlementsSettlementIdDelete({ accountSetId, settlementId: record.id })
            message.success("已删除核销单")
            await load()
        } catch (err) {
            message.error(await apiErrorMessage(err, "删除失败，请重试。"))
        }
    }

    const cpColumns: TableColumnsType<CounterpartyDto> = [
        { title: "编码", dataIndex: "code", width: 140 },
        { title: "名称", dataIndex: "name" },
        {
            title: assistType === 1 ? "未核销应收" : "未核销应付",
            dataIndex: "unsettledAmount",
            width: 160,
            align: "right",
            render: (v: number) => (v ?? 0).toFixed(2),
        },
        {
            title: "操作", fixed: "right",
            width: 120,
            render: (_, r) => <Button type="link" size="small" icon={<SearchIcon />} onClick={() => void openItem(r)}>核销</Button>,
        },
    ]

    const recColumns: TableColumnsType<SettlementRecordDto> = [
        { title: "日期", dataIndex: "date", width: 120, render: (d: Date) => fmtDate(d) },
        { title: "维度", dataIndex: "assistTypeText", width: 90 },
        { title: "往来单位", width: 200, render: (_, r) => `${r.assistItemCode} ${r.assistItemName}` },
        { title: "备注", dataIndex: "memo", render: (m: string) => m || "—" },
        { title: "核销金额", dataIndex: "totalAmount", width: 140, align: "right", render: (v: number) => (v ?? 0).toFixed(2) },
        { title: "分摊分录数", width: 110, align: "right", render: (_, r) => (r.allocations ?? []).length },
        {
            title: "操作", fixed: "right",
            width: 90,
            render: (_, r) => <Button type="text" danger title="删除" icon={<DeleteIcon />} onClick={() => void deleteRecord(r)} />,
        },
    ]

    const outstandingColumns: TableColumnsType<OutstandingEntryDto> = [
        { title: "凭证", dataIndex: "voucherLabel", width: 90 },
        { title: "日期", dataIndex: "date", width: 110, render: (d: Date) => fmtDate(d) },
        { title: "摘要", dataIndex: "summary", ellipsis: true },
        { title: "科目", width: 160, render: (_, r) => `${r.accountCode} ${r.accountName}` },
        { title: "原始", dataIndex: "grossAmount", width: 100, align: "right", render: (v: number) => (v ?? 0).toFixed(2) },
        { title: "已核销", dataIndex: "settledAmount", width: 100, align: "right", render: (v: number) => (v ?? 0).toFixed(2) },
        {
            title: "未核销",
            dataIndex: "unsettledAmount",
            width: 110,
            align: "right",
            render: (v: number) => <span className="font-medium">{(v ?? 0).toFixed(2)}</span>,
        },
        {
            title: "本次核销",
            width: 140,
            render: (_, r) => {
                const eid = r.voucherEntryId ?? ""
                const left = r.unsettledAmount ?? 0
                if (left <= 0) return <span className="text-[12px] text-(--muted-foreground)">已清</span>
                return (
                    <NumberField
                        value={amounts[eid]}
                        min={0}
                        max={left}
                        precision={2}
                        placeholder="0.00"
                        onChange={(v) => setAmounts((prev) => ({ ...prev, [eid]: v }))}
                    />
                )
            },
        },
    ]

    const selectedTotal = Object.values(amounts).reduce<number>((s, v) => s + (Number(v) || 0), 0)

    return (
        <div className="flex flex-col gap-4">
            <PageHeader
                actions={
                    <Space>
                        <Segmented
                            value={assistType}
                            onChange={(v) => setAssistType(Number(v))}
                            options={[
                                { label: "客户（应收）", value: 1 },
                                { label: "供应商（应付）", value: 2 },
                            ]}
                        />
                        <Button icon={<RefreshIcon />} loading={loading} onClick={() => void load()}>刷新</Button>
                    </Space>
                }
            />

            {error && <Alert type="error" showIcon message={error} />}

            <Tabs
                items={[
                    {
                        key: "cp",
                        label: "未核销往来",
                        children: (
                            <Table<CounterpartyDto>
                                rowKey={(r) => r.id ?? ""}
                                loading={loading}
                                columns={cpColumns}
                                dataSource={counterparties}
                                pagination={{ pageSize: 20, showSizeChanger: true }}
                                locale={{ emptyText: <Empty description={`暂无${assistType === 1 ? "应收" : "应付"}未核销往来`} /> }}
                            />
                        ),
                    },
                    {
                        key: "rec",
                        label: "核销记录",
                        children: (
                            <Table<SettlementRecordDto>
                                rowKey={(r) => r.id ?? ""}
                                loading={loading}
                                columns={recColumns}
                                dataSource={records}
                                scroll={{ x: 900 }}
                                pagination={{ pageSize: 20, showSizeChanger: true }}
                                expandable={{
                                    expandedRowRender: (r) => (
                                        <Table<SettlementAllocationDto>
                                            rowKey={(a) => a.id ?? ""}
                                            size="small"
                                            pagination={false}
                                            dataSource={r.allocations ?? []}
                                            columns={[
                                                { title: "凭证", dataIndex: "voucherLabel", width: 120 },
                                                { title: "日期", dataIndex: "date", width: 120, render: (d: Date) => fmtDate(d) },
                                                { title: "摘要", dataIndex: "summary" },
                                                { title: "分摊金额", dataIndex: "amount", width: 140, align: "right", render: (v: number) => (v ?? 0).toFixed(2) },
                                            ]}
                                        />
                                    ),
                                }}
                                locale={{ emptyText: <Empty description="暂无核销记录" /> }}
                            />
                        ),
                    },
                ]}
            />

            <Drawer
                open={!!drawerItem}
                width={860}
                title={drawerItem ? `核销 · ${drawerItem.code} ${drawerItem.name}` : ""}
                onClose={() => setDrawerItem(null)}
                footer={
                    <div className="flex items-center justify-between">
                        <span className="text-[12.5px] text-(--muted-foreground)">本次核销合计：<b className="text-(--foreground)">{selectedTotal.toFixed(2)}</b></span>
                        <Space>
                            <Button onClick={() => setDrawerItem(null)}>取消</Button>
                            <Button type="primary" loading={submitting} disabled={selectedTotal <= 0} onClick={() => void submitSettlement()}>
                                生成核销单
                            </Button>
                        </Space>
                    </div>
                }
            >
                <div className="mb-3 flex items-center gap-3">
                    <span className="text-[12.5px] text-(--muted-foreground)">核销日期</span>
                    <DatePicker value={settleDate} onChange={(d) => d && setSettleDate(d)} />
                    <Input className="flex-1" placeholder="备注（可选）" maxLength={200} value={memo} onChange={(e) => setMemo(e.target.value)} />
                    {outstanding && <Tag>{assistType === 1 ? "未核销合计" : "未核销合计"} {(outstanding.totalUnsettled ?? 0).toFixed(2)}</Tag>}
                </div>
                <Table<OutstandingEntryDto>
                    rowKey={(r) => r.voucherEntryId ?? ""}
                    loading={drawerLoading}
                    size="small"
                    columns={outstandingColumns}
                    dataSource={(outstanding?.entries ?? []).filter((e) => (e.unsettledAmount ?? 0) > 0)}
                    pagination={false}
                    locale={{ emptyText: <Empty description="该单位暂无未核销分录" /> }}
                />
            </Drawer>
        </div>
    )
}
