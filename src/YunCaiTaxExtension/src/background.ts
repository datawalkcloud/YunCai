import { BANK_STATEMENTS_MESSAGE, handleBankStatements, type BankStatementReply } from './bankStatementBridge'
/**
 * background service worker：插件的总调度。
 *
 * P0：网页唤醒 → 找税局 tab → 注入 inject → 派任务 → 收结果回网页（自检模式）。
 * P1：网页带一次性票据唤醒 → 票据换短期 token → poll 领任务 → 执行动作 → result 回传后端。
 *     云财 JWT 始终留在网页侧，插件只拿票据与短期 token。
 *
 * 真机取数（hook fetch/XHR/JSON.parse 拿明文报文）要在税局环境验证，本轮 P1 用 probe
 * 读 DOM 作为执行动作，验证的是「票据→token→任务→回传」这条通信链路是否打通。
 */
import { DECLARATION_TODOS_MESSAGE, handleDeclarationTodos } from './declarationTodoBridge'
import type { DeclarationTodoReply } from './actions/declarationTodos'
import type { CorrectionListReply } from './actions/correctionList'
import { DECLARATION_CORRECTION_MESSAGE, handleDeclarationCorrection } from './declarationCorrectionBridge'
import { ENTERPRISE_QUERY_MESSAGE, handleEnterpriseQuery, type EnterpriseQueryReply } from './enterpriseQueryBridge'
import { CERTIFICATE_ISSUE_MESSAGE, handleCertificateIssue, type CertificateIssueReply } from './certificateIssueBridge'
import { INVOICE_FETCH_MESSAGE, LEGACY_INVOICE_FETCH_MESSAGE, handleInvoiceFetch, type InvoiceFetchReply } from './invoiceFetchBridge'
import { restoreSiteBridge } from './restoreSiteBridge'
import { isTemporaryTaxTab } from './taxPortalTabs'
import { MESSAGE } from './types'
import type { PollTask, SessionToken } from './apiClient'
import {
  checkHealth,
  clearCachedToken,
  createTask,
  exchangeTicket,
  getCachedToken,
  getPortalUrl,
  getTaskStatus,
  issueTicket,
  listTasks,
  pollTasks,
  reportProgress,
  reportWaitingEnvironment,
  sendHeartbeat,
  submitResult,
} from './apiClient'
import type {
  PopupHistoryReply,
  PopupHistoryRequest,
  PopupStartReply,
  PopupStartRequest,
  PopupStatusReply,
  PopupStatusRequest,
  ProbeReply,
  ProbeRequest,
  ProbeResult,
  StartReply,
  StartRequest,
  TaskStatusView,
} from './types'
import { dispatchToTab, findTaxTab, isTaxPage, openTaxPortal } from './tabRegistry'
import { isProbeResult } from './actions/probeDom'
import { detectLoginPage, humanTakeoverSuggestion } from './actions/loginDetect'
import { summarizePlain, takePlainRows } from './actions/plainTake'
import { DEFAULT_API_BASE, IS_DEV, LOCAL_TEST_PAGE } from './config'

let seq = 0
const nextTaskId = () => `p0-${Date.now()}-${++seq}`
const LEGACY_INVOICE_TASK_KIND = 6
const LEGACY_INVOICE_HINT = '当前插件的一键取票使用接口查询，请刷新新版云财后重新发起。'

/** 收 content script 转发回来的结果，投给对应的等待者。 */
const waiters = new Map<string, (result: ProbeResult) => void>()

chrome.runtime.onMessage.addListener((message: unknown, sender: chrome.runtime.MessageSender) => {
  // content script 请求装明文抓手：装到 sender 所在 tab 的主世界。
  if (message && typeof message === 'object' && (message as { type?: string }).type === MESSAGE.installHook) {
    const tabId = sender.tab?.id
    if (tabId !== undefined) void installPlainHook(tabId)
    return false
  }
  if (!isProbeResult(message)) return
  const resolve = waiters.get(message.taskId)
  if (!resolve) return
  waiters.delete(message.taskId)
  resolve(message)
})

/** 注册 MAIN world 内容脚本用的固定 id。 */
const PLAIN_HOOK_ID = 'yuncai-plain-hook'

