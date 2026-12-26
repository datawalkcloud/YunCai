import { INVOICE_PORTAL_ORIGIN, INVOICE_QUERY_PATH, isInvoiceDate, parseInvoiceTable, type InvoiceRow, type InvoiceScope } from './actions/invoicePageRows'
import { driveInvoicePage } from './actions/invoicePageControls'
import { resolveZhejiangTaxHome } from './declarationTodoBridge'
import { queryEnterprisePage } from './actions/enterpriseQueryPage'
import { openInvoicePortal } from './actions/openInvoicePortal'
import { pausePortal, portalPath, ZHEJIANG_HOME, ZhejiangTemporaryTabs } from './zhejiangPortalTabs'

export const INVOICE_FETCH_MESSAGE = 'YUNCAI_INVOICE_DIRECT_FETCH_V3'
export const LEGACY_INVOICE_FETCH_MESSAGE = 'YUNCAI_INVOICE_DIRECT_FETCH_V2'
const activeProfiles = new Set<boolean>()
const maxInvoices = 5000
const incomplete = '税局页面未返回完整、可核对的发票清单，本次未导入。'

export type InvoiceFetchReply =
  | { ok: true; rows: InvoiceRow[] }
  | { ok: false; error: string }

interface Request {
  type?: unknown
  taxpayerNumber?: unknown
  start?: unknown
  end?: unknown
  direction?: unknown
}
type InvoiceHome = { tabId: number; taxpayerNumber: string }

export async function handleInvoiceFetch(request: Request, sender: chrome.runtime.MessageSender): Promise<InvoiceFetchReply> {
  const { start, end, direction } = request
  if (direction !== 1 && direction !== 2 &&
      (direction !== undefined || request.type === INVOICE_FETCH_MESSAGE)) {
    return { ok: false, error: '请选择有效的发票方向。' }
  }
  // 旧页面未发送方向时仍查两类，新页面必须指定一种。
  const directions: InvoiceScope['direction'][] = direction === 1 || direction === 2 ? [direction] : [1, 2]
  if (!sender.tab || !isInvoiceDate(start) || !isInvoiceDate(end) || start > end ||
      Date.parse(end) - Date.parse(start) >= 366 * 86_400_000) {
    return { ok: false, error: '单段取票须使用一年以内的有效开票日期区间。' }
  }
  const profile = sender.tab.incognito
  if (activeProfiles.has(profile)) return { ok: false, error: '当前浏览器正在取票，请等本次完成。' }
  activeProfiles.add(profile)
  const temporary = new ZhejiangTemporaryTabs(sender.tab)
  const deadline = Date.now() + 160_000
  try {
    const home = await resolveZhejiangTaxHome(request.taxpayerNumber, sender, temporary)
    if (!home.ok) return home
    const tabId = await reopenInvoiceSession(home, temporary)
    if (tabId === undefined) {
      return { ok: false, error: '未能从电子税务局进入全量发票查询。请确认当前企业的数电发票业务可正常打开。' }
    }

    const rows: InvoiceRow[] = []
    const taxpayerNumber = home.taxpayerNumber
    for (const direction of directions) {
      const result = await fetchDirection(tabId, { taxpayerNumber, start, end, direction }, deadline, maxInvoices - rows.length)
      if (!result.ok) return result
      rows.push(...result.rows)
    }
    return { ok: true, rows }
  } finally {
    await temporary.close()
    activeProfiles.delete(profile)
  }
}

async function fetchDirection(tabId: number, scope: InvoiceScope, deadline: number, remaining: number): Promise<InvoiceFetchReply> {
  const rows: InvoiceRow[] = []
  const keys = new Set<string>()
  let total: number | undefined
  for (let page = 1; page <= 250 && Date.now() < deadline; page++) {
    const [execution] = await chrome.scripting.executeScript({
      target: { tabId }, func: driveInvoicePage,
      args: [page === 1 ? 'search' : 'next', scope.start, scope.end, scope.direction,
        page, Math.max(0, Math.min(14_000, deadline - Date.now()))],
    }).catch(() => [])
    const result = execution?.result
    if (!result) break
    if (!result.ok) {
      const label = scope.direction === 1 ? '销项' : '进项'
      return { ok: false, error: label + '发票第 ' + page + ' 页查询失败。' + result.error }
    }
    total ??= result.total
    if (total > remaining) return { ok: false, error: '发票数量超过单段取票上限，请缩短开票日期区间。' }
    if (result.total !== total || rows.length + result.rows.length > total || (total > 0 && !result.rows.length)) break
    const parsed = parseInvoiceTable(result.rows, total, scope)
    if ('error' in parsed) return { ok: false, error: parsed.error }
    for (const row of parsed.rows) {
      if (keys.has(row.invoiceNo)) return { ok: false, error: incomplete }
      keys.add(row.invoiceNo)
      rows.push(row)
    }
    if (rows.length === total) return { ok: true, rows }
  }
  return { ok: false, error: incomplete }
}

