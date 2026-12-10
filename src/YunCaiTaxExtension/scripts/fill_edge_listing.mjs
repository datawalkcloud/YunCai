/**
 * 用 playwright-cli 驱动真实 Edge，把 Edge Partner Center 的各页填好。
 *
 * 为什么要有这个脚本：后台的表单结构（Shadow DOM、自定义控件、懒加载路由）
 * 每次手点都很脆，而填写内容已经在 stores.mjs 里结构化好了，用脚本灌一遍可靠得多。
 *
 * 用法：
 *   node scripts/fill_edge_listing.mjs            # 只打印每页要填什么（干跑）
 *   node scripts/fill_edge_listing.mjs --run      # 真的开浏览器填
 *   node scripts/fill_edge_listing.mjs --run --publish   # 填完最后一步直接点「发布」（不可逆）
 *
 * 前置条件：
 *   1. 已用 Microsoft 账号登录 https://partner.microsoft.com/dashboard/microsoftedge
 *      （本脚本复用 playwright-cli 的持久化 profile：.workbuddy/edge-profile）
 *   2. playwright-cli 插件已装好且依赖完整（node_modules/playwright 在）
 *   3. 扩展包已上传通过校验（否则「Store 一览」的语言详情里没有扩展名）
 *
 * ⚠️ 实测结论（2026-12-12）：「提交你的扩展」页**什么都不存**。
 *    认证说明文本框与「是否需要凭据」单选，刷新后都会回到初始值（单选默认是「是」）。
 *    这两个字段只在点「发布」那一刻随表单一起提交。
 *    ⇒ 所以「先填好认证说明，回头再点发布」是行不通的，必须同一会话里连着做。
 *    ⇒ --publish 做的就是这件事：填完直接点发布，中间不让页面刷新。
 *
 * ⚠️ 默认（不加 --publish）**不会**点「发布」。提交认证不可逆，必须人工确认后再点。
 */
import { execFile } from 'node:child_process'
import { copyFile, mkdir, readFile } from 'node:fs/promises'
import { existsSync } from 'node:fs'
import { resolve } from 'node:path'
import { promisify } from 'node:util'
import { getStore } from './stores.mjs'

const run = promisify(execFile)
const root = resolve(import.meta.dirname, '..')
const repo = resolve(root, '../..')

const CLI_DIR =
  process.env.PLAYWRIGHT_CLI_DIR ??
  `${process.env.HOME}/.workbuddy/plugins/cache/codebuddy-plugins-official/playwright-cli/0.1.0`
const CLI = `${CLI_DIR}/playwright-cli.js`
const PROFILE = resolve(repo, '.workbuddy/edge-profile')
const SESSION = 'edge'

const listing = getStore('edge').listing
const assets = [
  { src: listing.assets.badge, dst: 'a-badge.png' },
  { src: listing.assets.promoTile, dst: 'a-promo.png' },
  { src: listing.assets.screenshots[0], dst: 'a-shot.png' },
  { src: listing.assets.marquee, dst: 'a-marquee.png' },
]

/** 在 playwright-cli 里跑一段 Playwright 代码，返回它的 stdout。 */
async function pcli(code) {
  const { stdout } = await run(process.execPath, [CLI, `-s=${SESSION}`, 'run-code', code], {
    cwd: CLI_DIR,
    maxBuffer: 20 * 1024 * 1024,
  })
  return stdout
}

/**
 * 跑一段代码并把返回值当 JSON 取出来。
 * playwright-cli 的 stdout 形如：
 *   ### Result
 *   "{\"len\":5}"      ← 整体是一个 JSON 字符串
 *   ### Ran Playwright code
 *   ...
 * 所以要剥两层：第一层是 JSON 字符串，第二层才是我们返回的对象。
 */
async function pcliJson(code) {
  const out = await pcli(code)
  const line = out.split('\n').find((l) => l.startsWith('"'))
  if (!line) throw new Error(`playwright-cli 没有返回可解析的结果：\n${out.slice(0, 400)}`)
  return JSON.parse(JSON.parse(line))
}

const DRY = !process.argv.includes('--run')