/**
 * 把明文抓手注册成 document_start 的 MAIN world 内容脚本。
 *
 * 为什么要这么早：税局页面（尤其个税 ITS）的取数请求在导航后很快就发出去，
 * 等任务到达再注入就晚了——明文已经解完并交给过 JSON.parse，抓手只能看到后续的。
 * 注册成 MAIN world + document_start，钩子能赶在页面自己的脚本之前装上。
 *
 * 内核不支持 MAIN world 注册时（旧版本 Chromium）静默失败，
 * 由 content script 的兜底请求在页面加载时补插。
 */
async function registerPlainHook(): Promise<void> {
  const matches = chrome.runtime.getManifest().content_scripts?.[0]?.matches ?? []
  if (matches.length === 0) return
  try {
    const existing = await chrome.scripting.getRegisteredContentScripts({ ids: [PLAIN_HOOK_ID] })
    if (existing.length > 0) {
      await chrome.scripting.unregisterContentScripts({ ids: [PLAIN_HOOK_ID] })
    }
    await chrome.scripting.registerContentScripts([
      {
        id: PLAIN_HOOK_ID,
        js: ['plainHook.js'],
        matches,
        runAt: 'document_start',
        world: 'MAIN',
        persistAcrossSessions: true,
      },
    ])
  } catch (error) {
    console.warn('[云财] MAIN world 内容脚本注册失败，改由 content script 兜底注入：', error)
  }
}

/** 往指定 tab 的主世界插一次明文抓手（脚本内部有幂等守卫，重复调用无副作用）。 */
async function installPlainHook(tabId: number): Promise<void> {
  try {
    await chrome.scripting.executeScript({
      target: { tabId },
      world: 'MAIN',
      files: ['plainHook.js'],
    })
  } catch (error) {
    console.warn('[云财] 明文抓手注入失败：', error)
  }
}

chrome.runtime.onInstalled.addListener(() => {
  void registerPlainHook()
  void restoreSiteBridge().catch(() => console.warn('[云财] 未能恢复已打开页面的插件连接。'))
})

chrome.runtime.onStartup.addListener(() => {
  void registerPlainHook()
})

// service worker 可能被随时唤醒；每次醒来都确认一次注册还在（用户手动改了扩展也会失效）。
void registerPlainHook()

/** 网页通过 externally_connectable 直接唤醒插件，不走轮询。 */
chrome.runtime.onMessageExternal.addListener(
  (
    message: unknown,
    sender: chrome.runtime.MessageSender,
    sendResponse: (reply: ProbeReply | StartReply | DeclarationTodoReply | EnterpriseQueryReply | CertificateIssueReply | CorrectionListReply | InvoiceFetchReply | BankStatementReply) => void,
  ) => {
    if (!message || typeof message !== 'object') return false
    const request = message as { type?: string }
    if (request.type === BANK_STATEMENTS_MESSAGE) {
      void handleBankStatements(message, sender).then(sendResponse)
      return true
    }
    if (request.type === 'YUNCAI_INVOICE_FETCH_V1' || request.type === 'YUNCAI_INVOICE_FLOW') {
      sendResponse({ ok: false, error: LEGACY_INVOICE_HINT })
      return false
    }
    if (request.type === INVOICE_FETCH_MESSAGE || request.type === LEGACY_INVOICE_FETCH_MESSAGE) {
      void handleInvoiceFetch(message, sender)
        .then(sendResponse)
        .catch(() => sendResponse({ ok: false, error: '浏览器取票中断，请确认税局已登录后重试。' }))
      return true
    }
    if (request.type === DECLARATION_CORRECTION_MESSAGE) {
      void handleDeclarationCorrection(message, sender)
        .then(sendResponse)
        .catch(() => sendResponse({ ok: false, error: '税局更正与作废页面连接中断，请重新同步。' }))
      return true
    }
    if (request.type === CERTIFICATE_ISSUE_MESSAGE) {
      void handleCertificateIssue(message, sender)
        .then(sendResponse)
        .catch(() => sendResponse({ ok: false, error: '完税证明流程中断，请先核对税局开具记录。' }))
      return true
    }
    if (request.type === ENTERPRISE_QUERY_MESSAGE) {
      const query = message as { kind?: unknown; taxpayerNumber?: unknown; from?: unknown; to?: unknown }
      void handleEnterpriseQuery(query, sender)
        .then(sendResponse)
        .catch(() => sendResponse({ ok: false, error: '无法读取税局查询结果，请确认页面已登录并重试。' }))
      return true
    }
    if (request.type === DECLARATION_TODOS_MESSAGE) {
      const todoRequest = message as { taxpayerNumber?: unknown }
      void handleDeclarationTodos(todoRequest, sender)
        .then(sendResponse)
        .catch(() => sendResponse({ ok: false, error: '无法读取电子税务局首页，请确认已登录并重新同步。' }))
      return true
    }
    if (request.type === MESSAGE.start) {
      void runSession(message as StartRequest)
        .then(sendResponse)
        .catch((error: unknown) =>
          sendResponse({ ok: false, error: error instanceof Error ? error.message : String(error) }),
        )
      return true
    }
    if (request.type === MESSAGE.probe) {
      const probe = message as ProbeRequest
      void runProbe(probe.selector ?? 'body')
        .then(sendResponse)
        .catch((error: unknown) =>
          sendResponse({
            ok: false,
            error: error instanceof Error ? error.message : String(error),
          }),
        )
      return true
    }
    return false
  },
)

