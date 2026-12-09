import { createServer } from 'node:http'
import { readFile } from 'node:fs/promises'
import { extname, resolve, sep } from 'node:path'

const root = resolve(import.meta.dirname, '..', 'test')
// 5173 被主站 Vite dev server 占用，测试页固定用 5174。
const port = Number(process.env.PORT ?? 5174)
// P1：把 /api 代理到主站后端并剥掉前缀，行为与主站 Vite 一致，
// 让测试页能用 JWT 调票据 / 建任务 / 查状态接口。插件侧仍直连这个后端地址。
const apiTarget = process.env.API_TARGET ?? 'http://localhost:5271'

const CONTENT_TYPES = {
  '.html': 'text/html; charset=utf-8',
  '.js': 'text/javascript; charset=utf-8',
  '.css': 'text/css; charset=utf-8',
}

createServer(async (req, res) => {
  try {
    const url = new URL(req.url ?? '/', `http://localhost:${port}`)

    // /api 前缀代理到后端，剥掉 /api（与主站 Vite 代理行为一致）。
    if (url.pathname.startsWith('/api/')) {
      const target = new URL(apiTarget)
      const upstream = new URL(url.pathname.slice('/api'.length) + url.search, target)
      const headers = { ...req.headers, host: target.host }
      const upstreamRes = await fetch(upstream, {
        method: req.method,
        headers,
        body: ['GET', 'HEAD'].includes(req.method ?? '') ? undefined : await readBody(req),
      })
      const buffer = Buffer.from(await upstreamRes.arrayBuffer())
      res.writeHead(upstreamRes.status, {
        'Content-Type': upstreamRes.headers.get('content-type') ?? 'application/json; charset=utf-8',
      })
      res.end(buffer)
      return
    }

    const relative = url.pathname === '/' ? '/test.html' : url.pathname
    const filePath = resolve(root, `.${relative}`)

    // 防目录穿越：解析后的路径必须仍在 test 目录内。
    if (filePath !== root && !filePath.startsWith(root + sep)) {
      res.writeHead(403).end('Forbidden')
      return
    }

    const body = await readFile(filePath)
    res.writeHead(200, { 'Content-Type': CONTENT_TYPES[extname(filePath)] ?? 'application/octet-stream' })
    res.end(body)
  } catch {
    res.writeHead(404, { 'Content-Type': 'text/plain; charset=utf-8' }).end('Not found')
  }
}).listen(port, () => {
  console.log(`测试页已启动：http://localhost:${port}/test.html`)
  console.log(`独立税局视图：http://localhost:${port}/test.html#tax`)
  console.log(`/api 代理目标：${apiTarget}（P1 真实链路需要后端已启动）`)
})

function readBody(req) {
  return new Promise((resolve, reject) => {
    const chunks = []
    req.on('data', (chunk) => chunks.push(chunk))
    req.on('end', () => resolve(Buffer.concat(chunks)))
    req.on('error', reject)
  })
}
