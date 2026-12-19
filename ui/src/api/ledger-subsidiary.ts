/**
 * 明细账取数的手写封装（含「按币种查看」）。
 *
 * 后端已支持 subsidiary 接口的 currencyId 与分币种字段，但 apis-gen 客户端尚未重新生成，
 * 故页面直接走 fetch；后端契约（参数名、字段名）改动时同步维护这里。范式与 currency-rates.ts 一致。
 */
import type { LedgerMetaDto } from "@/apis-gen"
import { apiRequest } from "./request"
import { toISODate } from "@/lib/format"
import type { LedgerConditions } from "@/components/ledger/types"

/** 明细账一行；按币种查看时原币三列有值，综合本位币口径为 0/缺省。 */
export interface SubsidiaryLedgerRowView {
  kind?: number
  date?: string | null
  voucherNo?: string | null
  summary?: string
  counterAccount?: string | null
  debit?: number
  credit?: number
  debitForeign?: number
  creditForeign?: number
  balanceForeign?: number
  debitQty?: number
  debitPrice?: number
  creditQty?: number
  creditPrice?: number
  balanceQty?: number
  balancePrice?: number
  direction?: string | null
  balance?: number | null
}

export interface SubsidiaryLedgerAccountView {
  code?: string
  name?: string
  totalDebit?: number
  totalCredit?: number
  totalDebitForeign?: number
  totalCreditForeign?: number
  rows?: SubsidiaryLedgerRowView[]
}

export interface SubsidiaryLedgerView {
  meta: LedgerMetaDto
  currencyId?: string | null
  currencyCode?: string | null
  currencyName?: string | null
  accounts?: SubsidiaryLedgerAccountView[]
  activeAccountCodes?: string[]
}

/** 把明细账查询条件拼成 query（与后端 GET /ledgers/subsidiary 的参数名对齐）。 */
function buildQuery(conditions: LedgerConditions): string {
  const params = new URLSearchParams()
  const start = toISODate(conditions.startDate)
  const end = toISODate(conditions.endDate)
  if (start) params.set("startDate", start)
  if (end) params.set("endDate", end)
  const text = (value?: string) => (value && value.trim() ? value.trim() : undefined)
  for (const [key, value] of Object.entries({
    accountFrom: text(conditions.accountFrom),
    accountTo: text(conditions.accountTo),
    summaryKeyword: text(conditions.summaryKeyword),
    sortBy: conditions.sortBy,
    currencyId: conditions.currencyId,
  })) {
    if (value) params.set(key, String(value))
  }
  for (const [key, value] of Object.entries({
    maxLevel: conditions.maxLevel,
    minLevel: conditions.minLevel,
  })) {
    if (value != null) params.set(key, String(value))
  }
  for (const [key, value] of Object.entries({
    showAssist: conditions.showAssist,
    showCounterAccount: conditions.showCounterAccount,
    showOnlyLeaf: conditions.showOnlyLeaf,
    hideZeroBalance: conditions.hideZeroBalance,
    hideNoActivity: conditions.hideNoActivity,
    hideTotalsNoActivity: conditions.hideTotalsNoActivity,
    includeIdleAccounts: conditions.includeIdleAccounts,
    showQtyAmount: conditions.showQtyAmount,
  })) {
    if (value != null) params.set(key, value ? "true" : "false")
  }
  const query = params.toString()
  return query ? `?${query}` : ""
}

export function getSubsidiaryLedger(
  accountSetId: string,
  conditions: LedgerConditions,
  token?: string | null,
): Promise<SubsidiaryLedgerView> {
  return apiRequest<SubsidiaryLedgerView>(`/accountsets/${accountSetId}/ledgers/subsidiary${buildQuery(conditions)}`, token)
}
