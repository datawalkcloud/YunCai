/** 仅在已核对纳税人的临时首页展开办税菜单，不触发任何表单操作。 */
export async function openCorrectionMenu(origin: string): Promise<boolean> {
  const atHome = () => location.origin === origin && location.pathname === '/loginb/'
  const deadline = Date.now() + 8000
  const visible = (el: HTMLElement) => el.getClientRects().length > 0 &&
    !el.closest('[hidden],[aria-hidden=true],[aria-disabled=true]') && getComputedStyle(el).visibility === 'visible'
  const exact = (text: string, selector = 'span,div,li,a,p,h3,h4,label,[role=menuitem]') => {
    const all = Array.from(document.querySelectorAll<HTMLElement>(selector))
      .filter((el) => visible(el) && el.innerText.replace(/\s/g, '') === text)
    return all.filter((el) => !all.some((other) => other !== el && el.contains(other)))
  }
  const wait = async (ready: () => boolean, until = deadline) => {
    while (atHome() && Date.now() < until) {
      if (ready()) return true
      await new Promise((resolve) => setTimeout(resolve, 150))
    }
    return false
  }
  const expand = async (name: string, ready: () => boolean) => {
    if (!await wait(() => exact(name).length === 1)) return false
    const [el] = exact(name)
    el.dispatchEvent(new MouseEvent('mouseover', { bubbles: true }))
    for (const item of [el, el.parentElement, el.closest('li')]) item?.dispatchEvent(new MouseEvent('mouseenter'))
    if (await wait(ready, Math.min(deadline, Date.now() + 600))) return true
    if (!atHome() || !el.isConnected || !visible(el)) return false
    el.click()
    return wait(ready)
  }
  const category = () => exact('税费申报及缴纳').length === 1
  if (!atHome() || (!category() && !await expand('我要办税', category))) return false
  // 限定在“申报更正”分组中，排除最近使用、批量入口和其他同名链接。
  const target = () => {
    const headings = exact('申报更正', 'span,div,li,a,p,h2,h3,h4,h5,strong,label')
    const links = exact('申报更正与作废', 'a,[role=link]')
    if (headings.length !== 1) return
    for (let parent = headings[0].parentElement; parent && parent !== document.body; parent = parent.parentElement) {
      const matches = links.filter((link) => parent?.contains(link))
      if (matches.length) return matches.length === 1 ? matches[0] : undefined
    }
  }
  if (!await expand('税费申报及缴纳', () => !!target())) return false
  const link = target()
  if (!link || !atHome()) return false
  link.click()
  return true
}