/**
 * 弹窗（扩展内部页面）用 chrome.runtime.sendMessage 走这个通道。
 * 与 onMessageExternal（网页唤醒）分开：弹窗要代网页做换票据/建任务，会短暂持有 JWT，
 * 但只在本次消息的内存里，绝不写 storage、不缓存；票据换到 token 后仍按原链路办事。
 */
chrome.runtime.onMessage.addListener(
  (
    message: unknown,
    _sender: chrome.runtime.MessageSender,
    sendResponse: (reply: PopupStatusReply | PopupStartReply | PopupHistoryReply) => void,
  ) => {
    if (!message || typeof message !== 'object') return false
    const request = message as { type?: string }
    if (request.type === MESSAGE.popupStatus) {
      void popupStatus(request as PopupStatusRequest)
        .then(sendResponse)
        .catch((error: unknown) =>
          sendResponse({ extensionId: chrome.runtime.id, backendHealthy: false, session: null, taxTabCount: 0, error: errorText(error) } as PopupStatusReply),
        )
      return true
    }
    if (request.type === MESSAGE.popupStart) {
      void popupStart(request as PopupStartRequest)
        .then(sendResponse)
        .catch((error: unknown) => sendResponse({ ok: false, error: errorText(error) }))
      return true
    }
    if (request.type === MESSAGE.popupHistory) {
      void popupHistory(request as PopupHistoryRequest)
        .then(sendResponse)
        .catch((error: unknown) => sendResponse({ tasks: [], error: errorText(error) }))
      return true
    }
    if (request.type === MESSAGE.popupClear) {
      void clearCachedToken()
        .then(() => sendResponse({ ok: true } as PopupStartReply))
        .catch((error: unknown) => sendResponse({ ok: false, error: errorText(error) }))
      return true
    }
    return false
  },
)

/** 弹窗「连接与环境状态」：后端健康、当前会话归属、税局 tab 数。 */
async function popupStatus(request: PopupStatusRequest): Promise<PopupStatusReply> {
  const baseUrl = (request.baseUrl || DEFAULT_API_BASE).replace(/\/$/, '')
  const [healthy, session, tabs] = await Promise.all([
    checkHealth(baseUrl),
    getCachedToken(),
    chrome.tabs.query({}),
  ])
  const taxTabCount = tabs.filter((tab) => isTaxPage(tab.url)).length
  return {
    extensionId: chrome.runtime.id,
    backendHealthy: healthy,
    session: session
      ? { accountSetId: session.accountSetId, userId: session.userId, expiresAt: session.expiresAt }
      : null,
    taxTabCount,
  }
}

