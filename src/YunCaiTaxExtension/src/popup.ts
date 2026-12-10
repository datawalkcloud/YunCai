/**
 * 工具栏弹窗 UI 逻辑。面向普通用户：主区只讲「能不能用、怎么用、最近结果」，
 * 技术字段（服务器地址、扩展 ID、调试参数）收在「更多设置」折叠区里。
 *
 * 所有后端调用都通过内部消息交给 background，让 JWT 留在弹窗内存、
 * 由 background 一次性换票后立即丢弃，不写任何存储。
 */
import { DEFAULT_API_BASE, DEFAULT_SITE_URL, ENV_NAME } from './config'
import { MESSAGE } from './types'
import type {
  PopupHistoryReply,
  PopupStartReply,
  PopupStatusReply,
  TaskStatusView,
} from './types'

const BASE_KEY = 'yuncai.extension.baseUrl'
const SITE_KEY = 'yuncai.extension.siteUrl'
const THEME_KEY = 'yuncai.extension.theme'
const DEFAULT_BASE = DEFAULT_API_BASE
const DEFAULT_SITE = DEFAULT_SITE_URL

function el<T extends HTMLElement>(id: string): T {
  return document.getElementById(id) as T
}

function baseUrl(): string {
  return (el<HTMLInputElement>('cfg-base').value.trim() || DEFAULT_BASE).replace(/\/$/, '')
}

function siteUrl(): string {
  return (el<HTMLInputElement>('cfg-site').value.trim() || DEFAULT_SITE).replace(/\/$/, '')
}

function send<T>(message: unknown): Promise<T> {
  return new Promise((resolve, reject) => {
    if (typeof chrome === 'undefined' || !chrome?.runtime?.sendMessage) {
      reject(new Error('缺少扩展运行环境，请用 Chrome 工具栏图标打开本弹窗。'))
      return
    }
    chrome.runtime.sendMessage(message, (reply: T) => {
      const err = chrome.runtime.lastError
      if (err) reject(new Error(err.message))
      else resolve(reply)
    })
  })
}

// ---------- 外观：跟随系统 / 手动覆盖 ----------
type ThemeMode = 'auto' | 'light' | 'dark'

async function loadTheme(): Promise<ThemeMode> {
  let mode: ThemeMode = 'auto'
  try {
    const stored = await chrome.storage.local.get(THEME_KEY)
    mode = (stored[THEME_KEY] as ThemeMode) || 'auto'
  } catch {
    // 存储不可用时跟随系统
  }
  applyTheme(mode)
  return mode
}

function applyTheme(mode: ThemeMode): void {
  const root = document.documentElement
  if (mode === 'auto') root.removeAttribute('data-theme')
  else root.setAttribute('data-theme', mode)
}

async function cycleTheme(): Promise<void> {
  const current = await loadTheme()
  const next: ThemeMode = current === 'auto' ? 'light' : current === 'light' ? 'dark' : 'auto'
  await chrome.storage.local.set({ [THEME_KEY]: next })
  applyTheme(next)
  updateThemeButton(next)
  setFoot(next)
}

function updateThemeButton(mode: ThemeMode): void {
  el('btn-theme').textContent = mode === 'auto' ? '外观：跟随系统' : mode === 'light' ? '外观：明亮' : '外观：暗黑'
}

function setFoot(mode: ThemeMode): void {
  el('foot').textContent =
    mode === 'auto'
      ? '云财报税助手 · 外观跟随系统'
      : `云财报税助手 · 外观已手动设为${mode === 'light' ? '明亮' : '暗黑'}`
}

// ---------- 配置 ----------
async function loadConfig(): Promise<void> {
  try {
    const stored = await chrome.storage.local.get([BASE_KEY, SITE_KEY])
    el<HTMLInputElement>('cfg-base').value = (stored[BASE_KEY] as string) || DEFAULT_BASE
    el<HTMLInputElement>('cfg-site').value = (stored[SITE_KEY] as string) || DEFAULT_SITE
  } catch {
    el<HTMLInputElement>('cfg-base').value = DEFAULT_BASE
    el<HTMLInputElement>('cfg-site').value = DEFAULT_SITE
  }
}

el('btn-save').addEventListener('click', async () => {
  await chrome.storage.local.set({
    [BASE_KEY]: baseUrl(),
    [SITE_KEY]: siteUrl(),
  })
  await refreshStatus()
  el('foot').textContent = '地址已保存'
})

// ---------- 状态：用人话讲清楚能不能用 ----------
async function refreshStatus(): Promise<void> {
  const status = el('status')
  const icon = el('status-icon')
  const title = el('status-title')
  const desc = el('status-desc')
  const steps = el('steps')

  try {
    const reply = await send<PopupStatusReply>({ type: MESSAGE.popupStatus, baseUrl: baseUrl() })
    el('s-base').textContent = baseUrl()
    el('s-extid').textContent = reply.extensionId
    el('s-session').textContent = reply.session ? '已登录' : '未登录'
    el('s-tabs').textContent = `${reply.taxTabCount} 个`

    if (!reply.backendHealthy) {
      status.className = 'status bad'
      icon.textContent = '!'
      title.textContent = '连不上云财服务器'
      desc.textContent = '请检查网络，或稍后重试'
      steps.hidden = true
      return
    }
    if (reply.taxTabCount === 0) {
      status.className = 'status warn'
      icon.textContent = '!'
      title.textContent = '可以用了'
      desc.textContent = '建议先打开电子税务局并登录'
      steps.hidden = false
      return
    }
    status.className = 'status'
    icon.textContent = '✓'
    title.textContent = '一切正常'
    desc.textContent = '电子税务局页面已就绪，随时可以取数'
    steps.hidden = true
  } catch (error) {
    status.className = 'status bad'
    icon.textContent = '!'
    title.textContent = '检查失败'
    desc.textContent = errorText(error)
    steps.hidden = true
  }
}

