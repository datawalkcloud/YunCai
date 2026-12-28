import { INVOICE_QUERY_PATH, isInvoiceDate, parseInvoiceTable, type InvoiceRow, type InvoiceScope } from './actions/invoicePageRows'
import { driveInvoicePage } from './actions/invoicePageControls'
import { resolveTaxHome } from './declarationTodoBridge'
import { queryEnterprisePage } from './actions/enterpriseQueryPage'
import { openInvoicePortal } from './actions/openInvoicePortal'
import { pausePortal, portalPath, TaxTemporaryTabs, taxPortalOrigin, type TaxPortalHome } from './taxPortalTabs'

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
type VerifiedHome = TaxPortalHome & { origin: string }
interface OwnedDpptTab {
  tabId: number
  path: string
  origin: string
}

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
  const temporary = new TaxTemporaryTabs(sender.tab)
  const deadline = Date.now() + 160_000
  try {
    const home = await resolveTaxHome(request.taxpayerNumber, sender, temporary)
    if (!home.ok) return home
    // 首页域必须仍是官方 etax 域，精确 origin 从此一路传到入口、分页与注入脚本。
    const homeOrigin = taxPortalOrigin(home.origin, 'etax')
    if (home.origin === undefined || homeOrigin !== home.origin) {
      return { ok: false, error: '已核验的税局首页地址不是官方电子税务局域名，本次未取票。' }
    }
    const portal = await reopenInvoiceSession({ ...home, origin: homeOrigin }, temporary)
    if (portal === undefined) {
      return { ok: false, error: '未能从电子税务局进入全量发票查询。请确认当前企业的数电发票业务可正常打开。' }
    }

    const rows: InvoiceRow[] = []
    const taxpayerNumber = home.taxpayerNumber
    for (const direction of directions) {
      const result = await fetchDirection(portal, { taxpayerNumber, start, end, direction }, deadline, maxInvoices - rows.length)
      if (!result.ok) return result
      rows.push(...result.rows)
    }
    return { ok: true, rows }
  } finally {
    await temporary.close()
    activeProfiles.delete(profile)
  }
}

