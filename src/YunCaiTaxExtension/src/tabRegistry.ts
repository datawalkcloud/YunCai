import { IS_DEV, LOCAL_TEST_PAGE } from './config'
import { MESSAGE } from './types'
import type { ProbeDispatch } from './types'

/**
 * P0 的 tab 注册表：按 URL 判断哪些 tab 是「税局页面」。
 * 真实税局入口带 :8443 端口，见 TaxPortalRegions.cs（etax.<省>.chinatax.gov.cn:8443/loginb/）。
 * 本地测试页（含 #tax 视图）只在开发构建里算税局页，生产包不识别它。
 */
const TAX_URL_PATTERNS: RegExp[] = [
  /^https:\/\/etax\.[^/:]+\.chinatax\.gov\.cn(:\d+)?\//,
  /^https:\/\/etax\.chinatax\.gov\.cn(:\d+)?\//,
  /^https:\/\/tpass\.[^/:]+\.chinatax\.gov\.cn(:\d+)?\//,
]

if (IS_DEV) {
  TAX_URL_PATTERNS.push(new RegExp(`^${LOCAL_TEST_PAGE.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}`))
}

export function isTaxPage(url: string | undefined): boolean {
  if (!url) return false
  return TAX_URL_PATTERNS.some((pattern) => pattern.test(url))
}

/**
 * 找到第一个可用于取数的税局 tab。
 *
 * 没有税局页面时插件会自动开一个（见 openTaxPortal），所以这里返回 null 属于
 * 「环境还没准备好」，不是失败——任务会置为 waiting_environment 等用户把页面弄好。
 */
export async function findTaxTab(): Promise<number | null> {
  const tabs = await chrome.tabs.query({})
  const candidates = tabs.filter((tab) => isTaxPage(tab.url) && tab.id !== undefined)

  // 两个测试页都开着时优先选 #tax 视图，避免把「发起方」当成「税局页」读。
  const taxView = candidates.find((tab) => tab.url?.includes('#tax'))
  const chosen = taxView ?? candidates[0]
  return chosen?.id ?? null
}

/**
 * 打开一个税局页面（用户没开着的时候由插件代劳）。
 *
 * 关闭 tab ≠ 退出登录，多数情况下页面一开就是已登录态，所以这里只开页面、不碰登录。
 * 页面如果停在登录页，交给 needs_human 流程让用户自己登录。
 */
export async function openTaxPortal(url: string): Promise<number | null> {
  const tab = await chrome.tabs.create({ url, active: true })
  return tab.id ?? null
}

/** 给目标 tab 派发任务；若是最后一个 tab，Chrome 会报错，交由调用方转成中文提示。 */
export async function dispatchToTab(tabId: number, task: ProbeDispatch): Promise<void> {
  await chrome.tabs.sendMessage(tabId, task)
}

export { MESSAGE }
