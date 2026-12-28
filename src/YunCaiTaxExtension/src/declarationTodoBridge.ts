import { DEFAULT_SITE_URL } from './config'
import { queryEnterprisePage } from './actions/enterpriseQueryPage'
import { readDeclarationTodos, type DeclarationTodoReply } from './actions/declarationTodos'
import {
  PORTAL_HOME_PATH, isTemporaryTaxTab, pausePortal, portalPath, queryTaxPortalTabs, taxPortalHome, taxPortalOrigin,
  TaxPortalHome, TaxTemporaryTabs,
} from './taxPortalTabs'

export const DECLARATION_TODOS_MESSAGE = 'YUNCAI_DECLARATION_TODOS'

export async function resolveTaxHome(
  taxpayerNumber: unknown,
  sender: chrome.runtime.MessageSender,
  temporary: TaxTemporaryTabs,
  expectedOrigin?: string,
): Promise<({ ok: true } & TaxPortalHome) | { ok: false; error: string }> {
  if (sender.origin !== new URL(DEFAULT_SITE_URL).origin || sender.frameId !== 0 || sender.tab?.id === undefined) {
    return { ok: false, error: '请在云财账套页面发起税局查询。' }
  }
  if (typeof taxpayerNumber !== 'string' || !/^[0-9A-Z]{18}$/.test(taxpayerNumber)) {
    return { ok: false, error: '请先在当前账套维护有效的纳税人识别号。' }
  }
  const target = expectedOrigin === undefined ? undefined : taxPortalOrigin(expectedOrigin)
  if (expectedOrigin !== undefined && target === undefined) {
    return { ok: false, error: '税局会话地址无效，请重新打开税局页面。' }
  }

  async function matches(tabId: number, origin: string, expectedTaxpayer: string): Promise<boolean> {
    try {
      const [execution] = await chrome.scripting.executeScript({
        target: { tabId },
        func: queryEnterprisePage,
        args: [expectedTaxpayer, 'identity', '', '', 1, origin],
      })
      return execution?.result?.ok === true
    } catch {
      // 税局可能正从登录页跳回首页，下一次观察会使用新页面。
      return false
    }
  }

  // 门户发现只取官方 etax 域标签，按浏览器隔离并再校验 origin。
  const tabs = await queryTaxPortalTabs()
  const official: { id: number; origin: string; path: string }[] = []
  for (const tab of tabs) {
    if (tab.id === undefined || isTemporaryTaxTab(tab.id) || tab.incognito !== sender.tab?.incognito) continue
    const origin = taxPortalOrigin(tab.url)
    if (origin === undefined || (target !== undefined && origin !== target)) continue
    official.push({ id: tab.id, origin, path: portalPath(tab, origin) })
  }

  // 优先已打开的首页；同源临时首页仅在存在官方标签时才允许。
  for (const home of official) {
    if (home.path !== PORTAL_HOME_PATH) continue
    if (await matches(home.id, home.origin, taxpayerNumber)) {
      return { ok: true, tabId: home.id, taxpayerNumber, origin: home.origin }
    }
  }

  // 已登录的浏览器可能只剩业务页。临时首页可复用仍有效的浏览器会话，按官方标签所属地区打开。
  const candidates: { tabId: number; origin: string }[] = []
  for (const origin of [...new Set(official.map((tab) => tab.origin))]) {
    candidates.push({ tabId: await temporary.open(taxPortalHome(origin)), origin })
  }
  if (candidates.length > 0) {
    const stopAt = Date.now() + 8_000
    do {
      for (const { tabId, origin } of candidates) {
        const tab = await chrome.tabs.get(tabId).catch(() => undefined)
        if (tab && portalPath(tab, origin) === PORTAL_HOME_PATH && await matches(tabId, origin, taxpayerNumber)) {
          return { ok: true, tabId, taxpayerNumber, origin }
        }
      }
      await pausePortal(300)
    } while (Date.now() < stopAt)
  }

  if (official.length === 0) {
    return { ok: false, error: '请在当前浏览器打开并登录所在地区电子税务局后重试。' }
  }
  return { ok: false, error: '请在当前浏览器登录电子税务局，并确认登录的纳税人与当前云财账套一致。' }
}

export async function handleDeclarationTodos(
  request: { taxpayerNumber?: unknown },
  sender: chrome.runtime.MessageSender,
): Promise<DeclarationTodoReply> {
  if (!sender.tab) return { ok: false, error: '请在云财账套页面发起同步。' }
  const temporary = new TaxTemporaryTabs(sender.tab)
  try {
    const home = await resolveTaxHome(request.taxpayerNumber, sender, temporary)
    if (!home.ok) return home
    const [execution] = await chrome.scripting.executeScript({
      target: { tabId: home.tabId },
      func: readDeclarationTodos,
      args: [home.taxpayerNumber, home.origin],
    })
    return execution?.result ?? { ok: false, error: '电子税务局没有返回申报待办，请稍后重试。' }
  } finally {
    await temporary.close()
  }
}
