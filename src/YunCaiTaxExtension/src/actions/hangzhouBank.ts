/** 杭州银行实时明细查询：只操作日期、查询和分页，不触碰网银登录/支付/回单。 */
export interface BankStatementRow {
  serial: string; accountNo: string; currency: string; date: string; summary: string
  counterparty: string; income: number; expense: number; remark: string
}
export type BankStatementReply = { ok: true; rows: BankStatementRow[] } | { ok: false; error: string }

/** 单次注入函数须独立闭包；在银行页面隔离世界中运行，不读取 Cookie、网银凭据或页面内部状态。 */
export async function queryHangzhouBank(accountNo: string, from: string, to: string): Promise<BankStatementReply> {
  const route = '/dashboard/accountManage/accountQuery/hzAccQuery'
  const deadline = Date.now() + 220_000
  const sleep = (ms: number) => new Promise<void>(resolve => setTimeout(resolve, ms))
  const visible = (el: Element) => (el as HTMLElement).getBoundingClientRect().width > 0
  function guard() {
    if (location.origin !== 'https://ebank.hzbank.com.cn' || location.pathname !== '/corporBank/' || location.hash.split('?')[0] !== '#' + route)
      throw new Error('杭州银行查询页面已离开，请登录并打开「杭银实时明细查询」后重试。')
    if (Date.now() > deadline) throw new Error('银行流水查询超时，本次结果未导入。')
  }
  const waitFor = async <T,>(read: () => T | undefined, message: string, ms = 15_000): Promise<T> => {
    const until = Date.now() + ms
    do { guard(); const value = read(); if (value !== undefined) return value; await sleep(100) } while (Date.now() < until)
    throw new Error(message)
  }
  function dates() {
    return [...document.querySelectorAll<HTMLInputElement>('input.el-range-input')].filter(visible)
  }
  function guardAccount() {
    const input = [...document.querySelectorAll('.ant-form-item')].find(el => el.querySelector('label')?.textContent?.trim() === '己方银行账号')
    const selected = input?.querySelector('.ant-select-selection-selected-value')?.textContent ?? ''
    const digits = selected.replace(/\s/g, '').match(/\d+/g) ?? []
    if (!digits.some(d => d === accountNo || d.length >= 4 && accountNo.endsWith(d)))
      throw new Error('网银当前选择的己方银行账号与资金账户不符，请先在网银选择对应的单位及账号。')
  }
  function changeDate(input: HTMLInputElement, value: string) {
    input.focus()
    Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value')?.set?.call(input, value)
    input.dispatchEvent(new Event('input', { bubbles: true }))
    input.dispatchEvent(new Event('change', { bubbles: true }))
    input.blur()
  }
  const tableBody = () => document.querySelector('.ant-table-scroll .ant-table-body')
  const pageNo = () => document.querySelector('.ant-pagination-item-active')?.getAttribute('title') ?? ''
  const loading = () => !!document.querySelector('.ant-spin-spinning') || /加载中/.test(document.querySelector('.ant-table-placeholder')?.textContent ?? '')
  /** 必须观察到本次查询/翻页刷新结果，而不是把上一页的旧数据当成新数据。 */
  async function refresh(click: () => void, expectedPage: string) {
    const root = document.querySelector('.ant-table-wrapper')
    if (!root) throw new Error('未找到银行明细表格，请重新打开查询页面。')
    let changed = false
    const observer = new MutationObserver(records => {
      if (records.some(r => {
        const target = r.target instanceof Element ? r.target : r.target.parentElement
        if (target?.closest('.ant-table-body, .ant-table-placeholder')) return true
        return [...r.addedNodes, ...r.removedNodes].some(node => node instanceof Element &&
          (node.matches('.ant-table-body, .ant-table-placeholder, .ant-spin-spinning') || !!node.querySelector('.ant-table-body, .ant-table-placeholder, .ant-spin-spinning')))
      })) changed = true
    })
    observer.observe(root, { childList: true, subtree: true, characterData: true })
    try {
      click()
      await waitFor(() => {
        if (loading()) { changed = true; return undefined }
        if (!changed || Date.now() < started + 500) return undefined
        const rows = tableBody()?.querySelectorAll('tr.ant-table-row').length ?? 0
        const empty = /暂无查询结果|暂无数据/.test(document.querySelector('.ant-table-placeholder')?.textContent ?? '')
        if (rows && pageNo() === expectedPage || !rows && empty && (expectedPage === '1')) return true
        return undefined
      }, '银行未返回可确认的查询结果，请检查网银页面提示后重试。', 20_000)
    } finally { observer.disconnect() }
  }
  let started = 0
  function parseAmount(value: string) {
    const plain = value.replace(/,/g, '').trim()
    if (!/^\d+(?:\.\d{1,2})?$/.test(plain)) throw new Error('银行金额格式异常，本次结果未导入。')
    const cents = Math.round(Number(plain) * 100)
    if (!Number.isSafeInteger(cents)) throw new Error('银行金额超出安全范围。')
    return cents / 100
  }
  function readRows(start: string, end: string): BankStatementRow[] {
    const headers = [...document.querySelectorAll('.ant-table-scroll .ant-table-header th')].map(th => th.textContent?.trim() ?? '')
    const index = (name: string) => {
      const i = headers.findIndex(h => h === name)
      if (i < 0) throw new Error('银行明细列发生变化，请显示流水号、账号、币种、交易时间、收支金额和摘要等列。')
      return i
    }
    return [...(tableBody()?.querySelectorAll('tr.ant-table-row') ?? [])].map(tr => {
      const cells = tr.querySelectorAll<HTMLTableCellElement>('td')
      const value = (name: string) => {
        const cell = cells[index(name)]
        if (!cell) throw new Error('银行明细表格不完整。')
        return (cell.title || cell.innerText).trim()
      }
      const ownAccount = value('己方银行账号').replace(/\s/g, '')
      const date = value('交易时间').slice(0, 10)
      const currency = value('币种')
      const serial = value('银行流水号')
      const income = parseAmount(value('收入金额（元）')), expense = parseAmount(value('支出金额（元）'))
      if (ownAccount !== accountNo || currency !== '人民币' || date < start || date > end || !serial || /…|\.\.\./.test(serial) || (income > 0) === (expense > 0))
        throw new Error('银行流水账号、币种、流水号或金额与查询条件不符，本次结果未导入。')
      const remark = value('附言（用途）')
      return { serial, accountNo, currency, date, summary: value('摘要') || remark || '银行流水',
        counterparty: value('对手方别名'), income, expense, remark }
    })
  }
  try {
    await waitFor(() => dates().length === 2 ? true : undefined, '未找到查询日期，请登录杭州银行并打开实时明细查询页面。')
    const rows: BankStatementRow[] = []
    const seenSerials = new Set<string>()
    // 自最近月份向前逐自然月查询，规避银行单次查询跨度限制；相邻区间不重叠。
    let cursor = to
    while (cursor >= from) {
      guard(); guardAccount()
      const monthStart = cursor.slice(0, 7) + '-01'
      const start = monthStart < from ? from : monthStart
      const [a, b] = dates()
      changeDate(a, start); changeDate(b, cursor)
      await sleep(150)
      if (a.value !== start || b.value !== cursor) throw new Error('银行未接受查询日期，请检查页面日期范围。')
      const query = [...document.querySelectorAll<HTMLButtonElement>('button')].filter(el => visible(el) && el.innerText.replace(/\s/g, '') === '查询')
      if (query.length !== 1 || query[0].disabled) throw new Error('未找到可用的实时明细查询按钮。')
      started = Date.now(); await refresh(() => query[0].click(), '1')
      let page = 1
      for (;;) {
        guard(); guardAccount()
        if (dates()[0]?.value !== start || dates()[1]?.value !== cursor) throw new Error('查询日期已变更，请重新查询。')
        const pageRows = readRows(start, cursor)
        for (const row of pageRows) {
          if (seenSerials.has(row.serial)) throw new Error('银行分页返回重复流水，无法确认查询完整性，请重新查询。')
          seenSerials.add(row.serial)
          rows.push(row)
        }
        if (rows.length > 10_000) throw new Error('银行流水超过单次导入上限，请联系管理员分批处理。')
        const next = document.querySelector<HTMLElement>('.ant-pagination-next[title="下一页"]')
        if (!next) throw new Error('银行分页控件未找到，无法确认取数完整性。')
        if (next.getAttribute('aria-disabled') === 'true' || next.classList.contains('ant-pagination-disabled')) break
        if (page >= 200) throw new Error('银行分页过多，本次结果未导入。')
        page++; started = Date.now(); await refresh(() => next.click(), String(page))
      }
      if (start === from) break
      const previous = new Date(`${monthStart}T00:00:00Z`)
      previous.setUTCDate(0); cursor = previous.toISOString().slice(0, 10)
    }
    return { ok: true, rows }
  } catch (error) {
    return { ok: false, error: error instanceof Error ? error.message : '银行流水查询中断，请重试。' }
  }
}
