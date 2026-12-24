import { useEffect, useMemo, useRef, useState } from "react"

import { Alert, Button, Input, Select, Tree, type TableColumnsType } from "antd"
import type { TreeDataNode } from "antd"
import { SearchIcon } from "tdesign-icons-react"

import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext"
import { useAuth } from "@/auth/AuthContext"
import {
    AssistItemsApi,
    LedgersApi,
    type LedgerAssistCategoryDto,
    type LedgerAssistItemDto,
    type SubsidiaryLedgerRowDto,
} from "@/apis-gen"
import { apiConfig, apiErrorMessage } from "@/lib/api-client"
import { fmtAmount } from "@/lib/format"
import { kindRowClass } from "@/components/ledger/format"
import { AMOUNT_COL } from "@/components/page/styles"
import { LedgerTable } from "@/components/ledger/LedgerTable"
import { LedgerPageShell } from "@/components/ledger/LedgerPageShell"
import { LedgerQueryPanel, type LedgerField } from "@/components/ledger/LedgerQueryPanel"
import { LedgerPrintButton, LedgerExportButton } from "@/components/ledger/LedgerExportButton"
import { ROW_KIND, asDate, type LedgerConditions } from "@/components/ledger/types"
import { useLedgerQuery } from "@/components/ledger/useLedgerQuery"
import { useVoucherLookup } from "@/components/ledger/useVoucherLookup"
import { VoucherDetailSheet } from "@/components/ledger/VoucherDetailSheet"

/** 档案段内的明细账行加上稳定行键与所属科目标签。 */
type AssistRow = SubsidiaryLedgerRowDto & { rowKey: string; accountLabel: string }

/** 快速切换候选：同类别下档案编码唯一，按编码去重。 */
interface ItemCandidate {
    code: string
    name: string
}

const FIELDS: readonly LedgerField[] = ["date", "accountRange", "summary", "assistItem"]
const SWITCHES = ["showCounterAccount", "showQtyAmount", "hideZeroBalance", "hideNoActivity"] as const

/** 进入页面时的条件：对方科目默认关闭，重置也回到这一组。 */
const INITIAL: LedgerConditions = { showCounterAccount: false }

/** 后端把 assistType 作为必填参数，未选类别时不发请求。 */
const canQuery = (conditions: LedgerConditions) => Boolean(conditions.assistType)

function fmtQty(value?: number): string {
    if (value == null || value === 0) return value === 0 ? "0" : ""
    return String(Number(value.toFixed(4)))
}

function buildColumns(showCounterAccount: boolean, showQty = false): TableColumnsType<AssistRow> {
    const base: TableColumnsType<AssistRow> = [
        { title: "日期", dataIndex: "date" },
        { title: "凭证字号", dataIndex: "voucherNo" },
        // 每行显示自己所属的科目编码与名称
        { title: "科目", dataIndex: "accountLabel", width: "180px" },
        { title: "摘要", dataIndex: "summary" },
        ...(showCounterAccount ? [{ title: "对方科目", dataIndex: "counterAccount" }] : []),
    ]
    if (!showQty) {
        return [
            ...base,
            { title: "借方", dataIndex: "debit", render: (v) => fmtAmount(v), ...AMOUNT_COL },
            { title: "贷方", dataIndex: "credit", render: (v) => fmtAmount(v), ...AMOUNT_COL },
            { title: "方向", dataIndex: "direction" },
            { title: "余额", dataIndex: "balance", render: (v) => fmtAmount(v), ...AMOUNT_COL },
        ]
    }
    // 数量金额式：借 / 贷 / 结存各带 数量·单价·金额。
    return [
        ...base,
        { title: "借方数量", dataIndex: "debitQty", render: (v) => fmtQty(v), width: 88, ...AMOUNT_COL },
        { title: "借方单价", dataIndex: "debitPrice", render: (v) => fmtAmount(v), width: 96, ...AMOUNT_COL },
        { title: "借方金额", dataIndex: "debit", render: (v) => fmtAmount(v), ...AMOUNT_COL },
        { title: "贷方数量", dataIndex: "creditQty", render: (v) => fmtQty(v), width: 88, ...AMOUNT_COL },
        { title: "贷方单价", dataIndex: "creditPrice", render: (v) => fmtAmount(v), width: 96, ...AMOUNT_COL },
        { title: "贷方金额", dataIndex: "credit", render: (v) => fmtAmount(v), ...AMOUNT_COL },
        { title: "方向", dataIndex: "direction" },
        { title: "结存数量", dataIndex: "balanceQty", render: (v) => fmtQty(v), width: 88, ...AMOUNT_COL },
        { title: "结存单价", dataIndex: "balancePrice", render: (v) => fmtAmount(v), width: 96, ...AMOUNT_COL },
        { title: "结存金额", dataIndex: "balance", render: (v) => fmtAmount(v), ...AMOUNT_COL },
    ]
}