if (DRY) {
  console.log('干跑模式（加 --run 才真的开浏览器）。要填的内容：\n')
  console.log('可用性：可见性 =', listing.visibility, '；市场 =', listing.markets.join(', '))
  console.log('属性：类别 =', listing.category, '；网站 =', listing.website, '；支持联系人 =', listing.supportContact)
  console.log('隐私：')
  console.log('  单一用途：', listing.singlePurpose)
  for (const [k, v] of Object.entries(listing.permissionJustifications)) {
    console.log(`  ${k}：${v}`)
  }
  console.log('  主机权限理由：\n' + listing.hostPermissionJustification)
  console.log('  远程代码：', listing.remoteCode ? '是' : '否')
  console.log(
    '  数据披露：',
    listing.dataDisclosures.map((d) => `${d.type}=${d.collected ? '✔' : '✘'}`).join(' '),
  )
  console.log('  隐私策略 URL：', listing.privacyPolicyUrl)
  console.log('Store 一览：描述', listing.listingDescription.length, '字符；搜索词', listing.searchTerms.join(' · '))
  console.log('  素材：', assets.map((a) => a.src).join('\n        '))
  console.log('\n提交页：认证说明', listing.certificationNotes.length, '字符')
  const ph = [...listing.certificationNotes.matchAll(/<<[^>]+>>/g)].map((m) => m[0])
  if (ph.length) {
    console.log(`  ⚠️ 认证说明里有 ${ph.length} 个占位符未替换（发布会被退回）：`)
    for (const p of ph) console.log(`     - ${p}`)
  }
  console.log('\n注：提交页不落库，认证说明刷新即丢失；加 --run --publish 可填完直接点发布。')
  process.exit(0)
}

// ---- 真跑 ----
if (!existsSync(CLI)) {
  console.error(`找不到 playwright-cli：${CLI}`)
  process.exit(1)
}

// playwright-cli 只允许读它自己目录下的文件，素材先拷过去。
await mkdir(CLI_DIR, { recursive: true })
for (const a of assets) {
  const from = resolve(repo, a.src)
  await copyFile(from, resolve(CLI_DIR, a.dst))
}

const EXT_ID = process.env.EDGE_EXTENSION_ID ?? '3f754c66-9955-4cc8-9ae4-6568d8e26e57'
const base = `https://partner.microsoft.com/zh-cn/dashboard/microsoftedge/${EXT_ID}`

async function open(url, waitMs = 9000) {
  await pcli(`async page => { await page.goto(${JSON.stringify(url)}); await page.waitForTimeout(${waitMs}); return page.url(); }`)
}

/** 后台的路由是懒加载的，直接 goto 常常只渲染出空壳，必须整页刷新一次。 */
async function gotoFresh(url, waitMs = 10000) {
  await open(url, waitMs)
  await pcli(
    `async page => { await page.reload({ waitUntil: 'domcontentloaded' }); await page.waitForTimeout(${waitMs}); return page.url(); }`,
  )
}

console.log('▶ 打开合作伙伴中心…')
await open('https://partner.microsoft.com/zh-cn/dashboard/microsoftedge/overview')

// ---- 可用性 ----
console.log('▶ 可用性')
await gotoFresh(`${base}/availability`)
await pcli(`async page => {
  const hid = page.locator('#radioDistribution_HiddenAudience');
  if (await hid.count()) { await hid.check({ force: true }); }
  const mk = page.getByRole('button', { name: '更改市场' });
  if (await mk.count()) {
    await mk.click(); await page.waitForTimeout(2500);
    const sel = page.getByText('取消全选', { exact: true });
    if (await sel.count()) { await sel.click(); await page.waitForTimeout(2000); }
    const search = page.getByPlaceholder(/搜索|Search/i).first();
    for (const m of ${JSON.stringify(listing.markets)}) {
      await search.fill(m); await page.waitForTimeout(2000);
      await page.locator('input[type=checkbox]').nth(1).check({ force: true });
      await page.waitForTimeout(1000);
    }
    await page.getByRole('button', { name: '确定', exact: true }).click();
    await page.waitForTimeout(3000);
  }
  await page.getByRole('button', { name: '保存并继续' }).click();
  await page.waitForTimeout(6000);
  return 'ok';
}`)

