import { DEFAULT_SITE_URL } from './config'
import { queryHangzhouBank, type BankStatementReply } from './actions/hangzhouBank'
export const BANK_STATEMENTS_MESSAGE = 'YUNCAI_BANK_STATEMENTS_V1'
export type { BankStatementReply } from './actions/hangzhouBank'
const ORIGIN = 'https://ebank.hzbank.com.cn'
const DETAIL = '/corporBank/#/dashboard/accountManage/accountQuery/hzAccQuery'
let busy = false

/** 仅接受云财顶层页面的显式查询请求，流水仅返回给发起网页，不上传、不缓存。 */
export async function handleBankStatements(message: unknown, sender: chrome.runtime.MessageSender): Promise<BankStatementReply> {
  if (sender.origin !== new URL(DEFAULT_SITE_URL).origin || sender.frameId !== 0 || sender.tab?.id === undefined)
    return { ok: false, error: '请在云财资金账户页面发起银企互联。' }
  const req = message as { bankCode?: unknown; accountNo?: unknown; from?: unknown; to?: unknown }
  const date = (v: unknown): v is string => typeof v === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(v) &&
    !Number.isNaN(Date.parse(v)) && new Date(v).toISOString().slice(0, 10) === v
  if (req.bankCode !== 'B0151H233010001' || typeof req.accountNo !== 'string' || !/^\d{6,50}$/.test(req.accountNo) ||
    !date(req.from) || !date(req.to) || req.from > req.to)
    return { ok: false, error: '银行、账号或查询范围无效。' }
  if (busy) return { ok: false, error: '已有银行流水查询任务，请等待完成。' }
  busy = true
  try {
    const tabs = (await chrome.tabs.query({ url: `${ORIGIN}/corporBank/*` })).filter(t => t.id !== undefined && t.incognito === sender.tab?.incognito)
    const detail = tabs.filter(t => t.url?.startsWith(ORIGIN + DETAIL))
    const dashboard = tabs.filter(t => t.url?.startsWith(`${ORIGIN}/corporBank/#/dashboard`))
    const candidates = detail.length ? detail : dashboard
    if (candidates.length !== 1) return { ok: false, error: '请在当前浏览器登录杭州银行企业网银，并保留一个「杭银实时明细查询」标签页。' }
    const tab = candidates[0], tabId = tab.id!
    if (!detail.length) await chrome.tabs.update(tabId, { url: `${ORIGIN}${DETAIL}?t=${Date.now()}&r=1` })
    // 页面 SPA 导航完成前不执行读表脚本。
    for (let i = 0; i < 40; i++) {
      if ((await chrome.tabs.get(tabId)).url?.startsWith(ORIGIN + DETAIL)) break
      await new Promise(resolve => setTimeout(resolve, 250))
    }
    const [execution] = await chrome.scripting.executeScript({ target: { tabId }, func: queryHangzhouBank, args: [req.accountNo, req.from, req.to] })
    return execution?.result ?? { ok: false, error: '银行页面未返回查询结果。' }
  } catch {
    return { ok: false, error: '无法读取杭州银行页面，请确认网银已登录、插件具有银行站点权限后重试。' }
  } finally { busy = false }
}
