import { build } from 'vite'
import { cp, mkdir, readFile, rm, writeFile } from 'node:fs/promises'
import { resolve } from 'node:path'
import { getEnv } from './envs.mjs'
import { getStore } from './stores.mjs'
import { buildManifest } from './manifest.mjs'
import { buildMessages, messagesPath } from './messages.mjs'

const root = resolve(import.meta.dirname, '..')

// --env=dev（默认，本地联调）| --env=prod（上传商店的发布包）
// --store=chrome（默认）| --store=edge
const envArg = process.argv.find((a) => a.startsWith('--env='))
const storeArg = process.argv.find((a) => a.startsWith('--store='))
const env = getEnv(envArg ? envArg.slice('--env='.length) : 'dev')
const store = getStore(storeArg ? storeArg.slice('--store='.length) : 'chrome')

// 产物目录：开发 dist/、发布 dist-prod/，Edge 版另开一个目录，两家商店的包互不覆盖。
const outDir = resolve(root, store.id === 'edge' ? `dist-${env.name}-edge` : `dist-${env.name}`)

await rm(outDir, { recursive: true, force: true })
await mkdir(outDir, { recursive: true })

// 四个入口运行时环境不同：service worker 走 ES module；content script、MAIN world
// 注入脚本、弹窗页面由浏览器按源码加载，必须用自执行代码、不能留 import。
// plainHook 也是 MAIN world 脚本（明文抓手），同样要 IIFE。
const entries = [
  { name: 'background', format: 'es' },
  { name: 'content', format: 'iife' },
  { name: 'inject', format: 'iife' },
  // 明文抓手在 actions/ 下（与它的读取端 plainTake.ts 放一起）。
  { name: 'plainHook', format: 'iife', entry: 'actions/plainHook' },
  // 云财站点上的桥：网页靠它判断插件装没装（通道降级的前提）。
  { name: 'webBridge', format: 'iife' },
  { name: 'popup', format: 'iife' },
]

for (const entry of entries) {
  await build({
    root,
    configFile: false,
    logLevel: 'warn',
    define: {
      // 把环境相关的默认地址编译进产物，避免运行时到处写死 localhost。
      __YUNCAI_API_BASE__: JSON.stringify(env.apiBase),
      __YUNCAI_SITE_URL__: JSON.stringify(env.siteUrl),
      __YUNCAI_ENV_NAME__: JSON.stringify(env.name),
    },
    build: {
      outDir,
      emptyOutDir: false,
      minify: false,
      target: 'chrome120',
      lib: {
        entry: resolve(root, `src/${entry.entry ?? entry.name}.ts`),
        name: entry.name, // iife 输出必填，es 输出会忽略
        formats: [entry.format],
        fileName: () => `${entry.name}.js`,
      },
    },
  })
}

// manifest 按环境 + 商店渲染后直接写进产物；弹窗 HTML 原样拷贝并替换地址占位符。
await writeFile(resolve(outDir, 'manifest.json'), `${JSON.stringify(buildManifest(env, store), null, 2)}\n`, 'utf8')
const popupHtml = await readFile(resolve(root, 'public/popup.html'), 'utf8')
await writeFile(
  resolve(outDir, 'popup.html'),
  popupHtml
    .replaceAll('__YUNCAI_API_BASE__', env.apiBase)
    .replaceAll('__YUNCAI_SITE_URL__', env.siteUrl),
  'utf8',
)

// i18n 文案：Edge 靠它识别 listing 语言，不带 _locales 会被强制要求英文 listing。
const messages = buildMessages(store)
await mkdir(resolve(outDir, '_locales', 'zh_CN'), { recursive: true })
await writeFile(resolve(outDir, messagesPath()), `${JSON.stringify(messages, null, 2)}\n`, 'utf8')

// 品牌图标：源文件在 public/icons/，原样拷进产物（换品牌标后跑 scripts/gen_icons.py 重新生成）。
await cp(resolve(root, 'public/icons'), resolve(outDir, 'icons'), { recursive: true })

console.log(
  `已生成 ${outDir}（env=${env.name} store=${store.id}）：` +
    `manifest.json / popup.html / _locales / icons(4) / background.js / content.js / inject.js / plainHook.js / webBridge.js / popup.js`,
)
console.log(`  默认后端：${env.apiBase}`)
console.log(`  默认站点：${env.siteUrl}`)
console.log(`  说明长度：${store.description.length} 字符（${store.label} 要求见 scripts/stores.mjs）`)
