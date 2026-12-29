import { resolveTaxHome } from './declarationTodoBridge'
import { queryEnterprisePage } from './actions/enterpriseQueryPage'
import { parseEnterpriseRow, type EnterpriseQueryRow } from './actions/enterpriseQueryRows'
import { groupTaxKindRows, type TaxKindRow } from './actions/taxKindRows'
import { readTaxListPage } from './actions/taxListPage'
import { initializeBusinessSessionViaMenu, prepareDigitalAccount, prepareTaxKindsFrame, removeTaxKindsFrame, type DigitalBusiness } from './taxDigitalAccount'
import { pausePortal, TaxPortalHome, TaxTemporaryTabs } from './taxPortalTabs'

export const ENTERPRISE_QUERY_MESSAGE = 'YUNCAI_ENTERPRISE_QUERY_V1'

export type EnterpriseQueryReply =
  | { ok: true; rows: EnterpriseQueryRow[] | TaxKindRow[]; levyType?: string; sourceRowCount?: number }
  | { ok: false; error: string }

function isIsoDate(value: unknown): value is string {
  if (typeof value !== 'string' || !/^\d{4}-\d{2}-\d{2}$/.test(value)) return false
  const date = new Date(value)
  return Number.isFinite(date.getTime()) && date.toISOString().slice(0, 10) === value
}

export async function handleEnterpriseQuery(
  request: { kind?: unknown; taxpayerNumber?: unknown; from?: unknown; to?: unknown },
  sender: chrome.runtime.MessageSender,
): Promise<EnterpriseQueryReply> {
  const { kind } = request
  if (kind !== 'financialReports' && kind !== 'declarations' && kind !== 'payments' && kind !== 'certificates' && kind !== 'taxKinds') {
    return { ok: false, error: '当前插件不支持此税局查询。' }
  }
  const from = kind === 'taxKinds' ? '' : request.from
  const to = kind === 'taxKinds' ? '' : request.to
  if (typeof from !== 'string' || typeof to !== 'string' || (kind !== 'taxKinds' &&
      (!isIsoDate(from) || !isIsoDate(to) || from > to || Date.parse(to) - Date.parse(from) > 366 * 86_400_000))) {
    return { ok: false, error: '单次税局查询只支持不超过一年的有效日期区间。' }
  }
  if (!sender.tab) return { ok: false, error: '请在云财账套页面发起查询。' }
  const temporary = new TaxTemporaryTabs(sender.tab, kind === 'taxKinds')
  try {
    const home = await resolveTaxHome(request.taxpayerNumber, sender, temporary)
    if (!home.ok) return home
    if (kind === 'financialReports') {
      const { origin, taxpayerNumber } = home
      const tabId = await initializeBusinessSessionViaMenu(temporary, Date.now() + 25_000, origin, taxpayerNumber, 'financialReports')
      if (tabId === undefined) return { ok: false, error: '未能通过一户式查询打开财务报表申报信息查询。' }
      const [page] = await chrome.scripting.executeScript({
        target: { tabId }, func: readTaxListPage, args: [origin, from, to],
      })
      if (!page?.result) return { ok: false, error: '税局未返回财务报表查询结果。' }
      if (!page.result.ok) return page.result
      if (!('rows' in page.result)) return { ok: false, error: '财务报表返回格式不符。' }
      const [identity] = await chrome.scripting.executeScript({
        target: { tabId: home.tabId }, func: queryEnterprisePage,
        args: [taxpayerNumber, 'identity', '', '', 1, origin],
      })
      if (!identity?.result?.ok) return { ok: false, error: '未能再次确认税局纳税人，已取消财务报表同步。' }
      return { ok: true, rows: page.result.rows.map(({ form, periodStart, periodEnd, declaredOn }) => ({
        key: ['financial', periodStart, periodEnd, declaredOn].join('|'),
        declareKind: form, periodStart, periodEnd, declareDate: declaredOn,
        status: '已申报', payable: 0, feedback: '来自税局财务报表申报信息查询',
      })) }
    }
    if (kind !== 'taxKinds') return await queryInPortal(home, kind, from, to, temporary)

    const frameId = 'yuncai-tax-kinds-' + crypto.randomUUID()
    try {
      const frameReady = await prepareTaxKindsFrame(home.tabId, frameId, home.origin)
      return await queryInPortal(home, kind, from, to, temporary, frameReady ? frameId : undefined)
    } finally {
      await removeTaxKindsFrame(home.tabId, frameId)
    }
  } finally {
    await temporary.close()
  }
}