// ---- 属性 ----
console.log('▶ 属性')
await gotoFresh(`${base}/properties`)
await pcli(`async page => {
  const sel = page.locator('select[aria-label*="类别"]');
  await sel.selectOption(${JSON.stringify(listing.category)});
  await page.locator('input#网站').fill(${JSON.stringify(listing.website)});
  await page.locator('input#支持联系人详细信息').fill(${JSON.stringify(listing.supportContact)});
  await page.getByRole('button', { name: '保存并继续' }).click();
  await page.waitForTimeout(6000);
  return 'ok';
}`)

// ---- 隐私 ----
console.log('▶ 隐私')
await gotoFresh(`${base}/privacy`)
await pcli(`async page => {
  const setTA = async (id, text) => {
    const t = page.locator('#' + id).locator('textarea').first();
    await t.fill(text); await t.dispatchEvent('input'); await page.waitForTimeout(400);
  };
  await setTA('singlePurpose', ${JSON.stringify(listing.singlePurpose)});
  await setTA('perm-scripting', ${JSON.stringify(listing.permissionJustifications.scripting)});
  await setTA('perm-tabs', ${JSON.stringify(listing.permissionJustifications.tabs)});
  await setTA('perm-storage', ${JSON.stringify(listing.permissionJustifications.storage)});
  await setTA('host-perm-justification', ${JSON.stringify(listing.hostPermissionJustification)});
  const pol = page.locator('#privacyPolicyUrl').locator('input').first();
  await pol.fill(${JSON.stringify(listing.privacyPolicyUrl)});
  await pol.dispatchEvent('input'); await page.waitForTimeout(400);
  await page.getByRole('radio').nth(0).check({ force: true });   // 否，我没有使用远程代码
  // 数据披露复选框：按后台顺序（前 9 个是数据类型，后 3 个是三项证明）
  const cbs = page.getByRole('checkbox');
  const on = ${JSON.stringify(listing.dataDisclosures.map((d) => d.collected))};
  for (let i = 0; i < on.length; i++) { if (on[i]) { await cbs.nth(i).check({ force: true }); await page.waitForTimeout(250); } }
  for (let i = on.length; i < 12; i++) { await cbs.nth(i).check({ force: true }); await page.waitForTimeout(250); }
  await page.getByRole('button', { name: '保存并继续' }).click();
  await page.waitForTimeout(6000);
  return 'ok';
}`)

// ---- Store 一览 ----
console.log('▶ Store 一览')
await gotoFresh(`${base}/listings`)
await pcli(`async page => {
  await page.getByText('编辑详细信息', { exact: true }).click({ force: true });
  await page.waitForTimeout(8000);
  const ta = page.locator('#formly_2_textarea_description_1');
  await ta.fill(${JSON.stringify(listing.listingDescription)});
  await ta.dispatchEvent('input'); await page.waitForTimeout(800);
  // 素材自底向上传，避免上传后 DOM 重绘导致索引漂移
  const files = [
    { i: 3, p: 'a-marquee.png' }, { i: 2, p: 'a-shot.png' },
    { i: 1, p: 'a-promo.png' },  { i: 0, p: 'a-badge.png' },
  ];
  for (const f of files) {
    const n = await page.locator('input[type=file]').count();
    if (n <= f.i) continue;
    await page.locator('input[type=file]').nth(f.i).setInputFiles(${JSON.stringify(CLI_DIR)} + '/' + f.p);
    await page.waitForTimeout(4000);
  }
  // 搜索词：填进 #last-search-item 再点同容器的「添加术语」按钮（按 Enter 会提交表单跳走）
  for (const t of ${JSON.stringify(listing.searchTerms)}) {
    const inp = page.locator('#last-search-item');
    if (await inp.count() === 0) break;
    await inp.fill(t); await inp.dispatchEvent('input'); await page.waitForTimeout(600);
    const btn = page.locator('#last-search-item').locator('xpath=../..').locator('button');
    if (await btn.first().isDisabled().catch(() => true)) continue;
    await btn.first().click({ force: true }); await page.waitForTimeout(900);
  }
  const save = page.getByRole('button', { name: '保存草稿' });
  if (await save.count()) { await save.click({ force: true }); await page.waitForTimeout(6000); }
  return 'ok';
}`)

// ---- 提交页 ----
console.log('▶ 提交你的扩展')
await gotoFresh(`${base}/submission`)

