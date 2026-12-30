/**
 * 云财站点上的桥：网页靠它判断「浏览器插件装没装、是不是同一个插件」。
 *
 * 为什么要单独一个 content script：网页不能假设自己知道扩展 ID——
 * Chrome 商店、Edge 商店各自的扩展 ID 不同，开发者模式加载的又是第三个。
 * 写死任何一个都会在别的渠道上误判成「没装插件」。
 * 让插件自己在自家站点上露个面，网页只认「有没有收到插件的招呼」。
 *
 * 通道降级就靠它：网页检测不到插件时，自动走服务器上的 Playwright 通道，
 * 插件在不在都不影响用户能把数取回来。
 */
import { MESSAGE, POST_SOURCE } from './types'

declare global {
  interface Window {
    __yuncaiWebBridgeInstalled?: boolean
  }
}

/** 往页面广播「插件在」，带上扩展 ID 与版本，网页好显示。 */
function announce(): void {
  let extensionId: string | undefined
  let version: string
  try {
    const runtime = chrome.runtime
    extensionId = runtime?.id
    if (!extensionId) return
    version = runtime.getManifest().version
  } catch (error) {
    // 浏览器抛出的异常可能来自不同执行环境，按消息识别失效上下文。
    if (
      typeof error === 'object' && error !== null && 'message' in error &&
      typeof error.message === 'string' && /^Extension context invalidated\.?$/.test(error.message)
    ) return
    throw error
  }

  window.postMessage(
    {
      source: POST_SOURCE,
      payload: {
        type: MESSAGE.extensionReady,
        extensionId,
        version,
        enterpriseQuery: true,
        taxKindsQuery: true,
        correctionMenu: true,
        certificateIssue: true,
        certificateDocuments: true,
        financialReports: true,
        invoicePageFetch: true,
        bankStatements: true,
        sharedTaxPortal: true,
      },
    },
    '*',
  )
}

// 清单注入和重载恢复可能覆盖同一文档，网页探测只需一个监听器。
if (!window.__yuncaiWebBridgeInstalled) {
  window.__yuncaiWebBridgeInstalled = true
  window.addEventListener('message', (event) => {
    if (event.source !== window) return
    const data = event.data as { source?: string; payload?: { type?: string } } | null
    if (data?.source !== POST_SOURCE) return
    if (data.payload?.type !== MESSAGE.extensionPing) return
    announce()
  })
  announce()
}
