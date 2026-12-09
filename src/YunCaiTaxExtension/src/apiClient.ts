/**
 * 云财后端插件通道的 HTTP 客户端。挂在 background service worker 上运行，
 * 只凭短期 token 办事——云财 JWT 始终留在网页侧，绝不进插件。
 *
 * baseUrl 由网页唤醒消息带来（默认 http://localhost:5271/api），token 缓存在 chrome.storage.session，
 * service worker 被回收后 token 仍在（session 存储随浏览器会话，不随 worker 生命周期）。
 */

const TOKEN_KEY = 'yuncai.extension.token'

export interface SessionToken {
  token: string
  accountSetId: string
  userId: string
  expiresAt: string
}

export interface PollTask {
  taskId: string
  accountSetId: string
  kind: number
  payload: string
  idempotencyKey: string
  createdAt: string
}

export async function exchangeTicket(
  baseUrl: string,
  ticket: string,
  extensionId: string,
): Promise<SessionToken> {
  const reply = await postJson<SessionToken>(`${baseUrl}/TaxExtension/session/exchange`, {
    ticket,
    extensionId,
  })
  await chrome.storage.session.set({ [TOKEN_KEY]: reply })
  return reply
}

export async function getCachedToken(): Promise<SessionToken | null> {
  const stored = await chrome.storage.session.get(TOKEN_KEY)
  const token = stored[TOKEN_KEY] as SessionToken | undefined
  if (!token || Date.parse(token.expiresAt) <= Date.now()) return null
  return token
}

export async function pollTasks(baseUrl: string, token: string, maxTasks = 5): Promise<PollTask[]> {
  return postJson<PollTask[]>(`${baseUrl}/TaxExtension/tasks/poll`, { token, maxTasks })
}

export async function reportProgress(
  baseUrl: string,
  token: string,
  taskId: string,
  message: string,
): Promise<void> {
  await postJson(`${baseUrl}/TaxExtension/tasks/${taskId}/progress`, { token, message })
}

export interface ResultPayload {
  token: string
  idempotencyKey: string
  success: boolean
  resultJson?: string
  suggestion?: string
  needsHuman?: boolean
}

export async function submitResult(
  baseUrl: string,
  taskId: string,
  result: ResultPayload,
): Promise<{ taskId: string; accepted: boolean }> {
  return postJson(`${baseUrl}/TaxExtension/tasks/${taskId}/result`, result)
}

async function postJson<T>(url: string, body: unknown): Promise<T> {
  const response = await fetch(url, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  })
  const text = await response.text()
  if (!response.ok) {
    throw new Error(parseError(text, response.status))
  }
  return (text ? JSON.parse(text) : undefined) as T
}

function parseError(text: string, status: number): string {
  try {
    const parsed = JSON.parse(text) as { message?: string }
    if (parsed.message) return parsed.message
  } catch {
    // 非 JSON 响应，回退到状态码。
  }
  return `后端返回 ${status}`
}
