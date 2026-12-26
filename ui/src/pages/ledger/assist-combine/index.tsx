import { useEffect, useMemo, useRef } from "react"

import { Button, Checkbox, Select, Table } from "antd"
import type { TableColumnsType, TableColumnType } from "antd"
import { SearchIcon } from "tdesign-icons-react"

import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext"
import { useAuth } from "@/auth/AuthContext"
import { type AssistCombineRowDto, LedgersApi } from "@/apis-gen"
import { apiConfig } from "@/lib/api-client"
import { fmtAmount } from "@/lib/format"
import { AMOUNT_COL } from "@/components/page/styles"
import { LedgerTable } from "@/components/ledger/LedgerTable"
import { LedgerPageShell } from "@/components/ledger/LedgerPageShell"
import { LedgerQueryPanel, type LedgerField } from "@/components/ledger/LedgerQueryPanel"
import { LedgerPrintButton, LedgerExportButton } from "@/components/ledger/LedgerExportButton"
import {
    COMBINE_ROW_KIND,
    asDate,
    assistTypeLabel,
    type LedgerConditions,
} from "@/components/ledger/types"
import { useAssistCategories } from "@/components/ledger/useLedgerOptions"
import { useLedgerQuery } from "@/components/ledger/useLedgerQuery"

/** 组合表一行：明细行或主档案合计行，行键由前端补齐。 */
type CombineRow = AssistCombineRowDto & { rowKey: string }

type AmountKey =
    | "openingDebit"
    | "openingCredit"
    | "periodDebit"
    | "periodCredit"
    | "endingDebit"
    | "endingCredit"

type QtyKey = "openingQty" | "periodInQty" | "periodOutQty" | "endingQty"

// 主 / 次辅助类别与显示开关都平铺在期间条上（与核算项目余额表、明细账一致），浮层只留期间与科目区间。
const FIELDS: readonly LedgerField[] = ["date", "accountRange"]

/** 主、次两个类别都选定才取数，否则后端直接报「请先选择辅助核算类别」。 */
const canQuery = (conditions: LedgerConditions) =>
    Boolean(conditions.assistType && conditions.secondaryAssistType)

/** 金额叶子列：0 显示为空，其余千分位保留两位。 */
const amount = (dataIndex: AmountKey, title: string): TableColumnType<CombineRow> => ({
    title,
    dataIndex,
    render: (v) => fmtAmount(v),
    ...AMOUNT_COL,
})

/** 数量叶子列：0 留白，非 0 千分位。 */
const qtyCol = (dataIndex: QtyKey, title: string): TableColumnType<CombineRow> => ({
    title,
    dataIndex,
    render: (v) => (v ? fmtAmount(v) : ""),
    ...AMOUNT_COL,
})

/** 列顺序与原厂一致：档案四列（勾选显示科目时前面多出科目两列）+ 期初 / 本期 / 期末三组借贷；开启数量金额式再追加「数量」分组四列。 */
function buildColumns(
    showAccount: boolean | undefined,
    assistTypeText: string,
    secondaryTypeText: string,
    showQty: boolean,
): TableColumnsType<CombineRow> {
    const columns: TableColumnsType<CombineRow> = []
    if (showAccount) {
        columns.push({ title: "科目编码", dataIndex: "accountCode" }, { title: "科目名称", dataIndex: "accountName" })
    }

    columns.push(
        { title: `${assistTypeText}编码`, dataIndex: "primaryCode" },
        { title: `${assistTypeText}名称`, dataIndex: "primaryName" },
        { title: `${secondaryTypeText}编码`, dataIndex: "secondaryCode" },
        { title: `${secondaryTypeText}名称`, dataIndex: "secondaryName" },
        { key: "opening", title: "期初余额", children: [amount("openingDebit", "借方"), amount("openingCredit", "贷方")] },
        { key: "period", title: "本期发生额", children: [amount("periodDebit", "借方"), amount("periodCredit", "贷方")] },
        { key: "ending", title: "期末余额", children: [amount("endingDebit", "借方"), amount("endingCredit", "贷方")] },
    )
    if (showQty) {
        columns.push({
            key: "qty",
            title: "数量",
            children: [
                qtyCol("openingQty", "期初"),
                qtyCol("periodInQty", "收入"),
                qtyCol("periodOutQty", "发出"),
                qtyCol("endingQty", "结存"),
            ],
        })
    }
    return columns
}