interface ItemSwitchProps {
    candidates: ItemCandidate[]
    value: string
    disabled?: boolean
    onChange: (code: string) => void
}

/** 结果内档案的快速切换栏：标题样式对齐「快速切换」科目树，仅操作已查询到的列表。 */
function ItemSwitch({ candidates, value, disabled, onChange }: ItemSwitchProps) {
    const [keyword, setKeyword] = useState("")
    const matched = useMemo(() => {
        const kw = keyword.trim()
        if (!kw) return candidates
        return candidates.filter((item) => item.code.includes(kw) || item.name.includes(kw))
    }, [candidates, keyword])
    const data: TreeDataNode[] = useMemo(
        () =>
            matched.map((item) => ({
                key: item.code,
                title: (
                    <span className="flex min-w-0 items-center gap-1.5 text-[12.5px]">
                        <span className="shrink-0 tabular-nums text-(--muted-foreground)">{item.code}</span>
                        <span className="truncate">{item.name}</span>
                    </span>
                ),
            })),
        [matched],
    )
    return (
        <div className="flex h-full flex-col border border-border bg-card">
            <div className="border-b border-border px-3 py-2 text-[13px] font-medium text-(--foreground)">快速切换</div>
            <div className="p-2">
                <Input
                    size="small"
                    allowClear
                    prefix={<SearchIcon className="text-(--muted-foreground)" />}
                    placeholder="搜索档案编码/名称"
                    value={keyword}
                    disabled={disabled}
                    onChange={(e) => setKeyword(e.target.value)}
                />
            </div>
            <div className="min-h-0 flex-1 overflow-y-auto px-1 pb-2">
                {data.length === 0 ? (
                    <div className="py-6 text-center text-[12.5px] text-(--muted-foreground)">未找到匹配档案</div>
                ) : (
                    <Tree
                        blockNode
                        treeData={data}
                        disabled={disabled}
                        selectedKeys={[value]}
                        onSelect={(_, info) => onChange(String(info.node.key))}
                    />
                )}
            </div>
        </div>
    )
}

