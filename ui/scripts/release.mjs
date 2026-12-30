/**
 * 发版脚本：一条命令完成版本号与更新日志的同步，杜绝两处不一致。
 *
 * 用法（在 ui/ 目录下）：
 *   npm run release 1.9.0 "新增 XX 功能" "修复 XX 问题"
 *   npm run release 1.9.0 "新增 XX" --date 2027-01     # 指定发布月份（默认当前月）
 *   npm run release 1.9.0 "新增 XX" --no-build         # 只改文件不构建
 *
 * 做的事：
 *   1. 校验新版本号格式合法且大于当前版本（防止回退/重复）。
 *   2. 更新 package.json 的 version。
 *   3. 在 src/lib/changelog.ts 顶部插入该版本的更新记录（发布功能点必须提供，防止空日志）。
 *   4. 默认执行 npm run build，并校验 dist/home.html 顶部徽标确实注入了新版本号，不一致直接报错退出。
 *   5. git 提交版本文件、打 v<version> tag 并推送——推送 tag 会触发
 *      .github/workflows/release-image.yml 构建并发布 yuncai-api / yuncai-web / yuncai-tax 镜像到 ACR。
 *
 * 可选参数：
 *   --date YYYY-MM      指定发布月份（默认当前月）
 *   --no-build          跳过构建与校验
 *   --no-git            跳过提交/打 tag/推送（只改文件）
 *   --include <路径>    随发布一并提交的其他文件（可重复），如本次发版包含的代码改动
 *
 * 注意：dev server 在启动时读一次 package.json，发版后需重启 dev 才能在本地看到新版本号。
 */
import fs from 'node:fs'
import path from 'node:path'
import { spawnSync } from 'node:child_process'
import { fileURLToPath } from 'node:url'

const scriptDir = path.dirname(fileURLToPath(import.meta.url))
const uiRoot = path.resolve(scriptDir, '..')
const pkgPath = path.join(uiRoot, 'package.json')
const changelogPath = path.join(uiRoot, 'src/lib/changelog.ts')
const distHomePath = path.join(uiRoot, 'dist/home.html')

function fail(message) {
  console.error(`[release] 失败：${message}`)
  process.exit(1)
}

// ---------- 解析参数 ----------
const args = process.argv.slice(2)
const flags = { date: null, noBuild: false, noGit: false, include: [] }
const positional = []
for (let i = 0; i < args.length; i++) {
  if (args[i] === '--date') {
    flags.date = args[++i]
  } else if (args[i] === '--no-build') {
    flags.noBuild = true
  } else if (args[i] === '--no-git') {
    flags.noGit = true
  } else if (args[i] === '--include') {
    const p = args[++i]
    if (!p) fail('--include 需要一个文件路径参数')
    flags.include.push(p)
  } else {
    positional.push(args[i])
  }
}

const version = positional[0]
const highlights = positional.slice(1)

const SEMVER = /^\d+\.\d+\.\d+(?:-[\w.]+)?$/
if (!version || !SEMVER.test(version)) {
  fail(`版本号缺失或格式不合法：「${version ?? ''}」。示例：npm run release 1.9.0 "新增 XX 功能"`)
}
if (highlights.length === 0) {
  fail('必须至少提供一条发布功能点。示例：npm run release 1.9.0 "新增 XX 功能" "修复 XX 问题"')
}

// ---------- 1. 版本号校验 ----------
const pkg = JSON.parse(fs.readFileSync(pkgPath, 'utf8'))
const current = pkg.version
if (!SEMVER.test(current)) fail(`package.json 现有版本号「${current}」不是合法 semver，请先手工修正。`)

const compare = (a, b) => {
  const pa = a.split('-')[0].split('.').map(Number)
  const pb = b.split('-')[0].split('.').map(Number)
  for (let i = 0; i < 3; i++) {
    if ((pa[i] ?? 0) !== (pb[i] ?? 0)) return (pa[i] ?? 0) - (pb[i] ?? 0)
  }
  return 0
}
if (compare(version, current) === 0) fail(`新版本号与当前版本号相同（${current}），没有需要发布的内容。`)
if (compare(version, current) < 0) fail(`新版本号 ${version} 小于当前版本号 ${current}，禁止回退。`)

// ---------- 2. 更新 package.json ----------
pkg.version = version
fs.writeFileSync(pkgPath, `${JSON.stringify(pkg, null, 2)}\n`, 'utf8')

// ---------- 3. 插入更新日志 ----------
const date = flags.date ?? new Date().toISOString().slice(0, 7) // YYYY-MM
if (!/^\d{4}-\d{2}(-\d{2})?$/.test(date)) fail(`--date 格式应为 YYYY-MM 或 YYYY-MM-DD，收到「${date}」。`)

