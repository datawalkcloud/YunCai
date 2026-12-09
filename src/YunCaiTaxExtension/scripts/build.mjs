import { build } from 'vite'
import { cp, mkdir, rm } from 'node:fs/promises'
import { resolve } from 'node:path'

const root = resolve(import.meta.dirname, '..')
const dist = resolve(root, 'dist')

await rm(dist, { recursive: true, force: true })
await mkdir(dist, { recursive: true })

// 三个入口运行时环境不同：service worker 走 ES module；content script 和
// MAIN world 注入脚本由浏览器按源码注入页面，必须用自执行代码、不能留 import。
const entries = [
  { name: 'background', format: 'es' },
  { name: 'content', format: 'iife' },
  { name: 'inject', format: 'iife' },
]

for (const entry of entries) {
  await build({
    root,
    configFile: false,
    logLevel: 'warn',
    build: {
      outDir: dist,
      emptyOutDir: false,
      minify: false,
      target: 'chrome120',
      lib: {
        entry: resolve(root, `src/${entry.name}.ts`),
        name: entry.name, // iife 输出必填，es 输出会忽略
        formats: [entry.format],
        fileName: () => `${entry.name}.js`,
      },
    },
  })
}

// manifest 无需编译，原样拷进产物根目录。
await cp(resolve(root, 'public/manifest.json'), resolve(dist, 'manifest.json'))

console.log(`已生成 ${dist}：manifest.json / background.js / content.js / inject.js`)
