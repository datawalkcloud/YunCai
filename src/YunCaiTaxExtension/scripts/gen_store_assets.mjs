import { cp, mkdir, readFile, rm, writeFile } from 'node:fs/promises'
import { execFile } from 'node:child_process'
import { access } from 'node:fs/promises'
import { resolve } from 'node:path'
import { promisify } from 'node:util'

const run = promisify(execFile)
const root = resolve(import.meta.dirname, '..')

/**
 * 生成商店素材：截图（1280x800）、小宣传图（440x280）、大横幅（1400x560）。
 *
 * 做法：把真实 popup.html 放进一个 mock 了 chrome.* 的宿主页里，
 * 让扩展界面渲染出「一切正常」的真实状态，再整页截图。
 * 用真实界面而不是手绘宣传图——商店审核要求截图与功能一致，
 * 手绘图容易被判「截图与描述不符」而拒审。
 */

const CHROME_CANDIDATES = [
  process.env.PLAYWRIGHT_CHROMIUM,
  `${process.env.HOME}/AppData/Local/ms-playwright/chromium-1248/chrome-win64/chrome.exe`,
]

async function findChrome() {
  for (const c of CHROME_CANDIDATES) {
    if (c && c.includes('chrome.exe')) {
      try {
        await access(c)
        return c
      } catch {
        /* 继续找下一个 */
      }
    }
  }
  return null
}

/** 模拟的插件运行时：让弹窗渲染「一切正常」+ 有历史记录的状态。 */
const MOCK_SCRIPT = `
<script>
(function () {
  var listeners = [];
  var store = {
    'yuncai.extension.baseUrl': 'https://yuncai.datawalk.cn/api',
    'yuncai.extension.siteUrl': 'https://yuncai.datawalk.cn',
    'yuncai.extension.theme': 'light',
  };  var M = {
    popupStatus: 'YUNCAI_POPUP_STATUS',
    popupHistory: 'YUNCAI_POPUP_HISTORY',
    popupStart: 'YUNCAI_POPUP_START',
    popupClear: 'YUNCAI_POPUP_CLEAR',
  };
  var replies = {
    'YUNCAI_POPUP_STATUS': {
      extensionId: 'abcdefghijklmnopabcdefghijklmnop',
      backendHealthy: true,
      session: { accountSetId: 'cb33cba4-4da5-4828-a160-ac99e81df53d', userId: '01a25b7d', expiresAt: '2026-12-10T18:00:00Z' },
      taxTabCount: 2,
    },
    'YUNCAI_POPUP_HISTORY': {
      tasks: [
        { taskId: 'd121fc5f', kind: 3, status: 'succeeded', success: true, resultJson: '{}', suggestion: null, createdAt: new Date().toISOString(), finishedAt: null },
        { taskId: 'a1b2c3d4', kind: 2, status: 'succeeded', success: true, resultJson: '{}', suggestion: null, createdAt: new Date(Date.now() - 86400000).toISOString(), finishedAt: null },
        { taskId: 'e5f6a7b8', kind: 6, status: 'failed', success: false, resultJson: null, suggestion: '登录状态已过期，请重新登录电子税务局', createdAt: new Date(Date.now() - 172800000).toISOString(), finishedAt: null },
      ],
    },
  };
  window.chrome = {
    runtime: {
      id: 'abcdefghijklmnopabcdefghijklmnop',
      sendMessage: function (msg, cb) {
        var reply = replies[msg && msg.type];
        if (cb) setTimeout(function () { cb(reply); }, 30);
      },
      onMessage: { addListener: function () {} },
      lastError: null,
    },
    storage: {
      local: {
        get: function (keys, cb) {
          var out = {};
          (Array.isArray(keys) ? keys : [keys]).forEach(function (k) { if (store[k] !== undefined) out[k] = store[k]; });
          cb(out);
        },
        set: function (obj, cb) { Object.assign(store, obj); if (cb) cb(); },
      },
      session: { get: function (k, cb) { cb({}); }, remove: function (k, cb) { if (cb) cb(); } },
    },
    tabs: {
      query: function (q, cb) { cb([]); },
      create: function (o) { return Promise.resolve(); },
      sendMessage: function () {},
    },
  };
})();
</script>
`

