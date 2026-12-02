import { useEffect, useMemo, useState } from "react"

import type { TableColumnsType } from "antd"
import { useSearchParams } from "react-router"

import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext"
import { useAuth } from "@/auth/AuthContext"
import {
    type AccountDto,
    LedgersApi,
    type MultiColumnHeaderDto,
} from "@/apis-gen"
import { apiConfig } from "@/lib/api-client"
import { fmtAmount } from "@/lib/format"
import { kindRowClass } from "@/components/ledger/format"
import { AMOUNT_COL } from "@/components/page/styles"
import { LedgerSection, LedgerTable } from "@/components/ledger/LedgerTable"
import { LedgerPageShell } from "@/components/ledger/LedgerPageShell"
import { LedgerQueryPanel, type LedgerField } from "@/components/ledger/LedgerQueryPanel"
import { LedgerPrintButton, LedgerExportButton } from "@/components/ledger/LedgerExportButton"
import { ROW_KIND, asDate, type LedgerConditions } from "@/components/ledger/types"
import { useLedgerQuery } from "@/components/ledger/useLedgerQuery"
import { useAccounts } from "@/components/ledger/useLedgerOptions"
import { useVoucherLookup } from "@/components/ledger/useVoucherLookup"
import { VoucherDetailSheet } from "@/components/ledger/VoucherDetailSheet"

/** 无栏目数据时的列骨架占位，避免每次渲染都重建列定义。 */
const EMPTY_COLUMNS: MultiColumnHeaderDto[] = []

/** 多栏账行：借方/贷方是本科目发生额，栏目金额与 columns 同序（带符号，红字为负）。 */
type MultiRow = {
    rowKey: string
    kind?: number
    date?: string | null
    voucherNo?: string | null
    summary: string
    debit?: number | null
    credit?: number | null
    direction?: string | null
    balance?: number | null
    amounts: number[]
}

const FIELDS: readonly LedgerField[] = ["account", "date", "summary"]

/**
 * 列序与主流代账软件多栏账一致：日期 / 凭证字号 / 摘要 / 借方 / 贷方 / 方向 / 余额，
 * 最后是按「借方／贷方」分组的各明细栏目，每栏只出一列带符号金额。
 */
function buildColumns(groupTitle: string, columns: MultiColumnHeaderDto[]): TableColumnsType<MultiRow> {
    const amount = (index: number) => (_: unknown, row: MultiRow) => fmtAmount(row.amounts[index])
    return [
        { title: "日期", dataIndex: "date" },
        { title: "凭证字号", dataIndex: "voucherNo" },
        { title: "摘要", dataIndex: "summary" },
        { title: "借方", dataIndex: "debit", render: (v) => fmtAmount(v), ...AMOUNT_COL },
        { title: "贷方", dataIndex: "credit", render: (v) => fmtAmount(v), ...AMOUNT_COL },
        { title: "方向", dataIndex: "direction" },
        { title: "余额", dataIndex: "balance", render: (v) => fmtAmount(v), ...AMOUNT_COL },
        ...(columns.length === 0
            ? []
            : [
                  {
                      key: "columns",
                      title: groupTitle,
                      children: columns.map((col, index) => ({
                          key: `col${index}`,
                          title: `${col.code} ${col.name}`,
                          render: amount(index),
                          ...AMOUNT_COL,
                      })),
                  },
              ]),
    ]
}

