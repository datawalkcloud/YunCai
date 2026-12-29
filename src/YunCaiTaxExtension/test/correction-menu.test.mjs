import test from 'node:test'
import assert from 'node:assert/strict'
import vm from 'node:vm'
import { openCorrectionMenu } from '../src/actions/openCorrectionMenu.ts'

const origin = 'https://portal.example.test'
async function navigate(count, pathname = '/loginb/') {
  const clicked = []
  let clock = 0
  let step = 0
  const body = { dispatchEvent() {} }
  const section = { parentElement: body, contains: (node) => node.parentElement === section }
  const item = (innerText, stage, parentElement = body) => ({
    innerText, parentElement, isConnected: true,
    getClientRects: () => step >= stage ? [1] : [],
    closest: () => null, contains: () => false, dispatchEvent() {},
    click() { clicked.push(innerText); step++ },
  })
  const links = [
    item('申报更正与作废', 0), // 最近使用中的同名链接
    item('批量申报更正与作废', 2, section),
    ...Array.from({ length: count }, () => item('申报更正与作废', 2, section)),
  ]
  const nodes = [item('我要办税', 0), item('税费申报及缴纳', 1), item('申报更正', 2, section), ...links]
  const ok = await vm.runInNewContext('(' + openCorrectionMenu.toString() + ')(origin)', {
    origin, location: { origin, pathname }, MouseEvent: class {},
    document: { body, querySelectorAll(selector) {
      assert.doesNotMatch(selector, /input|search/)
      return selector.startsWith('a,') ? links : nodes
    } },
    getComputedStyle: () => ({ visibility: 'visible' }), Date: { now: () => clock },
    setTimeout: (fn, ms) => { clock += ms; fn() },
  })
  return { ok, clicked }
}

test('通过办税菜单进入申报更正分组下的单户清单', async () => {
  assert.deepEqual(await navigate(1), { ok: true, clicked: ['我要办税', '税费申报及缴纳', '申报更正与作废'] })
})

test('分组缺少目标或存在歧义时不点击最近使用或批量入口', async () => {
  for (const count of [0, 2]) assert.deepEqual(await navigate(count), { ok: false, clicked: ['我要办税', '税费申报及缴纳'] })
  assert.deepEqual(await navigate(1, '/elsewhere'), { ok: false, clicked: [] })
})