// 这一页**不落库**：认证说明与凭据单选刷新后都会回初始值，只有点「发布」时才提交。
// 所以必须「填完立刻发」，中间不能刷新页面。
const notes = listing.certificationNotes
const placeholders = [...notes.matchAll(/<<[^>]+>>/g)].map((m) => m[0])
if (placeholders.length) {
  console.error(`\n✗ 认证说明里还有 ${placeholders.length} 个占位符没替换，发布会被以「无法测试」退回：`)
  for (const p of placeholders) console.error(`   - ${p}`)
  console.error('  → 先在 scripts/stores.mjs 的 certificationNotes 里填真实测试账号，再跑 listing:gen。')
  if (process.argv.includes('--publish')) {
    console.error('  → --publish 已指定，但占位符未清空，拒绝发布。')
    process.exit(1)
  }
  console.error('  → 本次只填不发布（页面刷新即丢失）。')
}

await pcli(`async page => {
  const ta = page.locator('textarea[aria-label^="认证说明"]').first();
  await ta.fill(${JSON.stringify(notes)});
  await ta.dispatchEvent('input');
  await page.waitForTimeout(800);
  // 「是，我需要为测试人员提供凭据」是默认选中项，这里再确认一次。
  const radios = page.getByRole('radio');
  if (await radios.count() > 1) await radios.nth(1).check({ force: true });
  await page.waitForTimeout(600);
  return 'filled';
}`)
// 回读：后台的字数计数器能证明组件模型真的收到了内容（只改 DOM 不算数）。
const probe = await pcliJson(`async page => {
  const ta = page.locator('textarea[aria-label^="认证说明"]').first();
  const v = await ta.inputValue();
  const sec = await page.evaluate(() => {
    const el = document.querySelector('textarea[aria-label^="认证说明"]');
    const s = el && el.closest('section');
    return s ? s.innerText : '';
  });
  const m = sec.match(/(\\d+)\\s*\\/\\s*[\\d,]+/);
  return JSON.stringify({ len: v.length, counter: m ? m[0] : null });
}`)

if (Number(probe.len) !== notes.length) {
  console.error(`\n✗ 认证说明回读长度 ${probe.len} ≠ 预期 ${notes.length}，没有填进去，停止。`)
  process.exit(1)
}
console.log(`  ✔ 认证说明已填入 ${probe.len} 字符（后台计数器显示 ${probe.counter}）`)

if (process.argv.includes('--publish')) {
  console.log('\n▶ 点「发布」（不可逆）…')
  const res = await pcliJson(`async page => {
    // 发布按钮是自定义元素 <v6_he-button id="publishButton">，
    // 里面才是原生 <button part="control">；认证说明为空时它带 disabled，点不动。
    const host = page.locator('#publishButton');
    if (await host.count() === 0) return JSON.stringify({ ok: false, why: 'no-button' });
    const disabled = await host.evaluate((el) => el.hasAttribute('disabled'));
    if (disabled) return JSON.stringify({ ok: false, why: 'still-disabled' });
    // Playwright 的 CSS 选择器能穿透 shadow DOM，命中里面那个原生 button。
    await page.locator('#publishButton button').first().click({ force: true });
    await page.waitForTimeout(9000);
    const url = page.url();
    const body = await page.evaluate(() => document.body.innerText.replace(/\\s+/g, ' ').slice(0, 400));
    return JSON.stringify({ ok: true, url, body });
  }`)
  if (!res.ok) {
    console.error(`\n✗ 没点成发布：${res.why === 'still-disabled' ? '「发布」按钮仍是禁用状态' : '找不到发布按钮'}`)
    process.exit(1)
  }
  console.log(`  ✔ 已点击发布。当前页面：${res.url}`)
  console.log(`  页面文字：${res.body?.slice(0, 200)}`)
} else {
  console.log('\n✔ 各页已填完。')
  console.log('⚠️ 「发布」按钮未点——提交认证不可逆，请人工核对测试账号后再点。')
  console.log('⚠️ 注意：这一页不落库，认证说明刷新即丢失。要先发就得用 `--run --publish` 连着做。')
  console.log('⚠️ 「发布」按钮在认证说明为空时是禁用的，填了内容才会解禁。')
}
