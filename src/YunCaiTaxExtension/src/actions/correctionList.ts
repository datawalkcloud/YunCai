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

/** 从办理清单读取税局当前公开的可用操作。定位时仅滚动到申报表。 */
export async function browseCorrectionList(selected?: CorrectionRow): Promise<CorrectionListReply> {
  const stopAt = Date.now() + 14_000
  const visible = (node: HTMLElement) => node.getClientRects().length > 0 &&
    !node.closest('[hidden], [aria-hidden="true"]') && getComputedStyle(node).visibility === 'visible'
  const normalize = (value: string) => value.normalize('NFKC').replace(/\s/g, '')
  const columns = ['序号', '申报表单', '所属期起', '所属期止', '申报日期', '应补退税额', '操作']
  const sleep = () => new Promise<void>((resolve) => setTimeout(resolve, 250))
  const activeRoute = () => location.origin === 'https://etax.zhejiang.chinatax.gov.cn:8443' &&
    location.pathname === '/sbzx/view/ggsfsb/' && location.hash.split('?')[0] === '#/declare/correct'

  function snapshot() {
    if (!activeRoute()) return undefined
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
      if (!dates.every((value) => /^\d{4}-\d{2}-\d{2}$/.test(value))) continue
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
    const pager = pagers.find((node) => /共\s*\d+\s*条/.test(node.innerText)) ?? (pagers.length === 1 ? pagers[0] : undefined)
    const totalText = /共\s*(\d+)\s*条/.exec(pager?.innerText ?? document.body.innerText)
    const next = pager?.querySelector<HTMLElement>(
      '.btn-next, .ant-pagination-next button, .t-pagination__btn-next, .arco-pagination-item-next, .vxe-pager--next-btn, [aria-label="下一页"], [title="下一页"]',
    )
    return { entries, total: totalText ? Number(totalText[1]) : undefined,
      next: next && visible(next) && !next.closest('[disabled], [aria-disabled="true"], .is-disabled, .ant-pagination-disabled') ? next : undefined }
  }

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
    if (page.total === rows.length || (page.total === undefined && !page.next)) {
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