el('btn-refresh').addEventListener('click', refreshStatus)

// ---------- 取数 ----------
el('btn-open').addEventListener('click', async () => {
  await chrome.tabs.create({ url: siteUrl() })
})

// ---------- 最近记录：用普通话描述 ----------
async function refreshHistory(): Promise<void> {
  const container = el('history')
  const actions = el('history-actions')
  try {
    const reply = await send<PopupHistoryReply>({ type: MESSAGE.popupHistory, baseUrl: baseUrl() })
    if (reply.error || reply.tasks.length === 0) {
      container.innerHTML = '<div class="empty">还没有取数记录</div>'
      actions.hidden = true
      return
    }
    container.textContent = ''
    reply.tasks.slice(0, 5).forEach((task) => container.appendChild(renderTask(task)))
    actions.hidden = false
  } catch (error) {
    container.innerHTML = '<div class="empty">读取记录失败</div>'
    actions.hidden = true
  }
}

function renderTask(task: TaskStatusView): HTMLElement {
  const row = document.createElement('div')
  row.className = 'record'

  const top = document.createElement('div')
  top.className = 'top'
  const what = document.createElement('span')
  what.className = 'what'
  what.textContent = kindLabel(task.kind)
  const tag = document.createElement('span')
  tag.className = 'tag' + (task.status === 'succeeded' ? '' : ' bad')
  tag.textContent = task.status === 'succeeded' ? '成功' : task.status === 'failed' ? '失败' : '待处理'
  top.append(what, tag)

  const when = document.createElement('div')
  when.className = 'note'
  when.textContent = formatTime(task.createdAt) + (task.suggestion ? ' · ' + task.suggestion : '')

  row.append(top, when)
  return row
}

function kindLabel(kind: number): string {
  return (
    ({
      1: '读取税局页面',
      2: '取税费种',
      3: '取申报记录',
      4: '取缴款信息',
      5: '取完税证明',
      6: '取发票',
    } as Record<number, string>)[kind] ?? '取数'
  )
}

function formatTime(iso: string): string {
  const d = new Date(iso)
  if (Number.isNaN(d.getTime())) return iso
  const now = new Date()
  const sameDay = d.toDateString() === now.toDateString()
  const hm = d.toLocaleTimeString('zh-CN', { hour: '2-digit', minute: '2-digit', hour12: false })
  return sameDay ? `今天 ${hm}` : `${d.getMonth() + 1}月${d.getDate()}日 ${hm}`
}

el('btn-history').addEventListener('click', refreshHistory)

// ---------- 进阶区：调试与退出 ----------
el('btn-run').addEventListener('click', async () => {
  const jwt = el<HTMLInputElement>('run-jwt').value.trim()
  const rawAccount = el<HTMLInputElement>('run-account').value.trim()
  // 兼容 Guid.ToString("N") 的 32 位连写格式
  const accountId = /^[0-9a-f]{32}$/i.test(rawAccount)
    ? rawAccount.replace(/^([0-9a-f]{8})([0-9a-f]{4})([0-9a-f]{4})([0-9a-f]{4})([0-9a-f]{12})$/i, '$1-$2-$3-$4-$5')
    : rawAccount
  const selector = el<HTMLInputElement>('run-selector').value.trim()
  const log = el('run-log')

  if (!jwt || !accountId) {
    log.textContent = '请先填写登录凭证与账套 ID。'
    return
  }
  log.textContent = '进行中：换票据 → 建任务 → 读取页面…'
  try {
    const reply = await send<PopupStartReply>({
      type: MESSAGE.popupStart,
      baseUrl: baseUrl(),
      jwt,
      accountSetId: accountId,
      extensionId: chrome.runtime.id,
      selector,
    })
    log.textContent = [
      `状态：${reply.status ?? (reply.ok ? '成功' : '失败')}`,
      `任务：${reply.taskId ?? '—'}`,
      `结果：${reply.resultJson ?? reply.suggestion ?? '（无）'}`,
    ].join('\n')
    if (reply.ok) {
      await refreshStatus()
      await refreshHistory()
    }
  } catch (error) {
    log.textContent = '✗ ' + errorText(error)
  }
})

el('btn-clear').addEventListener('click', async () => {
  try {
    await send({ type: MESSAGE.popupClear })
    await refreshStatus()
    await refreshHistory()
    el('run-log').textContent = '已退出登录，下次取数需重新建立会话。'
  } catch (error) {
    el('run-log').textContent = '✗ ' + errorText(error)
  }
})

el('btn-theme').addEventListener('click', () => {
  void cycleTheme()
})

function errorText(error: unknown): string {
  return error instanceof Error ? error.message : String(error)
}

// ---------- 初始化 ----------
void (async () => {
  await loadConfig()
  const mode = await loadTheme()
  updateThemeButton(mode)
  setFoot(mode)
  await Promise.all([refreshStatus(), refreshHistory()])
})()
