export const ZHEJIANG_ORIGIN = 'https://etax.zhejiang.chinatax.gov.cn:8443'
export const ZHEJIANG_HOME = ZHEJIANG_ORIGIN + '/loginb/'
const temporaryIds = new Set<number>()

export function isTemporaryTaxTab(tabId: number): boolean {
  return temporaryIds.has(tabId)
}

export function portalPath(tab: chrome.tabs.Tab): string {
  if (!tab.url) return ''
  const url = new URL(tab.url)
  return url.origin === ZHEJIANG_ORIGIN ? url.pathname : ''
}

export function pausePortal(ms: number): Promise<void> {
  return new Promise((resolve) => setTimeout(resolve, ms))
}

/** 只管理本次查询由插件打开的标签页。 */
export class ZhejiangTemporaryTabs {
  private readonly ids = new Set<number>()
  private isolatedWindowId: number | undefined

  constructor(private readonly source: chrome.tabs.Tab, private readonly minimize = false) {}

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
