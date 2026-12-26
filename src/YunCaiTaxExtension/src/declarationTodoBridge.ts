import { DEFAULT_SITE_URL } from './config'
import { queryEnterprisePage } from './actions/enterpriseQueryPage'
import { readDeclarationTodos, type DeclarationTodoReply } from './actions/declarationTodos'
import { isTemporaryTaxTab, pausePortal, portalPath, ZHEJIANG_HOME, ZhejiangTemporaryTabs } from './zhejiangPortalTabs'

export const DECLARATION_TODOS_MESSAGE = 'YUNCAI_DECLARATION_TODOS'

export async function resolveZhejiangTaxHome(
  taxpayerNumber: unknown,
  sender: chrome.runtime.MessageSender,
  temporary: ZhejiangTemporaryTabs,
): Promise<{ ok: true; tabId: number; taxpayerNumber: string } | { ok: false; error: string }> {
  if (sender.origin !== new URL(DEFAULT_SITE_URL).origin || sender.frameId !== 0 || sender.tab?.id === undefined) {
    return { ok: false, error: '请在云财账套页面发起税局查询。' }
  }
  if (typeof taxpayerNumber !== 'string' || !/^[0-9A-Z]{18}$/.test(taxpayerNumber)) {
    return { ok: false, error: '请先在当前账套维护有效的纳税人识别号。' }
  }

  async function matches(tabId: number, expectedTaxpayer: string): Promise<boolean> {
    try {
      const [execution] = await chrome.scripting.executeScript({
        target: { tabId },
        func: queryEnterprisePage,
        args: [expectedTaxpayer, 'identity', '', '', 1],
      })
      return execution?.result?.ok === true
    } catch {
      // 税局可能正从登录页跳回首页，下一次观察会使用新页面。
      return false
    }
  }

  const tabs = await chrome.tabs.query({ url: 'https://etax.zhejiang.chinatax.gov.cn/*' })
  for (const tab of tabs) {
    if (tab.id === undefined || isTemporaryTaxTab(tab.id) || tab.incognito !== sender.tab.incognito ||
        portalPath(tab) !== '/loginb/') continue
    if (await matches(tab.id, taxpayerNumber)) return { ok: true, tabId: tab.id, taxpayerNumber }
  }

  // 已登录的浏览器可能只剩业务页，或已关闭税局标签页。临时首页可复用仍有效的浏览器会话。
  const tabId = await temporary.open(ZHEJIANG_HOME)
  const stopAt = Date.now() + 8_000
  do {
    const tab = await chrome.tabs.get(tabId)
    if (portalPath(tab) === '/loginb/' && await matches(tabId, taxpayerNumber)) {
      return { ok: true, tabId, taxpayerNumber }
    }
    await pausePortal(300)
  } while (Date.now() < stopAt)
  return { ok: false, error: '请在当前浏览器登录浙江电子税务局，并确认登录的纳税人与当前云财账套一致。' }
}

export async function handleDeclarationTodos(
  request: { taxpayerNumber?: unknown },
  sender: chrome.runtime.MessageSender,
): Promise<DeclarationTodoReply> {
  if (!sender.tab) return { ok: false, error: '请在云财账套页面发起同步。' }
  const temporary = new ZhejiangTemporaryTabs(sender.tab)
  try {
    const home = await resolveZhejiangTaxHome(request.taxpayerNumber, sender, temporary)
    if (!home.ok) return home
    const [execution] = await chrome.scripting.executeScript({
      target: { tabId: home.tabId },
      func: readDeclarationTodos,
      args: [home.taxpayerNumber],
    })
    return execution?.result ?? { ok: false, error: '浙江税局没有返回申报待办，请稍后重试。' }
  } finally {
    await temporary.close()
  }
}
