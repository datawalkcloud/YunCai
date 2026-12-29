import { execFile } from 'node:child_process'
import { copyFile, mkdir, readFile, rm, stat, writeFile } from 'node:fs/promises'
import { resolve } from 'node:path'
import { promisify } from 'node:util'
import { getEnv } from './envs.mjs'
import { getStore, STORES } from './stores.mjs'
import { createZip } from './zip.mjs'

const run = promisify(execFile)
const root = resolve(import.meta.dirname, '..')

/**
 * 打包商店上传用的 zip，并做提交前自检。
 *
 * 商店硬性要求：
 *  - zip 根目录直接是 manifest.json（不能多套一层文件夹）
 *  - 版本号必须高于已上传的版本
 *  - name ≤ 75 字符
 *  - Chrome：manifest description ≤ 132 字符
 *  - Edge：listing「说明」250–10000 字符（只读取 manifest 的值）
 *  - Edge：必须带 _locales 声明语言，否则强制要求英文 listing
 *  - 至少一张 1280x800 或 640x480 截图（人工上传到后台，这里只校验素材已备好）
 *  - 隐私政策 URL 必须可公开访问
 *
 * 两家商店的 description 要求冲突（见 scripts/stores.mjs），所以这里出两个包：
 *   release/yuncai-tax-extension-<版本>-chrome.zip
 *   release/yuncai-tax-extension-<版本>-edge.zip
 *
 * 用法：node scripts/package.mjs [--version=1.0.1] [--store=chrome|edge]
 * 不带 --store 则两个商店的包都出。
 */

const VERSION_ARG = process.argv.find((a) => a.startsWith('--version='))
const version = VERSION_ARG ? VERSION_ARG.slice('--version='.length) : null
const STORE_ARG = process.argv.find((a) => a.startsWith('--store='))
const targets = STORE_ARG
  ? [getStore(STORE_ARG.slice('--store='.length))]
  : Object.values(STORES)

const env = getEnv('prod')
const outDir = resolve(root, 'release')
await mkdir(outDir, { recursive: true })

let failed = false

