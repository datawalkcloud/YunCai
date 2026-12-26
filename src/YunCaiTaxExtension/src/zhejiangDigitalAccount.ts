import { openDeclarationMenu } from './actions/openDeclarationMenu'
import { pausePortal, portalPath, ZHEJIANG_HOME, ZHEJIANG_ORIGIN, ZhejiangTemporaryTabs } from './zhejiangPortalTabs'

export type DigitalBusiness = 'declarations' | 'payments' | 'certificates' | 'taxKinds'
const businessPaths = {
  declarations: '/szzh/zhcx/sbxx/sbxxcx',
  payments: '/szzh/zhcx/jkxx/jkxxcx',
  certificates: '/szzh/zhcx/zmxxcx',
  taxKinds: '/szzh/zhcx/nsrxxcx',
}

export async function prepareTaxKindsFrame(tabId: number, frameId: string): Promise<boolean> {
  const [execution] = await chrome.scripting.executeScript({
    target: { tabId },
    func: selectTaxKindsTab,
    args: [6_000, frameId],
  }).catch(() => [])
  return execution?.result === true
}

export async function removeTaxKindsFrame(tabId: number, frameId: string): Promise<void> {
  await chrome.scripting.executeScript({
    target: { tabId },
    func: (id) => document.getElementById(id)?.remove(),
    args: [frameId],
  }).catch(() => undefined)
}

/** 在后台准备官网数字账户的正常会话，查询仍由已核对纳税人的首页发起。 */
export async function prepareDigitalAccount(
  kind: DigitalBusiness,
  temporary: ZhejiangTemporaryTabs,
  deadline: number,
): Promise<number | undefined> {
  const businessTab = await openBusinessPage(kind, temporary, deadline, kind === 'taxKinds')
  if (businessTab !== undefined || kind !== 'declarations' || Date.now() >= deadline) return businessTab

  const portal = await temporary.open(ZHEJIANG_HOME)
  if (!await waitForPage(portal, (path) => path === '/loginb/', Math.min(deadline, Date.now() + 5_000))) return undefined
  const rememberChild = (tab: chrome.tabs.Tab) => {
    if (tab.id !== undefined && tab.openerTabId !== undefined && temporary.contains(tab.openerTabId)) {
      temporary.add(tab.id)
    }
  }
  chrome.tabs.onCreated.addListener(rememberChild)
  try {
    const result = await chrome.scripting.executeScript({ target: { tabId: portal }, func: openDeclarationMenu })
      .then(([execution]) => execution?.result)
      .catch(() => 'opened' as const)
    if (typeof result === 'object' && result.url) {
      const target = new URL(result.url)
      if (target.origin === ZHEJIANG_ORIGIN && target.pathname === businessPaths.declarations) {
        const tabId = await temporary.open(target.href)
        if (await waitForPage(tabId, (path) => path === target.pathname, Math.min(deadline, Date.now() + 6_000))) return tabId
      }
    }
    if (result === 'opened') {
      const stopAt = Math.min(deadline, Date.now() + 5_000)
      do {
        const tabs = await chrome.tabs.query({ url: 'https://etax.zhejiang.chinatax.gov.cn/*' })
        for (const tab of tabs) rememberChild(tab)
        const opened = tabs.find((tab) => tab.id !== undefined && temporary.contains(tab.id) &&
            tab.status === 'complete' && portalPath(tab) === businessPaths.declarations)
        if (opened) return opened.id
        await pausePortal(300)
      } while (Date.now() < stopAt)
    }
  } finally {
    chrome.tabs.onCreated.removeListener(rememberChild)
  }

  return undefined
}

async function openBusinessPage(
  kind: keyof typeof businessPaths,
  temporary: ZhejiangTemporaryTabs,
  deadline: number,
  activateTaxKinds = false,
): Promise<number | undefined> {
  const path = businessPaths[kind]
  const url = new URL(path, ZHEJIANG_ORIGIN)
  url.searchParams.set('ruuid', String(Date.now()))
  const tabId = await temporary.open(url.href)
  if (!await waitForPage(tabId, (actual) => actual === path, Math.min(deadline, Date.now() + 8_000))) return undefined
  if (activateTaxKinds) {
    const [execution] = await chrome.scripting.executeScript({
      target: { tabId },
      func: selectTaxKindsTab,
      args: [Math.max(0, Math.min(6_000, deadline - Date.now()))],
    })
    if (execution?.result !== true) return undefined
  }
  return tabId
}

