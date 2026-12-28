import { browseCorrectionList, type CorrectionListReply, type CorrectionRow } from './actions/correctionList'
import { readDeclarationTodos } from './actions/declarationTodos'
import { queryEnterprisePage } from './actions/enterpriseQueryPage'
import { resolveTaxHome } from './declarationTodoBridge'
import { pausePortal, TaxTemporaryTabs } from './taxPortalTabs'

export const DECLARATION_CORRECTION_MESSAGE = 'YUNCAI_DECLARATION_CORRECTION_V1'
const CORRECTION_PATH = '/sbzx/view/ggsfsb/#/declare/correct'

function isCorrectionUrl(value: string | undefined, origin: string): boolean {
  if (!value) return false
  const url = new URL(value)
  return url.origin + url.pathname + url.hash.split('?')[0] === origin + CORRECTION_PATH
}

function isRow(value: unknown): value is CorrectionRow {
  if (!value || typeof value !== 'object') return false
  const row = value as Partial<CorrectionRow>
  return typeof row.position === 'number' && Number.isSafeInteger(row.position) && row.position > 0 && row.position <= 500 &&
    typeof row.form === 'string' && row.form.length > 0 && row.form.length <= 350 &&
    [row.periodStart, row.periodEnd, row.declaredOn].every((date) => typeof date === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(date)) &&
    typeof row.amount === 'string' && row.amount.length <= 32 && Array.isArray(row.actions) &&
    row.actions.length > 0 && row.actions.every((action) => action === '更正' || action === '作废')
}

export async function handleDeclarationCorrection(
  request: { action?: unknown; taxpayerNumber?: unknown; row?: unknown; todo?: unknown },
  sender: chrome.runtime.MessageSender,
): Promise<CorrectionListReply> {
  const { action, row, todo } = request
  if (!sender.tab || (action !== 'list' && action !== 'open') ||
      (row !== undefined && (action !== 'open' || todo !== undefined || !isRow(row))) ||
      (todo !== undefined && (action !== 'open' || !todo || typeof todo !== 'object'))) {
    return { ok: false, error: '请在云财账套页面选择税局申报表。' }
  }

  const temporary = new TaxTemporaryTabs(sender.tab)
  try {
    const home = await resolveTaxHome(request.taxpayerNumber, sender, temporary)
    if (!home.ok) return home
    const { origin } = home
    if (todo) {
      const match = todo as Record<string, unknown>
      const [execution] = await chrome.scripting.executeScript({
        target: { tabId: home.tabId }, func: readDeclarationTodos, args: [home.taxpayerNumber, origin],
      })
      const matches = execution?.result?.ok ? execution.result.rows.filter((item) =>
        item.name === match.name && item.dueDate === match.dueDate && item.status === match.status) : []
      if (matches.length !== 1 || !matches[0].canCorrect) {
        return { ok: false, error: '税局事项的办理入口已变化，请重新同步申报待办。' }
      }
    }

    const tabId = await temporary.open(origin + CORRECTION_PATH)
    const stopAt = Date.now() + 8_000
    let ready = false
    do {
      const tab = await chrome.tabs.get(tabId)
      ready = tab.status === 'complete' && isCorrectionUrl(tab.url, origin)
      if (ready) break
      await pausePortal(250)
    } while (Date.now() < stopAt)
    if (!ready) return { ok: false, error: '税局未打开「申报更正与作废」，请核对税局登录状态。' }

    let result: CorrectionListReply = { ok: true, opened: true }
    if (action === 'list' || isRow(row)) {
      const [execution] = await chrome.scripting.executeScript({
        target: { tabId },
        func: browseCorrectionList,
        args: isRow(row) ? [origin, row] : [origin],
      })
      result = execution?.result ?? { ok: false, error: '税局未返回「申报更正与作废」清单。' }
    }
    if (!result.ok) return result
    const [identity] = await chrome.scripting.executeScript({
      target: { tabId: home.tabId }, func: queryEnterprisePage, args: [home.taxpayerNumber, 'identity', '', '', 1, origin],
    })
    if (identity?.result?.ok !== true) {
      return { ok: false, error: '税局当前纳税人已变更，请重新同步。' }
    }
    if (action === 'open') {
      await chrome.tabs.update(tabId, { active: true })
      temporary.release(tabId)
    }
    return result
  } finally {
    await temporary.close()
  }
}
