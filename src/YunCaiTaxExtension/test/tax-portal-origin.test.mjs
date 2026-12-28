import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import test from 'node:test'
import vm from 'node:vm'
import ts from 'typescript'

function load(relative, dependencies = {}, context = {}) {
  const source = readFileSync(new URL(relative, import.meta.url), 'utf8')
  const { outputText } = ts.transpileModule(source, {
    compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 },
  })
  const exports = {}
  vm.runInNewContext(outputText, {
    exports, URL, setTimeout, require: (name) => dependencies[name], ...context,
  })
  return exports
}

const portals = load('../src/taxPortalTabs.ts')
const origin = 'https://etax.jiangsu.chinatax.gov.cn:8443'
const other = 'https://etax.zhejiang.chinatax.gov.cn'
const source = { origin: 'https://local.example.test', frameId: 0, tab: { id: 10, incognito: false } }
const taxpayer = '000000000000000001'

function resolver(tabs, approvedTab, temporaryPage) {
  const checks = []
  const opened = []
  const chrome = {
    tabs: {
      query: async ({ url }) => {
        assert.equal(url, 'https://*.chinatax.gov.cn/*')
        return tabs
      },
      get: async () => temporaryPage,
    },
    scripting: {
      executeScript: async ({ target, args }) => {
        checks.push({ id: target.tabId, origin: args[5] })
        return [{ result: { ok: target.tabId === approvedTab && args[0] === taxpayer } }]
      },
    },
  }
  const { resolveTaxHome } = load('../src/declarationTodoBridge.ts', {
    './config': { DEFAULT_SITE_URL: source.origin },
    './actions/enterpriseQueryPage': { queryEnterprisePage: () => {} },
    './actions/declarationTodos': {},
    './taxPortalTabs': load('../src/taxPortalTabs.ts', {}, { chrome }),
  }, { chrome })
  const temporary = { open: async (url) => { opened.push(url); return temporaryPage.id } }
  return { run: (expectedOrigin) => resolveTaxHome(taxpayer, source, temporary, expectedOrigin), checks, opened }
}

test('企业门户和数电发票使用相同的全国域名规则', () => {
  assert.equal(portals.taxPortalOrigin(origin + '/loginb/'), origin)
  assert.equal(portals.taxPortalOrigin(other + '/loginb/'), other)
  assert.equal(portals.taxPortalOrigin('https://etax.chinatax.gov.cn/loginb/'), 'https://etax.chinatax.gov.cn')
  assert.equal(portals.taxPortalOrigin('https://dppt.beijing.chinatax.gov.cn:8443/', 'dppt'), 'https://dppt.beijing.chinatax.gov.cn:8443')
  assert.equal(portals.taxPortalOrigin('https://etax.jiangsu.chinatax.gov.cn.example.test/loginb/'), undefined)
  assert.equal(portals.taxPortalOrigin('https://fake@etax.jiangsu.chinatax.gov.cn/loginb/'), undefined)
  assert.equal(portals.taxPortalOrigin('http://etax.jiangsu.chinatax.gov.cn/loginb/'), undefined)
  assert.equal(portals.taxPortalOrigin('https://etax.jiangsu.chinatax.gov.cn:9443/loginb/'), undefined)
})

test('同一流程选中实际税号匹配的首页并固定本次查询来源', async () => {
  const { run, checks, opened } = resolver([
    { id: 7, url: other + '/loginb/', incognito: true },
    { id: 8, url: 'https://etax.chinatax.gov.cn.example.test/loginb/', incognito: false },
    { id: 9, url: other + '/loginb/', incognito: false },
    { id: 11, url: origin + '/loginb/', incognito: false },
  ], 11)
  const result = await run()
  assert.equal(result.ok, true)
  assert.equal(result.origin, origin)
  assert.deepEqual(checks, [{ id: 9, origin: other }, { id: 11, origin }])
  assert.deepEqual(opened, [])
})

test('只有业务页时打开同源临时首页，预览重验绑定到原站点', async () => {
  const { run, checks, opened } = resolver([
    { id: 13, url: other + '/loginb/', incognito: false },
    { id: 14, url: origin + '/szzh/zhcx/nsrxxcx', incognito: false },
  ], 15, { id: 15, url: origin + '/loginb/', incognito: false })
  const result = await run(origin)
  assert.equal(result.ok, true)
  assert.equal(result.origin, origin)
  assert.deepEqual(checks, [{ id: 15, origin }])
  assert.deepEqual(opened, [origin + '/loginb/'])
})