async function reopenInvoiceSession(home: InvoiceHome, temporary: ZhejiangTemporaryTabs): Promise<number | undefined> {
  const businessPath = '/invoice-business'
  const statisticsPath = '/third-menu/invoice-query/invoice-query'
  const portal = await enterInvoicePortal(home, temporary)
  if (!portal) return undefined
  const { tabId, path } = portal
  if (path === '/' && !await followInvoiceLanding(tabId, '/', businessPath, ['发票业务'])) return undefined
  if ((path === '/' || path === businessPath) &&
      !await followInvoiceLanding(tabId, businessPath, statisticsPath, ['发票查询统计', '发票查询'])) return undefined
  if (path !== INVOICE_QUERY_PATH &&
      !await followInvoiceLanding(tabId, statisticsPath, INVOICE_QUERY_PATH, ['全量发票查询'])) return undefined
  return await waitForInvoicePage(tabId, INVOICE_QUERY_PATH) ? tabId : undefined
}

async function enterInvoicePortal(home: InvoiceHome, temporary: ZhejiangTemporaryTabs) {
  const homeTabId = temporary.contains(home.tabId) ? home.tabId : await temporary.open(ZHEJIANG_HOME)
  const candidates = new Set([homeTabId])
  const addOwnedTab = (tabId: number) => {
    candidates.add(tabId)
    temporary.add(tabId)
  }
  const addPopup = (tab: chrome.tabs.Tab) => {
    if (tab.id !== undefined && tab.openerTabId === homeTabId) addOwnedTab(tab.id)
  }
  const addNavigationTarget = (event: { sourceTabId: number; tabId: number }) => {
    if (event.sourceTabId === homeTabId) addOwnedTab(event.tabId)
  }
  chrome.tabs.onCreated.addListener(addPopup)
  // 跨站单点登录可能清除 opener，使用浏览器的导航来源保留本次窗口归属。
  chrome.webNavigation.onCreatedNavigationTarget.addListener(addNavigationTarget)
  try {
    const readyBy = Date.now() + 8_000
    let launched = false
    do {
      const tab = await chrome.tabs.get(homeTabId)
      if (portalPath(tab) === '/loginb/') {
        const [identity] = await chrome.scripting.executeScript({
          target: { tabId: homeTabId }, func: queryEnterprisePage,
          args: [home.taxpayerNumber, 'identity', '', '', 1],
        }).catch(() => [])
        if (identity?.result?.ok && identity.documentId) {
          const [entry] = await chrome.scripting.executeScript({
            target: { tabId: homeTabId, documentIds: [identity.documentId] }, func: openInvoicePortal,
          }).catch(() => [])
          launched = entry?.result === true || entry === undefined
          if (launched) break
        }
      }
      await pausePortal(200)
    } while (Date.now() < readyBy)
    if (!launched) return undefined

    const paths = ['/', '/invoice-business', '/third-menu/invoice-query/invoice-query', INVOICE_QUERY_PATH]
    const deadline = Date.now() + 12_000
    do {
      const tabs = await chrome.tabs.query({ url: 'https://dppt.zhejiang.chinatax.gov.cn/*' })
      for (const tab of tabs) {
        addPopup(tab)
        if (tab.id === undefined || !candidates.has(tab.id) || tab.status !== 'complete' || !tab.url) continue
        const url = new URL(tab.url)
        const path = url.pathname.replace(/\/$/, '') || '/'
        if (url.origin === INVOICE_PORTAL_ORIGIN && paths.includes(path)) return { tabId: tab.id, path }
      }
      await pausePortal(200)
    } while (Date.now() < deadline)
    return undefined
  } finally {
    chrome.tabs.onCreated.removeListener(addPopup)
    chrome.webNavigation.onCreatedNavigationTarget.removeListener(addNavigationTarget)
  }
}

/** 等官方应用渲染下一层入口后，从同一标签页按正常浏览器导航进入。 */
async function followInvoiceLanding(tabId: number, path: string, next: string, labels: string[]): Promise<boolean> {
  if (!await waitForInvoicePage(tabId, path)) return false
  const [entry] = await chrome.scripting.executeScript({
    target: { tabId },
    func: async (expectedPath: string, nextPath: string, expectedLabels: string[]) => {
      const origin = 'https://dppt.zhejiang.chinatax.gov.cn:8443'
      const deadline = Date.now() + 6_000
      do {
        if (location.origin !== origin || (location.pathname.replace(/\/$/, '') || '/') !== expectedPath) return false
        const text = document.body?.innerText ?? ''
        if (/电票平台会话已失效|电局账号已退出|数电票平台登录已失效/.test(text)) return false
        const lines = text.split('\n').map((line) => line.trim())
        if (expectedLabels.some((label) => lines.includes(label))) {
          const url = new URL(nextPath, origin)
          url.searchParams.set('ruuid', String(Date.now()))
          setTimeout(() => location.assign(url.href), 0)
          return true
        }
        await new Promise<void>((resolve) => setTimeout(resolve, 150))
      } while (Date.now() < deadline)
      return false
    },
    args: [path, next, labels],
  }).catch(() => [])
  return entry?.result === true
}

async function waitForInvoicePage(tabId: number, path: string): Promise<boolean> {
  const deadline = Date.now() + 12_000
  do {
    const tab = await chrome.tabs.get(tabId)
    if (tab.status === 'complete' && !tab.pendingUrl && tab.url && tab.url !== 'about:blank') {
      const url = new URL(tab.url)
      if (url.origin === INVOICE_PORTAL_ORIGIN && (url.pathname.replace(/\/$/, '') || '/') === path) return true
    }
    await pausePortal(150)
  } while (Date.now() < deadline)
  return false
}