/** 商店截图底板：品牌渐变 + 标题 + 弹窗界面。尺寸由 CSS 变量控制，避免逐尺寸改字符串。 */
function storeShotHtml(popupHtml, title, subtitle, variant) {
  const v = {
    main: {
      title: 52, sub: 21, gap: 64, pad: '60px 72px', copy: 560, frame: 420,
      iframeW: 380, iframeH: 660, scale: 1, points: true, brandLogo: 52, brandName: 19,
    },
    promo: {
      title: 30, sub: 14, gap: 18, pad: '24px 26px', copy: 380, frame: 0,
      iframeW: 380, iframeH: 700, scale: 0.5, points: false, brandLogo: 30, brandName: 14,
      origin: 'top left',
    },
    marquee: {
      title: 58, sub: 21, gap: 90, pad: '70px 90px', copy: 600, frame: 440,
      iframeW: 380, iframeH: 620, scale: 0.85, points: true, brandLogo: 52, brandName: 19,
      origin: 'top left',
    },
  }[variant]

  return `<!doctype html>
<html lang="zh-CN"><head><meta charset="utf-8"><style>
  * { box-sizing: border-box; }
  html, body { margin:0; padding:0; }
  body {
    width: 100%; height: 100vh; overflow: hidden;
    background: linear-gradient(135deg, #273CF3 0%, #4B5CF5 45%, #6E7BF7 100%);
    font-family: system-ui, -apple-system, "Segoe UI", "Microsoft YaHei", sans-serif;
    color: #fff; position: relative;
    color-scheme: light;
  }
  .glow { position:absolute; border-radius:50%; filter: blur(70px); opacity:.35; }
  .g1 { width:520px; height:520px; background:#8AA0FF; top:-180px; right:-120px; }
  .g2 { width:420px; height:420px; background:#1B2AE0; bottom:-160px; left:-100px; }
  .stage {
    position:relative; height:100%; display:flex; align-items:center; justify-content:center;
    gap:${v.gap}px; padding:${v.pad};
  }
  .copy { max-width: ${v.copy}px; }
  .brand { display:flex; align-items:center; gap:${Math.round(v.gap / 4)}px; margin-bottom:${Math.round(v.title / 2)}px; }
  .brand .logo { width:${v.brandLogo}px; height:${v.brandLogo}px; border-radius:${Math.round(v.brandLogo * 0.27)}px; background:rgba(255,255,255,.16); display:grid; place-items:center; flex:none; }
  .brand .logo svg { width:${Math.round(v.brandLogo * 0.66)}px; height:${Math.round(v.brandLogo * 0.66)}px; }
  .brand .name { font-size:${v.brandName}px; font-weight:600; letter-spacing:.5px; }
  h1 { font-size:${v.title}px; line-height:1.22; font-weight:700; margin:0 0 ${Math.round(v.title / 3)}px; letter-spacing:-.5px; }
  .sub { font-size:${v.sub}px; line-height:1.6; color:rgba(255,255,255,.86); font-weight:300; margin:0; }
  .points { margin:${Math.round(v.title / 2)}px 0 0; padding:0; list-style:none; }
  .points li { font-size:${Math.round(v.sub * 0.86)}px; color:rgba(255,255,255,.92); margin:0 0 ${Math.round(v.sub * 0.55)}px; padding-left:${Math.round(v.sub * 1.2)}px; position:relative; font-weight:300; }
  .points li::before { content:''; position:absolute; left:0; top:${Math.round(v.sub * 0.52)}px; width:${Math.round(v.sub * 0.42)}px; height:${Math.round(v.sub * 0.42)}px; border-radius:50%; background:#fff; }
  .frame {
    width:${v.frame}px; flex:none; border-radius:${Math.round(v.frame / 22)}px; overflow:hidden;
    box-shadow: 0 34px 70px rgba(10,18,60,.42); background:#fff;
    border: 1px solid rgba(255,255,255,.28);
  }
  .frame-bar { height:${Math.round(v.frame / 13)}px; background:rgba(255,255,255,.14); display:flex; align-items:center; padding:0 ${Math.round(v.frame / 30)}px; gap:${Math.round(v.frame / 60)}px; }
  .dot { width:${Math.round(v.frame / 42)}px; height:${Math.round(v.frame / 42)}px; border-radius:50%; background:rgba(255,255,255,.55); }
  /* 包裹层裁出可见区域：iframe 保持原始宽度，靠 transform 缩放，避免撑破容器 */
  .frame-view { width:${Math.round(v.iframeW * v.scale)}px; height:${Math.round(v.iframeH * v.scale)}px; overflow:hidden; }
  .frame iframe {
    width:${v.iframeW}px; height:${v.iframeH}px; border:0; display:block;
    transform:scale(${v.scale}); transform-origin: top left;
  }
  ${v.points ? '' : '.points { display:none; }'}
  ${v.frame === 0 ? '.frame { display:none; }' : ''}
</style></head>
<body>
  <div class="glow g1"></div><div class="glow g2"></div>
  <div class="stage">
    <div class="copy">
      <div class="brand">
        <div class="logo">
          <svg viewBox="0 0 32 32" fill="none">
            <path d="M23.78 8.22A11 11 0 1 0 23.78 23.78L20.6 20.6A6.5 6.5 0 1 1 20.6 11.4Z" fill="#fff"/>
            <circle cx="23.1" cy="16" r="2.25" fill="#fff"/>
          </svg>
        </div>
        <div class="name">云财报税助手</div>
      </div>
      <h1>${title}</h1>
      <p class="sub">${subtitle}</p>
      <ul class="points">
        <li>在电子税务局页面内直接读取申报数据</li>
        <li>自动回传云财财务系统，无需手工誊抄</li>
        <li>账号凭证不上传、不落盘，取完即用</li>
      </ul>
    </div>
    <div class="frame">
      <div class="frame-bar"><span class="dot"></span><span class="dot"></span><span class="dot"></span></div>
      <div class="frame-view"><iframe src="popup-frame.html" scrolling="no"></iframe></div>
    </div>
  </div>
</body></html>`
}