function MultiColumnLedger({
    initial,
    accounts,
}: {
    initial: LedgerConditions
    accounts: AccountDto[]
}) {
    const { token } = useAuth()
    const accountSetId = useCurrentAccountSetId() ?? ""

    const query = useLedgerQuery({
        accountSetId,
        token,
        initial,
        fallbackError: "加载多栏账失败，请重试。",
        fetch: ({ accountSetId: id, conditions }) =>
            new LedgersApi(apiConfig(token)).accountsetsAccountSetIdLedgersMultiColumnGet({
                accountSetId: id,
                accountId: conditions.accountId,
                startDate: asDate(conditions.startDate),
                endDate: asDate(conditions.endDate),
                summaryKeyword: conditions.summaryKeyword,
            }),
    })

    const lookup = useVoucherLookup(accountSetId, token)
    const [voucherId, setVoucherId] = useState<string | null>(null)

    const dto = query.data
    // 面板未选科目时，标题取后端返回的默认科目，与实际账页一致
    const selectedAccount =
        accounts.find((account) => account.id === query.conditions.accountId)
        ?? (dto ? accounts.find((account) => account.code === dto.code) : undefined)

    // 未选科目时后端给的是默认科目（本年有发生额的第一个费用类上级科目），把它的编码回填到查询条件，
    // 让科目选择器与标题和实际账页一致；用户已自行选择的科目不受影响。
    const defaultCode = dto?.code
    const patch = query.patch
    const committedAccountId = query.committed.accountId
    useEffect(() => {
        if (!defaultCode || committedAccountId) return
        const id = accounts.find((account) => account.code === defaultCode)?.id
        if (id) patch({ accountId: id })
    }, [defaultCode, committedAccountId, accounts, patch])

    // 空数组取模块级常量，保证列定义的 memo 依赖在数据未就绪时也是稳定引用。
    const columns = dto?.columns ?? EMPTY_COLUMNS
    const groupTitle = dto?.columnDirection ?? "借方"
    const tableColumns = useMemo(() => buildColumns(groupTitle, columns), [groupTitle, columns])

    const rows: MultiRow[] = (dto?.rows ?? []).map((row, index) => ({
        rowKey: `${index}`,
        kind: row.kind,
        date: row.date,
        voucherNo: row.voucherNo,
        summary: row.summary,
        debit: row.debit,
        credit: row.credit,
        direction: row.direction,
        balance: row.balance,
        // 越界当 0，与后端导出保持一致。
        amounts: columns.map((_, i) => row.amounts?.[i] ?? 0),
    }))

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
                    accounts={accounts}
                    caption={selectedAccount ? `科目：${selectedAccount.code} ${selectedAccount.name}` : "科目：未选择"}
                    loading={query.loading}
                    extra={
                        <>
                            <LedgerExportButton
                                kind="multi-column"
                                accountSetId={accountSetId}
                                token={token}
                                conditions={query.committed}
                            />
                            <LedgerPrintButton
                                kind="multi-column"
                                accountSetId={accountSetId}
                                token={token}
                                conditions={query.committed}
                            />
                        </>
                    }
                    disabled={!accountSetId}
                />
            }
            meta={query.meta}
            error={query.error}
        >
            {!accountSetId ? (
                <span className="py-4 text-muted-foreground">请先选择账套。</span>
            ) : !dto && !query.loading ? (
                // 未选科目也渲染表头与页脚
                <LedgerTable<MultiRow>
                    columns={buildColumns("借方", [])}
                    data={[]}
                    emptyText="暂无数据。"
                    rowKey={(row) => row.rowKey}
                />
            ) : dto ? (
                <LedgerSection
                    heading={
                        <span>
                            {dto.code} {dto.name}
                        </span>
                    }
                >
                    <LedgerTable
                        columns={tableColumns}
                        data={rows}
                        loading={query.loading}
                        emptyText="本科目该期间无发生额。"
                        rowKey={(row) => row.rowKey}
                        rowClassName={(row) => kindRowClass(row.kind)}
                        onRowClick={(row) => {
                            if (row.kind !== ROW_KIND.entry || !row.voucherNo) return
                            const id = lookup.resolveId(row.date, row.voucherNo)
                            if (id) setVoucherId(id)
                        }}
                    />
                </LedgerSection>
            ) : null}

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

export default function MultiColumnPage() {
    const [params] = useSearchParams()
    const accountSetId = useCurrentAccountSetId() ?? ""
    const { token } = useAuth()
    const accounts = useAccounts(accountSetId, token)

    // 从 URL 预置科目：按编码在科目表里解析出 id 作为初始条件。
    const code = params.get("account")
    const accountId = code ? accounts.find((a) => a.code === code)?.id : undefined
    const initial: LedgerConditions = {
        ...(accountId ? { accountId } : {}),
        ...(params.get("startDate") ? { startDate: params.get("startDate") ?? undefined } : {}),
        ...(params.get("endDate") ? { endDate: params.get("endDate") ?? undefined } : {}),
    }

    return (
        <MultiColumnLedger
            key={`${accountSetId}|${accountId ?? ""}`}
            initial={initial}
            accounts={accounts}
        />
    )
}