let changelog = fs.readFileSync(changelogPath, 'utf8')
if (changelog.includes(`version: "${version}"`)) {
  fail(`changelog.ts 里已存在版本 ${version} 的记录，请确认是否重复发版。`)
}

const items = highlights.map((t) => `            ${JSON.stringify(t)},`).join('\n')
const entry = [
  '    {',
  `        version: ${JSON.stringify(version)},`,
  `        date: ${JSON.stringify(date)},`,
  '        highlights: [',
  items,
  '        ],',
  '    },',
  '',
].join('\n')

// 工作区可能是 CRLF（git autocrlf），按文件实际换行符匹配与插入。
const nl = changelog.includes('\r\n') ? '\r\n' : '\n'
const marker = `export const CHANGELOG: ChangelogEntry[] = [${nl}`
if (!changelog.includes(marker)) {
  fail('changelog.ts 结构与预期不符（找不到 CHANGELOG 数组起点），未做任何修改，请手工处理。')
}
changelog = changelog.replace(marker, marker + entry.split('\n').join(nl))
fs.writeFileSync(changelogPath, changelog, 'utf8')

console.log(`[release] package.json: ${current} -> ${version}`)
console.log(`[release] changelog.ts: 已插入 ${version} / ${date}，共 ${highlights.length} 条功能点`)

// ---------- 4. 构建并校验 ----------
if (!flags.noBuild) {
  console.log('[release] 开始构建（npm run build）…')
  const build = spawnSync('npm', ['run', 'build'], { cwd: uiRoot, stdio: 'inherit', shell: true })
  if (build.status !== 0) fail('构建失败，请检查上方构建日志。')

  const home = fs.readFileSync(distHomePath, 'utf8')
  const badge = `v${version}`
  if (!home.includes(badge)) {
    fail(`构建产物 dist/home.html 中未找到版本徽标「${badge}」，版本注入可能失效，请检查 vite.config.ts 的 inject-home-version 插件。`)
  }
  if (home.includes('{{VERSION_BADGE}}')) {
    fail('构建产物 dist/home.html 仍残留 {{VERSION_BADGE}} 占位符，版本注入未生效。')
  }
  console.log(`[release] 已校验 dist/home.html 顶部徽标 = ${badge}`)
}

// ---------- 5. 提交、打 tag、推送（推送 tag 触发 CI 发布 ACR 镜像） ----------
const repoRoot = path.resolve(uiRoot, '..')
const git = (gitArgs, allowFail = false) => {
  // 不经 shell 直接执行 git：否则含空格的提交信息（如「发布: v1.0.0」）会被 shell 拆成多个参数，
  // 在 Windows cmd 下报 `pathspec 'v1.0.0' did not match`，在 bash 下同样会被分词。
  const r = spawnSync('git', gitArgs, { cwd: repoRoot, encoding: 'utf8', shell: false })
  if (!allowFail && r.status !== 0) {
    fail(`git ${gitArgs.join(' ')} 失败：${(r.stderr || r.stdout || '').trim()}`)
  }
  return r
}

if (!flags.noGit) {
  const tagName = `v${version}`
  if (git(['tag', '-l', tagName]).stdout.trim()) fail(`git tag ${tagName} 已存在，禁止重复发布同一版本。`)

  const files = ['ui/package.json', 'ui/src/lib/changelog.ts', ...flags.include]
  git(['add', '--', ...files])

  const staged = git(['diff', '--cached', '--name-only']).stdout.trim()
  if (!staged) fail('没有可提交的改动（版本文件与 --include 文件都无变化），已中止，未提交未打 tag。')
  console.log('[release] 本次提交包含：')
  console.log(staged.split(/\r?\n/).map((f) => `  - ${f}`).join('\n'))

  git(['commit', '-m', `发布: v${version}`])
  git(['tag', tagName])

  const branch = git(['rev-parse', '--abbrev-ref', 'HEAD']).stdout.trim()
  console.log(`[release] 推送 ${branch} 与 tag ${tagName}（推送 tag 将触发 CI 构建并发布镜像到 ACR）…`)
  git(['push', 'origin', branch])
  git(['push', 'origin', tagName])

  console.log(`[release] 已推送 ${tagName}，镜像构建进度见 GitHub Actions「发布镜像到阿里云 ACR」。`)
} else {
  console.log('[release] --no-git：跳过提交/打 tag/推送。镜像发布需自行打 tag 推送。')
}

console.log(`[release] v${version} 发版完成。dev server 需重启才能看到新版本号。`)