const chrome = await findChrome()
if (!chrome) {
  console.error('未找到 Chromium，无法生成商店素材。请设置 PLAYWRIGHT_CHROMIUM 环境变量。')
  process.exit(1)
}

const storeDir = resolve(root, 'store')
const scratch = resolve(root, '.scratch/store')
await mkdir(storeDir, { recursive: true })
await mkdir(scratch, { recursive: true })

// 1) 准备「弹窗宿主页」：真实 popup.html + mock 的 chrome 运行时。
//    mock 必须放在 popup.html 之前——popup 的脚本在解析末尾就抓取 chrome.*，
//    放晚了会拿到 undefined，界面停在「正在检查…」。
//    iframe 是独立文档，color-scheme 不从父页继承，所以这里单独声明明亮主题。
const popupHtml = await readFile(resolve(root, 'dist-prod/popup.html'), 'utf8')
const frameHtml = popupHtml
  .replace('</head>', `<style>html{color-scheme:light;}body{width:380px;max-height:none;overflow:hidden;}</style>${MOCK_SCRIPT}</head>`)
await writeFile(resolve(scratch, 'popup-frame.html'), frameHtml, 'utf8')
// popup.html 用相对路径引 popup.js，iframe 与它同目录，所以也得把 popup.js 拷进来。
await cp(resolve(root, 'dist-prod/popup.js'), resolve(scratch, 'popup.js'))

// 2) 各种尺寸的底板。
const SHOTS = [
  {
    file: 'screenshot-1280x800.png',
    size: [1280, 800],
    variant: 'main',
    title: '让申报数据<br>自己走回账套',
    subtitle: '打开电子税务局，点一下取数。<br>申报记录自动回到云财，不再手工誊抄。',
  },
  {
    file: 'promo-440x280.png',
    size: [440, 280],
    variant: 'promo',
    title: '申报数据<br>自动回传',
    subtitle: '电子税务局 → 云财，一键取数。',
  },  {
    file: 'marquee-1400x560.png',
    size: [1400, 560],
    variant: 'marquee',
    title: '让申报数据自己走回账套',
    subtitle: '在电子税务局页面内读取申报数据，自动回传云财财务系统。',
  },
]

for (const shot of SHOTS) {
  const html = storeShotHtml(popupHtml, shot.title, shot.subtitle, shot.variant)
  const page = resolve(scratch, shot.file.replace('.png', '.html'))
  await writeFile(page, html, 'utf8')
  await run(chrome, [
    '--headless',
    '--disable-gpu',
    '--hide-scrollbars',
    '--force-color-profile=srgb',
    '--virtual-time-budget=4000', // 等弹窗异步渲染完成再截图
    `--window-size=${shot.size[0]},${shot.size[1]}`,
    `--screenshot=${resolve(storeDir, shot.file)}`,
    page.replace(/\\/g, '/'),
  ])
  console.log(`已生成 store/${shot.file}`)
}

await rm(scratch, { recursive: true, force: true })
console.log('\n商店素材已生成于 store/')
