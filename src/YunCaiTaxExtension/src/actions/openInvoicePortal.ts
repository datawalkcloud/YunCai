/** 只激活浙江税局首页的发票业务入口，单点登录由税局自己处理。 */
export function openInvoicePortal(): boolean {
  if (location.origin !== 'https://etax.zhejiang.chinatax.gov.cn:8443' || location.pathname !== '/loginb/') return false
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
    const own = url.origin === location.origin || url.origin === 'https://dppt.zhejiang.chinatax.gov.cn:8443'
    if (url.protocol !== 'javascript:' && (!own || url.username || url.password)) return false
  }
  entry.click()
  return true
}
