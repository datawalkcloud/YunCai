import { readTaxListPage } from './actions/taxListPage'
import { parseDocumentRows, type DocumentDetail } from './actions/documentRows'
import { queryEnterprisePage } from './actions/enterpriseQueryPage'
import { DEFAULT_API_BASE, DEFAULT_SITE_URL } from './config'
import { resolveTaxHome } from './declarationTodoBridge'
import { driveCertificateIssueList, type CertificateVoucher } from './actions/certificateIssuePage'
import { actOnCertificatePreview, type CertificatePreviewAction, type CertificatePreviewReply } from './actions/certificatePreview'
import { pausePortal, portalPath, taxPortalOrigin, TaxTemporaryTabs } from './taxPortalTabs'

export const CERTIFICATE_ISSUE_MESSAGE = 'YUNCAI_CERTIFICATE_ISSUE_V1'
const LIST_PATH = '/skzx/view/skzs/wszm'
const PREVIEW_PATH = '/skzx/view/skzs/publishTax'
const PREFIX = 'zhejiang-certificate-preview:'
const PREVIEW_TTL_MS = 5 * 60_000
const submitting = new Set<string>()

type Receipt = Extract<CertificatePreviewReply, { phase: 'issued' }>
interface Preview {
  sourceTabId: number
  portalTabId: number
  documentId: string
  seal: string
  taxpayerNumber: string
  origin: string
  voucher: CertificateVoucher
  expiresAt: number
  phase: 'preview' | 'submitting' | 'issued'
  receipt?: Receipt
}

interface CertificateRequest {
  action?: unknown
  from?: unknown
  to?: unknown
  taxpayerNumber?: unknown
  voucher?: unknown
  previewId?: unknown
  grant?: unknown
}

export type CertificateIssueReply =
  | { ok: true; documents: DocumentDetail[] }
  | { ok: true; rows: CertificateVoucher[] }
  | { ok: true; previewId: string; voucher: CertificateVoucher }
  | { ok: true; receipt: Receipt }
  | { ok: true; downloaded: true }
  | { ok: true; cancelled: true }
  | { ok: false; error: string; unknown?: true }

function date(value: unknown): value is string {
  if (typeof value !== 'string' || !/^\d{4}-\d{2}-\d{2}$/.test(value)) return false
  const parsed = new Date(value)
  return !Number.isNaN(parsed.getTime()) && parsed.toISOString().slice(0, 10) === value
}

function amount(value: string): number | null {
  const parts = /^(-?)(\d+)(?:\.(\d{1,2}))?$/.exec(value.replace(/[,，￥¥\s]/g, ''))
  if (!parts) return null
  const cents = Number(parts[2]) * 100 + Number((parts[3] ?? '').padEnd(2, '0'))
  return Number.isSafeInteger(cents) ? (parts[1] ? -cents : cents) : null
}

function sameVoucher(value: unknown, row: CertificateVoucher): boolean {
  if (!value || typeof value !== 'object') return false
  const expected = value as Partial<CertificateVoucher>
  return expected.voucherNo === row.voucherNo && expected.paidOn === row.paidOn &&
    expected.periodStart === row.periodStart && expected.periodEnd === row.periodEnd &&
    typeof expected.amountText === 'string' && amount(expected.amountText) !== null &&
    amount(expected.amountText) === amount(row.amountText)
}

export async function handleCertificateIssue(
  request: CertificateRequest,
  sender: chrome.runtime.MessageSender,
): Promise<CertificateIssueReply> {
  const source = sender.tab
  if (source?.id === undefined || sender.origin !== new URL(DEFAULT_SITE_URL).origin || sender.frameId !== 0) {
    return { ok: false, error: '请在云财账套页面办理完税证明。' }
  }
  if (request.action === 'documents' || request.action === 'list' || request.action === 'preview') {
    const { from, to } = request
    if (!date(from) || !date(to) || from > to || Date.parse(to) - Date.parse(from) > 366 * 86_400_000) {
      return { ok: false, error: '请选择不超过一年的查询区间。' }
    }
    return browseList(request, sender, source, from, to)
  }
  if (typeof request.previewId !== 'string' || !/^[0-9a-f-]{36}$/.test(request.previewId)) {
    return { ok: false, error: '请先重新生成税局预览。' }
  }
  const key = PREFIX + request.previewId
  const stored = await chrome.storage.session.get(key)
  const preview = stored[key] as Preview | undefined
  if (!preview || !preview.origin || taxPortalOrigin(preview.origin) !== preview.origin ||
      preview.sourceTabId !== source.id || preview.expiresAt <= Date.now()) {
    if (preview?.sourceTabId === source.id) await chrome.storage.session.remove(key)
    return { ok: false, error: '税局预览已失效，请重新预览。' }
  }
  if (request.action === 'cancel' && preview.phase === 'preview' && !submitting.has(key)) {
    const current = await runPreview(preview, 'check').catch(() => undefined)
    await chrome.storage.session.remove(key)
    if (current?.phase === 'preview') await chrome.tabs.remove(preview.portalTabId).catch(() => {})
    return { ok: true, cancelled: true }
  }
  if (request.action === 'download' && preview.phase === 'issued') {
    const reply = await runPreview(preview, 'download')
    return reply?.phase === 'downloadRequested'
      ? { ok: true, downloaded: true }
      : { ok: false, error: '无法触发税局 PDF 下载，请在已开具页面检查下载入口。' }
  }
  if (request.action !== 'issue' || preview.phase !== 'preview' || submitting.has(key)) {
    return { ok: false, error: '当前预览已提交或不适合开具，请先核对税局开具记录。' }
  }
  if (typeof request.grant !== 'string' || !request.grant || request.grant.length > 4096) {
    return { ok: false, error: '缺少有效的开具授权，请重新确认。' }
  }

  submitting.add(key)
  try {
    return await issuePreview(key, request.previewId, request.grant, preview, sender, source)
  } finally {
    submitting.delete(key)
  }
}

