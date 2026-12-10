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
 * 关掉页面后 content script 随之销毁，所以 P0 只挑「还开着」的 tab；
 * 自动打开新页面与 waiting_environment 状态是 P1 的内容。
 */
export async function findTaxTab(): Promise<number | null> {
  const tabs = await chrome.tabs.query({})
  const candidates = tabs.filter((tab) => isTaxPage(tab.url) && tab.id !== undefined)

  // 两个测试页都开着时优先选 #tax 视图，避免把「发起方」当成「税局页」读。
  const taxView = candidates.find((tab) => tab.url?.includes('#tax'))
  const chosen = taxView ?? candidates[0]
  return chosen?.id ?? null
}

/** 给目标 tab 派发任务；若是最后一个 tab，Chrome 会报错，交由调用方转成中文提示。 */
export async function dispatchToTab(tabId: number, task: ProbeDispatch): Promise<void> {
  await chrome.tabs.sendMessage(tabId, task)
}

export { MESSAGE }
