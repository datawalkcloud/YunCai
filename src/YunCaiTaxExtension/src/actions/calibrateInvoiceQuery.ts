/** 仅用于采集页面本身使用的查询参数，保留税局表单的默认条件。 */
export async function calibrateInvoiceQuery(): Promise<boolean> {
  const deadline = Date.now() + 5_000
  do {
    if (location.origin !== 'https://dppt.zhejiang.chinatax.gov.cn:8443' ||
        location.pathname.replace(/\/$/, '') !== '/invoice-query/invoice-query') return false
    const text = document.body?.innerText ?? ''
    if (/电票平台会话已失效|电局账号已退出|数电票平台登录已失效/.test(text)) return false
    const visible = (element: HTMLElement) => element.getClientRects().length > 0 &&
      !element.closest('[hidden], [aria-hidden="true"]') && getComputedStyle(element).visibility === 'visible'
    // 验证弹层由税局处理，不能把它后面的查询按钮当成可用入口。
    const dialog = Array.from(document.querySelectorAll<HTMLElement>('[role="dialog"], .t-dialog, .t-modal'))
      .some(visible)
    if (!dialog && text.includes('查询类型') && text.includes('开票日期')) {
      const buttons = Array.from(document.querySelectorAll<HTMLElement>('button, [role="button"]')).filter((button) =>
        button.innerText.trim() === '查询' && visible(button) &&
        !button.closest('[disabled], [aria-disabled="true"], [aria-busy="true"], .t-is-disabled, .t-is-loading'))
      if (buttons.length === 1) {
        buttons[0].click()
        return true
      }
    }
    await new Promise<void>((resolve) => setTimeout(resolve, 150))
  } while (Date.now() < deadline)
  return false
}
