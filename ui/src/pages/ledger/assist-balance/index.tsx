import { useEffect, useMemo, useRef, useState } from "react"

import { Alert, Button, Checkbox, Select, type TableColumnGroupType, type TableColumnsType, type TableColumnType } from "antd"
import { SearchIcon } from "tdesign-icons-react"

import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext"
import { useAuth } from "@/auth/AuthContext"
import {
    AssistItemsApi,
    type AssistBalanceColumnDto,
    type AssistBalanceViewRowDto,
    type AssistBalanceCellDto,
    LedgersApi,
    type LedgerAssistCategoryDto,
    type LedgerAssistItemDto,
} from "@/apis-gen"
import { apiConfig, apiErrorMessage } from "@/lib/api-client"
import { fmtAmount } from "@/lib/format"
import { AMOUNT_COL } from "@/components/page/styles"
import { LedgerTable } from "@/components/ledger/LedgerTable"
import { LedgerPageShell } from "@/components/ledger/LedgerPageShell"
import { LedgerQueryPanel, type LedgerField } from "@/components/ledger/LedgerQueryPanel"
import { LedgerPrintButton, LedgerExportButton } from "@/components/ledger/LedgerExportButton"
import { asDate, type LedgerConditions } from "@/components/ledger/types"
import { useLedgerQuery } from "@/components/ledger/useLedgerQuery"

/** 余额表一行按视图列的下标取单元格，附加稳定行键。 */
type BalanceRow = AssistBalanceViewRowDto & { rowKey: string }

const FIELDS: readonly LedgerField[] = ["date", "accountRange", "assistItem"]
const SWITCHES = ["hideZeroBalance", "hideNoActivity", "includeIdleAccounts"] as const

const INITIAL: LedgerConditions = {}
const quantityFormat = new Intl.NumberFormat("zh-CN", { maximumFractionDigits: 8 })

/** 后端把 assistType 作为必填参数，未选类别时不发请求。 */
const canQuery = (conditions: LedgerConditions) => Boolean(conditions.assistType)

function leaf(column: AssistBalanceColumnDto, index: number): TableColumnType<BalanceRow> {
    const isQuantity = column.group === "数量" || column.subGroup === "数量"
    const renderCell = (cell: AssistBalanceCellDto | undefined) => {
        const amount = cell?.amount
        if (amount == null) return cell?.text ?? ""
        return isQuantity ? (amount ? quantityFormat.format(amount) : "") : fmtAmount(amount)
    }

    return {
        key: `leaf-${index}`,
        title: column.title,
        render: (_, row) => renderCell(row.cells?.[index]),
        ...(column.isNumeric ? AMOUNT_COL : {}),
    }
}

/**
 * 把后端视图列组装成最多三级的表头：分组 → 子分组 → 明细。
 * 单元格按其在扁平列数组里的下标对齐，因此叶子用闭包记住 index。
 */
function buildColumns(columns: AssistBalanceColumnDto[]): TableColumnsType<BalanceRow> {
    const result: TableColumnsType<BalanceRow> = []
    let currentGroup: TableColumnGroupType<BalanceRow> | null = null
    let currentSub: TableColumnGroupType<BalanceRow> | null = null

    columns.forEach((col, index) => {
        const group = col.group
        const subGroup = col.subGroup
        if (!group) {
            currentGroup = null
            currentSub = null
            result.push(leaf(col, index))
            return
        }
        if (currentGroup?.title !== group) {
            currentGroup = { key: `group-${index}`, title: group, children: [] }
            result.push(currentGroup)
            currentSub = null
        }
        if (!subGroup) {
            currentSub = null
            currentGroup.children.push(leaf(col, index))
            return
        }
        if (currentSub?.title !== subGroup) {
            currentSub = { key: `${currentGroup.key}-${subGroup}`, title: subGroup, children: [] }
            currentGroup.children.push(currentSub)
        }
        currentSub.children.push(leaf(col, index))
    })
    return result
}

