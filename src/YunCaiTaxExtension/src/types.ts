/** 网页 → background：发起一次 P0 示例任务。 */
export interface ProbeRequest {
  type: 'YUNCAI_PROBE'
  /** 要读取的 DOM 选择器，缺省读 body。 */
  selector?: string
}

/** background → content script：派发任务。 */
export interface ProbeDispatch {
  type: 'YUNCAI_DISPATCH'
  taskId: string
  selector: string
}

/** inject（MAIN world）→ content script → background：任务结果。 */
export interface ProbeResult {
  type: 'YUNCAI_PROBE_RESULT'
  taskId: string
  ok: boolean
  title: string
  text: string
  url: string
  error?: string
}

/** 统一回给网页的响应体。 */
export interface ProbeReply {
  ok: boolean
  taskId?: string
  title?: string
  text?: string
  url?: string
  error?: string
}

/** 网页 → background：P1 启动真实链路，带一次性票据与后端地址。 */
export interface StartRequest {
  type: 'YUNCAI_START'
  /** 后端 API 根地址；缺省取构建期注入的默认值（生产为 https://yuncai.datawalk.cn/api）。 */
  baseUrl: string
  /** 网页用云财 JWT 换来的一次性票据。 */
  ticket: string
  extensionId: string
  /** 要读取的 DOM 选择器（P1 用 probe 动作验证链路，真机取数后续替换）。 */
  selector?: string
}

/** background → 网页：一次 P1 运行的汇总回执。 */
export interface StartReply {
  ok: boolean
  /** 领取并处理的任务数。 */
  processed?: number
  error?: string
}

// ---------- Popup 弹窗 ↔ background 的内部消息 ----------

/** 弹窗查询连接与环境状态。 */
export interface PopupStatusRequest {
  type: 'YUNCAI_POPUP_STATUS'
  baseUrl: string
}

export interface PopupStatusReply {
  extensionId: string
  backendHealthy: boolean
  /** 当前缓存的短期 token 归属（账套 + 用户），无会话时为 null。 */
  session: { accountSetId: string; userId: string; expiresAt: string } | null
  taxTabCount: number
}

/** 弹窗一键发起取数：JWT 只在本次请求里用于换票据/建任务，用完不落盘。 */
export interface PopupStartRequest {
  type: 'YUNCAI_POPUP_START'
  baseUrl: string
  jwt: string
  accountSetId: string
  extensionId: string
  selector?: string
}

export interface PopupStartReply {
  ok: boolean
  processed?: number
  taskId?: string
  status?: string
  resultJson?: string
  suggestion?: string
  error?: string
}

/** 弹窗查询任务历史与结果（凭缓存 token）。 */
export interface PopupHistoryRequest {
  type: 'YUNCAI_POPUP_HISTORY'
  baseUrl: string
}

export interface TaskStatusView {
  taskId: string
  kind: number
  status: string
  success: boolean | null
  resultJson: string | null
  suggestion: string | null
  createdAt: string
  finishedAt: string | null
}

export interface PopupHistoryReply {
  tasks: TaskStatusView[]
  error?: string
}

export const MESSAGE = {
  probe: 'YUNCAI_PROBE',
  dispatch: 'YUNCAI_DISPATCH',
  result: 'YUNCAI_PROBE_RESULT',
  start: 'YUNCAI_START',
  /** content script → background：请把明文抓手装到这个 tab 的主世界。 */
  installHook: 'YUNCAI_INSTALL_HOOK',
  popupStatus: 'YUNCAI_POPUP_STATUS',
  popupStart: 'YUNCAI_POPUP_START',
  popupHistory: 'YUNCAI_POPUP_HISTORY',
  popupClear: 'YUNCAI_POPUP_CLEAR',
  /** webBridge → 网页：插件在云财站点上露个面，网页据此判断插件装没装。 */
  extensionReady: 'YUNCAI_EXTENSION_READY',
  /** 网页 → webBridge：插件装在页面加载之后时，网页主动问一声。 */
  extensionPing: 'YUNCAI_EXTENSION_PING',
} as const

/** postMessage 的 source 标记，避免和页面自身的消息混淆。 */
export const POST_SOURCE = 'yuncai-extension-bridge'
