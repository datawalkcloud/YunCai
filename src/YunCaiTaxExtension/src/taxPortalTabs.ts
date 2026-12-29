export const PORTAL_HOME_PATH = '/loginb/'
const temporaryIds = new Set<number>()
// Chrome 匹配模式只支持前置子域通配符。发现后再校验用途、主机和端口。
const officialTabPattern = 'https://*.chinatax.gov.cn/*'
const hostPatterns: Record<'etax' | 'dppt', RegExp> = {
  etax: /^etax(?:\.[a-z0-9]+)?\.chinatax\.gov\.cn$/,
  dppt: /^dppt(?:\.[a-z0-9]+)?\.chinatax\.gov\.cn$/,
}

/**
 * 解析并校验全国税局来源。仅接受 HTTPS、官方 etax/dppt 主机名、默认端口或 8443、
 * 且不含用户名密码的地址；合法时返回该 origin，否则返回 undefined。
 */
export function taxPortalOrigin(raw?: string, kind: 'etax' | 'dppt' = 'etax'): string | undefined {
  if (!raw) return undefined
  let url: URL
  try {
    url = new URL(raw)
  } catch {
    return undefined
  }
  if (url.protocol !== 'https:' || url.username !== '' || url.password !== '') return undefined
  if (url.port !== '' && url.port !== '8443') return undefined
  if (!hostPatterns[kind].test(url.hostname)) return undefined
  return url.origin
}

export function taxPortalHome(origin: string): string {
  return origin + PORTAL_HOME_PATH
}

/** 从官方税局域发现标签页；调用方仍须按 origin 二次校验后再注入。 */
export function queryTaxPortalTabs(): Promise<chrome.tabs.Tab[]> {
  return chrome.tabs.query({ url: officialTabPattern })
}

export function isTemporaryTaxTab(tabId: number): boolean {
  return temporaryIds.has(tabId)
}

export function portalPath(tab: chrome.tabs.Tab, origin: string): string {
  if (!tab.url) return ''
  try {
    const url = new URL(tab.url)
    return url.origin === origin ? url.pathname : ''
  } catch {
    return ''
  }
}

export function pausePortal(ms: number): Promise<void> {
  return new Promise((resolve) => setTimeout(resolve, ms))
}

export interface TaxPortalHome {
  tabId: number
  taxpayerNumber: string
  origin: string
}

/** 只管理本次查询由插件打开的标签页。 */
export class TaxTemporaryTabs {
  private readonly ids = new Set<number>()
  private isolatedWindowId: number | undefined

  private readonly source: chrome.tabs.Tab
  private readonly minimize: boolean

  // 同步默认在独立最小化窗口运行。只有用户主动办理、预览时才使用当前窗口。
  constructor(source: chrome.tabs.Tab, minimize = true) {
    this.source = source
    this.minimize = minimize
  }

  async open(url: string): Promise<number> {
    const tab = this.minimize ? await this.openMinimizedTab() : await chrome.tabs.create({
      url: 'about:blank', active: false, windowId: this.source.windowId, openerTabId: this.source.id,
    })
    if (tab.id === undefined) throw new Error('未能打开税局临时页面。')
    this.add(tab.id)
    await chrome.tabs.update(tab.id, { url })
    if (this.isolatedWindowId !== undefined) {
      await chrome.windows.update(this.isolatedWindowId, { state: 'minimized' })
    }
    return tab.id
  }

  private async openMinimizedTab(): Promise<chrome.tabs.Tab> {
    if (this.isolatedWindowId !== undefined) {
      return chrome.tabs.create({ url: 'about:blank', active: false, windowId: this.isolatedWindowId })
    }
    const window = await chrome.windows.create({
      url: 'about:blank', focused: false, state: 'minimized', incognito: this.source.incognito,
    })
    if (window?.id === undefined) throw new Error('未能打开税局后台窗口。')
    this.isolatedWindowId = window.id
    const tabs = window.tabs ?? await chrome.tabs.query({ windowId: window.id })
    const [tab] = tabs
    if (!tab || tab.id === undefined) throw new Error('未能定位税局后台标签页。')
    this.add(tab.id)
    if (window.state !== 'minimized') await chrome.windows.update(window.id, { state: 'minimized' })
    return tab
  }

  add(tabId: number): void {
    this.ids.add(tabId)
    temporaryIds.add(tabId)
  }

  contains(tabId: number): boolean {
    return this.ids.has(tabId)
  }

  release(tabId: number): void {
    if (this.ids.delete(tabId)) temporaryIds.delete(tabId)
  }

  async close(): Promise<void> {
    // 只在用户仍停留于本次临时页时返回发起页，避免切走用户自行选中的标签。
    if (this.source.id !== undefined && this.ids.size && !this.minimize) {
      const [active] = await chrome.tabs.query({ windowId: this.source.windowId, active: true }).catch(() => [])
      if (active?.id !== undefined && this.ids.has(active.id)) {
        await chrome.tabs.update(this.source.id, { active: true }).catch(() => undefined)
      }
    }
    const ids = [...this.ids]
    this.ids.clear()
    await Promise.allSettled(ids.map(async (id) => {
      try {
        await chrome.tabs.remove(id)
      } finally {
        temporaryIds.delete(id)
      }
    }))
  }
}