async function queryInPortal(
  home: TaxPortalHome,
  kind: DigitalBusiness,
  from: string,
  to: string,
  temporary: TaxTemporaryTabs,
  taxKindsFrameId?: string,
): Promise<EnterpriseQueryReply> {
  const { origin } = home
  const rows: EnterpriseQueryRow[] = []
  const kindRows: unknown[] = []
  let levyType: string | undefined
  const pages = new Set<string>()
  const deadline = Date.now() + 40_000
  let retriedSession = false
  let businessPrepared = taxKindsFrameId !== undefined
  if (kind === 'taxKinds' && !businessPrepared) {
    businessPrepared = await prepareDigitalAccount(kind, temporary, deadline, origin, home.taxpayerNumber) !== undefined
    if (!businessPrepared) return { ok: false, error: '已核对当前税局纳税人，但插件未能打开「税费种认定信息」页签。请在税局确认该页签可以打开后重试。' }
  }
  let expectedTotal: number | undefined
  const maxPages = kind === 'declarations' ? 1 : 20
  for (let page = 1; page <= maxPages && Date.now() < deadline; page++) {
    const fetchPage = async () => {
      const [execution] = await chrome.scripting.executeScript({
        target: { tabId: home.tabId },
        world: 'MAIN',
        func: queryEnterprisePage,
        args: [home.taxpayerNumber, kind, from, to, page, origin],
      })
      return execution?.result
    }
    const waitForBusinessSession = async (result: Awaited<ReturnType<typeof fetchPage>>) => {
      // 首屏可见时，税务数字账户可能仍在发起会话初始化请求。
      for (const delay of [500, 1_000, 1_500, 2_000, 2_500]) {
        if (Date.now() + delay >= deadline) break
        await pausePortal(delay)
        result = await fetchPage()
        if (result?.ok !== false || !result.needsBusinessSession) break
      }
      return result
    }
    let result = await fetchPage()
    if (result?.ok === false && result.needsBusinessSession && !retriedSession && Date.now() < deadline) {
      retriedSession = true
      if (!businessPrepared) businessPrepared = await prepareDigitalAccount(kind, temporary, deadline, origin, home.taxpayerNumber) !== undefined
      if (!businessPrepared) {
        return { ok: false, error: kind === 'declarations' || kind === 'payments'
          ? '插件未能从税局菜单打开申报信息查询。请在税局打开「我要查询 → 一户式查询 → 申报信息查询」，确认可进入后重试。'
          : '已核对当前税局纳税人，但插件未能打开对应查询页。' }
      }
      result = await waitForBusinessSession(result)
      if (taxKindsFrameId && result?.ok === false && result.needsBusinessSession && Date.now() < deadline) {
        await removeTaxKindsFrame(home.tabId, taxKindsFrameId)
        if (await prepareDigitalAccount(kind, temporary, deadline, origin, home.taxpayerNumber) !== undefined) {
          result = await waitForBusinessSession(result)
        }
      }
    }
    if (!result) return { ok: false, error: '未收到税局页面的查询结果。' }
    if (!result.ok) return result.needsBusinessSession
      ? { ok: false, error: kind === 'declarations' || kind === 'payments'
        ? '税局数字账户会话仍未恢复。请关闭失效页面，从税局首页重新进入数字账户后重试。'
        : '插件已打开对应查询页，税局仍未接受查询。请核对该企业的税局查询权限。' }
      : result
    expectedTotal ??= result.total
    const received = kind === 'taxKinds' ? kindRows.length : rows.length
    if (result.total !== expectedTotal || received + result.rows.length > expectedTotal) break
    if (result.rows.length === 0 && expectedTotal > 0) break
    if (kind === 'taxKinds') {
      const signature = JSON.stringify(result.rows)
      if (pages.has(signature)) break
      pages.add(signature)
      kindRows.push(...result.rows)
      levyType ??= result.levyType
      if (kindRows.length === expectedTotal) {
        return { ok: true, rows: groupTaxKindRows(kindRows), levyType, sourceRowCount: kindRows.length }
      }
      continue
    }
    const currentRows = result.rows.map((row) => parseEnterpriseRow(kind, row))
    const signature = JSON.stringify(currentRows.map((row) => row.key))
    if (pages.has(signature)) break
    pages.add(signature)
    rows.push(...currentRows)
    if (rows.length === expectedTotal) return { ok: true, rows }
  }
  if (kind === 'taxKinds') return { ok: false, error: '未能完整读取税费种认定，请在税局核对认定明细后重试。' }
  return { ok: false, error: '未能完整读取所选区间的税局记录，请缩短区间后重试。' }
}
