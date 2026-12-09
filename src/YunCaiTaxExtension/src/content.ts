/**
 * content script：运行在税局页面的 isolated world。
 * 它本身不碰页面 DOM，只做两件事：
 *   1. 收 background 派来的任务，postMessage 转发给 MAIN world 的 inject；
 *   2. 收 inject 回传的结果，用 chrome.runtime.sendMessage 转给 background。
 */
import { onFromInject, postToInject } from './bridge'
import { MESSAGE } from './types'
import type { ProbeDispatch } from './types'
import { isProbeResult } from './actions/probeDom'

onFromInject((payload) => {
  if (!isProbeResult(payload)) return
  void chrome.runtime.sendMessage(payload)
})

chrome.runtime.onMessage.addListener((message: unknown) => {
  if (!message || typeof message !== 'object') return
  const dispatch = message as ProbeDispatch
  if (dispatch.type !== MESSAGE.dispatch) return
  postToInject(dispatch)
})