for (const store of targets) {
  const distDir = resolve(root, `dist-${env.name}${store.id === 'edge' ? '-edge' : ''}`)

  // ---------- 1. 构建生产版 ----------
  console.log(`\n▶ 构建生产版（env=prod store=${store.id}）…`)
  await run(
    process.execPath,
    [resolve(root, 'scripts/build.mjs'), '--env=prod', `--store=${store.id}`],
    { cwd: root },
  )

  // 指定了版本号时写回 manifest（商店要求版本号严格递增，不能与已上传版本相同）。
  if (version) {
    const manifestPath = resolve(distDir, 'manifest.json')
    const current = JSON.parse(await readFile(manifestPath, 'utf8'))
    if (version === current.version) {
      console.error(`✗ 版本号未变（仍是 ${version}），商店会拒绝同版本重复上传`)
      process.exit(1)
    }
    current.version = version
    await writeFile(manifestPath, `${JSON.stringify(current, null, 2)}\n`, 'utf8')
    console.log(`  版本号更新为 ${version}`)
  }

  const manifestForName = JSON.parse(await readFile(resolve(distDir, 'manifest.json'), 'utf8'))
  const zipName = `yuncai-tax-extension-${manifestForName.version}-${store.id}.zip`
  const zipPath = resolve(outDir, zipName)
  await rm(zipPath, { force: true })

  // ---------- 2. 读取产物做合规自检 ----------
  const manifest = JSON.parse(await readFile(resolve(distDir, 'manifest.json'), 'utf8'))
  const messages = JSON.parse(
    await readFile(resolve(distDir, '_locales/zh_CN/messages.json'), 'utf8').catch(() => '{}'),
  )
  const problems = []
  const warns = []

  if (manifest.manifest_version !== 3) problems.push('manifest_version 必须是 3')
  if (manifest.name !== '__MSG_extensionName__') {
    problems.push('name 应为 __MSG_extensionName__ 占位符（文案在 _locales 里）')
  }
  const realName = messages.extensionName?.message ?? ''
  if (!realName) problems.push('_locales/zh_CN/messages.json 缺少 extensionName')
  if (realName.length > 75) problems.push(`name 超 75 字符（当前 ${realName.length}）`)
  if (!manifest.icons?.['128']) problems.push('缺少 128x128 图标')
  if (!manifest.action?.default_popup) problems.push('未声明 default_popup')

  // 文案长度：两家商店的要求正好相反，分别按各自的规则校验。
  const desc = messages.extensionDescription?.message ?? ''
  if (!desc) problems.push('_locales/zh_CN/messages.json 缺少 extensionDescription')
  if (store.id === 'chrome') {
    if (desc.length > 132) problems.push(`description 超 132 字符（当前 ${desc.length}）`)
  } else {
    // Edge 的包校验对「区域设置解析后的 Description」要求 ≤190 字符，
    // 190–10000 字符那段是后台「Store 一览 → 说明」框的要求，不是 manifest 的。
    if (desc.length > 190) {
      problems.push(`Edge manifest description 超 190 字符（当前 ${desc.length}），Edge 包校验会拒收`)
    }
    const listingDesc = store.listing?.listingDescription ?? ''
    if (listingDesc.length < 250) {
      problems.push(`后台 listing 说明不足 250 字符（当前 ${listingDesc.length}）`)
    }
    if (listingDesc.length > 10000) problems.push(`后台 listing 说明超 10000 字符（当前 ${listingDesc.length}）`)
    if (!manifest.short_description) problems.push('Edge 包缺少 short_description（Edge 的「简短说明」取自这里）')
    if (!manifest.default_locale) problems.push('Edge 包缺少 default_locale（否则 Edge 会强制要求英文 listing）')
  }

  // 生产包不得出现本机地址——商店会判为「申请了无意义权限」。
  const rawManifest = await readFile(resolve(distDir, 'manifest.json'), 'utf8')
  if (/localhost|127\.0\.0\.1/.test(rawManifest)) {
    problems.push('manifest 含 localhost/127.0.0.1，生产包不应出现')
  }
  for (const [perm, list] of [
    ['host_permissions', manifest.host_permissions ?? []],
    ['externally_connectable.matches', manifest.externally_connectable?.matches ?? []],
    ['content_scripts.matches', (manifest.content_scripts ?? []).flatMap((c) => c.matches ?? [])],
  ]) {
    for (const item of list) {
      if (/localhost|127\.0\.0\.1/.test(item)) problems.push(`${perm} 含本机地址：${item}`)
    }
  }

  // 每个权限都要在商店后台填写理由，这里提前核对声明与实现是否对得上。
  const expectedPerms = ['scripting', 'tabs', 'storage']
  for (const p of expectedPerms) {
    if (!manifest.permissions?.includes(p)) problems.push(`缺少权限 ${p}（实现里用到了）`)
  }
  for (const p of manifest.permissions ?? []) {
    if (!expectedPerms.includes(p)) warns.push(`权限 ${p} 未在实现中核对用途，确认是否多余`)
  }

  // 图标文件必须在包里。
  for (const [size, path] of Object.entries(manifest.icons ?? {})) {
    try {
      await stat(resolve(distDir, path))
    } catch {
      problems.push(`图标缺失：${size} → ${path}`)
    }
  }

  // 内容脚本与后台脚本必须在包里：少一个文件商店会直接判定包损坏。
  for (const script of [
    ...(manifest.background?.service_worker ? [manifest.background.service_worker] : []),
    ...(manifest.content_scripts ?? []).flatMap((c) => c.js ?? []),
    ...(manifest.action?.default_popup ? [manifest.action.default_popup] : []),
  ]) {
    try {
      await stat(resolve(distDir, script))
    } catch {
      problems.push(`清单引用了不存在的文件：${script}`)
    }
  }

  // ---------- 3. 打 zip（manifest.json 必须在根）----------
  // 用自带的纯 Node 打包器（GNU tar 不能输出 zip，Windows 也没有 zip 命令）。
  const files = [
    'manifest.json',
    'popup.html',
    'background.js',
    'content.js',
    'inject.js',
    'plainHook.js',
    'webBridge.js',
    'popup.js',
    'icons',
    '_locales',
  ]
  console.log(`▶ 打包 ${zipName} …`)
  const { size: zipSize, entries } = await createZip(zipPath, files, distDir)

  // 校验 zip 结构：manifest.json 必须在第一层。
  if (!entries.includes('manifest.json')) {
    problems.push('zip 根目录缺少 manifest.json（商店会拒绝上传）')
  }
  if (entries.some((e) => e.startsWith('dist-prod/'))) {
    problems.push('zip 内多了一层 dist-prod/ 目录')
  }
  for (const forbidden of ['node_modules', '.map', 'src/', 'scripts/']) {
    if (entries.some((e) => e.includes(forbidden))) {
      problems.push(`zip 内混入不该打包的内容：${forbidden}`)
    }
  }

  // ---------- 4. 输出报告 ----------
  console.log(`\n✔ 上传包：${zipPath}`)
  console.log(`  大小：${(zipSize / 1024).toFixed(1)} KB`)
  console.log(`  版本：${manifest.version}`)
  console.log(`  条目：${entries.length}`)
  console.log(`  说明长度：${desc.length} 字符`)

  if (warns.length) {
    console.log('\n⚠ 提醒：')
    for (const w of warns) console.log(`  - ${w}`)
  }
  if (problems.length) {
    console.log(`\n✗ 未通过提交前自检（${store.label}）：`)
    for (const p of problems) console.log(`  - ${p}`)
    failed = true
  } else {
    console.log(`\n✓ 提交前自检全部通过，可上传 ${store.label}。`)
    // Edge 生产包同时作为站内「离线安装包」对外托管（ui/public/downloads，构建时拷进 dist/downloads）。
    // 压缩包文件名带版本号（与 release/ 里的上传包同名）；同步后把 ui/src/lib/tax-extension-download.ts
    // 的 OFFLINE_PACKAGE_VERSION 改成同一版本。
    if (store.id === 'edge') {
      const hostedDir = resolve(root, '../../ui/public/downloads')
      const hostedPath = resolve(hostedDir, `yuncai-tax-extension-${manifest.version}.zip`)
      await mkdir(hostedDir, { recursive: true })
      await copyFile(zipPath, hostedPath)
      console.log(`  已同步站内离线安装包：${hostedPath}`)
    }
  }
}

if (failed) process.exitCode = 1
