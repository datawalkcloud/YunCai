import { test } from 'node:test'
import assert from 'node:assert/strict'

const source = { id: 1, windowId: 10, incognito: false }
let ids = 100

function newChrome(initialTabs = [source]) {
  const tabs = [...initialTabs]
  const state = { tabs, windows: [], createdWindows: [], removed: [], updatedTabs: [], updatedWindows: [] }
  let nextWindow = 200
  const api = {
    create: async (o) => {
      const tab = { id: ++ids, active: false, ...o }
      tabs.push(tab)
      if (o.windowId !== undefined) state.windows.find((w) => w.id === o.windowId)?.tabs.push(tab)
      return tab
    },
    query: async (q) => tabs.filter((t) =>
      (q.windowId === undefined || t.windowId === q.windowId) &&
      (q.active === undefined || t.active === q.active)),
    remove: async (id) => { state.removed.push(id) },
    update: async (id, props) => {
      state.updatedTabs.push({ id, props })
      const tab = tabs.find((t) => t.id === id)
      if (tab) Object.assign(tab, props)
      return tab
    },
  }
  const windows = {
    create: async (o) => {
      const id = ++nextWindow
      const win = { id, state: 'minimized', tabs: [{ id: ++ids, windowId: id, active: true }] }
      state.windows.push(win)
      state.createdWindows.push({ o, win })
      const tab = win.tabs[0]
      tabs.push(tab)
      return win
    },
    update: async (id, props) => { state.updatedWindows.push({ id, props }) },
  }
  globalThis.chrome = { tabs: api, windows }
  return state
}

const { TaxTemporaryTabs, isTemporaryTaxTab } = await import('../src/taxPortalTabs.ts')

test('税费种最小化模式 创建非聚焦最小化独立窗口，不触碰来源窗口', async () => {
  const state = newChrome()
  const mgr = new TaxTemporaryTabs(source, true)
  const tabId = await mgr.open('https://portal.example.test/x')
  assert.equal(state.createdWindows.length, 1)
  assert.equal(state.createdWindows[0].o.focused, false)
  assert.equal(state.createdWindows[0].o.state, 'minimized')
  assert.equal(state.createdWindows[0].win.state, 'minimized')
  assert.deepEqual(state.updatedWindows, [{ id: state.createdWindows[0].win.id, props: { state: 'minimized' } }],
    '仅最小化隔离窗口，不触碰来源窗口')
  assert.ok(mgr.contains(tabId))
  assert.ok(isTemporaryTaxTab(tabId))
  assert.deepEqual(state.removed, [])
  await mgr.close()
})

test('复用同一最小化窗口，只创建一次窗口', async () => {
  const state = newChrome()
  const mgr = new TaxTemporaryTabs(source, true)
  const a = await mgr.open('https://portal.example.test/a')
  const b = await mgr.open('https://portal.example.test/b')
  assert.equal(state.createdWindows.length, 1)
  assert.notEqual(a, b)
  assert.equal(state.windows[0].tabs.length, 2, '第二个标签应加入同一窗口')
  const bTab = state.tabs.find((t) => t.id === b)
  assert.equal(bTab.windowId, state.createdWindows[0].win.id)
  await mgr.close()
})

test('minimize=false 在来源窗口后台建标签，不新建窗口', async () => {
  const state = newChrome()
  const mgr = new TaxTemporaryTabs(source)
  const tabId = await mgr.open('https://portal.example.test/x')
  assert.equal(state.createdWindows.length, 0)
  const tab = state.tabs.find((t) => t.id === tabId)
  assert.equal(tab.windowId, source.windowId)
  assert.equal(tab.openerTabId, source.id)
  assert.equal(tab.active, false)
  await mgr.close()
})

test('仅清理自己创建的标签，不动他人标签', async () => {
  const foreign = { id: 555, windowId: 10, active: true }
  const state = newChrome([source, foreign])
  const mgr = new TaxTemporaryTabs(source, true)
  const a = await mgr.open('https://portal.example.test/a')
  const b = await mgr.open('https://portal.example.test/b')
  await mgr.close()
  assert.deepEqual([...state.removed].sort(), [a, b].sort())
  assert.ok(!isTemporaryTaxTab(a))
  assert.ok(!isTemporaryTaxTab(b))
  assert.ok(!state.tabs.some((t) => t.id === foreign.id && state.removed.includes(foreign.id)))
})

test('导航失败后 close 仍能清理已登记的标签', async () => {
  const state = newChrome()
  const mgr = new TaxTemporaryTabs(source, true)
  chrome.tabs.update = async (id, props) => {
    state.updatedTabs.push({ id, props })
    throw new Error('nav failed')
  }
  await assert.rejects(() => mgr.open('https://portal.example.test/x'), /nav failed/)
  await mgr.close()
  assert.equal(state.removed.length, 1, 'open 抛错前已 add 的标签应被清理')
  assert.ok(!isTemporaryTaxTab(state.removed[0]))
})

test('最小化模式 close 不查询、不激活来源标签', async () => {
  const state = newChrome()
  const mgr = new TaxTemporaryTabs(source, true)
  const before = { queries: 0, updates: state.updatedTabs.length }
  const query = chrome.tabs.query
  chrome.tabs.query = async (q) => { before.queries++; return query(q) }
  const tabId = await mgr.open('https://portal.example.test/x')
  await mgr.close()
  assert.deepEqual(state.removed, [tabId])
  assert.equal(state.updatedTabs.length, before.updates + 1, '只应有导航用的 tabs.update')
  assert.equal(before.queries, 0, '最小化模式 open/close 均不应查询或切换来源窗口')
})