function AssistBalanceContent({ accountSetId, token }: { accountSetId: string; token?: string | null }) {
    const query = useLedgerQuery({
        accountSetId,
        token,
        initial: INITIAL,
        canQuery,
        fallbackError: "加载核算项目余额表失败，请重试。",
        fetch: ({ accountSetId: id, conditions }) =>
            new LedgersApi(apiConfig(token)).accountsetsAccountSetIdLedgersAssistBalanceGet({
                accountSetId: id,
                assistType: conditions.assistType?.toString(),
                startDate: asDate(conditions.startDate),
                endDate: asDate(conditions.endDate),
                accountFrom: conditions.accountFrom,
                accountTo: conditions.accountTo,
                assistItemId: conditions.assistItemId,
                showAccount: conditions.showAccount ?? false,
                // 「科目横向展示」仅在开启「显示科目」时生效。
                showAccountHorizontal: Boolean(conditions.showAccount) && Boolean(conditions.showAccountHorizontal),
                showQtyAmount: conditions.showQtyAmount,
                hideZeroBalance: conditions.hideZeroBalance,
                hideNoActivity: conditions.hideNoActivity,
                includeIdleAccounts: conditions.includeIdleAccounts,
                showYearToDate: conditions.showYearToDate,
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

    // 档案跟随草稿类别，供「核算项目」下拉候选；失败只影响档案筛选，仍可按全部档案查。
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

    const view = query.data?.view
    const columns = useMemo(() => buildColumns(view?.columns ?? []), [view?.columns])
    const rows = useMemo<BalanceRow[]>(
        () => (view?.rows ?? []).map((row, index) => ({ ...row, rowKey: String(index) })),
        [view?.rows],
    )

    const categoryOptions = useMemo(
        () => (categories ?? []).flatMap(({ type, name }) => (type == null ? [] : [{ value: type, label: name }])),
        [categories],
    )
    const hasCategory = categoryOptions.length > 0

    const reset = () => {
        query.reset()
        // 重置回到默认展示设置 + 第一个类别，而不是清空必填类别。
        const first = categories?.[0]?.type
        if (first !== undefined) patch({ assistType: first, assistItemId: undefined }, true)
    }

    const busy = query.loading
    const display = query.committed
    const displayDisabled = busy || !display.assistType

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
                        <div className="flex flex-wrap items-center gap-x-3 gap-y-2">
                            <Checkbox checked={Boolean(display.showAccount)} disabled={displayDisabled}
                                onChange={(event) => query.patchCommitted(event.target.checked
                                    ? { showAccount: true } : { showAccount: false, showAccountHorizontal: false })}>
                                显示科目
                            </Checkbox>
                            <Checkbox checked={Boolean(display.showAccountHorizontal)} disabled={displayDisabled || !display.showAccount}
                                onChange={(event) => query.patchCommitted({ showAccountHorizontal: event.target.checked })}>
                                科目横向展示
                            </Checkbox>
                            <Checkbox checked={Boolean(display.showQtyAmount)} disabled={displayDisabled}
                                onChange={(event) => query.patchCommitted({ showQtyAmount: event.target.checked })}>
                                显示数量金额
                            </Checkbox>
                            <Checkbox checked={Boolean(display.showYearToDate)} disabled={displayDisabled}
                                onChange={(event) => query.patchCommitted({ showYearToDate: event.target.checked })}>
                                显示本年累计
                            </Checkbox>
                            {!busy && view && !categoryError && (
                                <>
                                    <LedgerPrintButton kind="assist-balance" accountSetId={accountSetId} token={token} conditions={display} />
                                    <LedgerExportButton kind="assist-balance" accountSetId={accountSetId} token={token} conditions={display} />
                                </>
                            )}
                        </div>
                    }
                    disabled={!accountSetId || !hasCategory}
                />
            }
            meta={query.meta}
        >
            {!accountSetId ? (
                <span className="py-4 text-muted-foreground">请先选择账套。</span>
            ) : categoryLoading ? (
                <LedgerTable<BalanceRow> columns={columns} data={[]} loading rowKey={(row) => row.rowKey} />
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
                        <Alert type="error" showIcon title={query.error}
                            action={<Button size="small" disabled={busy} onClick={query.reload}>重试</Button>} />
                    ) : !busy && query.data && !view ? (
                        <Alert type="error" showIcon title="服务未返回余额表视图。"
                            action={<Button size="small" onClick={query.reload}>重试</Button>} />
                    ) : (
                        <LedgerTable<BalanceRow>
                            columns={columns}
                            data={busy ? [] : rows}
                            loading={busy}
                            rowKey={(row) => row.rowKey}
                            rowClassName={(row) => (row.isTotal ? "font-semibold" : undefined)}
                            emptyText="当前查询条件下暂无核算项目余额。"
                        />
                    )}
                </>
            )}
        </LedgerPageShell>
    )
}

export default function AssistBalancePage() {
    const { token } = useAuth()
    const accountSetId = useCurrentAccountSetId() ?? ""
    // 按账套重建内层组件，切账套时草稿、类别、档案等状态一并归零（科目隔离）。
    return <AssistBalanceContent key={accountSetId} accountSetId={accountSetId} token={token} />
}
