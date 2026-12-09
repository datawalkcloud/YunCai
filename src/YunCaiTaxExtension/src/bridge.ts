import { POST_SOURCE } from './types'

/**
 * content script（isolated world） ↔ inject（MAIN world）的 postMessage 桥。
 * MAIN world 的 hook 拿到报文后 postMessage 到 window，content script 在这里收，
 * 再用 chrome.runtime.sendMessage 转给 background。P0 只有一条读取任务，
 * 但桥的形状按 P1 多任务复用设计：带 taskId、带 source 标记。
 */
export function onFromInject(handler: (payload: unknown) => void): void {
  window.addEventListener('message', (event) => {
    if (event.source !== window) return
    const data = event.data as { source?: string; payload?: unknown } | null
    if (data?.source !== POST_SOURCE) return
    handler(data.payload)
  })
}

/** content script 主动给 MAIN world 下指令。 */
export function postToInject(payload: unknown): void {
  window.postMessage({ source: POST_SOURCE, payload }, '*')
}