async function fetchDirection(portal: OwnedDpptTab, scope: InvoiceScope, deadline: number, remaining: number): Promise<InvoiceFetchReply> {
  const rows: InvoiceRow[] = []
  const keys = new Set<string>()
  let total: number | undefined
  for (let page = 1; page <= 250 && Date.now() < deadline; page++) {
    const [execution] = await chrome.scripting.executeScript({
      target: { tabId: portal.tabId }, func: driveInvoicePage,
      args: [portal.origin, page === 1 ? 'search' : 'next', scope.start, scope.end, scope.direction,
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
    // 本标签由已核验纳税人身份的税局首页启动，仅在列表明确只列对方时沿用会话身份。
    const parsed = parseInvoiceTable(result.rows, total, scope, result.counterpartyOnly ? 'verifiedPortal' : 'invoice')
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

const normalizePath = (pathname: string): string => pathname.replace(/\/$/, '') || '/'

async function reopenInvoiceSession(home: VerifiedHome, temporary: TaxTemporaryTabs): Promise<OwnedDpptTab | undefined> {
  const businessPath = '/invoice-business'
  const statisticsPath = '/third-menu/invoice-query/invoice-query'
  const portal = await enterInvoicePortal(home, temporary)
  if (!portal) return undefined
  const { tabId, path, origin } = portal
  if (path === '/' && !await followInvoiceLanding(tabId, origin, '/', businessPath, ['发票业务'])) return undefined
  if ((path === '/' || path === businessPath) &&
      !await followInvoiceLanding(tabId, origin, businessPath, statisticsPath, ['发票查询统计', '发票查询'])) return undefined
  if (path !== INVOICE_QUERY_PATH &&
      !await followInvoiceLanding(tabId, origin, statisticsPath, INVOICE_QUERY_PATH, ['全量发票查询'])) return undefined
  return await waitForInvoicePage(tabId, origin, INVOICE_QUERY_PATH) ? portal : undefined
}

/** 从已核验身份的各省税局首页经官方「发票业务」入口进入数电票平台，只承认本次拥有的 dppt 标签。 */
async function enterInvoicePortal(home: VerifiedHome, temporary: TaxTemporaryTabs): Promise<OwnedDpptTab | undefined> {
  const homeTabId = temporary.contains(home.tabId) ? home.tabId : await temporary.open(home.origin + '/loginb/')
  const dpptHostname = new URL(home.origin).hostname.replace(/^etax\./, 'dppt.')
  const owned = new Set([homeTabId])
  const adopt = (tabId: number) => {
    owned.add(tabId)
    temporary.add(tabId)
  }
  const addPopup = (tab: chrome.tabs.Tab) => {
    if (tab.id !== undefined && tab.openerTabId === homeTabId) adopt(tab.id)
  }
  const addNavigationTarget = (event: { sourceTabId: number; tabId: number }) => {
    if (event.sourceTabId === homeTabId) adopt(event.tabId)
  }
  chrome.tabs.onCreated.addListener(addPopup)
  // 跨站单点登录可能清除 opener，使用浏览器的导航来源保留本次窗口归属。
  chrome.webNavigation.onCreatedNavigationTarget.addListener(addNavigationTarget)
  try {
    const readyBy = Date.now() + 8_000
    let launched = false
    do {
      const tab = await chrome.tabs.get(homeTabId)
      if (portalPath(tab, home.origin) === '/loginb/') {
        const [identity] = await chrome.scripting.executeScript({
          target: { tabId: homeTabId }, func: queryEnterprisePage,
          args: [home.taxpayerNumber, 'identity', '', '', 1, home.origin],
        }).catch(() => [])
        if (identity?.result?.ok && identity.documentId) {
          const [entry] = await chrome.scripting.executeScript({
            target: { tabId: homeTabId, documentIds: [identity.documentId] }, func: openInvoicePortal,
            args: [home.origin, dpptHostname],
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
      // 各省数电票平台域名不同，只接受与已核验首页同省的官方 dppt 域；归属与路径全部核验后才放行。
      const tabs = await chrome.tabs.query({ url: 'https://*.chinatax.gov.cn/*' })
      for (const tab of tabs) {
        addPopup(tab)
        const tabId = tab.id
        if (tabId === undefined || !owned.has(tabId) || tab.status !== 'complete' || !tab.url) continue
        const origin = taxPortalOrigin(tab.url, 'dppt')
        if (!origin || new URL(origin).hostname !== dpptHostname) continue
        const path = normalizePath(new URL(tab.url).pathname)
        if (paths.includes(path)) return { tabId, path, origin }
      }
      await pausePortal(200)
    } while (Date.now() < deadline)
    return undefined
  } finally {
    chrome.tabs.onCreated.removeListener(addPopup)
    chrome.webNavigation.onCreatedNavigationTarget.removeListener(addNavigationTarget)
  }
}

/** 等官方应用渲染下一层入口后，从同一标签页按正常浏览器导航进入；页面内再次核对本次观察到的精确 origin。 */
async function followInvoiceLanding(tabId: number, origin: string, path: string, next: string, labels: string[]): Promise<boolean> {
  if (!await waitForInvoicePage(tabId, origin, path)) return false
  const [entry] = await chrome.scripting.executeScript({
    target: { tabId },
    func: async (expectedOrigin: string, expectedPath: string, nextPath: string, expectedLabels: string[]) => {
      const deadline = Date.now() + 6_000
      do {
        if (location.origin !== expectedOrigin || (location.pathname.replace(/\/$/, '') || '/') !== expectedPath) return false
        const text = document.body?.innerText ?? ''
        if (/电票平台会话已失效|电局账号已退出|数电票平台登录已失效/.test(text)) return false
        const lines = text.split('\n').map((line) => line.trim())
        if (expectedLabels.some((label) => lines.includes(label))) {
          const url = new URL(nextPath, expectedOrigin)
          url.searchParams.set('ruuid', String(Date.now()))
          setTimeout(() => location.assign(url.href), 0)
          return true
        }
        await new Promise<void>((resolve) => setTimeout(resolve, 150))
      } while (Date.now() < deadline)
      return false
    },
    args: [origin, path, next, labels],
  }).catch(() => [])
  return entry?.result === true
}

async function waitForInvoicePage(tabId: number, origin: string, path: string): Promise<boolean> {
  const deadline = Date.now() + 12_000
  do {
    const tab = await chrome.tabs.get(tabId)
    if (tab.status === 'complete' && !tab.pendingUrl && tab.url) {
      const url = new URL(tab.url)
      if (url.origin === origin && normalizePath(url.pathname) === path) return true
    }
    await pausePortal(150)
  } while (Date.now() < deadline)
  return false
}
