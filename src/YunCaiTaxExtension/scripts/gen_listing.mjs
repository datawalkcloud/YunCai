import { mkdir, writeFile } from 'node:fs/promises'
import { resolve } from 'node:path'
import { getStore } from './stores.mjs'

/**
 * 把 Edge 加载项商店的后台填写内容导出成 JSON。
 *
 * 用途：
 *  1. 给「用脚本驱动 Partner Center 填表」的自动化当输入；
 *  2. 给 store/上架清单.md 做对照——markdown 是给人看的，这份 JSON 是给机器看的，
 *     两边内容必须一致。改文案时两边一起改。
 *
 * 用法：node scripts/gen_listing.mjs
 */

const root = resolve(import.meta.dirname, '..')
const store = getStore('edge')
const listing = store.listing

const out = {
  store: store.id,
  storeLabel: store.label,
  // manifest 里的三个只读字段：后台的「扩展名称 / 说明 / 简短说明」都取自这里。
  manifestDerived: {
    // name / description 走 i18n 占位符，实际文案在 _locales/zh_CN/messages.json
    name: '__MSG_extensionName__',
    description: '__MSG_extensionDescription__',
    // short_description 是 manifest 的直接键，不走 i18n
    shortDescriptionKey: 'short_description',
    resolvedName: '云财报税助手',
    resolvedDescription: store.description,
    resolvedShortDescription: store.shortDescription,
  },
  ...listing,
}

const outDir = resolve(root, 'store')
await mkdir(outDir, { recursive: true })
const outPath = resolve(outDir, 'edge-listing.json')
await writeFile(outPath, `${JSON.stringify(out, null, 2)}\n`, 'utf8')

console.log(`已生成 ${outPath}`)
console.log(`  manifest 说明：${store.description.length} 字符（Edge 包校验上限 190）`)
console.log(`  后台描述：${(listing.listingDescription ?? '').length} 字符（后台要求 250–10000）`)
console.log(`  搜索词：${listing.searchTerms.length} 个 / 合计 ${listing.searchTerms.join('').length} 字`)
console.log(`  权限理由：${Object.keys(listing.permissionJustifications).length} 条`)
console.log(`  数据披露：${listing.dataDisclosures.length} 项（勾选 ${listing.dataDisclosures.filter((d) => d.collected).length} 项）`)
console.log(`  认证说明：${listing.certificationNotes.length} 字符（上限 2000）`)

// 认证说明里的占位符（测试账号等）不填，提交认证后大概率被微软以「无法测试」退回。
// 这里做一次硬提示，不阻断生成——草稿阶段本来就该留占位符。
const placeholders = [...listing.certificationNotes.matchAll(/<<[^>]+>>/g)].map((m) => m[0])
if (placeholders.length) {
  console.log('')
  console.log(`⚠️ 认证说明里还有 ${placeholders.length} 个占位符未替换：`)
  for (const p of placeholders) console.log(`   - ${p}`)
  console.log('  → 在 scripts/stores.mjs 的 certificationNotes 里替换成真实测试账号，再重新上传包。')
}
