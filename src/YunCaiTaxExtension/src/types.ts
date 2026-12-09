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
  /** 后端 API 根地址，如 http://localhost:5271/api。 */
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

export const MESSAGE = {
  probe: 'YUNCAI_PROBE',
  dispatch: 'YUNCAI_DISPATCH',
  result: 'YUNCAI_PROBE_RESULT',
  start: 'YUNCAI_START',
} as const

/** postMessage 的 source 标记，避免和页面自身的消息混淆。 */
export const POST_SOURCE = 'yuncai-extension-bridge'
