type InvoicePageResult =
  | { ok: true; total: number; rows: Record<string, string>[]; counterpartyOnly?: true }
  | { ok: false; error: string }

export type InvoicePageCommand = 'search' | 'next'

/** 在隔离世界操作可见控件，并只读取本次查询重新渲染的表格。expectedOrigin 为初次观察核验过的官方 dppt 精确 origin。 */
export async function driveInvoicePage(
  expectedOrigin: string, command: InvoicePageCommand, start: string, end: string, direction: 1 | 2,
  expectedPage: number, waitMs: number,
): Promise<InvoicePageResult> {
  const sleep = (ms: number): Promise<void> => new Promise<void>((r) => setTimeout(r, ms))

  const isVisible = (el: Element | null | undefined): el is HTMLElement => {
    if (!el) return false
    if (el.getClientRects().length === 0) return false
    const s = getComputedStyle(el as HTMLElement)
    return s.visibility !== 'hidden' && s.display !== 'none'
  }

  const pathOk = (): boolean =>
    location.origin === expectedOrigin &&
    /^\/invoice-query\/invoice-query\/?$/.test(location.pathname)

  const DATE_RE = /^\d{4}-\d{2}-\d{2}$/

  const waitFor = async (fn: () => boolean, timeoutMs: number, stepMs = 150): Promise<boolean> => {
    const deadline = Date.now() + timeoutMs
    for (;;) {
      if (blocked()) return false
      if (fn()) return true
      if (Date.now() >= deadline) return false
      await sleep(stepMs)
    }
  }

  const findQueryButton = (): HTMLElement | null => {
    const primary = Array.from(
      document.querySelectorAll<HTMLElement>('.t-button--variant-base.t-button--theme-primary'),
    ).filter(
      (b) =>
        isVisible(b) &&
        !(b as HTMLButtonElement).disabled &&
        !b.closest('[aria-disabled="true"], .t-is-disabled') &&
        (b.textContent ?? '').trim() === '查询',
    )
    if (primary.length === 1) return primary[0]
    const loose = Array.from(document.querySelectorAll<HTMLElement>('button, .t-button')).filter(
      (b) =>
        isVisible(b) &&
        !(b as HTMLButtonElement).disabled &&
        !b.closest('[aria-disabled="true"], .t-is-disabled') &&
        (b.textContent ?? '').trim() === '查询',
    )
    return loose.length === 1 ? loose[0] : null
  }

  const typeItem = (): HTMLElement | null => {
    const items = Array.from(document.querySelectorAll<HTMLElement>('.t-form-item__gjbq')).filter(isVisible)
    return items.length === 1 ? items[0] : null
  }

  const typeInput = (): HTMLInputElement | null => {
    const item = typeItem()
    if (!item) return null
    return (
      (item.querySelector('input.t-select__input') as HTMLInputElement | null) ??
      (item.querySelector('.t-input__inner') as HTMLInputElement | null) ??
      (item.querySelector('input') as HTMLInputElement | null)
    )
  }

  const inPanel = (el: Element | null): boolean =>
    !!el?.closest(
      '.t-date-picker__panel-container, .t-date-range-picker__panel-container, .t-date-picker__panel, .t-date-range-picker__panel',
    )

  /** 只取真实日期触发框（排除面板内输入框、禁用/不可见项），按文档顺序。 */
  const dateTriggers = (): HTMLInputElement[] => {
    const usable = (i: HTMLInputElement) => i.getClientRects().length > 0 && !i.disabled && !inPanel(i)
    const seen = new Set<HTMLInputElement>()
    const out: HTMLInputElement[] = []
    const add = (nodes: NodeListOf<HTMLInputElement>) => {
      for (const i of Array.from(nodes)) {
        if (seen.has(i) || !usable(i)) continue
        seen.add(i)
        out.push(i)
      }
    }
    add(document.querySelectorAll<HTMLInputElement>('.t-date-picker input, .t-date-range-picker input'))
    if (out.length < 2) add(document.querySelectorAll<HTMLInputElement>('input[placeholder*="日期"]'))
    out.sort((a, b) => (a.compareDocumentPosition(b) & Node.DOCUMENT_POSITION_FOLLOWING ? -1 : 1))
    return out.length === 2 ? out : []
  }

  const visiblePanel = (): HTMLElement | null => {
    const containers = Array.from(
      document.querySelectorAll<HTMLElement>(
        '.t-date-picker__panel-container, .t-date-range-picker__panel-container',
      ),
    ).filter(isVisible)
    if (containers.length) return containers[containers.length - 1]
    const inners = Array.from(
      document.querySelectorAll<HTMLElement>('.t-date-picker__panel, .t-date-range-picker__panel'),
    ).filter(isVisible)
    return inners[inners.length - 1] ?? null
  }

  const anyPanelVisible = (): boolean => {
    const els = Array.from(
      document.querySelectorAll<HTMLElement>(
        '.t-date-picker__panel-container, .t-date-range-picker__panel-container, .t-date-picker__panel, .t-date-range-picker__panel',
      ),
    )
    return els.some((e) => isVisible(e))
  }

  const readPanelView = (): { y: number; m: number } | null => {
    const p = visiblePanel()
    if (!p) return null
    let y = 0
    let m = 0
    p.querySelectorAll('input').forEach((i) => {
      const v = (i.value || '').trim()
      if (/^\d{4}$/.test(v)) y = parseInt(v, 10)
      const mm = /(\d{1,2})\s*月/.exec(v)
      if (mm) m = parseInt(mm[1], 10)
    })
    return y && m ? { y, m } : null
  }

  const closePanel = async (): Promise<void> => {
    if (!anyPanelVisible()) return
    const active = document.activeElement
    if (active instanceof HTMLElement) active.blur()
    for (const type of ['mousedown', 'mouseup', 'click']) {
      document.body.dispatchEvent(new MouseEvent(type, { bubbles: true, cancelable: true, view: window }))
    }
    await waitFor(() => !anyPanelVisible(), 800, 100)
    if (anyPanelVisible()) {
      const key = { key: 'Escape', code: 'Escape', keyCode: 27, bubbles: true }
      document.activeElement?.dispatchEvent(new KeyboardEvent('keydown', key))
      document.dispatchEvent(new KeyboardEvent('keydown', key))
      await waitFor(() => !anyPanelVisible(), 800, 100)
    }
  }

  const setNativeValue = (input: HTMLInputElement, v: string): void => {
    const proto = HTMLInputElement.prototype
    const desc = Object.getOwnPropertyDescriptor(proto, 'value')
    if (desc?.set) desc.set.call(input, v)
    else input.value = v
    input.dispatchEvent(new Event('input', { bubbles: true }))
    input.dispatchEvent(new Event('change', { bubbles: true }))
  }

  const tryNativeFill = async (idx: number, date: string): Promise<boolean> => {
    const t = dateTriggers()[idx]
    if (!t || t.readOnly || t.closest('.t-date-picker, .t-date-range-picker')) return false
    t.focus()
    setNativeValue(t, date)
    t.blur()
    const kept = await waitFor(() => dateTriggers()[idx]?.value === date, 1500, 150)
    await closePanel()
    return kept
  }

  const openTriggerPanel = async (idx: number): Promise<boolean> => {
    for (let attempt = 0; attempt < 3; attempt++) {
      await closePanel()
      const t = dateTriggers()[idx]
      if (!t || blocked()) return false
      t.focus()
      t.click()
      if (await waitFor(() => anyPanelVisible(), 3000, 150)) return true
    }
    return false
  }

  /** 面板翻月（[0]=上月、[2]=下月），每次点击后轮询等视图真正变化。 */
  const navigatePanel = async (date: string): Promise<boolean> => {
    const parts = date.split('-').map(Number)
    const ty = parts[0]
    const tm = parts[1]
    const deadline = Date.now() + 25_000
    while (Date.now() < deadline) {
      const v = readPanelView()
      if (!v) return false
      const dist = (ty - v.y) * 12 + (tm - v.m)
      if (dist === 0) return true
      const p = visiblePanel()
      if (!p) return false
      const btn = p.querySelectorAll('button')[dist > 0 ? 2 : 0] as HTMLElement | undefined
      if (!btn || !isVisible(btn) || blocked()) return false
      btn.click()
      const moved = await waitFor(() => {
        const v2 = readPanelView()
        return !!v2 && (v2.y !== v.y || v2.m !== v.m)
      }, 2000, 150)
      if (!moved) return false
    }
    const v = readPanelView()
    return !!v && v.y === ty && v.m === tm
  }

  /** 点日格：可用面板内唯一、文本一致、非补位（additional/prev/next）的可见日格。 */
  const pickDay = async (date: string): Promise<boolean> => {
    const td = String(parseInt(date.split('-')[2], 10))
    const p = visiblePanel()
    if (!p) return false
    const cells = Array.from(p.querySelectorAll<HTMLElement>('td')).filter(
      (c) =>
        isVisible(c) &&
        (c.textContent ?? '').trim() === td &&
        !c.closest('[aria-disabled="true"], .t-is-disabled') &&
        !/additional|prev-month|next-month/.test(c.className || ''),
    )
    if (cells.length !== 1 || blocked()) return false
    const el = (cells[0].querySelector('[class*="cell-inner"]') as HTMLElement | null) ?? cells[0]
    el.click()
    return true
  }

  const fillDateViaPanel = async (idx: number, date: string): Promise<boolean> => {
    if (!(await openTriggerPanel(idx))) return false
    if (!(await navigatePanel(date))) {
      await closePanel()
      return false
    }
    if (!(await pickDay(date))) {
      await closePanel()
      return false
    }
    const ok = await waitFor(() => dateTriggers()[idx]?.value === date, 2500, 200)
    await closePanel()
    return ok
  }

  const setQueryType = async (label: string): Promise<boolean> => {
    const input = typeInput()
    if (!input) return false
    if ((input.value || '').trim() === label) return true
    const item = typeItem() as HTMLElement
    input.focus()
    input.click()
    const found = await waitFor(() => {
      const opts = Array.from(document.querySelectorAll<HTMLElement>('.t-select-option')).filter(isVisible)
      return opts.some((o) => (o.textContent ?? '').trim() === label)
    }, 3000, 150)
    if (!found) {
      for (const type of ['mousedown', 'mouseup', 'click']) {
        document.body.dispatchEvent(new MouseEvent(type, { bubbles: true, cancelable: true, view: window }))
      }
      return false
    }
    const opt = Array.from(document.querySelectorAll<HTMLElement>('.t-select-option'))
      .filter(isVisible)
      .filter((o) => (o.textContent ?? '').trim() === label && !o.closest('[aria-disabled="true"], .t-is-disabled'))
    if (opt.length !== 1 || blocked()) return false
    opt[0].click()
    return waitFor(() => (typeInput()?.value || '').trim() === label, 2500, 150)
  }

  const blocked = (): string | undefined => {
    if (!pathOk()) return '已离开税局全量发票查询页面。'
    const alerts = Array.from(document.querySelectorAll<HTMLElement>(
      '[role="alert"], [role="dialog"], .t-dialog, .t-message, .t-drawer',
    )).filter(isVisible)
    const status = alerts.map((item) => item.innerText).join(' ') || document.body?.innerText?.slice(0, 250) || ''
    if (/会话.{0,5}(失效|过期)|登录.{0,5}(失效|过期|超时)|重新登录|电局账号已退出/.test(status)) {
      return '税局数电票会话已失效，请重新登录电子税务局后取票。'
    }
    if (/查询超时|请求超时/.test(status)) return '税局页面报告查询超时。'
    if (Array.from(document.querySelectorAll('input[type="password"], input[placeholder*="验证码"]')).some(isVisible) ||
        alerts.some((item) => item.matches('[role="dialog"], .t-dialog, .t-drawer')) ||
        /请.{0,12}(完成验证|身份验证|输入验证码|拖动滑块)|无权|权限不足|访问受限|操作频繁|查询失败/.test(status)) {
      return '税局页面提示需要验证、授权或处理错误，请查看税局提示后重试。'
    }
    return undefined
  }

  const busy = () => Array.from(document.querySelectorAll(
    '.t-table .t-loading, .t-loading__mask, .t-loading__overlay, [aria-busy="true"]',
  )).some(isVisible)
  const normalized = (cell: HTMLElement) => cell.innerText.replace(/\s+/g, '').trim()
  const aliases: Record<string, RegExp> = {
    digital: /^(数电票号码|数电发票号码|数电号码|电子发票号码)$/,
    fphm: /^(发票号码|发票代码及号码|发票代码和号码)$/,
    gmfmc: /^(购买方|购方)名称$/,
    gmfnsrsbh: /^(购买方|购方)(纳税人识别号|纳税识别号|识别号|税号|统一社会信用代码)$/,
    xsfmc: /^(销售方|销方)名称$/,
    xsfnsrsbh: /^(销售方|销方)(纳税人识别号|纳税识别号|识别号|税号|统一社会信用代码)$/,
    counterpartyName: /^购[/／]销方名称$/,
    counterpartyTaxNumber: /^购[/／]销方(?:纳税人)?识别号$/,
    kprq: /^开票(日[期]|时间)$/,
    fplxmc: /^(发票类型|发票种类|票种|票种名称)$/,
    hjje: /^(金额|合计金额|不含税金额)([（(]元[）)])?$/,
    hjse: /^(税额|合计税额)([（(]元[）)])?$/,
    jshj: /^价税合计([（(]元[）)])?$/,
  }
  const matching = <T extends HTMLElement>(root: ParentNode, selector: string) =>
    Array.from(root.querySelectorAll<T>(selector)).filter(isVisible)
  const pagers = () => matching<HTMLElement>(document, '.t-pagination')
  const tableOwner = (table: HTMLTableElement) => table.closest('.t-table') ?? table
  const tableCopies = '.t-date-picker__panel, .t-date-range-picker__panel, [class*="t-table__fixed"]'
  const result = (loadingCompleted: boolean): InvoicePageResult | undefined => {
    const tables = matching<HTMLTableElement>(document, 'table').filter((table) =>
      !table.closest(tableCopies))
    const candidates = tables.flatMap((table) => {
      const lastHeader = table.tHead?.rows.item((table.tHead?.rows.length ?? 0) - 1)
      if (!lastHeader) return []
      const headers = Array.from(lastHeader.cells)
      const indices = Object.fromEntries(Object.entries(aliases).map(([key, rule]) => [key,
        headers.flatMap((cell, index) => isVisible(cell) && rule.test(normalized(cell)) ? [index] : []),
      ]))
      return indices.digital.length || indices.fphm.length ? [{ table, headers, indices }] : []
    })
    if (!candidates.length) return undefined
    const wrapper = tableOwner(candidates[0].table)
    if (candidates.some(({ table }) => tableOwner(table) !== wrapper)) {
      return { ok: false, error: '发现多张独立的发票结果表，无法确定查询结果。' }
    }
    const bodies = matching<HTMLTableSectionElement>(wrapper, 'tbody').filter((body) => {
      const table = body.closest('table')
      return table && tableOwner(table) === wrapper && !table.closest(tableCopies) &&
        Array.from(body.rows).some(isVisible) && (!table.tHead || candidates.some((candidate) => candidate.table === table))
    })
    if (bodies.length > 1) return { ok: false, error: '发现多份发票明细，无法核对查询结果。' }
    // 滚动表格会分开渲染表头和表身，也可能保留一份粘性表头。优先使用明细所在表的表头。
    const bodyHeader = candidates.find(({ table }) => table === bodies[0]?.parentElement)
    const { headers, indices } = bodyHeader ?? candidates[0]
    if (!bodyHeader && candidates.some((candidate) => candidate.headers.length !== headers.length ||
      Object.entries(indices).some(([key, columns]) => columns.join(',') !== candidate.indices[key].join(',')))) {
      return { ok: false, error: '发票结果的表头列不一致，无法核对查询结果。' }
    }
    const allPagers = pagers()
    const ownPagers = allPagers.filter((item) => wrapper.contains(item))
    if (ownPagers.length > 1) return undefined
    const pagerEl = ownPagers[0] ?? (allPagers.length === 1 ? allPagers[0] : undefined)
    if (allPagers.length > 1 && pagerEl === undefined) return undefined
    const readTotal = (text: string): number | undefined => {
      const values = [...new Set(Array.from(text.matchAll(/共\s*([\d,，]+)\s*(?:条|项)/g),
        (item) => Number(item[1].replace(/[,，]/g, ''))))]
      return values.length === 1 && Number.isSafeInteger(values[0]) ? values[0] : undefined
    }
    let total = pagerEl ? readTotal(pagerEl.innerText) : undefined
    // 税局表格的分页组件可能不是同一种控件：分页元素里找不到总数时，退回页面正文里的「共 N 条」。
    if (total === undefined) total = readTotal(document.body?.innerText ?? '')
    const active = pagerEl ? matching<HTMLElement>(pagerEl,
      '[aria-current="page"], .t-pagination__number.t-is-active, .t-pagination__number[aria-current="true"], .t-pagination__number.t-button--theme-primary') : []
    const activePage = active.length === 1 ? normalized(active[0]) : ''
    if (active.length > 1 || (activePage && /^\d+$/.test(activePage) && Number(activePage) !== expectedPage)) return undefined

    const noMatches = /^(未查询到(?:相关|符合条件的)?(?:数据|发票|记录)|当前条件下无数据|查询结果为空)[。！!]?$/
    const emptyLabel = /^(暂无数据|没有数据|无数据|暂无记录)[。]?$/
    const emptyLabels = matching<HTMLElement>(wrapper, '.t-table__empty').filter((cell) =>
      !cell.closest(tableCopies) && (cell.closest('.t-table') ?? cell.closest('table')) === wrapper)
    const bodyRows = bodies[0] ? Array.from(bodies[0].rows).filter(isVisible) : []
    const emptyTexts = [...emptyLabels, ...bodyRows.flatMap((row) => Array.from(row.cells).filter(isVisible))].map(normalized)
    const explicitEmpty = emptyTexts.some((text) => noMatches.test(text))
    const empty = explicitEmpty || emptyTexts.some((text) => emptyLabel.test(text))
    if (total === 0 || total === undefined) {
      // 税局可能隐藏零条结果的分页。通用空提示须同时有一次可观察的加载完成。
      const completedEmpty = total === 0 ? empty : explicitEmpty || (loadingCompleted && empty)
      const onlyEmptyRows = bodyRows.every((row) => row.cells.length === 1 &&
        (noMatches.test(normalized(row.cells[0])) || emptyLabel.test(normalized(row.cells[0]))))
      return command === 'search' && completedEmpty && onlyEmptyRows ? { ok: true, total: 0, rows: [] } : undefined
    }
    if (!bodyRows.length || empty || total < bodyRows.length) return undefined
    const [ownTaxNumber, partnerName, partnerTaxNumber] = direction === 1
      ? ['xsfnsrsbh', 'gmfmc', 'gmfnsrsbh']
      : ['gmfnsrsbh', 'xsfmc', 'xsfnsrsbh']
    // 通用表头只展示交易对方。当前纳税人由进入数电票平台前的官方身份核验确认。
    const counterpartyOnly = !indices[ownTaxNumber].length && !indices[partnerName].length &&
      !indices[partnerTaxNumber].length && indices.counterpartyName.length === 1 && indices.counterpartyTaxNumber.length === 1
    const necessary = ['kprq', 'fplxmc', 'hjse', ...(counterpartyOnly ? [] : [ownTaxNumber, partnerName])]
    if (Object.values(indices).some((columns) => columns.length > 1) ||
        necessary.some((key) => !indices[key].length) || (!indices.hjje.length && !indices.jshj.length)) {
      const found = headers.map(normalized).filter(Boolean).slice(0, 16).join('/')
      return { ok: false, error: '税局发票表缺少唯一可核对的日期、票种、购销方或金额税额列（表头：' + (found || '无') + '）。' }
    }
    const rows: Record<string, string>[] = []
    for (const row of bodyRows) {
      if (row.cells.length !== headers.length || Array.from(row.cells).some((cell) => cell.colSpan !== 1)) {
        return { ok: false, error: '税局发票表头与数据行的列数不一致。' }
      }
      const record: Record<string, string> = {}
      for (const [key, columns] of Object.entries(indices)) {
        const cell = row.cells[columns[0]]
        if (isVisible(cell)) record[key] = cell.innerText.trim()
      }
      if (counterpartyOnly) {
        record[partnerName] = record.counterpartyName
        record[partnerTaxNumber] = record.counterpartyTaxNumber
        delete record.counterpartyName
        delete record.counterpartyTaxNumber
      }
      record.fphm = /^\d{6,32}$/.test(record.digital) ? record.digital : record.fphm
      rows.push(record)
    }
    return counterpartyOnly ? { ok: true, total, rows, counterpartyOnly: true } : { ok: true, total, rows }
  }

  /** 只在读不到可确认结果时附带：让用户/排查方看到页面上到底有什么，不再只有一句笼统失败。 */
  const describePage = (): string => {
    const pageText = document.body?.innerText ?? ''
    const totalText = (pageText.match(/共\s*[\d,，]+\s*(?:条|项)/) ?? ['无'])[0]
    const tables = matching<HTMLTableElement>(document, 'table').filter((table) => !table.closest(tableCopies))
    const headers = tables.flatMap((table) => {
      const head = table.tHead?.rows.item((table.tHead?.rows.length ?? 0) - 1)
      if (!head) return []
      return ['[' + Array.from(head.cells).map(normalized).filter(Boolean).slice(0, 16).join('/') + ']']
    }).slice(0, 3)
    const buttons = [...new Set(Array.from(document.querySelectorAll<HTMLElement>('button, [role="button"], .t-button'))
      .filter((button) => isVisible(button) && !button.closest('.t-date-picker__panel, .t-date-range-picker__panel'))
      .map((button) => (button.textContent ?? '').trim()).filter((text) => text && text.length <= 6))].slice(0, 10)
    const pagerEl = pagers()[0]
    return '表头' + (headers.length ? headers.join(' ') : '无') +
      '；分页' + (pagerEl ? normalized(pagerEl).slice(0, 40) : '无') +
      '；总数' + totalText + '；按钮' + (buttons.length ? buttons.join(',') : '无')
  }

  /** 时间范围页签（「近24小时 / 全量」）：停在「近24小时」时开票日期区间不会生效。 */
  const timeScopeTab = (): HTMLElement | null => {
    const hits = Array.from(document.querySelectorAll<HTMLElement>('a, button, span, div, li, [role="tab"]'))
      .filter((item) => isVisible(item) && (item.textContent ?? '').trim() === '全量' &&
        !item.closest('.t-date-picker__panel, .t-date-range-picker__panel'))
    const leaves = hits.filter((item) => !hits.some((other) => other !== item && item.contains(other)))
    const entries = [...new Set(leaves.map((item) => item.closest<HTMLElement>('a, button, [role="tab"], [role="button"], li') ?? item))]
    return entries.length === 1 ? entries[0] : null
  }

  const label = direction === 1 ? '开具发票' : '取得发票'
  const filtersMatch = () => typeInput()?.value.trim() === label &&
    dateTriggers()[0]?.value === start && dateTriggers()[1]?.value === end
  const failure = (error: string): InvoicePageResult => ({ ok: false, error: blocked() || error })
  if (blocked()) return failure('全量发票查询页面不可用。')
  if (command === 'search') {
    if (!DATE_RE.test(start) || !DATE_RE.test(end) || start > end) return failure('开票日期有误。')
    if (!await waitFor(() => !!findQueryButton() && !!typeInput() && dateTriggers().length === 2 && !busy(), 6000)) {
      return failure('税局未显示完整的全量发票查询表单。')
    }
    const scopeTab = timeScopeTab()
    if (scopeTab) {
      scopeTab.click()
      await sleep(300)
    }
    if (!await setQueryType(label)) return failure('税局查询类型未能切换到' + label + '。')
    const dates = [start, end]
    const currentEnd = dateTriggers()[1]?.value
    const order = currentEnd && start > currentEnd ? [1, 0] : [0, 1]
    for (const index of order) {
      const date = dates[index]
      if (dateTriggers()[index]?.value === date) continue
      if (!await tryNativeFill(index, date) && !await fillDateViaPanel(index, date)) {
        return failure('税局未接受所选的开票' + (index === 0 ? '起始' : '截止') + '日期。')
      }
    }
  }
  if (!filtersMatch()) return failure('税局的日期或发票方向与本次取票条件不一致。')
  const usableNext = (): HTMLElement | null => {
    const disabled = (item: HTMLElement) =>
      item.closest('[disabled], [aria-disabled="true"], .t-is-disabled') !== null || (item as HTMLButtonElement).disabled === true
    const byClass = matching<HTMLElement>(document, '.t-pagination__btn-next').filter((item) => !disabled(item))
    if (byClass.length === 1) return byClass[0]
    const byText = Array.from(document.querySelectorAll<HTMLElement>('button, [role="button"], a, .t-button, li'))
      .filter((item) => isVisible(item) && !item.closest('.t-date-picker__panel, .t-date-range-picker__panel') &&
        (item.textContent ?? '').trim() === '下一页' && !disabled(item))
    return byText.length === 1 ? byText[0] : null
  }
  const button = command === 'search' ? findQueryButton() : usableNext()
  if (!button || busy() || blocked()) return failure(command === 'search' ? '税局查询按钮当前不可用。' : '税局还有未读取的记录，但下一页按钮不可用。')

  // 页码可以先于表身变化。只在结果区域重绘后接收数据，并等待一次稳定读取。
  const resultArea = 'tbody, .t-table__empty'
  const isInvoiceTable = (element: Element) => matching<HTMLElement>(element, 'thead th').some((cell) =>
    aliases.fphm.test(normalized(cell)) || aliases.digital.test(normalized(cell)))
  const resultContainer = (element: Element) => element.closest('.t-table') ?? element.closest('table')
  const hasResultBody = (element: Element) => element.matches(resultArea) || !!element.querySelector(resultArea)
  const mutationTouchesResult = (mutation: MutationRecord) => {
    const element = mutation.target instanceof Element ? mutation.target : mutation.target.parentElement
    if (!element) return false
    const container = resultContainer(element)
    const changed = [...mutation.addedNodes, ...mutation.removedNodes]
    if (container && isInvoiceTable(container)) {
      return !!element.closest(resultArea) || changed.some((node) => node instanceof Element && hasResultBody(node))
    }
    return changed.some((node) => node instanceof Element && hasResultBody(node) && isInvoiceTable(node))
  }
  let revision = 0
  let sawLoading = false
  const observer = new MutationObserver((mutations) => {
    if (mutations.some(mutationTouchesResult)) revision++
    if (!sawLoading && busy()) sawLoading = true
  })
  observer.observe(document.body, { subtree: true, childList: true, characterData: true, attributes: true,
    attributeFilter: ['class', 'style', 'hidden', 'aria-busy'] })
  try {
    button.click()
    const deadline = Date.now() + waitMs
    let previousRevision = -1
    do {
      const reason = blocked()
      if (reason) return { ok: false, error: reason }
      const loading = busy()
      sawLoading ||= loading
      if (revision > 0 && !loading) {
        const current = result(sawLoading)
        if (current && revision === previousRevision) {
          return filtersMatch() ? current : failure('税局的日期或发票方向在查询期间发生变化。')
        }
        previousRevision = current ? revision : -1
      } else {
        previousRevision = -1
      }
      await sleep(200)
    } while (Date.now() < deadline)
    const reason = busy()
      ? '等待结束时税局仍在加载发票。'
      : '税局页面未显示可确认的查询结果，无法判断本次是否查到发票。'
    return failure(reason + '（页面诊断：' + describePage() + '）')
  } finally {
    observer.disconnect()
  }
}
