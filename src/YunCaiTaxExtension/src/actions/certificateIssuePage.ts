export interface CertificateVoucher {
  voucherNo: string
  paidOn: string
  periodStart: string
  periodEnd: string
  amountText: string
}

type ListResult = { ok: true; rows: CertificateVoucher[] } | { ok: true; preview: true } |
  { ok: false; error: string }

/** 仅序列化这一个函数，在浙江税局表格式证明列表内查询或预览。 */
export async function driveCertificateIssueList(input: {
  from: string
  to: string
  voucher?: CertificateVoucher
}): Promise<ListResult> {
  if (location.origin !== 'https://etax.zhejiang.chinatax.gov.cn:8443' ||
      location.pathname !== '/skzx/view/skzs/wszm') return { ok: false, error: '税局开具列表已离开。' }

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

  function filterValue(name: string): string {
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

  const tabSelector = '[role="tab"],.el-tabs__item,.ant-tabs-tab,button'
  const formDeadline = Date.now() + 6_000
  while (!hasExpectedFilters() && Date.now() < formDeadline) await sleep(250)
  const mode = exact('完税证明（表格式）', tabSelector)
  if (!mode.length) return error('未找到税局的表格式完税证明页签。')
  const dates = ['缴退款时间起', '缴退款时间止'].map((name) => {
    const labels = exact(name, 'label,.el-form-item__label,.ant-form-item-label label')
    if (labels.length !== 1) return undefined
    const label = labels[0]
    const associated = label instanceof HTMLLabelElement ? label.control : null
    if (associated instanceof HTMLInputElement && visible(associated)) return associated
    const inputs = label.closest('.el-form-item,.ant-form-item')?.querySelectorAll<HTMLInputElement>('input:not([type=hidden])')
    return inputs?.length === 1 && visible(inputs[0]) ? inputs[0] : undefined
  })
  if (!dates[0] || !dates[1]) return error('无法识别缴退款起止日期，请核对税局页面。')
  if (!hasExpectedFilters()) {
    return error('税局开具条件与本企业、按缴退款日期、首次开具及非电子退税的口径不一致。')
  }

  const desired = [input.from, input.to]
  const changed = dates.some((field, index) => field?.value !== desired[index])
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
  query[0].click()
  try {
    const deadline = Date.now() + 10_000
    do {
      await sleep(350)
      if (location.pathname !== '/skzx/view/skzs/wszm') return error('查询期间税局页面已切换。')
      const result = visibleVouchers()
      if (changed && initial && result?.wrapper === initial && !changedTable) continue
      if (!result || Array.from(document.querySelectorAll<HTMLElement>('.el-loading-mask,.ant-spin-spinning,[aria-busy="true"]')).some(visible)) continue
      const countText = /共\s*(\d+)\s*(?:项数据|条记录|条数据|条)/u.exec(document.body.innerText)?.[1]
      if (countText === undefined) continue
      if (Number(countText) > result.entries.length) {
        return error('本次区间的证明记录超出当前可完整读取的页数，请缩短缴退款日期区间。')
      }
      if (Number(countText) === result.entries.length) return { ok: true, rows: result.entries.map(({ voucher }) => voucher) }
    } while (Date.now() < deadline)
    return error('无法确认税局返回了完整的可开具清单。')
  } finally {
    observer.disconnect()
  }
}
