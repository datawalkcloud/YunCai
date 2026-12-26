export interface DeclarationTodoRow {
  name: string
  dueDate: string
  status: string
  canCorrect?: true
}

export type DeclarationTodoReply =
  | { ok: true; rows: DeclarationTodoRow[] }
  | { ok: false; error: string }

/** 由 Chrome 序列化后在税局首页执行，辅助函数须定义在函数体内。 */
export function readDeclarationTodos(expectedTaxpayerNumber: string): DeclarationTodoReply {
  if (location.origin !== 'https://etax.zhejiang.chinatax.gov.cn:8443' ||
      location.pathname !== '/loginb/' || !document.body) {
    return { ok: false, error: '请打开已登录的浙江电子税务局首页。' }
  }

  function isVisible(element: HTMLElement): boolean {
    if (element.getClientRects().length === 0) return false
    for (let current: HTMLElement | null = element; current; current = current.parentElement) {
      const style = getComputedStyle(current)
      if (current.hidden || current.getAttribute('aria-hidden') === 'true' ||
          style.visibility !== 'visible' || style.opacity === '0') return false
    }
    return true
  }

  const labels = Array.from(document.body.querySelectorAll<HTMLElement>('div, span, p, strong, b, label, a, h1, h2, h3, h4'))
    .filter((element) => element.childElementCount === 0)
  const hasLabel = (text: string) =>
    labels.some((element) => element.textContent?.trim() === text && isVisible(element))
  if (!hasLabel('我的待办') || !hasLabel('本期应申报')) {
    return { ok: false, error: '未找到浙江税局首页的本期应申报栏目，请打开该栏目后重试。' }
  }
  if (!/^[0-9A-Z]{18}$/.test(expectedTaxpayerNumber) || !hasLabel(expectedTaxpayerNumber)) {
    return { ok: false, error: '无法确认税局当前纳税人与云财账套一致，请核对税局首页和账套资料。' }
  }

  const headers = ['事项名称', '办理期限', '标签状态', '操作']
  const tables = Array.from(document.querySelectorAll('table')).filter((table) => {
    const row = Array.from(table.rows).find(isVisible)
    return row?.cells.length === headers.length &&
      Array.from(row.cells).every((cell, index) => isVisible(cell) && cell.innerText.trim() === headers[index])
  })
  if (tables.length !== 1) {
    return { ok: false, error: '无法识别本期应申报表格，请打开税局首页的本期应申报栏目后重试。' }
  }
  const [table] = tables
  const visibleRows = Array.from(table.rows).filter(isVisible).slice(1)
  const empty = new Set(['暂无数据', '暂无应申报事项', '暂无待办事项', '暂无待办'])
  if (visibleRows.length === 1 && visibleRows[0].cells.length === 1 && empty.has(visibleRows[0].innerText.trim())) {
    return { ok: true, rows: [] }
  }
  if (!visibleRows.length || visibleRows.length > 200) {
    return { ok: false, error: '税局待办尚未加载或超出读取范围，请在税局首页核对。' }
  }

  const rows: DeclarationTodoRow[] = []
  for (const row of visibleRows) {
    const cells = Array.from(row.cells)
    if (cells.length !== 4 || !cells.slice(0, 3).every((cell) => isVisible(cell) && cell.colSpan === 1 && cell.rowSpan === 1)) {
      return { ok: false, error: '税局待办列发生变化，请在税局首页核对。' }
    }
    const [name, dueDate, status] = cells.slice(0, 3).map((cell) => cell.innerText.trim())
    const date = new Date(dueDate)
    if (!name || name.length > 120 || !status || status.length > 30 ||
        !/^\d{4}-\d{2}-\d{2}$/.test(dueDate) || Number.isNaN(date.getTime()) ||
        date.toISOString().slice(0, 10) !== dueDate) {
      return { ok: false, error: '税局返回的待办字段不完整，请在税局首页核对。' }
    }
    const anchors = Array.from(cells[3].querySelectorAll<HTMLElement>('a, button, [role="button"], span'))
      .filter((element) => {
        const label = element.innerText.normalize('NFKC').replace(/\s/g, '').replaceAll('\\', '/')
        return (label === '更正/作废' || label === '作废/更正') && isVisible(element) &&
          !element.closest('[disabled], [aria-disabled="true"]')
      })
    const entries = anchors.filter((element) => !anchors.some((parent) => parent !== element && parent.contains(element)))
    const entry = status !== '已作废' && entries.length === 1 ? entries[0] : undefined
    rows.push({ name, dueDate, status, ...(entry ? { canCorrect: true } : {}) })
  }
  return { ok: true, rows }
}
