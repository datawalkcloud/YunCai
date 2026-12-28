import assert from 'node:assert/strict'
import { execFileSync } from 'node:child_process'
import { existsSync, mkdtempSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { test } from 'node:test'
import { pathToFileURL } from 'node:url'
import { driveInvoicePage } from '../src/actions/invoicePageControls.ts'
import { parseInvoiceTable } from '../src/actions/invoicePageRows.ts'

const browser = process.env.CHROMIUM_PATH || [
  'C:/Program Files/Google/Chrome/Application/chrome.exe',
  'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe',
  '/usr/bin/chromium',
  '/usr/bin/google-chrome',
].find(existsSync)

test('发票页面按逻辑结果表读取重复表头、拆分表身和分页', {
  skip: browser ? false : '请设置 CHROMIUM_PATH 指向 Chromium 浏览器',
}, () => {
  const fixtureDir = mkdtempSync(join(tmpdir(), 'yuncai-invoice-page-'))
  try {
    const fixture = join(fixtureDir, 'invoice.html')
    // 将注入函数与扩展调用方式一样独立执行，用合成页面模拟税局 DOM。
    writeFileSync(fixture, `<!doctype html><meta charset="UTF-8"><body>
<script>
(async () => {
  const zhejiang = 'https://dppt.zhejiang.chinatax.gov.cn:8443'
  const shanghai = 'https://dppt.shanghai.chinatax.gov.cn:8443'
  // 模拟注入执行：外层闭包遮蔽 location 为页面实际域，返回的 drive 首参为本次核验的精确 origin。
  const drive = ((location => (function (...args) { return (${driveInvoicePage.toString()})(...args) }))
    ({ origin: zhejiang, pathname: '/invoice-query/invoice-query' }))
  // 非浙江省份的 same-origin 例子：页面与传入 origin 同为上海官方域时应正常放行；
  // 页面在上海、传入 origin 却是浙江时必须按离开页面拒绝。
  const driveSh = ((location => (function (...args) { return (${driveInvoicePage.toString()})(...args) }))
    ({ origin: shanghai, pathname: '/invoice-query/invoice-query' }))
  const start = '2025-01-01'
  const end = '2025-01-31'
  const columns = ['数电票号码', '开票日期', '发票类型', '销售方名称', '购买方纳税人识别号', '金额', '税额']
  const firstNo = '00000000000000000001'
  const secondNo = '00000000000000000002'
  const head = '<thead><tr>' + columns.map(text => '<th>' + text + '</th>').join('') + '</tr></thead>'
  const row = (number) => '<tr>' + [number, start, '电子发票', '示例销方', '000000000000000001', '100.00', '13.00']
    .map(text => '<td>' + text + '</td>').join('') + '</tr>'
  const table = (content) => '<div class="t-table">' + content + '</div>'
  const pager = (total) => '<div class="t-pagination">共 ' + total + ' 条 <span aria-current="page">1</span>' +
    '<button class="t-pagination__btn-next">下一页</button></div>'
  const filterForm = '<div class="t-form-item__gjbq"><input value="取得发票"></div>' +
    '<input placeholder="日期" value="' + start + '"><input placeholder="日期" value="' + end + '">' +
    '<button id="search">查询</button><section id="results"></section>'
  async function search(markup, direction = 2, driver = drive, origin = zhejiang) {
    document.body.innerHTML = filterForm
    if (direction === 1) document.querySelector('.t-form-item__gjbq input').value = '开具发票'
    document.querySelector('#search').onclick = () => { document.querySelector('#results').innerHTML = markup }
    return await driver(origin, 'search', start, end, direction, 1, 1600)
  }
  const results = {}
  results.sticky = await search(table('<table>' + head + '<tbody></tbody></table><table>' + head +
    '<tbody>' + row(firstNo) + '</tbody></table>' + pager(2)))
  document.querySelector('.t-pagination__btn-next').onclick = () => {
    document.querySelector('[aria-current="page"]').textContent = '2'
    document.querySelector('tbody:has(tr)').innerHTML = row(secondNo)
  }
  results.next = await drive(zhejiang, 'next', start, end, 2, 2, 1600)
  results.split = await search(table('<table>' + head + '</table><table>' + head +
    '</table><table><tbody>' + row(firstNo) + '</tbody></table>' + pager(1)))
  results.empty = await search(table('<table>' + head + '</table><table>' + head +
    '</table><div class="t-table__empty">未查询到数据</div>'))
  const fullTable = (number) => '<table>' + head + '<tbody>' + row(number) + '</tbody></table>'
  results.independent = await search(table(fullTable(firstNo) + pager(1)) + table(fullTable(secondNo) + pager(1)))
  results.twoBodies = await search(table(fullTable(firstNo) + fullTable(secondNo) + pager(2)))
  const portalHeaders = ['序号', '票种', '发票状态', '数电发票号码', '发票代码', '发票号码', '发票风险等级',
    '购/销方名称', '购/销方识别号', '金额', '税额', '价税合计', '特定业务类型', '开票日期', '查询类型', '发票来源']
  const portalTable = (partner, queryType) => {
    const cells = ['1', '电子发票', '正常', firstNo, '', '', '', partner, '000000000000000002',
      '100.00', '13.00', '113.00', '', start, queryType, '']
    return table('<table><thead><tr>' + portalHeaders.map(text => '<th>' + text + '</th>').join('') +
      '</tr></thead><tbody><tr>' + cells.map(text => '<td>' + text + '</td>').join('') +
      '</tr></tbody></table>' + pager(1))
  }
  results.incoming = await search(portalTable('示例销方', '取得发票'))
  results.outgoing = await search(portalTable('示例购方', '开具发票'), 1)
  // 上海官方域 same-origin：精确 origin 与页面一致时全国流程与浙江行为相同。
  results.shanghai = await search(table(fullTable(firstNo) + pager(1)), 2, driveSh, shanghai)
  // 传入 origin 与页面实际域不一致时按已离开查询页拒绝，不跨省读取。
  results.originMismatch = await search(table(fullTable(firstNo) + pager(1)), 2, driveSh, zhejiang)
  const output = document.createElement('pre')
  output.id = 'test-output'
  output.textContent = JSON.stringify(results)
  document.body.replaceChildren(output)
})()
</script>`)
    const output = execFileSync(browser, [
      '--headless', '--disable-background-networking', '--disable-extensions', '--no-first-run',
      '--dump-dom', '--virtual-time-budget=16000', '--user-data-dir=' + join(fixtureDir, 'profile'),
      pathToFileURL(fixture).href,
    ], { encoding: 'utf8', timeout: 30_000, windowsHide: true })
    const serialized = output.match(/<pre id="test-output">([^<]+)<\/pre>/)?.[1]
    assert.ok(serialized, 'Chromium 未返回发票页面测试结果')
    const results = JSON.parse(serialized)
    for (const [name, total, number] of [
      ['sticky', 2, '00000000000000000001'],
      ['next', 2, '00000000000000000002'],
      ['split', 1, '00000000000000000001'],
    ]) {
      const result = results[name]
      assert.ok(result.ok, name + '：' + result.error)
      assert.equal(result.total, total)
      assert.equal(result.rows.length, 1)
      assert.equal(result.rows[0].fphm, number)
      assert.equal(result.rows[0].hjje, '100.00')
    }
    assert.deepEqual(results.empty, { ok: true, total: 0, rows: [] })
    assert.equal(results.independent.ok, false)
    assert.match(results.independent.error, /多张.*发票结果表/)
    assert.equal(results.twoBodies.ok, false)
    assert.match(results.twoBodies.error, /多份发票明细/)
    for (const [name, direction, partnerName] of [['incoming', 2, '示例销方'], ['outgoing', 1, '示例购方']]) {
      const result = results[name]
      assert.ok(result.ok, result.error)
      assert.equal(result.counterpartyOnly, true)
      const ownKey = direction === 1 ? 'xsfnsrsbh' : 'gmfnsrsbh'
      const counterpartyKey = direction === 1 ? 'gmfnsrsbh' : 'xsfnsrsbh'
      assert.equal(result.rows[0][ownKey], undefined)
      assert.equal(result.rows[0][counterpartyKey], '000000000000000002')
      const scope = { direction, taxpayerNumber: '000000000000000001', start: '2025-01-01', end: '2025-01-31' }
      assert.match(parseInvoiceTable(result.rows, result.total, scope).error, /纳税人识别号/)
      const parsed = parseInvoiceTable(result.rows, result.total, scope, 'verifiedPortal')
      assert.deepEqual(parsed.rows.map(({ invoiceNo, partnerName, amount, tax }) => ({ invoiceNo, partnerName, amount, tax })),
        [{ invoiceNo: '00000000000000000001', partnerName, amount: 100, tax: 13 }])
    }
    const explicitScope = { direction: 2, taxpayerNumber: '000000000000000099', start: '2025-01-01', end: '2025-01-31' }
    assert.match(parseInvoiceTable(results.sticky.rows, results.sticky.total, explicitScope).error, /纳税人识别号/)
    assert.ok(results.shanghai.ok, '上海 same-origin：' + results.shanghai.error)
    assert.equal(results.shanghai.rows.length, 1)
    assert.equal(results.shanghai.rows[0].fphm, '00000000000000000001')
    assert.equal(results.originMismatch.ok, false)
    assert.match(results.originMismatch.error, /离开税局全量发票查询页面/)
  } finally {
    rmSync(fixtureDir, { recursive: true, force: true, maxRetries: 3, retryDelay: 100 })
  }
})
