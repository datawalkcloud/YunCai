import { MESSAGE } from '../types'
import type { ProbeDispatch, ProbeResult } from '../types'

/** 类型守卫：把 postMessage 带回的未知对象收窄成任务结果。 */
export function isProbeResult(payload: unknown): payload is ProbeResult {
  if (!payload || typeof payload !== 'object') return false
  const candidate = payload as Partial<ProbeResult>
  return (
    candidate.type === MESSAGE.result &&
    typeof candidate.taskId === 'string' &&
    typeof candidate.ok === 'boolean'
  )
}

/** 默认派发参数：P0 无外部参数时读整页文本。 */
export function defaultDispatch(taskId: string): ProbeDispatch {
  return { type: MESSAGE.dispatch, taskId, selector: 'body' }
}
