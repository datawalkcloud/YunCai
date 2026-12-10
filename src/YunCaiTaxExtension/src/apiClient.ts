/**
 * 云财后端插件通道的 HTTP 客户端。挂在 background service worker 上运行，
 * 只凭短期 token 办事——云财 JWT 始终留在网页侧，绝不进插件。
 *
 * baseUrl 由网页唤醒消息带来（缺省取 src/config.ts 的构建期默认值），token 缓存在 chrome.storage.session，
 * service worker 被回收后 token 仍在（session 存储随浏览器会话，不随 worker 生命周期）。
 */

const TOKEN_KEY = 'yuncai.extension.token'

export interface SessionToken {
  token: string
  accountSetId: string
  userId: string
  expiresAt: string
  /** 换到 token 时的后端地址：续跑时没有别的来源能知道该连哪个后端。 */
  baseUrl?: string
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
  // 连同后端地址一起缓存：service worker 被回收后，续跑时才知道该连哪儿。
  const cached: SessionToken = { ...reply, baseUrl }
  await chrome.storage.session.set({ [TOKEN_KEY]: cached })
  return cached
}

export async function getCachedToken(): Promise<SessionToken | null> {
  const stored = await chrome.storage.session.get(TOKEN_KEY)
  const token = stored[TOKEN_KEY] as SessionToken | undefined
  if (!token || Date.parse(token.expiresAt) <= Date.now()) return null
  return token
}

export async function clearCachedToken(): Promise<void> {
  await chrome.storage.session.remove(TOKEN_KEY)
}

/** 后端探活：/health 含数据库连通检查。 */
export async function checkHealth(baseUrl: string): Promise<boolean> {
  try {
    const response = await fetch(`${baseUrl}/health`)
    return response.ok
  } catch {
    return false
  }
}

/** 网页侧换票据（弹窗代网页发起时使用 JWT，仅内存不落盘）。 */
export async function issueTicket(
  baseUrl: string,
  accountSetId: string,
  jwt: string,
  extensionId: string,
): Promise<{ ticket: string; expiresAt: string }> {
  return postJson(`${baseUrl}/TaxExtension/${accountSetId}/session/ticket`, { extensionId }, jwt)
}

/** 网页侧建任务。 */
export async function createTask(
  baseUrl: string,
  accountSetId: string,
  jwt: string,
  kind: number,
  payload: string,
): Promise<{ taskId: string; idempotencyKey?: string }> {
  return postJson(`${baseUrl}/TaxExtension/${accountSetId}/tasks`, { kind, payload }, jwt)
}

/** 网页侧查任务状态与原始报文。 */
export async function getTaskStatus(
  baseUrl: string,
  accountSetId: string,
  jwt: string,
  taskId: string,
): Promise<{
  taskId: string
  status: string
  success: boolean | null
  resultJson: string | null
  suggestion: string | null
  createdAt: string
  finishedAt: string | null
}> {
  return getJson(`${baseUrl}/TaxExtension/${accountSetId}/tasks/${taskId}/status`, jwt)
}

/** 插件凭短期 token 查自己的任务历史。 */
export async function listTasks(
  baseUrl: string,
  token: string,
  take = 20,
): Promise<Array<{
  taskId: string
  kind: number
  status: string
  success: boolean | null
  resultJson: string | null
  suggestion: string | null
  createdAt: string
  finishedAt: string | null
}>> {
  return postJson(`${baseUrl}/TaxExtension/tasks/list`, { token, take })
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

/**
 * 上报「环境未就绪」：没有税局页面、页面还停在登录环节。
 * 服务端把任务转成 waiting_environment——不算失败，等环境就绪后可以重新领走续跑。
 */
export async function reportWaitingEnvironment(
  baseUrl: string,
  token: string,
  taskId: string,
  message: string,
): Promise<void> {
  await postJson(`${baseUrl}/TaxExtension/tasks/${taskId}/waiting-environment`, { token, message })
}

/**
 * 问服务端该打开哪个税局页面：按账套里保存的报税地区解析出该省电子税务局首页。
 * 地区表只在服务端维护一份（契约层的 TaxPortalRegions），插件不自己拼域名。
 */
export async function getPortalUrl(
  baseUrl: string,
  token: string,
): Promise<{ url: string; region: string | null }> {
  return postJson(`${baseUrl}/TaxExtension/portal-url`, { token })
}

/** 心跳：告诉服务端插件还活着（带 token 才能定位到账套）。 */
export async function sendHeartbeat(
  baseUrl: string,
  token: string,
  version: string,
): Promise<void> {
  await postJson(`${baseUrl}/TaxExtension/plugin/heartbeat`, {
    token,
    extensionId: chrome.runtime.id,
    version,
  })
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

async function postJson<T>(url: string, body: unknown, jwt?: string): Promise<T> {
  const response = await fetch(url, {
    method: 'POST',
    headers: {
      'Content-Type': 'application/json',
      ...(jwt ? { Authorization: `Bearer ${jwt}` } : {}),
    },
    body: JSON.stringify(body),
  })
  const text = await response.text()
  if (!response.ok) {
    throw new Error(parseError(text, response.status))
  }
  return (text ? JSON.parse(text) : undefined) as T
}

async function getJson<T>(url: string, jwt: string): Promise<T> {
  const response = await fetch(url, { headers: { Authorization: `Bearer ${jwt}` } })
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
