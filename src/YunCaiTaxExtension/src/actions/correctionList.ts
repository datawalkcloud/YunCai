export interface CorrectionRow {
  position: number
  form: string
  periodStart: string
  periodEnd: string
  declaredOn: string
  amount: string
  actions: ('更正' | '作废')[]
}

export type CorrectionListReply =
  | { ok: true; rows: CorrectionRow[] }
  | { ok: true; opened: true }
  | { ok: false; error: string }

/** 从办理清单读取税局当前公开的可用操作。origin 必填，定位时仅滚动到申报表。 */
export async function browseCorrectionList(origin: string, from: string, to: string, selected: CorrectionRow | null, open: boolean): Promise<CorrectionListReply> {
  const stopAt = Date.now() + 32_000
  const visible = (node: HTMLElement) => node.getClientRects().length > 0 &&
    !node.closest('[hidden], [aria-hidden="true"]') && getComputedStyle(node).visibility === 'visible'
  const normalize = (value: string) => value.normalize('NFKC').replace(/\s/g, '')
  const columns = ['序号', '申报表单', '所属期起', '所属期止', '申报日期', '应补退税额', '操作']
  const sleep = () => new Promise<void>((resolve) => setTimeout(resolve, 250))
  const activeRoute = () => location.origin === origin &&
    location.pathname === '/sbzx/view/ggsfsb/' && location.hash.split('?')[0] === '#/declare/correct'

  const wait = async (check: () => boolean, ms = 2500) => {
    const until = Math.min(stopAt, Date.now() + ms)
    while (activeRoute() && Date.now() < until) {
      if (check()) return true
      await sleep()
    }
    return false
  }
  // 同页还有「税款所属期」，只在「申报日期」对应的容器内找起止框。
  function fields() {
    for (const label of document.querySelectorAll<HTMLElement>('label,span,div')) {
      if (!visible(label) || normalize(label.innerText).replace(/[*:]/g, '') !== '申报日期') continue
      for (let box = label.parentElement; box && box !== document.body; box = box.parentElement) {
        const inputs = Array.from(box.querySelectorAll('input')).filter(visible)
        if (inputs.length === 2 && !box.innerText.includes('税款所属期')) return inputs
        if (inputs.length > 2) break
      }
    }
    return []
  }
  const matchesDates = () => {
    const [start, end] = fields()
    return start?.value === from && end?.value === to
  }
  // 双月范围控件的左右日历各有年月选择框，按子面板匹配，避免命中另一月的同一天。
  const panels = () => Array.from(document.querySelectorAll<HTMLElement>(
    '.t-date-picker__panel,.t-date-range-picker__panel .t-date-picker__panel-content,.el-date-range-picker__content,.ant-picker-panel',
  )).filter((p) => visible(p) && p.querySelector('td'))
  async function pick(input: HTMLInputElement, date: string, index: number) {
    if (!activeRoute() || input.disabled) return false
    input.focus()
    input.click()
    if (!input.readOnly) {
      Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value')?.set?.call(input, date)
      input.dispatchEvent(new Event('input', { bubbles: true }))
    }
    if (!await wait(() => panels().length > 0, 1000)) {
      if (input.readOnly) return false
      input.dispatchEvent(new Event('change', { bubbles: true }))
      input.blur()
      return input.value === date
    }
    const [year, month, day] = date.split('-').map(Number)
    const picker = (panel: HTMLElement, re: RegExp) =>
      Array.from(panel.querySelectorAll('input')).find((el) => visible(el) && re.test(normalize(el.value)))
    const sameMonth = (panel: HTMLElement) => Number(picker(panel, /^\d{4}$/)?.value) === year &&
      parseInt(picker(panel, /^\d{1,2}月$/)?.value ?? '') === month
    const target = () => panels().find(sameMonth) ?? panels()[index] ?? panels()[0]
    for (const [pattern, value] of [[/^\d{4}$/, year], [/^\d{1,2}月$/, month]] as const) {
      const panel = target()
      if (!panel) return false
      const field = picker(panel, pattern)
      if (!field) return false
      if (parseInt(field.value) === value) continue
      field.click()
      const options = () => Array.from(document.querySelectorAll<HTMLElement>('li,[role=option]'))
        .filter((el) => visible(el) && pattern.test(normalize(el.innerText)) && parseInt(el.innerText) === value &&
          !el.closest('[aria-disabled=true],.t-is-disabled,.is-disabled'))
      if (!await wait(() => options().length === 1)) return false
      options()[0].click()
      if (!await wait(() => !!target() && parseInt(picker(target(), pattern)?.value ?? '') === value)) return false
    }
    const cells = () => panels().filter(sameMonth).flatMap((p) => Array.from(p.querySelectorAll('td')))
      .filter((cell) => visible(cell) && cell.innerText.trim() === String(day) &&
        !/additional|disabled|prev-month|next-month/.test(cell.className) && !cell.closest('[aria-disabled=true]'))
    if (!await wait(() => cells().length === 1)) return false
    cells()[0].click()
    await sleep()
    return true
  }
  if (!await wait(() => fields().length === 2, 8000))
    return { ok: false, error: '未能识别申报更正与作废页面的申报日期。' }
  if (!matchesDates()) {
    for (const [i, date] of [from, to].entries()) {
      const field = fields()[i]
      if (!field || !await pick(field, date, i)) return { ok: false, error: '税局申报日期选择失败，请核对查询区间。' }
    }
  }
  // 部分范围控件确认后仍保持展开，模拟点击表单外的空白处收起。
  if (activeRoute() && matchesDates() && panels().length) {
    for (const type of ['mousedown', 'mouseup', 'click'])
      document.body.dispatchEvent(new MouseEvent(type, { bubbles: true }))
  }
  if (!await wait(() => matchesDates() && !panels().length))
    return { ok: false, error: '税局未确认申报日期区间。' }
  const buttons = Array.from(document.querySelectorAll<HTMLElement>('button,[role=button]'))
    .filter((el) => visible(el) && normalize(el.innerText) === '查询' && !el.matches(':disabled,[aria-disabled=true]'))
  if (buttons.length !== 1) return { ok: false, error: '无法唯一确定申报更正与作废查询按钮。' }
  const busy = () => Array.from(document.querySelectorAll<HTMLElement>('.t-loading,.el-loading-mask,.ant-spin-spinning,[aria-busy=true]')).some(visible)
  let refreshed = false
  const observer = new MutationObserver((events) => {
    if (events.some((event) => (event.target as Element).parentElement?.closest('tbody,.t-table,.t-pagination') ||
        (event.target instanceof Element && event.target.matches('tbody,.t-table,.t-pagination')) ||
        Array.from(event.addedNodes).some((node) => node instanceof Element && node.matches('tbody,.t-table,.t-loading')))) refreshed = true
  })
  observer.observe(document.body, { subtree: true, childList: true, characterData: true })
  try {
    buttons[0].click()
    if (!await wait(() => refreshed && !busy(), 9000)) return { ok: false, error: '未确认更正清单已刷新，请重试。' }
    await sleep()
  } finally {
    observer.disconnect()
  }

  function snapshot() {
    if (!activeRoute() || !matchesDates() || busy() || /查询失败|登录失效|请重新登录|系统异常/.test(document.body.innerText)) return undefined
    const headers = Array.from(document.querySelectorAll('tr')).filter((row) => visible(row) &&
      row.cells.length === columns.length && Array.from(row.cells).every((cell, index) =>
        normalize(cell.innerText).replace(/[()]/g, '') === columns[index]))
    if (headers.length !== 1) return undefined
    const header = headers[0]
    // 有些表格组件将表头和表身分别渲染为 table。
    const grid = header.closest('.el-table, .ant-table, .t-table, .arco-table, .vxe-table, [role="grid"]') ?? header.closest('table')
    if (!grid) return undefined
    const items = Array.from(grid.querySelectorAll<HTMLTableRowElement>('tbody tr')).filter((row) => row !== header && visible(row))
    const entries: { row: Omit<CorrectionRow, 'position'>; node: HTMLTableRowElement }[] = []
    for (const node of items) {
      if (node.cells.length !== columns.length) continue
      const [, form, start, end, date, amount, operation] = Array.from(node.cells)
      const dates = [start, end, date].map((cell) => cell.innerText.trim())
      if (!dates.every((value) => /^\d{4}-\d{2}-\d{2}$/.test(value)) || dates[2] < from || dates[2] > to) return undefined
      const links = Array.from(operation.querySelectorAll<HTMLElement>('a, button, [role="button"], span'))
        .filter((link) => visible(link) && !link.closest('[disabled], [aria-disabled="true"]'))
      const actions = (['更正', '作废'] as const).filter((label) => links.some((link) => normalize(link.innerText) === label))
      const formName = (form.querySelector<HTMLElement>('[title]')?.title || form.innerText).trim()
      entries.push({ row: { form: formName, periodStart: dates[0], periodEnd: dates[1], declaredOn: dates[2],
        amount: amount.innerText.trim(), actions }, node })
    }
    const empty = entries.length === 0 && Array.from(grid.querySelectorAll<HTMLElement>('td, div, span, p')).some((node) =>
      ['暂无数据', '暂无记录'].includes(node.innerText.trim()) && visible(node))
    if (!entries.length && !empty) return undefined
    const pagers = Array.from(document.querySelectorAll<HTMLElement>(
      '.el-pagination, .ant-pagination, .t-pagination, .arco-pagination, .vxe-pager, [role="navigation"]',
    )).filter(visible)
    const pager = pagers.find((node) => /共\s*\d+\s*(?:条|项数据)/.test(node.innerText)) ?? (pagers.length === 1 ? pagers[0] : undefined)
    const totalText = /共\s*(\d+)\s*(?:条|项数据)/.exec(pager?.innerText ?? document.body.innerText)
    const next = pager?.querySelector<HTMLElement>(
      '.btn-next, .ant-pagination-next button, .t-pagination__btn-next, .t-pagination__btn-next-icon, .arco-pagination-item-next, .vxe-pager--next-btn, [aria-label="下一页"], [title="下一页"]',
    )
    return { entries, total: totalText ? Number(totalText[1]) : undefined,
      next: next && visible(next) && !next.closest('[disabled], [aria-disabled="true"], .is-disabled, .t-is-disabled, .ant-pagination-disabled') ? next : undefined }
  }

  let expectedTotal: number | undefined
  let previous = ''
  const rows: CorrectionRow[] = []
  const matches = (row: CorrectionRow) => selected && normalize(row.form) === normalize(selected.form) &&
    row.periodStart === selected.periodStart && row.periodEnd === selected.periodEnd &&
    row.declaredOn === selected.declaredOn && normalize(row.amount) === normalize(selected.amount) &&
    selected.actions.every((action) => row.actions.includes(action))

  while (activeRoute() && Date.now() < stopAt) {
    const page = snapshot()
    const signature = page && JSON.stringify(page.entries.map(({ row }) => row))
    if (!page || !signature || signature === previous) {
      await sleep()
      continue
    }
    previous = signature
    if (page.total === undefined || page.total > 500 || (!page.entries.length && page.total > 0)) break
    expectedTotal ??= page.total
    if (page.total !== expectedTotal) break
    if (open && !selected) return { ok: true, opened: true }
    const offset = rows.length
    const current = page.entries.map(({ row }, index) => ({ ...row, position: offset + index + 1 }))
    if (offset + current.length > 500 || (page.total !== undefined && offset + current.length > page.total)) break
    if (selected && selected.position <= offset + current.length) {
      const index = selected.position - offset - 1
      if (index < 0 || !matches(current[index])) break
      const { node } = page.entries[index]
      node.style.outline = '2px solid #2875e3'
      node.style.outlineOffset = '-2px'
      node.scrollIntoView({ block: 'center' })
      return { ok: true, opened: true }
    }
    rows.push(...current)
    if (page.total === rows.length) {
      if (!selected) return { ok: true, rows }
      break
    }
    if (!page.next || rows.length >= 500) break
    page.next.click()
    await sleep()
  }
  return { ok: false, error: selected
    ? '未能定位仍可办理的申报表，请重新同步税局清单。'
    : '未能完整读取税局更正与作废清单，请确认税局已登录后重试。' }
}
