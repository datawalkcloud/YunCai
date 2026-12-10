/**
 * content script：运行在税局页面的 isolated world。
 * 它本身不碰页面 DOM，只做三件事：
 *   1. 收 background 派来的任务，postMessage 转发给 MAIN world 的 inject；
 *   2. 收 inject 回传的结果，用 chrome.runtime.sendMessage 转给 background；
 *   3. 页面一加载就请 background 把「明文抓手」插进主世界——页面脚本随时可能取数，
 *      抓手晚一步就抓不到刚解出来的那份明文。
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

// 兜底路径：正常情况下 background 已经用 registerContentScripts 把抓手注册成
// document_start 的 MAIN world 内容脚本，这里再要一次是幂等的，不会重复包装。
// 之所以还要走这一趟，是因为老版本内核不支持 MAIN world 注册。
void chrome.runtime.sendMessage({ type: MESSAGE.installHook }).catch(() => {
  // background 还没醒（极早期的 race）时忽略，注册那条路会兜住。
})
