import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import test from 'node:test'
import vm from 'node:vm'
import ts from 'typescript'

const source = readFileSync(new URL('../src/taxDigitalAccount.ts', import.meta.url), 'utf8')
const { outputText } = ts.transpileModule(source, {
  compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 },
})
const origin = 'https://portal.example.test'
const homePath = '/loginb/'
const businessPath = '/szzh/zhcx/nsrxxcx'

function mockPortal({ frameOrigin = origin, fireLoad = true } = {}) {
  let clicks = 0
  let removed = false
  let elapsed = 0
  let onLoad
  const tab = {
    innerText: '税费种认定信息',
    closest: () => null,
    getClientRects: () => [{}],
    getAttribute: () => clicks ? 'true' : 'false',
    classList: { contains: () => false },
    querySelector: () => null,
    click: () => { clicks++ },
  }
  const frame = {
    style: {},
    setAttribute() {},
    addEventListener: (_event, handler) => { onLoad = handler },
    remove: () => { removed = true },
    contentDocument: {
      location: { origin: frameOrigin, pathname: businessPath },
      defaultView: { getComputedStyle: () => ({ visibility: 'visible' }) },
      querySelectorAll: () => [tab],
    },
  }
  const document = {
    createElement: () => frame,
    documentElement: { append: () => { if (fireLoad) onLoad() } },
  }
  const exports = {}
  vm.runInNewContext(outputText, {
    exports,
    require: () => ({ PORTAL_HOME_PATH: homePath }),
    chrome: { scripting: { executeScript: async ({ func, args }) => {
      // 模拟 Chrome 序列化注入函数，网页上下文无法访问扩展模块的变量。
      const result = await vm.runInNewContext(`(${func.toString()})(...args)`, {
        args, document, location: { origin, pathname: homePath },
        Date: { now: () => elapsed },
        setTimeout: (handler, ms) => { elapsed += ms; handler() },
      })
      return [{ result }]
    } } },
  })
  return {
    prepare: () => exports.prepareTaxKindsFrame(1, 'tax-kinds-test', origin),
    get clicks() { return clicks },
    get removed() { return removed },
  }
}

test('独立注入后能打开税费种认定页签', async () => {
  const portal = mockPortal()
  assert.equal(await portal.prepare(), true)
  assert.equal(portal.clicks, 1)
  assert.equal(portal.removed, false)
})

test('业务页签已可用时无需等待 iframe 的 load 事件', async () => {
  const portal = mockPortal({ fireLoad: false })
  assert.equal(await portal.prepare(), true)
  assert.equal(portal.clicks, 1)
  assert.equal(portal.removed, false)
})

test('来源不匹配时清理 iframe，且不点击页签', async () => {
  const portal = mockPortal({ frameOrigin: 'https://other.example.test' })
  assert.equal(await portal.prepare(), false)
  assert.equal(portal.clicks, 0)
  assert.equal(portal.removed, true)
})