function AssistSubsidiaryContent({ accountSetId, token }: { accountSetId: string; token?: string | null }) {
    const query = useLedgerQuery({
        accountSetId,
        token,
        initial: INITIAL,
        canQuery,
        fallbackError: "加载核算项目明细账失败，请重试。",
        fetch: ({ accountSetId: id, conditions }) =>
            new LedgersApi(apiConfig(token)).accountsetsAccountSetIdLedgersAssistSubsidiaryGet({
                accountSetId: id,
                assistType: conditions.assistType?.toString(),
                startDate: asDate(conditions.startDate),
                endDate: asDate(conditions.endDate),
                accountFrom: conditions.accountFrom,
                accountTo: conditions.accountTo,
                assistItemId: conditions.assistItemId,
                summaryKeyword: conditions.summaryKeyword,
                showCounterAccount: conditions.showCounterAccount ?? false,
                hideZeroBalance: conditions.hideZeroBalance,
                hideNoActivity: conditions.hideNoActivity,
                showQtyAmount: conditions.showQtyAmount,
            }),
    })
    const patch = query.patch
    const draftType = query.conditions.assistType

    // 启用类别（含自定义）：失败要显式报错并可重试，不能当成「没有类别」。
    const [categories, setCategories] = useState<LedgerAssistCategoryDto[] | null>(null)
    const [categoryError, setCategoryError] = useState<string | null>(null)
    const [categoryReloadKey, setCategoryReloadKey] = useState(0)
    const categoryLoading = categories === null && categoryError === null

    useEffect(() => {
        if (!accountSetId) return
        let cancelled = false
        setCategories(null)
        setCategoryError(null)
        new AssistItemsApi(apiConfig(token))
            .accountsetsAccountSetIdAssistItemsLedgerCategoriesGet({ accountSetId })
            .then((res) => {
                if (!cancelled) setCategories(res)
            })
            .catch(async (err) => {
                if (cancelled) return
                const message = await apiErrorMessage(err, "加载辅助核算类别失败，请重试。")
                if (!cancelled) setCategoryError(message)
            })
        return () => {
            cancelled = true
        }
    }, [accountSetId, token, categoryReloadKey])

    // 档案跟随草稿类别，供浮层里的「核算项目」下拉候选；失败只影响档案筛选，仍可按全类别查。
    const [items, setItems] = useState<LedgerAssistItemDto[]>([])
    const [itemsError, setItemsError] = useState<string | null>(null)
    const [itemsReloadKey, setItemsReloadKey] = useState(0)

    useEffect(() => {
        if (!accountSetId || draftType == null) {
            setItems([])
            setItemsError(null)
            return
        }
        let cancelled = false
        setItems([])
        setItemsError(null)
        new AssistItemsApi(apiConfig(token))
            .accountsetsAccountSetIdAssistItemsLedgerItemsGet({ accountSetId, type: draftType })
            .then((res) => {
                if (!cancelled) setItems(res)
            })
            .catch(async (err) => {
                if (cancelled) return
                const message = await apiErrorMessage(err, "加载核算项目档案失败，可按全部档案查询。")
                if (!cancelled) setItemsError(message)
            })
        return () => {
            cancelled = true
        }
    }, [accountSetId, token, draftType, itemsReloadKey])

    const seeded = useRef(false)
    // 类别加载成功后自动选中第一个并立即查询，只补一次。
    useEffect(() => {
        const first = categories?.[0]?.type
        if (seeded.current || first == null) return
        if (draftType != null) {
            seeded.current = true
            return
        }
        seeded.current = true
        patch({ assistType: first }, true)
    }, [categories, draftType, patch])

    const lookup = useVoucherLookup(accountSetId, token)
    const [voucherId, setVoucherId] = useState<string | null>(null)

    // 列与导出/打印一律按已提交条件，草稿上的开关不影响当前表体。
    const showCounterAccount = query.committed.showCounterAccount ?? false
    const showQty = query.committed.showQtyAmount ?? false
    const columns = useMemo(() => buildColumns(showCounterAccount, showQty), [showCounterAccount, showQty])
    const accounts = query.data?.accounts

    // 候选档案来自已查询成功的结果：按科目再按档案，编码同类别唯一，跨科目按编码去重。
    const candidates = useMemo(() => {
        const seen = new Map<string, string>()
        for (const account of accounts ?? []) {
            for (const item of account.items ?? []) {
                if (!seen.has(item.code)) seen.set(item.code, item.name)
            }
        }
        return [...seen].map(([code, name]) => ({ code, name }))
    }, [accounts])

    const committedType = query.committed.assistType
    const [selection, setSelection] = useState<{ type?: number; code: string }>()
    const selectedCode = selection?.type === committedType ? selection?.code : undefined
    const selected = candidates.find((item) => item.code === selectedCode) ?? candidates[0]
    const selectItem = (code: string) => setSelection({ type: committedType, code })

    // 当前档案跨科目的服务端明细行合并进单个表，保持各科目分段内的原始行序与合计行。
    const rows = useMemo<AssistRow[]>(() => {
        if (!selected) return []
        const result: AssistRow[] = []
        for (const account of accounts ?? []) {
            const accountLabel = `${account.code} ${account.name}`
            for (const item of account.items ?? []) {
                if (item.code !== selected.code) continue
                const itemRows = item.rows ?? []
                itemRows.forEach((row, index) => {
                    result.push({ ...row, accountLabel, rowKey: `${account.code}-${item.code}-${index}` })
                })
            }
        }
        return result
    }, [accounts, selected])

    const categoryOptions = useMemo(
        () => (categories ?? []).flatMap(({ type, name }) => type == null ? [] : [{ value: type, label: name }]),
        [categories],
    )
    const hasCategory = categoryOptions.length > 0

    const reset = () => {
        query.reset()
        // 重置回到默认期间 + 第一个类别，而不是把必填的类别清空。
        const first = categories?.[0]?.type
        if (first !== undefined) patch({ assistType: first, assistItemId: undefined }, true)
    }

    const busy = query.loading

    return (
        <LedgerPageShell
            panel={
                <LedgerQueryPanel
                    value={query.conditions}
                    onChange={patch}
                    onQuery={query.query}
                    onCancel={query.cancel}
                    onReset={reset}
                    fields={FIELDS}
                    switches={SWITCHES}
                    assistItems={items}
                    loading={busy}
                    quickFilters={
                        <div className="flex flex-wrap items-center gap-2">
                            <span className="text-[13px]">辅助核算类别</span>
                            <Select
                                aria-label="辅助核算类别"
                                className="w-[168px]"
                                placeholder={categoryLoading ? "类别加载中…" : "辅助核算类别"}
                                disabled={!accountSetId || categoryLoading || categoryError !== null || !hasCategory}
                                loading={categoryLoading}
                                value={draftType ?? undefined}
                                options={categoryOptions}
                                onChange={(next: number) => patch({ assistType: next, assistItemId: undefined })}
                            />
                            <Button
                                type="primary"
                                icon={<SearchIcon />}
                                disabled={!accountSetId || busy || draftType == null}
                                onClick={query.query}
                            >
                                查询
                            </Button>
                        </div>
                    }
                    extra={
                        !busy && query.data && !categoryError ? <>
                            <LedgerExportButton
                                kind="assist-subsidiary"
                                accountSetId={accountSetId}
                                token={token}
                                conditions={query.committed}
                            />
                            <LedgerPrintButton
                                kind="assist-subsidiary"
                                accountSetId={accountSetId}
                                token={token}
                                conditions={query.committed}
                            />
                        </> : null
                    }
                    disabled={!accountSetId || !hasCategory}
                />
            }
            meta={query.meta}
            side={
                // 多个候选档案才出右侧快速切换；只操作已查询成功的列表，不发请求。
                !busy && query.data && candidates.length > 1 ? (
                    <ItemSwitch
                        key={committedType}
                        candidates={candidates}
                        value={selected?.code ?? ""}
                        onChange={selectItem}
                    />
                ) : null
            }
        >
            {!accountSetId ? (
                <span className="py-4 text-muted-foreground">请先选择账套。</span>
            ) : categoryLoading ? (
                <LedgerTable<AssistRow> columns={columns} data={[]} loading rowKey={(row) => row.rowKey} />
            ) : categoryError ? (
                <Alert
                    type="error"
                    showIcon
                    title={categoryError}
                    action={
                        <Button size="small" onClick={() => setCategoryReloadKey((key) => key + 1)}>
                            重试
                        </Button>
                    }
                />
            ) : !hasCategory ? (
                <span className="py-4 text-muted-foreground">当前账套未启用任何辅助核算类别，请先在辅助核算设置中启用。</span>
            ) : (
                <>
                    {itemsError && (
                        <Alert
                            type="warning"
                            showIcon
                            title={itemsError}
                            action={
                                <Button size="small" onClick={() => setItemsReloadKey((key) => key + 1)}>
                                    重试
                                </Button>
                            }
                        />
                    )}
                    {query.error ? (
                        <Alert
                            type="error"
                            showIcon
                            title={query.error}
                            action={
                                <Button size="small" disabled={busy} onClick={query.reload}>
                                    重试
                                </Button>
                            }
                        />
                    ) : busy ? (
                        // 查询中用带 loading 的空表遮住上一次结果，避免新旧类别混在一屏。
                        <LedgerTable<AssistRow> columns={columns} data={[]} loading rowKey={(row) => row.rowKey} />
                    ) : !selected ? (
                        // 空数据也渲染表头与页脚，仅表体提示
                        <LedgerTable<AssistRow>
                            columns={columns}
                            data={[]}
                            emptyText="当前查询条件下暂无核算项目明细。"
                            rowKey={(row) => row.rowKey}
                        />
                    ) : (
                        <>
                            <h2 className="text-[13px] font-semibold">
                                {query.data?.assistTypeText ? `${query.data.assistTypeText}：` : ""}
                                {selected.code} {selected.name}
                            </h2>
                            {candidates.length > 1 && (
                                // 窄屏用内联 Select 切换；宽屏走右侧 side 栏（shell 仅在 xl 显示）。
                                <div className="flex items-center gap-2 xl:hidden">
                                    <span className="shrink-0 text-[13px] text-(--muted-foreground)">快速切换</span>
                                    <Select
                                        aria-label="快速切换核算项目"
                                        className="w-full max-w-[280px]"
                                        showSearch
                                        optionFilterProp="label"
                                        value={selected.code}
                                        options={candidates.map((item) => ({
                                            value: item.code,
                                            label: `${item.code} ${item.name}`,
                                        }))}
                                        onChange={selectItem}
                                    />
                                </div>
                            )}
                            <LedgerTable
                                columns={columns}
                                data={rows}
                                rowKey={(row) => row.rowKey}
                                rowClassName={(row) => kindRowClass(row.kind)}
                                onRowClick={(row) => {
                                    if (row.kind !== ROW_KIND.entry || !row.voucherNo) return
                                    const id = lookup.resolveId(row.date, row.voucherNo)
                                    if (id) setVoucherId(id)
                                }}
                            />
                        </>
                    )}
                </>
            )}

            <VoucherDetailSheet
                accountSetId={accountSetId}
                token={token}
                voucherId={voucherId}
                onOpenChange={(open) => {
                    if (!open) setVoucherId(null)
                }}
            />
        </LedgerPageShell>
    )
}

export default function AssistSubsidiaryPage() {
    const { token } = useAuth()
    const accountSetId = useCurrentAccountSetId() ?? ""
    // 按账套重建内层组件，切账套时草稿、类别、档案等状态一并归零。
    return <AssistSubsidiaryContent key={accountSetId} accountSetId={accountSetId} token={token} />
}
