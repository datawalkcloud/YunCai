export interface DeclarationTodoRow {
  name: string
  dueDate: string
  status: string
  canCorrect?: true
}

export type DeclarationTodoReply =
  | { ok: true; rows: DeclarationTodoRow[] }
  | { ok: false; error: string }

/** 由 Chrome 序列化后在核对过的税局首页执行，辅助函数须定义在函数体内。 */
export function readDeclarationTodos(expectedTaxpayerNumber: string, origin: string): DeclarationTodoReply {
  if (location.origin !== origin ||
      location.pathname !== '/loginb/' || !document.body) {
    return { ok: false, error: '请打开已登录的电子税务局首页。' }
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

  const suffixNoise = /[\u2190-\u21BB\u21C0-\u21FF\u2300-\u23FF\u25A0-\u25FF\u2794-\u27BF\uE000-\uF8FF\uFE00-\uFE0F>》〉»›]+$/
  const stripChrome = (text: string) =>
    text.normalize('NFKC').replace(/\s+/g, '').replace(suffixNoise, '')
  const ownText = (element: Element) =>
    Array.from(element.childNodes)
      .filter((node) => node.nodeType === 3)
      .map((node) => node.textContent ?? '')
      .join('')

  const labels = Array.from(document.body.querySelectorAll<HTMLElement>('div, span, p, strong, b, label, a, i, em, li, h1, h2, h3, h4'))
  const hasLabel = (text: string) => {
    const expected = stripChrome(text)
    return labels.some((element) => {
      if (!isVisible(element)) return false
      return stripChrome(ownText(element)) === expected || stripChrome(element.textContent ?? '') === expected
    })
  }
  if (!hasLabel('我的待办') || !hasLabel('本期应申报')) {
    return { ok: false, error: '未找到税局首页的本期应申报栏目，请打开该栏目后重试。' }
  }
  const taxpayerVisible = labels.some((element) => isVisible(element) &&
    (ownText(element).trim() === expectedTaxpayerNumber ||
      (element.childElementCount === 0 && element.textContent?.trim() === expectedTaxpayerNumber)))
  if (!/^[0-9A-Z]{18}$/.test(expectedTaxpayerNumber) || !taxpayerVisible) {
    return { ok: false, error: '无法确认税局当前纳税人与云财账套一致，请核对税局首页和账套资料。' }
  }

  const headers = ['事项名称', '办理期限', '标签状态', '操作']
  const isHeaderRow = (row: HTMLTableRowElement) =>
    isVisible(row) && row.cells.length === headers.length &&
    Array.from(row.cells).every((cell, index) => isVisible(cell) && stripChrome(cell.innerText) === headers[index])

  const tables = Array.from(document.querySelectorAll('table'))
  const headerTables = tables.filter((table) => Array.from(table.rows).some(isHeaderRow))
  if (headerTables.length !== 1) {
    return { ok: false, error: '无法识别本期应申报表格，请打开税局首页的本期应申报栏目后重试。' }
  }
  const [headerTable] = headerTables
  const headerRowIndex = Array.from(headerTable.rows).findIndex(isHeaderRow)
  let visibleRows = Array.from(headerTable.rows).slice(headerRowIndex + 1).filter(isVisible)

  const empty = new Set(['暂无数据', '暂无应申报事项', '暂无待办事项', '暂无待办'])
  if (!visibleRows.length) {
    // 拆分表格只在同一表组件内配对，避免读入旁边的其他待办。
    const grid = headerTable.closest('.el-table, .ant-table, .t-table, .arco-table, .vxe-table, [role="grid"], [role="table"]')
    const container = grid ?? headerTable.parentElement
    const bodyTables = Array.from(container?.querySelectorAll('table') ?? []).filter((table) =>
      table !== headerTable && Array.from(table.rows).some((row) =>
        isVisible(row) && (row.cells.length === headers.length || empty.has(row.innerText.trim()))))
    if (bodyTables.length !== 1) {
      return { ok: false, error: '无法识别本期应申报表格，请打开税局首页的本期应申报栏目后重试。' }
    }
    visibleRows = Array.from(bodyTables[0].rows).filter(isVisible)
  }

  if (visibleRows.length === 1 && visibleRows[0].cells.length === 1 && empty.has(visibleRows[0].innerText.trim())) {
    return { ok: true, rows: [] }
  }
  if (!visibleRows.length || visibleRows.length > 200) {
    return { ok: false, error: '税局待办尚未加载或超出读取范围，请在税局首页核对。' }
  }

  const entryLabels = new Set(['更正/作废', '作废/更正'])
  const separatorPattern = /[\\／|｜、,，]+/g
  const buttonLabel = (element: HTMLElement) =>
    element.innerText.normalize('NFKC').replace(/[\s\uE000-\uF8FF]+/g, '').replace(separatorPattern, '/')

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
    const anchors = Array.from(cells[3].querySelectorAll<HTMLElement>('a, button, [role="button"], span, div'))
      .filter((element) => entryLabels.has(buttonLabel(element)) && isVisible(element))
    const entries = anchors.filter((element) => !anchors.some((child) => child !== element && element.contains(child)) &&
      !element.closest('[disabled], [aria-disabled="true"]'))
    const entry = status !== '已作废' && entries.length === 1 ? entries[0] : undefined
    rows.push({ name, dueDate, status, ...(entry ? { canCorrect: true } : {}) })
  }
  return { ok: true, rows }
}