/** 在已核对身份的首页内加载同源业务页，或在独立业务页激活已确认的只读页签。 */
async function selectTaxKindsTab(waitMs: number, frameId?: string): Promise<boolean> {
  const origin = 'https://etax.zhejiang.chinatax.gov.cn:8443'
  const path = '/szzh/zhcx/nsrxxcx'
  if (location.origin !== origin || location.pathname !== (frameId ? '/loginb/' : path)) return false

  let frame: HTMLIFrameElement | undefined
  let frameLoaded = false
  let ready = false
  if (frameId) {
    frame = document.createElement('iframe')
    frame.id = frameId
    frame.tabIndex = -1
    frame.setAttribute('aria-hidden', 'true')
    frame.setAttribute('sandbox', 'allow-scripts allow-same-origin')
    // 保留页签布局尺寸，同时让帧避开视口、鼠标和键盘焦点。
    frame.style.cssText = 'position:fixed;right:100%;bottom:100%;width:100vw;height:100vh;pointer-events:none;border:0'
    frame.addEventListener('load', () => { frameLoaded = true })
    frame.src = origin + path + '?ruuid=' + Date.now()
    document.documentElement.append(frame)
  }

  try {
    ready = await activate()
    return ready
  } finally {
    if (!ready) frame?.remove()
  }

  async function activate(): Promise<boolean> {
    const deadline = Date.now() + waitMs
    let clicked = false
    do {
      const page = frame ? frame.contentDocument : document
      if (frame && !frameLoaded) {
        await new Promise<void>((resolve) => setTimeout(resolve, 250))
        continue
      }
      if (!page?.defaultView || page.location.origin !== origin || page.location.pathname !== path) return false

      const label = '税费种认定信息'
      const visible = (element: HTMLElement) => element.getClientRects().length > 0 &&
        !element.closest('[hidden], [aria-hidden="true"]') && page.defaultView?.getComputedStyle(element).visibility === 'visible'
      const tabs = Array.from(page.querySelectorAll<HTMLElement>('[role="tab"], .el-tabs__item, .ant-tabs-tab, .ant-tabs-tab-btn'))
        .map((element) => element.closest<HTMLElement>('[role="tab"], .el-tabs__item, .ant-tabs-tab') ?? element)
      const matchesLabel = (element: HTMLElement) => element.innerText.trim() === label && visible(element)
      const tabsMatching = [...new Set(tabs)].filter(matchesLabel)
      const matches = tabsMatching.length > 0 ? tabsMatching :
        Array.from(page.querySelectorAll<HTMLElement>('button, a, span, div, li'))
          .filter((element) => element.childElementCount === 0 && element.textContent?.trim() === label && visible(element))
      if (matches.length === 1) {
        const [tab] = matches
        const selected = tab.getAttribute('aria-selected')
        if (selected === 'true' || tab.classList.contains('is-active') || tab.classList.contains('ant-tabs-tab-active')) return true
        if (!clicked) {
          const button = tab.querySelector<HTMLElement>('button, [role="tab"], .ant-tabs-tab-btn') ?? tab
          button.click()
          clicked = true
        }
        if (selected === null) return true
      }
      await new Promise<void>((resolve) => setTimeout(resolve, 250))
    } while (Date.now() < deadline)
    return false
  }
}

async function waitForPage(
  tabId: number,
  pathMatches: (path: string) => boolean,
  deadline: number,
): Promise<boolean> {
  do {
    const tab = await chrome.tabs.get(tabId)
    if (tab.status === 'complete' && pathMatches(portalPath(tab))) return true
    await pausePortal(300)
  } while (Date.now() < deadline)
  return false
}
