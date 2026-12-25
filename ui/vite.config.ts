import path from 'node:path'
import fs from 'node:fs'
import { defineConfig, type ViteDevServer } from 'vite'
import react, { reactCompilerPreset } from '@vitejs/plugin-react'
import babel from '@rolldown/plugin-babel'
import tailwindcss from '@tailwindcss/vite'

// 从 package.json 读取版本号，构建期注入到前端（见下方 define），
// 作为「当前系统版本」的唯一来源，避免与更新日志里的版本号两处不一致。
const pkgVersion: string = JSON.parse(fs.readFileSync(path.resolve(__dirname, 'package.json'), 'utf-8')).version

// 官网首页顶部版本徽标：把 "YYYY-MM" / "YYYY-MM-DD" 归一为中文「YYYY 年 MM 月」。
function formatCnDate(raw: string): string {
  const [y, m] = raw.split('-')
  if (!y || !m) return raw
  return `${y} 年 ${Number(m)} 月`
}

// 版本徽标文案：版本号取自 package.json；发布日期取 changelog.ts 中与该版本对应的一条，
// 找不到就只显示版本号。这样 home.html 里不再硬编码版本，保持单一来源。
function resolveVersionBadge(): string {
  let dateCn = ''
  try {
    const src = fs.readFileSync(path.resolve(__dirname, 'src/lib/changelog.ts'), 'utf-8')
    const escaped = pkgVersion.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')
    const m = src.match(new RegExp(`version:\\s*"${escaped}",\\s*\\n?\\s*date:\\s*"([^"]+)"`))
    if (m) dateCn = formatCnDate(m[1])
  } catch {
    // changelog 读不到时降级为只显示版本号，不影响构建。
  }
  return dateCn ? `v${pkgVersion} · ${dateCn}` : `v${pkgVersion}`
}

// 读取源 home.html 并替换 {{VERSION_BADGE}} 占位，dev 中间件与 build 产物重写共用。
function renderHomeHtml(): string {
  return fs
    .readFileSync(path.resolve(__dirname, 'public/home.html'), 'utf-8')
    .replace(/\{\{VERSION_BADGE\}\}/g, resolveVersionBadge())
}

// 构建产物目录，由 inject-home-version 插件在 configResolved 时捕获。
let outDir: string | undefined

// https://vite.dev/config/
export default defineConfig({
  define: {
    __APP_VERSION__: JSON.stringify(pkgVersion),
  },
  plugins: [
    react(),
    babel({ presets: [reactCompilerPreset()] }),
    tailwindcss(),
    {
      // 开发态官网首页与生产对齐：生产 nginx 把 / 指向 public/home.html 静态稿，
      // dev 让 / 也直接返回同一个静态稿，做到本地所见即生产所得。
      // /login 等其余路径仍走 React SPA（登录页依赖它）。
      name: 'dev-home-page',
      configureServer(server: ViteDevServer) {
        server.middlewares.use((req, res, next) => {
          if (req.method === 'GET' && req.url && req.url.split('?')[0] === '/') {
            const file = path.resolve(__dirname, 'public/home.html')
            if (fs.existsSync(file)) {
              res.setHeader('Content-Type', 'text/html; charset=utf-8')
              res.setHeader('Cache-Control', 'no-cache')
              res.end(renderHomeHtml())
              return
            }
          }
          next()
        })
      },
    },
    {
      // 构建期：public/home.html 原样拷到 dist 后，把 {{VERSION_BADGE}} 占位替换为实际版本，
      // 让官网顶部版本号与 package.json 单一来源。nginx 的 / 正是取 dist/home.html。
      name: 'inject-home-version',
      apply: 'build',
      configResolved(config) {
        outDir = path.resolve(config.root, config.build.outDir)
      },
      closeBundle() {
        const target = path.resolve(outDir ?? path.resolve(__dirname, 'dist'), 'home.html')
        if (fs.existsSync(target)) {
          fs.writeFileSync(target, renderHomeHtml(), 'utf-8')
        }
      },
    },
    {
      name: 'copy-pdfjs-worker',
      buildStart() {
        const src = path.resolve(__dirname, 'node_modules/pdfjs-dist/build/pdf.worker.min.mjs')
        const dest = path.resolve(__dirname, 'public/vendor/pdfjs/pdf.worker.min.js')
        if (fs.existsSync(src)) {
          fs.mkdirSync(path.dirname(dest), { recursive: true })
          fs.copyFileSync(src, dest)
        }
      },
    },
    {
      // OCR 引擎资源本地自托管（私有部署不依赖 CDN）。语言包 chi_sim.traineddata.gz 已入库 public/vendor/tesseract/lang。
      name: 'copy-tesseract-assets',
      buildStart() {
        const destDir = path.resolve(__dirname, 'public/vendor/tesseract')
        const copies: Array<[string, string]> = [
          ['node_modules/tesseract.js/dist/worker.min.js', 'worker.min.js'],
          ['node_modules/tesseract.js-core/tesseract-core-lstm.wasm.js', 'core/tesseract-core-lstm.wasm.js'],
          ['node_modules/tesseract.js-core/tesseract-core-simd-lstm.wasm.js', 'core/tesseract-core-simd-lstm.wasm.js'],
          ['node_modules/tesseract.js-core/tesseract-core-relaxedsimd-lstm.wasm.js', 'core/tesseract-core-relaxedsimd-lstm.wasm.js'],
        ]
        for (const [src, rel] of copies) {
          const from = path.resolve(__dirname, src)
          const to = path.resolve(destDir, rel)
          if (fs.existsSync(from)) {
            fs.mkdirSync(path.dirname(to), { recursive: true })
            fs.copyFileSync(from, to)
          }
        }
      },
    },
  ],
  resolve: {
    alias: {
      '@': path.resolve(__dirname, './src'),
    },
  },
  server: {
    // 编辑器/工具用「临时文件 + 改名」落盘时，Windows 上 vite 监听这些临时文件会抛 EBUSY 直接把 dev server 弄挂。
    // public/downloads 下的大文件（安装包 zip）常被系统或杀软占用，同样会抛 EBUSY，一并忽略。
    watch: {
      ignored: ['**/*.tmpdir/**', '**/*.tmp', '**/public/downloads/**', '**/*.zip'],
    },
    proxy: {
      // 将 /api 转发到 ASP.NET Core 后端，去掉 /api 前缀
      '/api': {
        target: 'http://localhost:5271',
        changeOrigin: true,
        rewrite: (path) => path.replace(/^\/api/, ''),
      },
    },
  },
})