/** 弹窗「一键发起取数」：换票据 → 建任务 → 复用 P1 链路 → 回查终态原始报文。 */
async function popupStart(request: PopupStartRequest): Promise<PopupStartReply> {
  const baseUrl = (request.baseUrl || DEFAULT_API_BASE).replace(/\/$/, '')
  if (!request.jwt) return { ok: false, error: '请填入云财登录 JWT。' }
  if (!/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(request.accountSetId)) {
    return { ok: false, error: '账套 ID 格式不正确。' }
  }
  const extensionId = request.extensionId || chrome.runtime.id

  // 换票据与建任务都在本次消息里用 JWT；换出的短期 token 进 session 缓存，JWT 到此为止。
  const ticket = await issueTicket(baseUrl, request.accountSetId, request.jwt, extensionId)
  const created = await createTask(
    baseUrl,
    request.accountSetId,
    request.jwt,
    1,
    JSON.stringify({ selector: request.selector || 'body' }),
  )
  const run = await runSession({
    type: MESSAGE.start,
    baseUrl,
    ticket: ticket.ticket,
    extensionId,
    selector: request.selector,
  })
  if (!run.ok) return { ok: false, error: run.error }

  // 回查终态，把原始报文带回弹窗（和网页侧测试页看到的结果一致）。
  let status
  for (let i = 0; i < 20; i++) {
    status = await getTaskStatus(baseUrl, request.accountSetId, request.jwt, created.taskId)
    if (['succeeded', 'failed', 'needs_human', 'waiting_environment'].includes(status.status)) break
    await new Promise((resolve) => setTimeout(resolve, 300))
  }
  return {
    ok: status?.status === 'succeeded',
    processed: run.processed,
    taskId: created.taskId,
    status: status?.status,
    resultJson: status?.resultJson ?? undefined,
    suggestion: status?.suggestion ?? undefined,
  }
}

/** 弹窗「任务历史与结果」：没有会话时给出提示，让弹窗引导用户先发起一次取数。 */
async function popupHistory(request: PopupHistoryRequest): Promise<PopupHistoryReply> {
  const baseUrl = (request.baseUrl || DEFAULT_API_BASE).replace(/\/$/, '')
  const session = await getCachedToken()
  if (!session) {
    return { tasks: [], error: '暂无插件会话，请先在云财网页或本弹窗发起一次取数。' }
  }
  const tasks = await listTasks(baseUrl, session.token, 20)
  return { tasks: tasks as TaskStatusView[] }
}

/** P1 主链路：票据换 token → 领任务 → 逐个执行 → 回传结果。 */
async function runSession(request: StartRequest): Promise<StartReply> {
  const baseUrl = (request.baseUrl ?? DEFAULT_API_BASE).replace(/\/$/, '')
  if (!request.ticket) {
    return { ok: false, error: '缺少一次性票据，请在网页上重新发起。' }
  }

  // 票据只能用一次，所以每次启动都重新兑换；失败则回退到缓存 token（同会话内多次运行）。
  let session: SessionToken
  try {
    session = await exchangeTicket(baseUrl, request.ticket, request.extensionId)
  } catch (error) {
    const cached = await getCachedToken()
    if (!cached) return { ok: false, error: `票据兑换失败：${errorText(error)}` }
    session = cached
  }

  // 心跳：告诉服务端插件还在线，网页据此决定走插件通道还是 Playwright 兜底通道。
  void heartbeat(baseUrl, session)

  const tasks = await pollTasks(baseUrl, session.token, 5)
  if (tasks.length === 0) {
    return { ok: true, processed: 0 }
  }

  const processed = await executeTasks(baseUrl, session, tasks, request.selector)
  return { ok: true, processed }
}

/**
 * 执行一批任务，逐条处理。
 *
 * 生命周期三件事在这里落地（设计文档第 7 节）：
 *  - 没有税局页面 → 自动开一个，任务转入 waiting_environment，不算失败，等页面就绪再续跑；
 *  - 页面停在登录 / 验证环节 → 交还控制权（needs_human），让用户自己登录，插件不自动重登；
 *  - 正常读到数据 → 回传成功，明文缓冲一并带回，方便判断「抓到没有」。
 */
