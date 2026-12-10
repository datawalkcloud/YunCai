/**
 * 从正在运行的浏览器会话里，读税局页面的明文缓冲。
 *
 * 真机取数验证用：插件的明文抓手装在税局页的主世界，
 * 这个脚本借 playwright-cli 从页面上下文把缓冲读出来，看看抓到了什么。
 *
 * 用法：
 *   node scripts/probe_plain.mjs                       # 用默认会话 tax
 *   node scripts/probe_plain.mjs --session=tax5        # 指定会话
 *   node scripts/probe_plain.mjs --clear               # 读完清空缓冲
 *   node scripts/probe_plain.mjs --full                # 打印完整报文正文
 */
import { execFile } from 'node:child_process'
import { existsSync } from 'node:fs'
import { resolve } from 'node:path'
import { promisify } from 'node:util'

const run = promisify(execFile)

const root = resolve(import.meta.dirname, '..')
const repo = resolve(root, '../..')

const CLI_DIR =
  process.env.PLAYWRIGHT_CLI_DIR ??
  `${process.env.HOME}/.workbuddy/plugins/cache/codebuddy-plugins-official/playwright-cli/0.1.0`
const CLI = `${CLI_DIR}/playwright-cli.js`

const arg = (name, fallback) => {
  const hit = process.argv.find((a) => a.startsWith(`--${name}=`))
  return hit ? hit.slice(name.length + 3) : fallback
}
const SESSION = arg('session', 'tax')
const CLEAR = process.argv.includes('--clear')
const FULL = process.argv.includes('--full')

if (!existsSync(CLI)) {
  console.error(`找不到 playwright-cli：${CLI}`)
  process.exit(1)
}

/** 在 playwright-cli 里跑一段 Playwright 代码，返回它的 stdout。 */
async function pcli(code) {
  const { stdout } = await run(process.execPath, [CLI, `-s=${SESSION}`, 'run-code', code], {
    cwd: CLI_DIR,
    maxBuffer: 40 * 1024 * 1024,
  })
  return stdout
}

/** playwright-cli 的 stdout 是 `### Result` + JSON 套 JSON 的字符串，要剥两层。 */
async function pcliJson(code) {
  const out = await pcli(code)
  const line = out.split('\n').find((l) => l.startsWith('"'))
  if (!line) throw new Error(`playwright-cli 没有返回可解析的结果：\n${out.slice(0, 400)}`)
  return JSON.parse(JSON.parse(line))
}

const data = await pcliJson(`async page => {
  const out = { pages: [], buffer: null };
  for (const p of page.context().pages()) {
    const url = p.url();
    if (!/chinatax\\.gov\\.cn/.test(url)) continue;
    const snap = await p.evaluate(() => {
      const P = window.__yuncaiPlain;
      if (!P) return { installed: false };
      return {
        installed: true,
        parseCalls: P.parseCalls,
        big: P.big,
        hookError: P.hookError || null,
        lastUrl: window.__yuncaiLastUrl || '',
        rows: (P.rows || []).map(r => ({ url: r.url, at: r.at, len: r.len, count: r.count, keys: r.keys, body: r.body })),
      };
    });
    out.pages.push({ url: url.slice(0, 90), title: (await p.title()).slice(0, 40) });
    out.buffer = snap;
  }
  return JSON.stringify(out);
}`)

console.log(`会话：${SESSION}`)
for (const p of data.pages) console.log(`  页面 ${p.title} — ${p.url}`)
if (!data.buffer) {
  console.log('\n没有找到 chinatax.gov.cn 的页面。')
  process.exit(1)
}
if (!data.buffer.installed) {
  console.log('\n✗ 该页面上没有明文抓手（扩展没装上，或页面是装扩展之前就打开的——刷新一下）。')
  process.exit(1)
}

const b = data.buffer
console.log(`\n明文缓冲：JSON.parse 调用 ${b.parseCalls} 次，其中疑似业务报文 ${b.big} 条，缓冲现存 ${b.rows.length} 条`)
if (b.hookError) console.log(`⚠️ 挂钩异常：${b.hookError}`)
console.log(`最近请求地址：${b.lastUrl || '(空)'}`)

if (b.rows.length === 0) {
  console.log('\n缓冲是空的——页面还没发出过像样的 JSON 请求，或报文都超过 60KB 上限被丢掉了。')
} else {
  console.log('')
  for (const r of b.rows) {
    console.log(`─ ${r.url || '(无地址)'}  [${r.len} 字符${r.count === null ? '' : `, ${r.count} 条`}]`)
    console.log(`  字段：${(r.keys || []).join(', ') || '(无)'}`)
    console.log(`  正文：${(FULL ? r.body : r.body.replace(/\s+/g, ' ').slice(0, 300)).slice(0, FULL ? 4000 : 300)}`)
    console.log('')
  }
}

if (CLEAR) {
  await pcli(`async page => {
    for (const p of page.context().pages()) {
      if (!/chinatax\\.gov\\.cn/.test(p.url())) continue;
      await p.evaluate(() => { if (window.__yuncaiPlain) { window.__yuncaiPlain.rows.length = 0; window.__yuncaiPlain.parseCalls = 0; window.__yuncaiPlain.big = 0; } });
    }
    return 'cleared';
  }`)
  console.log('缓冲已清空。')
}
