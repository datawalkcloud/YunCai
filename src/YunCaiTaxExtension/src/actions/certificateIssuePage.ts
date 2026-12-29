export interface CertificateVoucher {
  voucherNo: string
  paidOn: string
  periodStart: string
  periodEnd: string
  amountText: string
}

type ListResult = { ok: true; rows: CertificateVoucher[] } | { ok: true; preview: true } |
  { ok: false; error: string }

/** 仅序列化这一个自包含函数，在税局表格式证明列表内查询或预览；门户源由后台按登录会话解析后传入。 */
export async function driveCertificateIssueList(input: {
  from: string
  to: string
  origin: string
  voucher?: CertificateVoucher
}): Promise<ListResult> {
  const listPath = '/skzx/view/skzs/wszm'
  if (!/^https:\/\/[A-Za-z0-9.-]+(?::\d{1,5})?$/.test(input.origin) ||
      location.origin !== input.origin || location.pathname !== listPath) return { ok: false, error: '税局开具列表已离开。' }

  const headers = ['原凭证号', '税款所属期起', '税款所属期止', '入(退)库日期', '实缴(退)金额', '操作']
  const normalize = (value: string) => value.replace(/\s/g, '').replaceAll('（', '(').replaceAll('）', ')')
  const visible = (item: HTMLElement) => item.getClientRects().length > 0 &&
    !item.closest('[hidden], [aria-hidden="true"]') && getComputedStyle(item).visibility === 'visible'
  const sleep = (ms: number) => new Promise<void>((resolve) => setTimeout(resolve, ms))
  const exact = (value: string, selector: string) => Array.from(document.querySelectorAll<HTMLElement>(selector))
    .filter((item) => visible(item) && normalize(item.innerText) === normalize(value))
  const error = (message: string): ListResult => ({ ok: false, error: message })

  function getList() {
    const candidates = Array.from(document.querySelectorAll<HTMLTableRowElement>('table thead tr')).flatMap((row) => {
      if (!visible(row)) return []
      const names = Array.from(row.cells).map((cell) => normalize(cell.innerText))
      const indexes = headers.map((name) => names.indexOf(name))
      const host = row.closest('.el-table, .ant-table, table')
      const wrapper = host?.closest('.el-table, .ant-table') ?? host
      return wrapper && indexes.every((column) => column >= 0) ? [{ wrapper, indexes }] : []
    })
    const distinct = candidates.filter((candidate, index) => candidates.findIndex((other) => other.wrapper === candidate.wrapper) === index)
    return distinct.length === 1 ? distinct[0] : undefined
  }

  function visibleVouchers() {
    const table = getList()
    if (!table) return undefined
    const entries = Array.from(table.wrapper.querySelectorAll<HTMLTableRowElement>('tbody tr')).flatMap((row) => {
      if (!visible(row)) return []
      const cells = table.indexes.map((index) => row.cells[index])
      if (cells.some((cell) => !cell)) return []
      const [voucherNo, periodStart, periodEnd, paidOn, amountText] = cells
        .slice(0, 5).map((cell) => cell.innerText.trim())
      const actions = Array.from(cells[5].querySelectorAll<HTMLElement>('button,a,[role="button"]'))
        .filter((element) => visible(element) && element.innerText.trim() === '预览' &&
          !element.matches(':disabled,[aria-disabled="true"]'))
      if (!/^\d{6,35}$/.test(voucherNo) || ![periodStart, periodEnd, paidOn].every((value) => /^\d{4}-\d{2}-\d{2}$/.test(value))) return []
      if (actions.length !== 1 || !/^-?[\d,]+(?:\.\d{1,2})?$/.test(amountText.replace(/[￥¥\s]/g, ''))) return []
      return [{ voucher: { voucherNo, periodStart, periodEnd, paidOn, amountText }, action: actions[0] }]
    })
    return { entries, wrapper: table.wrapper }
  }

  // 税局新版表单以只读输入框展示筛选值，标签可能嵌在多层容器中。
  function fieldFor(name: string) {
    const fields = new Set<HTMLInputElement>()
    for (const label of exact(name, 'label,span,div')) {
      let container: HTMLElement | null = label
      for (let i = 0; i < 5 && container; i++, container = container.parentElement) {
        const inputs = Array.from(container.querySelectorAll<HTMLInputElement>('input:not([type=hidden])')).filter(visible)
        if (inputs.length === 1) fields.add(inputs[0])
        if (inputs.length) break
      }
    }
    return fields.size === 1 ? [...fields][0] : undefined
  }

  function filterValue(name: string): string {
    const field = fieldFor(name)
    if (field) return normalize(field.value)
    const labels = exact(name, 'label,.el-form-item__label,.ant-form-item-label label')
    if (labels.length !== 1) return ''
    const label = labels[0]
    const associated = label instanceof HTMLLabelElement ? label.control : null
    if (associated instanceof HTMLSelectElement || associated instanceof HTMLInputElement) return normalize(associated.value)
    const item = label.closest('.el-form-item,.ant-form-item')
    const value = item?.querySelector<HTMLElement>('.el-select__selected-item,.ant-select-selection-item')
    const input = item?.querySelector<HTMLInputElement>('input:not([type=hidden])')
    return normalize(value?.innerText ?? input?.value ?? '')
  }

  function hasExpectedFilters(): boolean {
    return filterValue('查询方式') === '缴(退)款时间' && filterValue('企业/个人身份') === '本企业/本人' &&
      filterValue('是否补打') === '否' && filterValue('是否电子退税') === '否'
  }

  if (input.voucher) {
    // 预览和前一轮查询使用同一个列表，同步核对整行后才点击，避免选中同号的其他记录。
    if (!hasExpectedFilters()) return error('税局查询条件已变化，请重新查询。')
    const target = input.voucher
    const rows = visibleVouchers()?.entries ?? []
    const matches = rows.filter(({ voucher }) => voucher.voucherNo === target.voucherNo &&
      voucher.paidOn === target.paidOn && voucher.periodStart === target.periodStart &&
      voucher.periodEnd === target.periodEnd && voucher.amountText === target.amountText)
    if (matches.length !== 1) return error('无法在税局列表中唯一确认该笔原凭证，请重新查询。')
    matches[0].action.click()
    return { ok: true, preview: true }
  }

  const resolveDates = (): [HTMLInputElement, HTMLInputElement] | undefined => {
    const found = ['缴退款时间起', '缴退款时间止'].map((name) => {
      const field = fieldFor(name)
      if (field) return field
      const labels = exact(name, 'label,.el-form-item__label,.ant-form-item-label label')
      if (labels.length !== 1) return undefined
      const label = labels[0]
      const associated = label instanceof HTMLLabelElement ? label.control : null
      if (associated instanceof HTMLInputElement && visible(associated)) return associated
      const inputs = label.closest('.el-form-item,.ant-form-item')?.querySelectorAll<HTMLInputElement>('input:not([type=hidden])')
      return inputs && inputs.length === 1 && visible(inputs[0]) ? inputs[0] : undefined
    })
    return found[0] && found[1] && found[0] !== found[1] ? [found[0]!, found[1]!] : undefined
  }

  const tabSelector = '[role="tab"],.el-tabs__item,.ant-tabs-tab,.ant-tabs-tab-btn,.t-tabs__nav-item'
  const formatNames = new Set(['完税证明(表格式)', '税收完税证明(表格式)', '表格式'])
  const documentNames = new Set(['完税证明(文书式)', '税收完税证明(文书式)', '文书式'])
  const findTabs = (names: Set<string>) => {
    const matches = Array.from(document.querySelectorAll<HTMLElement>(tabSelector + ',button'))
      .filter((tab) => visible(tab) && names.has(normalize(tab.innerText)))
    return matches.filter((tab) => !matches.some((parent) => parent !== tab && parent.contains(tab)))
  }
  const active = (tab: HTMLElement) => tab.matches(
    '[aria-selected="true"],[data-state="active"],.is-active,.ant-tabs-tab-active,.t-is-active',
  )
  const sessionExpired = /(?:登录|会话)(?:已)?(?:失效|过期|超时)|请重新登录/
  const deadline = Date.now() + 8_000
  let selected = false
  let foundFormat = false
  let foundDocument = false
  let dates: ReturnType<typeof resolveDates>
  do {
    if (location.origin !== input.origin || location.pathname !== listPath) return error('税局开具列表已离开。')
    if (sessionExpired.test(normalize(document.body.innerText))) {
      return error('税局会话已失效，请从电子税务局首页重新进入「开具税收完税证明」后再同步。')
    }
    const tabs = findTabs(formatNames)
    if (tabs.length > 1) return error('税局有多个表格式完税证明页签，请在税局核对当前页面后重试。')
    const [mode] = tabs
    const documentTabs = findTabs(documentNames)
    const documentActive = documentTabs.some(active) ||
      Array.from(document.querySelectorAll<HTMLElement>('h1,h2,h3,[role="heading"]'))
        .some((heading) => visible(heading) && documentNames.has(normalize(heading.innerText)))
    foundFormat = !!mode
    foundDocument = documentActive
    const inactive = mode?.matches('[aria-selected="false"],[data-state="inactive"]')
    const disabled = mode?.closest(':disabled,[aria-disabled="true"],.is-disabled,.t-is-disabled,.ant-tabs-tab-disabled')
    const formatVisible = mode ? !inactive && !disabled && !documentActive : !documentTabs.length && !documentActive && !!getList()
    if (formatVisible && hasExpectedFilters()) {
      dates = resolveDates()
      if (dates) break
    }
    if (mode?.matches(tabSelector) && !selected && !active(mode) && !disabled) {
      mode.click()
      selected = true
    }
    await sleep(250)
  } while (Date.now() < deadline)

  if (!dates) {
    if (foundDocument) return error('税局当前显示文书式完税证明，请切换到表格式后再同步。')
    if (foundFormat && !hasExpectedFilters()) {
      return error('税局开具条件与本企业、按缴退款日期、首次开具及非电子退税的口径不一致。')
    }
    return error('未能确认税局的表格式完税证明查询表单，请在税局打开表格式页面后重试。')
  }

  const desired = [input.from, input.to]
  for (let index = 0; index < dates.length; index++) {
    const field = dates[index]!
    if (field.value === desired[index]) continue
    if (field.readOnly || field.disabled) return error('税局日期控件不支持直接填入所选区间。')
    const setter = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value')?.set
    if (!setter) return error('无法填写税局的缴退款日期。')
    field.focus()
    setter.call(field, desired[index])
    field.dispatchEvent(new Event('input', { bubbles: true }))
    field.dispatchEvent(new Event('change', { bubbles: true }))
    field.blur()
  }

  await sleep(200)
  if (dates.some((field, index) => field?.value !== desired[index])) return error('税局没有接收所选日期，请重新选择。')
  const query = exact('查询', 'button,a,[role="button"]').filter((item) => !item.matches(':disabled,[aria-disabled="true"]'))
  if (query.length !== 1) return error('无法唯一确认税局列表的查询按钮。')

  const initial = getList()?.wrapper
  let changedTable = !initial
  const observer = new MutationObserver(() => { changedTable = true })
  if (initial) observer.observe(initial, { childList: true, subtree: true, characterData: true })
  const emptyMessage = '未查询到可开具完税证明信息'
  const alreadyEmpty = document.body.innerText.includes(emptyMessage)
  query[0].click()
  try {
    const deadline = Date.now() + 10_000
    do {
      await sleep(350)
      if (location.origin !== input.origin || location.pathname !== listPath) return error('查询期间税局页面已切换。')
      if (!alreadyEmpty && document.body.innerText.includes(emptyMessage) &&
          !sessionExpired.test(normalize(document.body.innerText)) && hasExpectedFilters() &&
          dates.every((field, i) => field.isConnected && field.value === desired[i]) &&
          /共\s*0\s*(?:项数据|条)/u.test(document.body.innerText)) return { ok: true, rows: [] }
      const result = visibleVouchers()
      if (initial && result?.wrapper === initial && !changedTable) continue
      if (!result || Array.from(document.querySelectorAll<HTMLElement>('.el-loading-mask,.ant-spin-spinning,[aria-busy="true"]')).some(visible)) continue
      const countText = /共\s*(\d+)\s*(?:项数据|条记录|条数据|条)/u.exec(document.body.innerText)?.[1]
      if (countText === undefined) continue
      if (Number(countText) > result.entries.length) {
        return error('本次区间的证明记录超出当前可完整读取的页数，请缩短缴退款日期区间。')
      }
      if (Number(countText) === 0 && !changedTable) continue
      if (Number(countText) === result.entries.length) return { ok: true, rows: result.entries.map(({ voucher }) => voucher) }
    } while (Date.now() < deadline)
    return error('无法确认税局返回了完整的可开具清单。')
  } finally {
    observer.disconnect()
  }
}
