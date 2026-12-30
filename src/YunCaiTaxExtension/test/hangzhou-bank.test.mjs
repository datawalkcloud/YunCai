import assert from 'node:assert/strict'
import { readFile } from 'node:fs/promises'
import test from 'node:test'
import vm from 'node:vm'
import ts from 'typescript'

const source = await readFile(new URL('../src/actions/hangzhouBank.ts', import.meta.url), 'utf8')
const { outputText } = ts.transpileModule(source, { compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 } })
const accountNo = '0001234567890123456'
const headers = ['', '序号', '银行流水号', '己方银行账号', '币种', '收入金额（元）', '支出金额（元）', '交易时间', '摘要', '附言（用途）', '对手方别名']
function item(serial, date, own = accountNo) {
  return ['', '1', serial, own, '人民币', '1,002.50', '0.00', `${date} 12:00:00`, '测试收入', '测试附言', '测试单位']
}
function page(months, { selected = '测试银行 ...3456', stale = false, origin = 'https://ebank.hzbank.com.cn' } = {}) {
  let now = 0, active = 1, result = [], observer, loading = false
  const queries = []
  class Element {
    constructor(props = {}) { Object.assign(this, props) }
    getBoundingClientRect() { return { width: 100 } }
    closest() { return this }
    matches() { return false }
    querySelector() { return null }
  }
  class Input extends Element {
    #value = ''
    get value() { return this.#value }
    set value(v) { this.#value = v }
    focus() {}
    blur() {}
    dispatchEvent() {}
  }
  const a = new Input(), b = new Input()
  const body = new Element({ querySelectorAll: () => result[active - 1]?.map(values => ({
    querySelectorAll: () => values.map(value => ({ title: value, innerText: value })),
  })) ?? [] })
  function mutate() { if (!stale) observer?.([{ target: body, addedNodes: [], removedNodes: [] }]) }
  const next = new Element({ getAttribute: () => String(active >= result.length), classList: { contains: () => active >= result.length }, click() { active++; mutate() } })
  const query = new Element({ innerText: '查 询', click() {
    queries.push([a.value, b.value]); active = 1; result = months[a.value] ?? []; mutate()
  } })
  const selector = new Element({ querySelector: key => key === 'label' ? { textContent: '己方银行账号' } : { textContent: selected } })
  const document = {
    querySelectorAll(key) {
      if (key === 'input.el-range-input') return [a, b]
      if (key === '.ant-form-item') return [selector]
      if (key === 'button') return [query]
      if (key === '.ant-table-scroll .ant-table-header th') return headers.map(textContent => ({ textContent }))
      throw new Error('未知控件 ' + key)
    },
    querySelector(key) {
      if (key === '.ant-table-scroll .ant-table-body') return body
      if (key === '.ant-pagination-item-active') return { getAttribute: () => String(result.length ? active : 0) }
      if (key === '.ant-table-wrapper') return new Element()
      if (key === '.ant-table-placeholder') return { textContent: loading ? '加载中' : result.length ? '' : '暂无查询结果' }
      if (key === '.ant-spin-spinning') return loading ? {} : null
      if (key === '.ant-pagination-next[title="下一页"]') return next
      throw new Error('未知控件 ' + key)
    },
  }
  class Clock extends Date { static now() { return now } }
  const exports = {}
  vm.runInNewContext(outputText, { exports, Element, HTMLInputElement: Input, document, Event,
    Date: Clock, setTimeout(fn, ms) { now += ms; queueMicrotask(fn) },
    MutationObserver: class { constructor(cb) { observer = cb } observe() {} disconnect() { observer = undefined } },
    location: { origin, pathname: '/corporBank/', hash: '#/dashboard/accountManage/accountQuery/hzAccQuery' } })
  return { queries, run: () => exports.queryHangzhouBank(accountNo, '2025-12-15', '2026-02-03') }
}

test('跨年区间按自然月查询，遍历全部分页和空月', async () => {
  const bank = page({ '2026-02-01': [[item('TEST-1', '2026-02-02')], [item('TEST-2', '2026-02-01')]], '2025-12-15': [[item('TEST-3', '2025-12-20')]] })
  const result = await bank.run()
  assert.equal(result.ok, true, result.error)
  assert.deepEqual(bank.queries, [['2026-02-01', '2026-02-03'], ['2026-01-01', '2026-01-31'], ['2025-12-15', '2025-12-31']])
  assert.equal(result.rows.length, 3)
  assert.equal(result.rows[0].income, 1002.5)
  assert.equal(result.rows[0].serial, 'TEST-1')
})

test('分页出现其他账号或重复流水时拒绝整个结果', async () => {
  for (const row of [item('WRONG-ACCOUNT', '2026-02-01', '00012300000003456'), item('TEST-1', '2026-02-02')]) {
    const result = await page({ '2026-02-01': [[item('TEST-1', '2026-02-02')], [row]] }).run()
    assert.equal(result.ok, false)
    assert.equal(result.rows, undefined)
  }
})

test('不匹配账号或非银行站点不执行查询，未观察到刷新不返回旧数据', async () => {
  for (const options of [{ selected: '测试银行 ...0000' }, { origin: 'https://example.test' }]) {
    const bank = page({}, options)
    assert.equal((await bank.run()).ok, false)
    assert.equal(bank.queries.length, 0)
  }
  const stale = page({ '2026-02-01': [[item('TEST-1', '2026-02-02')]] }, { stale: true })
  const result = await stale.run()
  assert.equal(result.ok, false)
  assert.match(result.error, /未返回可确认/)
})
