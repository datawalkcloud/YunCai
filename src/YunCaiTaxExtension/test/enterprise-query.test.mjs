import assert from 'node:assert/strict'
import { readFile } from 'node:fs/promises'
import { test } from 'node:test'
import vm from 'node:vm'
import ts from 'typescript'

const taxpayerNumber = '000000000000000001'
const origin = 'https://etax.zhejiang.chinatax.gov.cn:8443'
const otherRegionOrigin = 'https://etax.beijing.chinatax.gov.cn'
const querySource = await readFile(new URL('../src/actions/enterpriseQueryPage.ts', import.meta.url), 'utf8')
const rowSource = await readFile(new URL('../src/actions/enterpriseQueryRows.ts', import.meta.url), 'utf8')
const kindSource = await readFile(new URL('../src/actions/taxKindRows.ts', import.meta.url), 'utf8')
const portalSource = await readFile(new URL('../src/taxPortalTabs.ts', import.meta.url), 'utf8')

function load(source, globals = {}) {
  const exports = {}
  const { outputText } = ts.transpileModule(source, {
    compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 },
  })
  vm.runInNewContext(outputText, { exports, URL, ...globals })
  return exports
}

function page(visibleCode, response, pathname = '/loginb/', pageOrigin = origin) {
  const calls = []
  const element = { getClientRects: () => [1], closest: () => null }
  const document = {
    body: {},
    createTreeWalker() {
      let pending = true
      return {
        currentNode: { textContent: visibleCode, parentElement: element },
        nextNode() {
          const hasNext = pending
          pending = false
          return hasNext
        },
      }
    },
  }
  const { queryEnterprisePage } = load(querySource, {
    location: { origin: pageOrigin, pathname },
    document,
    NodeFilter: { SHOW_TEXT: 4 },
    getComputedStyle: () => ({ visibility: 'visible' }),
    AbortSignal,
    fetch: async (path, options) => {
      calls.push({ path, ...options })
      return { ok: true, json: async () => response }
    },
  })
  return {
    run: (kind = 'payments', callOrigin = pageOrigin) =>
      queryEnterprisePage(taxpayerNumber, kind, '2025-01-01', '2025-12-31', 1, callOrigin),
    calls,
  }
}

test('门户来源仅接受官方 etax/dppt 的 HTTPS 域、默认端口或 8443、且无账号密码', () => {
  const { taxPortalOrigin } = load(portalSource)
  assert.equal(taxPortalOrigin('https://etax.zhejiang.chinatax.gov.cn:8443/loginb/'), 'https://etax.zhejiang.chinatax.gov.cn:8443')
  assert.equal(taxPortalOrigin('https://etax.beijing.chinatax.gov.cn/'), 'https://etax.beijing.chinatax.gov.cn')
  assert.equal(taxPortalOrigin('https://etax.chinatax.gov.cn:8443/x'), 'https://etax.chinatax.gov.cn:8443')
  assert.equal(taxPortalOrigin('https://dppt.shanghai.chinatax.gov.cn/', 'dppt'), 'https://dppt.shanghai.chinatax.gov.cn')
  assert.equal(taxPortalOrigin('http://etax.zhejiang.chinatax.gov.cn:8443/'), undefined)
  assert.equal(taxPortalOrigin('https://etax.zhejiang.chinatax.gov.cn:8080/'), undefined)
  assert.equal(taxPortalOrigin('https://evil.example.com/'), undefined)
  assert.equal(taxPortalOrigin('https://user:pw@etax.zhejiang.chinatax.gov.cn/'), undefined)
  assert.equal(taxPortalOrigin('https://etax.zhejiang.chinatax.gov.cn.evil.net/'), undefined)
})

test('两个地区共用同一链路，仅按传入 origin 校验并查询', async () => {
  const response = { Response: { Data: { Total: '1', List: { nsrsbh: taxpayerNumber, sjje: 1 } } } }
  for (const region of [origin, otherRegionOrigin]) {
    const browser = page(taxpayerNumber, response, '/loginb/', region)
    const result = await browser.run()
    assert.equal(result.ok, true)
    assert.equal(browser.calls[0].path, '/szc/szzh/sjswszzh/zhcx/jkxx/v1/DescribeJkxxcx')
  }
})

test('拒绝与页面实际来源不一致的 origin，不发起查询', async () => {
  const browser = page(taxpayerNumber, { Response: { Data: { Total: '0' } } }, '/loginb/', otherRegionOrigin)
  const result = await browser.run('payments', origin)
  assert.equal(result.ok, false)
  assert.equal(browser.calls.length, 0)
})

