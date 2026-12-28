/** 只激活已核验省份税局首页的发票业务入口，单点登录由税局自己处理；注入参数须可序列化，故传域名而非函数。 */
export function openInvoicePortal(homeOrigin: string, dpptHostname: string): boolean {
  if (location.origin !== homeOrigin || location.pathname !== '/loginb/') return false
  const labels = Array.from(document.querySelectorAll<HTMLElement>('a, button, [role="button"], [role="menuitem"], span, div, li'))
    .filter((element) => element.innerText?.trim() === '发票业务' && element.getClientRects().length > 0 &&
      getComputedStyle(element).visibility === 'visible' &&
      !element.closest('[hidden], [aria-hidden="true"], [disabled], [aria-disabled="true"]'))
  const leaves = labels.filter((element) => !labels.some((other) => other !== element && element.contains(other)))
  const entries = [...new Set(leaves.map((element) =>
    element.closest<HTMLElement>('a, button, [role="button"], [role="menuitem"]') ?? element))]
  if (entries.length !== 1) return false
  const [entry] = entries
  if (entry instanceof HTMLAnchorElement && entry.hasAttribute('href')) {
    const url = new URL(entry.href, location.href)
    // 入口只许指向本省首页同源或本省官方数电票平台，其余域名一律视为非官方。
    const own = url.origin === location.origin ||
      (url.protocol === 'https:' && !url.username && !url.password && url.hostname === dpptHostname &&
        (url.port === '' || url.port === '8443'))
    if (url.protocol !== 'javascript:' && (!own || url.username || url.password)) return false
  }
  entry.click()
  return true
}
