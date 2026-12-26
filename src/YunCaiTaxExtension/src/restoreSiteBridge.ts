/** 扩展重载时为已打开的云财页面重新建立连接。 */
export async function restoreSiteBridge(): Promise<void> {
  const declaration = chrome.runtime.getManifest().content_scripts?.find(
    script => script.js?.includes('webBridge.js'),
  )
  if (!declaration?.js?.length || !declaration.matches?.length) return

  const { js: files, matches } = declaration
  // 云财站点的匹配规则由清单生成器写成精确 origin + /*。
  const origins = new Set(matches.map(match => match.slice(0, -2)))
  const tabs = await chrome.tabs.query({ url: matches })
  await Promise.allSettled(tabs.map(async ({ id: tabId }) => {
    if (tabId === undefined) return
    const frame = await chrome.webNavigation.getFrame({ tabId, frameId: 0 })
    if (!frame?.documentId || !origins.has(new URL(frame.url).origin)) return
    // 绑定已核验的文档，避免标签页在查询与注入之间导航到其他站点。
    await chrome.scripting.executeScript({ target: { tabId, documentIds: [frame.documentId] }, files })
  }))
}