async function executeTasks(
  baseUrl: string,
  session: SessionToken,
  tasks: PollTask[],
  selector?: string,
): Promise<number> {
  let processed = 0
  for (const task of tasks) {
    try {
      if (task.kind === LEGACY_INVOICE_TASK_KIND) {
        await submitResult(baseUrl, task.taskId, {
          token: session.token, idempotencyKey: task.idempotencyKey,
          success: false, suggestion: LEGACY_INVOICE_HINT,
        })
        processed += 1
        continue
      }
      await reportProgress(baseUrl, session.token, task.taskId, '插件已领取，准备读取税局页面')

      // ① 环境没准备好：没有税局页面就自动开一个，任务转入等待，不算失败。
      if ((await findTaxTab()) === null) {
        const opened = await ensurePortalTab(baseUrl, session)
        await reportWaitingEnvironment(
          baseUrl,
          session.token,
          task.taskId,
          opened
            ? '还没有打开电子税务局页面，已自动为你打开；请在浏览器中登录后继续取数。'
            : '还没有打开电子税务局页面，请先在浏览器中打开并登录电子税务局，再重新发起取数。',
        )
        continue
      }

      // ② 页面停在登录 / 验证环节：交还控制权，不自动重登。
      const tabId = await findTaxTab()
      if (tabId !== null) {
        const login = await detectLoginPage(tabId)
        if (login.login) {
          await submitResult(baseUrl, task.taskId, {
            token: session.token,
            idempotencyKey: task.idempotencyKey,
            success: false,
            needsHuman: true,
            suggestion: humanTakeoverSuggestion(login.reason),
          })
          processed += 1
          continue
        }
      }

      const probe = await executeTask(task, selector)

      // 真机取数的关键：明文抓手装在税局页的主世界，这里把它缓冲到的
      // 解密后报文一并带回。抓到就说明这条链路在真机上确实能拿到明文。
      // 失败时也要带：选择器没命中 ≠ 页面没取到数，靠这份快照才能区分
      // 「页面还没就绪」和「已抓到明文但选择器选错了」。
      const plain = await takePlainRowsForTaxTab()

      if (probe.ok) {
        await submitResult(baseUrl, task.taskId, {
          token: session.token,
          idempotencyKey: task.idempotencyKey,
          success: true,
          resultJson: JSON.stringify({
            kind: task.kind,
            title: probe.title,
            text: probe.text,
            url: probe.url,
            plain: summarizePlain(plain),
          }),
        })
      } else {
        await submitResult(baseUrl, task.taskId, {
          token: session.token,
          idempotencyKey: task.idempotencyKey,
          success: false,
          suggestion: probe.error ?? '取数失败',
          resultJson: JSON.stringify({
            kind: task.kind,
            plain: summarizePlain(plain),
          }),
        })
      }
      processed += 1
    } catch (error) {
      // 单条任务失败不影响其余任务；把失败原因回传，让网页能看到。
      try {
        await submitResult(baseUrl, task.taskId, {
          token: session.token,
          idempotencyKey: task.idempotencyKey,
          success: false,
          suggestion: errorText(error),
        })
      } catch {
        // 连回传都失败时只能跳过，下次 poll 不会重复领到（任务已置 running）。
      }
    }
  }

  return processed
}

/** 我们自己打开过的税局页：避免没页面时反复开一堆新标签。 */
const openedPortalTabs = new Set<number>()

/**
 * 自动打开税局首页。入口地址由服务端按账套的报税地区解析，插件不自己维护地区表。
 * 已经在开着税局页（或我们刚开过）时不会重复开。
 */
async function ensurePortalTab(baseUrl: string, session: SessionToken): Promise<boolean> {
  const tabs = await chrome.tabs.query({})
  const aliveIds = new Set(tabs.map((tab) => tab.id).filter((id): id is number => id !== undefined))
  for (const id of Array.from(openedPortalTabs)) {
    if (!aliveIds.has(id)) openedPortalTabs.delete(id)
  }
  if (tabs.some((tab) => isTaxPage(tab.url))) return true

  try {
    const { url } = await getPortalUrl(baseUrl, session.token)
    if (!url) return false
    const tabId = await openTaxPortal(url)
    if (tabId !== null) openedPortalTabs.add(tabId)
    return true
  } catch (error) {
    console.warn('[云财] 打开税局页面失败：', error)
    return false
  }
}

/** 心跳失败不影响主流程：插件离线只影响通道选择，不影响正确性。 */
async function heartbeat(baseUrl: string, session: SessionToken): Promise<void> {
  try {
    await sendHeartbeat(baseUrl, session.token, chrome.runtime.getManifest().version)
  } catch (error) {
    console.warn('[云财] 心跳上报失败：', error)
  }
}

