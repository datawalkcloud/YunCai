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
import { exchangeTicket, getCachedToken, pollTasks, reportProgress, submitResult } from './apiClient'
import type { ProbeReply, ProbeRequest, ProbeResult, StartReply, StartRequest } from './types'
import { dispatchToTab, findTaxTab } from './tabRegistry'
import { isProbeResult } from './actions/probeDom'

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

/** P1 主链路：票据换 token → 领任务 → 逐个执行 → 回传结果。 */
async function runSession(request: StartRequest): Promise<StartReply> {
  const baseUrl = (request.baseUrl ?? 'http://localhost:5271').replace(/\/$/, '')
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
      error: '没有打开的税局页面。请先打开税局页面，或用 http://localhost:5174/test.html 发起自检。',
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