async function browseList(
  request: CertificateRequest,
  sender: chrome.runtime.MessageSender,
  source: chrome.tabs.Tab,
  from: string,
  to: string,
): Promise<CertificateIssueReply> {
  const temporary = new TaxTemporaryTabs(source, request.action !== 'preview')
  const rememberOpened = (tab: chrome.tabs.Tab) => {
    if (tab.id !== undefined && tab.openerTabId !== undefined && temporary.contains(tab.openerTabId)) temporary.add(tab.id)
  }
  try {
    const home = await resolveTaxHome(request.taxpayerNumber, sender, temporary)
    if (!home.ok) return home
    const listTab = await temporary.open(home.origin + LIST_PATH)
    const ready = await waitForOwnedPage(temporary, home.origin, LIST_PATH)
    if (!ready || ready !== listTab) return { ok: false, error: '未能打开税局的完税证明开具列表。' }

    // 文书式仅核对查询清单，不进入表格式的预览、授权及开具流程。
    if (request.action === 'documents') {
      // 后台标签会暂停税局日历动画，切换月份后控件无法完成选日。
      await chrome.tabs.update(listTab, { active: true })
      const [page] = await chrome.scripting.executeScript({
        target: { tabId: listTab }, func: readTaxListPage, args: [home.origin, from, to, true],
      })
      const result = page?.result
      if (!result || !result.ok || !('documents' in result))
        return { ok: false, error: result?.ok === false ? result.error : '未取得文书式清单。' }
      const [identity] = await chrome.scripting.executeScript({
        target: { tabId: home.tabId }, func: queryEnterprisePage,
        args: [home.taxpayerNumber, 'identity', '', '', 1, home.origin],
      })
      if (!identity?.result?.ok) return { ok: false, error: '税局纳税人身份未能复核，已取消查询。' }
      try {
        return { ok: true, documents: parseDocumentRows(result.documents, from, to) }
      } catch (error) {
        return { ok: false, error: error instanceof Error ? error.message : '文书式清单校验失败。' }
      }
    }
    const [list] = await chrome.scripting.executeScript({
      target: { tabId: listTab },
      func: driveCertificateIssueList,
      args: [{ from, to, origin: home.origin }],
    })
    const result = list?.result
    if (!result || !result.ok || !('rows' in result)) {
      return { ok: false, error: result?.ok === false ? result.error : '税局没有返回可开具证明的列表。' }
    }
    if (request.action === 'list') return { ok: true, rows: result.rows }

    const candidates = result.rows.filter((row) => sameVoucher(request.voucher, row))
    if (candidates.length !== 1) {
      return { ok: false, error: '税局列表中的原凭证、日期或金额已变化，请重新查询后选择。' }
    }
    const [voucher] = candidates
    chrome.tabs.onCreated.addListener(rememberOpened)
    try {
      await chrome.scripting.executeScript({
        target: { tabId: listTab },
        func: driveCertificateIssueList,
        args: [{ from, to, origin: home.origin, voucher }],
      })
    } catch {
      // 预览在当前标签内跳转时，原页面的脚本可能先于返回结果卸载。
    }
    const portalTabId = await waitForOwnedPage(temporary, home.origin, PREVIEW_PATH, rememberOpened)
    if (!portalTabId || source.id === undefined) return { ok: false, error: '税局未打开完税证明预览，请重试。' }
    const previewId = crypto.randomUUID()
    const documentId = await sealPreview(portalTabId, previewId, home.origin)
    if (!documentId) {
      return { ok: false, error: '税局预览未就绪或页面结构已变化，请重新预览。' }
    }
    const preview: Preview = {
      sourceTabId: source.id, portalTabId, documentId, taxpayerNumber: home.taxpayerNumber, origin: home.origin,
      seal: previewId, voucher, phase: 'preview', expiresAt: Date.now() + PREVIEW_TTL_MS,
    }
    await chrome.storage.session.set({ [PREFIX + previewId]: preview })
    await chrome.tabs.update(portalTabId, { active: true })
    temporary.release(portalTabId)
    return { ok: true, previewId, voucher }
  } finally {
    chrome.tabs.onCreated.removeListener(rememberOpened)
    await temporary.close()
  }
}

