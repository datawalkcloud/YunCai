/**
 * 用 playwright-cli 驱动真实 Edge，把 Edge Partner Center 的各页填好。
 *
 * 为什么要有这个脚本：后台的表单结构（Shadow DOM、自定义控件、懒加载路由）
 * 每次手点都很脆，而填写内容已经在 stores.mjs 里结构化好了，用脚本灌一遍可靠得多。
 *
 * 用法：
 *   node scripts/fill_edge_listing.mjs            # 只打印每页要填什么（干跑）
 *   node scripts/fill_edge_listing.mjs --run      # 真的开浏览器填
 *
 * 前置条件：
 *   1. 已用 Microsoft 账号登录 https://partner.microsoft.com/dashboard/microsoftedge
 *      （本脚本复用 playwright-cli 的持久化 profile：.workbuddy/edge-profile）
 *   2. playwright-cli 插件已装好且依赖完整（node_modules/playwright 在）
 *   3. 扩展包已上传通过校验（否则「Store 一览」的语言详情里没有扩展名）
 *
 * ⚠️ 本脚本**不会**点「发布」。提交认证不可逆，必须人工确认后再点。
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
await pcli(`async page => {
  const ta = page.locator('textarea[aria-label^="认证说明"]');
  await ta.fill(${JSON.stringify(listing.certificationNotes)});
  await ta.dispatchEvent('input'); await page.waitForTimeout(800);
  await page.getByRole('radio').nth(1).check({ force: true });  // 是，我需要提供凭据
  return 'ok';
}`)

console.log('\n✔ 各页已填完。')
console.log('⚠️ 「发布」按钮未点——提交认证不可逆，请人工核对测试账号后再点。')
