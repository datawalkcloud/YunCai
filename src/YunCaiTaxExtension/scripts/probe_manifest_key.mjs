/**
 * 探针：确认 Chromium 是否对 manifest 里的未知键产生告警。
 *
 * 背景：Edge 的 listing「简短说明」取自 manifest 的 short_description，
 * 而 Chrome 的清单 schema 里没有这个键，所以 Chrome 包不写它（见 scripts/stores.mjs）。
 * 这个脚本用实测把「不写就一定安全」这个结论钉死，避免以后有人手滑把键加进 Chrome 包。
 *
 * 方法（坑点已踩平，勿简化）：
 *  1. --load-extension 必须给**绝对路径**。Chromium 把相对路径按 chrome.exe 所在目录解析，
 *     那样扩展根本没被加载，探针会假报「无告警」——第一次就是这么被骗过去的。
 *  2. 必须带**对照用例**：一个必然失败的扩展（路径不存在 / manifest 是坏 JSON），
 *     用来证明报���通道本身是通的。没有对照，「没看到告警」什么也证明不了。
 *  3. 判定信号是 stderr 里的
 *     `extensions\browser\load_error_reporter.cc:73] Extension error: ...`。
 *
 * 实测结论（2026-12-10，chromium-1248）：
 *  - 路径不存在      → 报「清单文件缺失或不可读取」✓ 通道通
 *  - manifest 坏 JSON → 报「Manifest is not valid JSON」✓ 通道通
 *  - short_description → 无任何清单错误
 *  - zzz_totally_bogus_key → 无任何清单错误
 *  结论：Chromium 对未知键**静默忽略**，不产生加载期错误。
 *  这与「Chrome 包干脆不带这个键」的做法不冲突——那条是更保守的策略，
 *  避免 chrome://extensions 里出现「未识别清单键」这类软性警告。
 *
 * 用法：node scripts/probe_manifest_key.mjs
 */
import { cp, mkdir, readFile, rm, writeFile } from 'node:fs/promises'
import { resolve } from 'node:path'
import { spawn } from 'node:child_process'

const root = resolve(import.meta.dirname, '..')
const probe = resolve(root, '.probe-tmp')
const chrome =
  process.env.PLAYWRIGHT_CHROMIUM ??
  `${process.env.HOME}/AppData/Local/ms-playwright/chromium-1248/chrome-win64/chrome.exe`

/** 起一次 chromium，把 stdout/stderr 全收下来（execFile 成功时会丢掉 stderr，所以自己接管道）。 */
function launch(args) {
  return new Promise((done) => {
    const child = spawn(chrome, args, { stdio: ['ignore', 'pipe', 'pipe'] })
    let out = ''
    child.stdout.on('data', (d) => { out += d })
    child.stderr.on('data', (d) => { out += d })
    const timer = setTimeout(() => child.kill(), 45000)
    child.on('close', () => {
      clearTimeout(timer)
      done(out)
    })
  })
}

async function loadAndReport(label, extPath) {
  const out = await launch([
    '--headless',
    '--disable-gpu',
    '--no-sandbox',
    '--enable-logging=stderr',
    '--v=1',
    `--user-data-dir=${resolve(probe, `ud-${label}`)}`,
    `--load-extension=${extPath}`, // 必须绝对路径
    '--dump-dom',
    'about:blank',
  ])
  const hits = out
    .split(/\r?\n/)
    .filter((l) => /Extension error|load_error_reporter|unrecognized|manifest key/i.test(l))
  console.log(`\n===== ${label} =====`)
  if (!hits.length) console.log('  ✓ 无清单错误/告警')
  else for (const h of hits.slice(0, 6)) console.log(`  ✗ ${h.slice(0, 240)}`)
  return hits.length
}

await rm(probe, { recursive: true, force: true })
await mkdir(probe, { recursive: true })

// ---- 对照组：必须报错，用来证明报���通道通 ----
const missing = resolve(probe, 'missing')
const controlHits = await loadAndReport('control-路径不存在', missing)
if (!controlHits) {
  console.error('\n✗ 对照组没有报错，说明本环境的 stderr 抓不到清单错误，探针结论不可信。')
  await rm(probe, { recursive: true, force: true })
  process.exit(1)
}

// ---- 被测组：两个扩展目录，只差一个键 ----
for (const key of ['short_description', 'zzz_totally_bogus_key']) {
  const dir = resolve(probe, key)
  await mkdir(dir, { recursive: true })
  await cp(resolve(root, 'dist-prod-edge'), dir, { recursive: true })
  const mp = resolve(dir, 'manifest.json')
  const m = JSON.parse(await readFile(mp, 'utf8'))
  if (key !== 'short_description') delete m.short_description
  m[key] = 'probe-value'
  await writeFile(mp, JSON.stringify(m, null, 2), 'utf8')
  await loadAndReport(`被测-${key}`, dir)
}

await rm(probe, { recursive: true, force: true })