async function sealPreview(tabId: number, seal: string, origin: string): Promise<string | undefined> {
  const deadline = Date.now() + 6_000
  do {
    const [snapshot] = await chrome.scripting.executeScript({
      target: { tabId },
      func: actOnCertificatePreview,
      args: ['check', seal, origin, true],
    })
    if (snapshot?.result?.phase === 'preview') return snapshot.documentId
    await pausePortal(300)
  } while (Date.now() < deadline)
}

async function waitForOwnedPage(
  temporary: TaxTemporaryTabs,
  origin: string,
  path: string,
  observe?: (tab: chrome.tabs.Tab) => void,
): Promise<number | undefined> {
  const deadline = Date.now() + 12_000
  do {
    const tabs = await chrome.tabs.query({})
    if (observe) tabs.forEach(observe)
    const tab = tabs.find((item) => item.id !== undefined && temporary.contains(item.id) &&
      portalPath(item, origin) === path && item.status === 'complete')
    if (tab) return tab.id
    await pausePortal(300)
  } while (Date.now() < deadline)
}

async function runPreview(preview: Preview, action: CertificatePreviewAction): Promise<CertificatePreviewReply | undefined> {
  const [result] = await chrome.scripting.executeScript({
    target: { tabId: preview.portalTabId, documentIds: [preview.documentId] },
    func: actOnCertificatePreview,
    args: [action, preview.seal, preview.origin],
  })
  return result?.result
}

async function grantCall(path: 'consume' | 'complete', body: Record<string, unknown>): Promise<boolean> {
  const response = await fetch(`${DEFAULT_API_BASE.replace(/\/$/, '')}/TaxPortal/certificates/${path}-issue-grant`, {
    method: 'POST',
    credentials: 'omit',
    redirect: 'error',
    signal: AbortSignal.timeout(8_000),
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  })
  return response.ok
}

async function issuePreview(
  key: string,
  previewId: string,
  grant: string,
  preview: Preview,
  sender: chrome.runtime.MessageSender,
  source: chrome.tabs.Tab,
): Promise<CertificateIssueReply> {
  const temporary = new TaxTemporaryTabs(source, false)
  try {
    // 开具只允许在预览记录的同一门户会话上进行，税号需按该源重新核对。
    const home = await resolveTaxHome(preview.taxpayerNumber, sender, temporary, preview.origin)
    if (!home.ok) return home
    if ((await runPreview(preview, 'check'))?.phase !== 'preview') {
      return { ok: false, error: '税局预览已变更，请重新生成预览。' }
    }
    const authorization = { previewId, taxpayerNumber: preview.taxpayerNumber, voucherNo: preview.voucher.voucherNo, grant }
    if (!await grantCall('consume', authorization)) {
      return { ok: false, error: '本次开具授权已失效或已使用，请先核对税局开具记录。' }
    }
    let succeeded = false
    try {
      await chrome.storage.session.set({ [key]: { ...preview, phase: 'submitting' } })
      if ((await runPreview(preview, 'submit'))?.phase === 'submitted') {
        const deadline = Date.now() + 18_000
        do {
          await pausePortal(450)
          const receipt = await runPreview(preview, 'receipt')
          if (receipt?.phase === 'issued') {
            if (amount(receipt.total) !== amount(preview.voucher.amountText)) break
            succeeded = true
            await chrome.storage.session.set({
              [key]: { ...preview, phase: 'issued', receipt, expiresAt: Date.now() + PREVIEW_TTL_MS },
            })
            return { ok: true, receipt }
          }
        } while (Date.now() < deadline)
      }
    } catch {
      // 已尝试开具时只允许核对结果，不自动重发。
    } finally {
      await grantCall('complete', { ...authorization, succeeded }).catch(() => false)
    }
    return { ok: false, unknown: true, error: '未能确认开具结果。请先查看税局开具记录，避免重复开具。' }
  } finally {
    await temporary.close()
  }
}