test('账套不一致或首页已离开时拒绝请求', async () => {
  for (const browser of [page('000000000000000002', null), page(taxpayerNumber, null, '/elsewhere')]) {
    assert.equal((await browser.run()).ok, false)
    assert.equal(browser.calls.length, 0)
  }
})

test('税局拒绝会话后原样停止查询', async () => {
  const browser = page(taxpayerNumber, { code: '9999' })
  const result = await browser.run()
  assert.equal(result.ok, false)
  assert.match(result.error, /缴款信息查询/)
  assert.equal(browser.calls.length, 1)
})

test('缴款只向税局同源的查询路径送日期参数，响应只带白名单字段', async () => {
  const browser = page(taxpayerNumber, {
    Response: { Data: { Total: '1', List: { nsrsbh: taxpayerNumber, zsxmMc: '示例税种', sjje: '-2.50', jkrq: '2025-04-11', extra: '忽略此字段' } } },
  })
  const result = await browser.run()
  assert.equal(result.ok, true)
  assert.equal(result.total, 1)
  assert.equal(browser.calls[0].path, '/szc/szzh/sjswszzh/zhcx/jkxx/v1/DescribeJkxxcx')
  assert.equal(JSON.parse(browser.calls[0].body).jkrqq, '2025-01-01')
  assert.equal(browser.calls[0].body.includes(taxpayerNumber), false)
  assert.equal(Object.hasOwn(result.rows[0], 'extra'), false)
  assert.equal(Object.hasOwn(result.rows[0], 'nsrsbh'), false)

  const { parseEnterpriseRow } = load(rowSource)
  const row = parseEnterpriseRow('payments', result.rows[0])
  assert.equal(row.amount, -2.5)
  assert.equal(row.paidOn, '2025-04-11')
})

test('证明确认为零行才返回空清单，未知信封明确失败', async () => {
  const empty = page(taxpayerNumber, { Response: { Data: { Total: 0 } } })
  const result = await empty.run('certificates')
  assert.equal(result.ok, true)
  assert.equal(result.rows.length, 0)

  const unknown = page(taxpayerNumber, { Response: { Data: {} } })
  assert.equal((await unknown.run('certificates')).ok, false)
})

test('申报保留零金额和更正状态，非法日期或缺失金额明确拒绝', () => {
  const { parseEnterpriseRow } = load(rowSource)
  const raw = {
    yzpzzlMc: '01-示例申报表', skssqq: '20250201', skssqz: '2025-02-28 00:00:00',
    nssbrq: '2025-03-14', ybtse: 0, gzlx: '更正',
  }
  const row = parseEnterpriseRow('declarations', raw)
  assert.equal(row.declareKind, '示例申报表')
  assert.equal(row.payable, 0)
  assert.equal(row.status, '已更正')
  assert.throws(() => parseEnterpriseRow('declarations', { ...raw, skssqz: '2025-02-29' }), /日期/)
  assert.throws(() => parseEnterpriseRow('declarations', { ...raw, ybtse: null }), /必填/)
})

test('税费种按认定项目和期限分组，保留税率、有效期及征收类型', async () => {
  const first = { Zsxmmc: '示例税种', Zspmmc: '示例品目甲', Nsqxmc: '按季', Rdyxqq: '2025-01-01 00:00:00', Rdyxqz: '9999-12-31', Slhdwse: 0.015, Zsl: 0 }
  const browser = page(taxpayerNumber, { Response: { Data: {
    Total: 4, Zslxmc: '服务型', SfzrdxxList: [first, first, { ...first, Zspmmc: '示例品目乙', Slhdwse: 0 }, { ...first, Nsqxmc: '按年' }],
  } } })
  const result = await browser.run('taxKinds')
  assert.equal(result.ok, true)
  assert.equal(result.levyType, '服务型')
  assert.match(browser.calls[0].path, /DescribeSfzrdxx\?pageNum=1/)
  assert.equal(browser.calls[0].body, undefined)
  const { groupTaxKindRows } = load(kindSource)
  const rows = groupTaxKindRows(result.rows)
  assert.equal(rows.length, 2)
  assert.equal(rows[0].period, '季')
  assert.equal(rows[1].period, '年')
  assert.equal(rows[0].validTo, '9999-12-31')
  assert.deepEqual(Array.from(rows[0].items, (item) => item.rate), ['0.015', '0'])
  assert.throws(() => groupTaxKindRows([{ zsxmmc: '示例税种', rdyxqq: '2025-02-29' }]), /非法/)
})
