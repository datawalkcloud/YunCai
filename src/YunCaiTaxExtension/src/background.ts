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
import { MESSAGE } from './types'
import type { PollTask, SessionToken } from './apiClient'
import {
  checkHealth,
  clearCachedToken,
  createTask,
  exchangeTicket,
  getCachedToken,
  getTaskStatus,
  issueTicket,
  listTasks,
  pollTasks,
  reportProgress,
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
import { dispatchToTab, findTaxTab, isTaxPage } from './tabRegistry'
import { isProbeResult } from './actions/probeDom'
import { DEFAULT_API_BASE, IS_DEV, LOCAL_TEST_PAGE } from './config'

let seq = 0
const nextTaskId = () => `p0-${Date.now()}-${++seq}`

/** 收 content script 转发回来的结果，投给对应的等待者。 */
const waiters = new Map<string, (result: ProbeResult) => void>()

chrome.runtime.onMessage.addListener((message: unknown) => {
  if (!isProbeResult(message)) return
  const resolve = waiters.get(message.taskId)
  if (!resolve) return
  waiters.delete(message.taskId)
  resolve(message)
})

/** 网页通过 externally_connectable 直接唤醒插件，不走轮询。 */
chrome.runtime.onMessageExternal.addListener(
  (
    message: unknown,
    _sender: chrome.runtime.MessageSender,
    sendResponse: (reply: ProbeReply | StartReply) => void,
  ) => {
    if (!message || typeof message !== 'object') return false
    const request = message as { type?: string }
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
    if (['succeeded', 'failed', 'needs_human'].includes(status.status)) break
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

  const tasks = await pollTasks(baseUrl, session.token, 5)
  if (tasks.length === 0) {
    return { ok: true, processed: 0 }
  }

  let processed = 0
  for (const task of tasks) {
    try {
      await reportProgress(baseUrl, session.token, task.taskId, '插件已领取，准备读取税局页面')
      const probe = await executeTask(task, request.selector)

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
          }),
        })
      } else {
        await submitResult(baseUrl, task.taskId, {
          token: session.token,
          idempotencyKey: task.idempotencyKey,
          success: false,
          suggestion: probe.error ?? '取数失败',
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

  return { ok: true, processed }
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