/**
 * 续跑：税局页面加载完成后，把之前挂在 waiting_environment 的任务捡起来接着跑。
 *
 * 触发点是 chrome.tabs.onUpdated——它会唤醒 service worker，
 * 因此不必额外申请 alarms 权限（商店审核会逐条核对权限清单，能少一条是一条）。
 */
chrome.tabs.onUpdated.addListener((tabId, changeInfo, tab) => {
  if (changeInfo.status !== 'complete' || isTemporaryTaxTab(tabId)) return
  if (!isTaxPage(tab.url)) return
  void resumeWaitingTasks()
})

/** 同一时刻只跑一轮续跑，避免用户连续切页面时重复领同一批任务。 */
let resumeInFlight: Promise<void> | null = null

/** 领一轮任务继续跑；没有会话（票据还没换过）时直接返回。 */
async function resumeWaitingTasks(): Promise<void> {
  if (resumeInFlight) return resumeInFlight
  resumeInFlight = (async () => {
    const session = await getCachedToken()
    if (!session) return
    const baseUrl = (session.baseUrl ?? DEFAULT_API_BASE).replace(/\/$/, '')
    await heartbeat(baseUrl, session)
    const tasks = await pollTasks(baseUrl, session.token, 5)
    if (tasks.length === 0) return
    await executeTasks(baseUrl, session, tasks)
  })().catch((error: unknown) => {
    console.warn('[云财] 续跑失败：', error)
  })
  try {
    await resumeInFlight
  } finally {
    resumeInFlight = null
  }
}

/** 找到税局 tab 并读它的明文缓冲；找不到 tab 就返回空快照。 */
async function takePlainRowsForTaxTab() {
  const tabId = await findTaxTab()
  if (tabId === null) {
    return { installed: false, parseCalls: 0, big: 0, dupes: 0, lastUrl: '', rows: [] }
  }
  return takePlainRows(tabId)
}

/** 执行一条任务：解析 payload 里的选择器，走 P0 的注入读取流程。 */
async function executeTask(task: PollTask, fallbackSelector?: string): Promise<ProbeResult> {
  let selector = fallbackSelector ?? 'body'
  try {
    const parsed = JSON.parse(task.payload) as { selector?: string }
    if (parsed.selector) selector = parsed.selector
  } catch {
    // payload 不是 JSON 时用兜底选择器。
  }
  return runProbeInternal(selector)
}

/** P0 自检入口：直接读 DOM 回给网页，不经过后端。 */
async function runProbe(selector: string): Promise<ProbeReply> {
  const result = await runProbeInternal(selector)
  return {
    ok: result.ok,
    taskId: result.taskId,
    title: result.title,
    text: result.text,
    url: result.url,
    error: result.error,
  }
}

async function runProbeInternal(selector: string): Promise<ProbeResult> {
  const tabId = await findTaxTab()
  if (tabId === null) {
    return {
      type: MESSAGE.result,
      taskId: `err-${Date.now()}`,
      ok: false,
      title: '',
      text: '',
      url: '',
      error: IS_DEV
        ? `没有打开的税局页面。请先打开税局页面，或用 ${LOCAL_TEST_PAGE} 发起自检。`
        : '没有打开的税局页面。请先打开并登录电子税务局，再回到云财网页发起取数。',
    }
  }

  const taskId = nextTaskId()
  const resultPromise = new Promise<ProbeResult>((resolve) => waiters.set(taskId, resolve))

  // 老页面可能是在扩展装上之前就打开的，抓手不一定在；执行前补一次（脚本内部幂等）。
  await installPlainHook(tabId)

  // world: 'MAIN' 是关键：MV3 的 webRequest 拿不到响应体，
  // 只有注入到页面主世界才能 tap 到税局自己解密出的明文。
  await chrome.scripting.executeScript({
    target: { tabId },
    world: 'MAIN',
    files: ['inject.js'],
  })

  await dispatchToTab(tabId, { type: MESSAGE.dispatch, taskId, selector })

  const timeout = new Promise<never>((_, reject) =>
    setTimeout(() => {
      waiters.delete(taskId)
      reject(new Error('等待税局页面回传超时（10 秒）。'))
    }, 10_000),
  )

  return Promise.race([resultPromise, timeout])
}

function errorText(error: unknown): string {
  return error instanceof Error ? error.message : String(error)
}