export default function AssistCombinePage() {
    const { token } = useAuth()
    const accountSetId = useCurrentAccountSetId() ?? ""
    const categories = useAssistCategories(accountSetId, token)
    // 下拉只显示账套已启用的类别，标签用类别名（支持自定义类别），与余额表 / 明细账同口径。
    const categoryOptions = useMemo(
        () =>
            categories
                .filter((c) => c.isEnabled === true && c.type != null)
                .map((c) => ({ value: c.type as number, label: c.name || assistTypeLabel(c.type) })),
        [categories],
    )
    // 默认值优先挑已有档案的类别，否则交叉出来是空表。
    const typesWithItems = useMemo(
        () =>
            categories
                .filter((c) => c.isEnabled === true && (c.itemCount ?? 0) > 0)
                .map((c) => c.type as number),
        [categories],
    )

    const query = useLedgerQuery({
        accountSetId,
        token,
        canQuery,
        fallbackError: "加载核算项目组合表失败，请重试。",
        fetch: ({ accountSetId: id, conditions }) =>
            new LedgersApi(apiConfig(token)).accountsetsAccountSetIdLedgersAssistCombineGet({
                accountSetId: id,
                assistType: conditions.assistType?.toString(),
                secondaryAssistType: conditions.secondaryAssistType?.toString(),
                startDate: asDate(conditions.startDate),
                endDate: asDate(conditions.endDate),
                accountFrom: conditions.accountFrom,
                accountTo: conditions.accountTo,
                showAccount: conditions.showAccount,
                showPrimaryTotal: conditions.showPrimaryTotal,
                showQtyAmount: conditions.showQtyAmount,
            }),
    })

    const seeded = useRef(false)
    // 组合表要主、次两个类别都有值才能取数；默认取前两个「已启用且已有档案」的类别，免得打开就是一张空表。
    useEffect(() => {
        if (seeded.current || query.conditions.assistType || typesWithItems.length < 2) return
        seeded.current = true
        query.patch({ assistType: typesWithItems[0], secondaryAssistType: typesWithItems[1] }, true)
    }, [typesWithItems, query])

    const dto = query.data
    const rows = useMemo<CombineRow[]>(
        () => (dto?.rows ?? []).map((row, index) => ({ ...row, rowKey: `${row.primaryCode}-${index}` })),
        [dto?.rows],
    )
    // 未取到数据（未选类别）时也按已选类别出表头，空表照样是完整的账页版式。
    const assistTypeText = dto?.assistTypeText || assistTypeLabel(query.conditions.assistType) || "客户"
    const secondaryTypeText =
        dto?.secondaryAssistTypeText || assistTypeLabel(query.conditions.secondaryAssistType) || "项目"
    const columns = useMemo(
        () => buildColumns(dto?.showAccount, assistTypeText, secondaryTypeText, dto?.showQtyAmount ?? query.conditions.showQtyAmount ?? false),
        [dto?.showAccount, dto?.showQtyAmount, query.conditions.showQtyAmount, assistTypeText, secondaryTypeText],
    )
    const labelSpan = (dto?.showAccount ? 6 : 4) + 1

    return (
        <LedgerPageShell
            panel={
                <LedgerQueryPanel
                    value={query.conditions}
                    onChange={query.patch}
                    onQuery={query.query}
                    onCancel={query.cancel}
                    onReset={query.reset}
                    fields={FIELDS}
                    loading={query.loading}
                    quickFilters={
                        <div className="flex flex-wrap items-center gap-2">
                            <span className="text-[13px]">主辅助类别</span>
                            <Select
                                aria-label="主辅助类别"
                                className="w-[150px]"
                                placeholder="请选择"
                                disabled={!accountSetId}
                                value={query.conditions.assistType}
                                options={categoryOptions}
                                onChange={(next: number) =>
                                    query.patch({
                                        assistType: next,
                                        // 主、次撞同一个类别时清掉次类别，免得交叉出空表。
                                        secondaryAssistType:
                                            next === query.conditions.secondaryAssistType
                                                ? undefined
                                                : query.conditions.secondaryAssistType,
                                    })
                                }
                            />
                            <span className="text-[13px]">次辅助类别</span>
                            <Select
                                aria-label="次辅助类别"
                                className="w-[150px]"
                                placeholder="请选择"
                                disabled={!accountSetId}
                                value={query.conditions.secondaryAssistType}
                                options={categoryOptions.filter((o) => o.value !== query.conditions.assistType)}
                                onChange={(next: number) => query.patch({ secondaryAssistType: next })}
                            />
                            <Button
                                type="primary"
                                icon={<SearchIcon />}
                                disabled={!accountSetId || query.loading || !canQuery(query.conditions)}
                                onClick={query.query}
                            >
                                查询
                            </Button>
                        </div>
                    }
                    extra={
                        <div className="flex flex-wrap items-center gap-x-3 gap-y-2">
                            <Checkbox
                                checked={Boolean(query.committed.showAccount)}
                                disabled={!canQuery(query.committed)}
                                onChange={(e) => query.patchCommitted({ showAccount: e.target.checked })}
                            >
                                显示科目
                            </Checkbox>
                            <Checkbox
                                checked={Boolean(query.committed.showPrimaryTotal)}
                                disabled={!canQuery(query.committed)}
                                onChange={(e) => query.patchCommitted({ showPrimaryTotal: e.target.checked })}
                            >
                                显示主辅助类别合计
                            </Checkbox>
                            <Checkbox
                                checked={Boolean(query.committed.showQtyAmount)}
                                disabled={!canQuery(query.committed)}
                                onChange={(e) => query.patchCommitted({ showQtyAmount: e.target.checked })}
                            >
                                显示数量金额
                            </Checkbox>
                            {!query.loading && query.data && (
                                <>
                                    <LedgerExportButton
                                        kind="assist-combine"
                                        accountSetId={accountSetId}
                                        token={token}
                                        conditions={query.committed}
                                    />
                                    <LedgerPrintButton
                                        kind="assist-combine"
                                        accountSetId={accountSetId}
                                        token={token}
                                        conditions={query.committed}
                                    />
                                </>
                            )}
                        </div>
                    }
                    disabled={!accountSetId}
                />
            }
            meta={query.meta}
            error={query.error}
        >
            {/* 空表也出表头（与原厂一致），文案点名原因 */}
            <LedgerTable<CombineRow>
                columns={columns}
                data={rows}
                loading={query.loading}
                emptyText={
                    !accountSetId
                        ? "请先选择账套。"
                        : !canQuery(query.conditions)
                            ? "请同时选择主辅助类别与次辅助类别。"
                            : "该区间内没有同时挂上两类辅助核算的已过账分录。"
                }
                rowKey={(row) => row.rowKey}
                rowClassName={(row) =>
                    row.kind === COMBINE_ROW_KIND.primaryTotal ? "bg-muted/60 font-medium" : ""
                }
                pagination={{
                    // 非受控：传 pageSize 常量会被 antd 的 mergeProps 覆盖内部状态，切换每页条数无效。
                    defaultPageSize: 20,
                    showSizeChanger: true,
                    pageSizeOptions: [20, 50, 100],
                    showTotal: (total, range) => `显示 ${range[0]} 到 ${range[1]}，共 ${total} 条记录`,
                }}
                footer={
                    <Table.Summary.Row>
                        <Table.Summary.Cell index={0} colSpan={labelSpan} className="font-medium">
                            合计
                        </Table.Summary.Cell>
                        {(
                            [
                                ["totalOpeningDebit", dto?.totalOpeningDebit],
                                ["totalOpeningCredit", dto?.totalOpeningCredit],
                                ["totalPeriodDebit", dto?.totalPeriodDebit],
                                ["totalPeriodCredit", dto?.totalPeriodCredit],
                                ["totalEndingDebit", dto?.totalEndingDebit],
                                ["totalEndingCredit", dto?.totalEndingCredit],
                            ] as const
                        ).map(([key, value], index) => (
                            <Table.Summary.Cell
                                key={key}
                                index={labelSpan + index}
                                align="right"
                                className="tabular-nums font-medium"
                            >
                                {fmtAmount(value, true)}
                            </Table.Summary.Cell>
                        ))}
                        {/* 数量跨单位不相加，合计行数量列留白。 */}
                        {(dto?.showQtyAmount ?? query.conditions.showQtyAmount ?? false) &&
                            (["q0", "q1", "q2", "q3"] as const).map((k, i) => (
                                <Table.Summary.Cell key={k} index={labelSpan + 6 + i} />
                            ))}
                    </Table.Summary.Row>
                }
            />
        </LedgerPageShell>
    )
}
