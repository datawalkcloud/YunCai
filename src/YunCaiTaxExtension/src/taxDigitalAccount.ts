import { openCorrectionMenu } from './actions/openCorrectionMenu'
import { openDeclarationMenu } from './actions/openDeclarationMenu'
import { queryEnterprisePage } from './actions/enterpriseQueryPage'
import {
  PORTAL_HOME_PATH, pausePortal, portalPath, queryTaxPortalTabs, taxPortalHome, TaxTemporaryTabs,
} from './taxPortalTabs'

export type DigitalBusiness = 'declarations' | 'payments' | 'certificates' | 'taxKinds'
// declarations/payments 必须经菜单初始化，不在此登记可直开的业务路径，防止拼 URL 误判会话成功。
const declarationQueryPath = '/szzh/zhcx/sbxx/sbxxcx'
const businessPaths = {
  certificates: '/szzh/zhcx/zmxxcx',
  taxKinds: '/szzh/zhcx/nsrxxcx',
}

export async function prepareTaxKindsFrame(tabId: number, frameId: string, origin: string): Promise<boolean> {
  const [execution] = await chrome.scripting.executeScript({
    target: { tabId },
    func: selectTaxKindsTab,
    args: [6_000, origin, { id: frameId, homePath: PORTAL_HOME_PATH }],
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
  temporary: TaxTemporaryTabs,
  deadline: number,
  origin: string,
  taxpayerNumber: string,
): Promise<number | undefined> {
  if (kind === 'declarations' || kind === 'payments') {
    return initializeBusinessSessionViaMenu(temporary, deadline, origin, taxpayerNumber)
  }
  return openBusinessPage(kind, temporary, deadline, origin, kind === 'taxKinds')
}

/** 通过临时首页的菜单进入指定业务，只接收本次导航产生的标签页。 */
export async function initializeBusinessSessionViaMenu(
  temporary: TaxTemporaryTabs,
  deadline: number,
  origin: string,
  taxpayerNumber: string,
  destination: 'declarations' | 'financialReports' | 'correction' = 'declarations',
): Promise<number | undefined> {
  const portal = await temporary.open(taxPortalHome(origin))
  await chrome.tabs.update(portal, { active: true })
  const homeReadyBy = Math.min(deadline, Date.now() + 8_000)
  if (!await waitForPage(portal, origin, (path) => path === PORTAL_HOME_PATH, homeReadyBy)) return undefined

  let documentId: string | undefined
  do {
    const [identity] = await chrome.scripting.executeScript({
      target: { tabId: portal },
      func: queryEnterprisePage,
      args: [taxpayerNumber, 'identity', '', '', 1, origin],
    }).catch(() => [])
    if (identity?.result?.ok && identity.documentId) {
      documentId = identity.documentId
      break
    }
    await pausePortal(200)
  } while (Date.now() < homeReadyBy)
  if (!documentId) return undefined

  const menuTargets = new Set([portal])
  const rememberChild = (tab: chrome.tabs.Tab) => {
    if (tab.id !== undefined && tab.openerTabId === portal) {
      temporary.add(tab.id)
      menuTargets.add(tab.id)
    }
  }
  const rememberTarget = (detail: { sourceTabId: number; tabId: number }) => {
    if (detail.sourceTabId === portal) {
      temporary.add(detail.tabId)
      menuTargets.add(detail.tabId)
    }
  }
  chrome.tabs.onCreated.addListener(rememberChild)
  chrome.webNavigation.onCreatedNavigationTarget.addListener(rememberTarget)
  try {
    const target = { tabId: portal, documentIds: [documentId] }
    const opened = destination === 'correction'
      ? await chrome.scripting.executeScript({ target, func: openCorrectionMenu, args: [origin] })
        .then(([execution]) => execution?.result).catch(() => true)
      : await chrome.scripting.executeScript({ target, func: openDeclarationMenu, args: [origin, destination === 'financialReports'] })
        .then(([execution]) => execution?.result === 'opened').catch(() => true)
    if (!opened) return undefined
    // 菜单点击可能令首页同页导航到业务页，也可能另开子标签；两条路径都只认这次菜单打开的页面。
    const stopAt = Math.min(deadline, Date.now() + 12_000)
    do {
      const tabs = await queryTaxPortalTabs()
      for (const tab of tabs) rememberChild(tab)
      for (const id of menuTargets) {
        const tab = await chrome.tabs.get(id).catch(() => undefined)
        if (tab?.status !== 'complete' || !tab.url) continue
        const path = portalPath(tab, origin)
        if (destination === 'correction') {
          if (path === '/sbzx/view/ggsfsb/' && new URL(tab.url).hash.split('?')[0] === '#/declare/correct') return id
          continue
        }
        if (destination === 'financialReports'
          ? path === '/szc/szzh/sbss/view/' && new URL(tab.url).hash.split('?')[0] === '#/zhcx/cwbbxxcx'
          : path === declarationQueryPath) return id
      }
      await pausePortal(300)
    } while (Date.now() < stopAt)
    return undefined
  } finally {
    chrome.tabs.onCreated.removeListener(rememberChild)
    chrome.webNavigation.onCreatedNavigationTarget.removeListener(rememberTarget)
  }
}

async function openBusinessPage(
  kind: 'certificates' | 'taxKinds',
  temporary: TaxTemporaryTabs,
  deadline: number,
  origin: string,
  activateTaxKinds = false,
): Promise<number | undefined> {
  const path = businessPaths[kind]
  const url = new URL(path, origin)
  url.searchParams.set('ruuid', String(Date.now()))
  const tabId = await temporary.open(url.href)
  if (!await waitForPage(tabId, origin, (actual) => actual === path, Math.min(deadline, Date.now() + 8_000))) return undefined
  if (activateTaxKinds) {
    const [execution] = await chrome.scripting.executeScript({
      target: { tabId },
      func: selectTaxKindsTab,
      args: [Math.max(0, Math.min(6_000, deadline - Date.now())), origin],
    })
    if (execution?.result !== true) return undefined
  }
  return tabId
}

/** 在首页的同源帧或独立业务页激活只读页签。注入执行时只可读取入参和网页上下文。 */
async function selectTaxKindsTab(
  waitMs: number,
  origin: string,
  frameOptions?: { id: string; homePath: string },
): Promise<boolean> {
  const path = '/szzh/zhcx/nsrxxcx'
  if (location.origin !== origin || location.pathname !== (frameOptions?.homePath ?? path)) return false

  let frame: HTMLIFrameElement | undefined
  let frameLoaded = false
  let ready = false
  if (frameOptions) {
    frame = document.createElement('iframe')
    frame.id = frameOptions.id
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
      if (!page?.defaultView || page.location.origin !== origin || page.location.pathname !== path) {
        // 初始空白页可以继续等待。有效业务页的页签在其他资源加载完成前就可能可用。
        if (!frame || frameLoaded) return false
        await new Promise<void>((resolve) => setTimeout(resolve, 250))
        continue
      }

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
  origin: string,
  pathMatches: (path: string) => boolean,
  deadline: number,
): Promise<boolean> {
  do {
    const tab = await chrome.tabs.get(tabId)
    if (tab.status === 'complete' && pathMatches(portalPath(tab, origin))) return true
    await pausePortal(300)
  } while (Date.now() < deadline)
  return false
}
