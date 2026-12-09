/**
 * MAIN world 注入脚本：真正读页面 DOM 的地方。
 * 编译成 IIFE 后由 background 用 chrome.scripting.executeScript({ world: 'MAIN' }) 注入。
 * P0 只做「读一段 DOM 文本」验证链路；P1 在这里挂 fetch / XHR / JSON.parse 的 hook，
 * 拿税局页面解密后的明文报文，形式与这里完全一致：postMessage 出 window 给 content script。
 */
import { MESSAGE, POST_SOURCE } from './types'
import type { ProbeDispatch, ProbeResult } from './types'

declare global {
  interface Window {
    __yuncaiInjected?: boolean
  }
}

if (!window.__yuncaiInjected) {
  window.__yuncaiInjected = true

  window.addEventListener('message', (event) => {
    if (event.source !== window) return
    const data = event.data as { source?: string; payload?: ProbeDispatch } | null
    if (data?.source !== POST_SOURCE) return
    if (data.payload?.type !== MESSAGE.dispatch) return

    const { taskId, selector } = data.payload
    let result: ProbeResult

    try {
      const element = document.querySelector(selector || 'body')
      result = {
        type: MESSAGE.result,
        taskId,
        ok: true,
        title: document.title,
        text: (element?.textContent ?? '').trim().slice(0, 2000),
        url: location.href,
      }
    } catch (error) {
      result = {
        type: MESSAGE.result,
        taskId,
        ok: false,
        title: document.title,
        text: '',
        url: location.href,
        error: error instanceof Error ? error.message : String(error),
      }
    }

    window.postMessage({ source: POST_SOURCE, payload: result }, '*')
  })
}
