import { TAX_HOSTS } from './envs.mjs'
import { BRAND_INFO } from './stores.mjs'

/** 扩展内声明的语言。_locales 目录名与 default_locale 必须一致。 */
export const LOCALE = 'zh_CN'

/**
 * 按环境 + 商店生成 MV3 manifest。
 *
 * 为什么不用静态 manifest.json：商店审核会逐条检查 host_permissions，
 * 生产包里出现 localhost 会被判「申请了无意义权限」；开发包又必须留 localhost
 * 才能跑 P0/P1。两者用同一份模板按环境渲染，避免手工维护两份清单走样。
 *
 * 为什么商店也要分开：Chrome 与 Edge 对 description 的要求是冲突的
 * （Chrome ≤132 字符，Edge 的 listing 说明 ≥250 字符且只读取 manifest 的值），
 * 详见 scripts/stores.mjs。
 *
 * 名称与说明走 i18n 占位符：Edge 按 manifest 声明的语言识别 listing，
 * 不声明语言时它会强制要求一份英文 listing；声明 zh_CN 后只需维护中文一套。
 *
 * 权限最小化说明（对应商店「权限理由」逐条填写）：
 *  - scripting：在用户已打开的税局页注入 MAIN world 脚本，读取页面已渲染的申报数据
 *  - tabs：定位用户已打开的税局标签页并向其派发读取任务
 *  - webNavigation：只在发票单点登录期间识别税局从本次临时页新开的标签
 *  - storage：存放扩展配置与短期会话令牌
 *  - host_permissions（chinatax.gov.cn）：访问电子税务局
 *  - host_permissions（ebank.hzbank.com.cn）：仅在银企互联操作时读取杭州银行实时明细
 *  - host_permissions（自家站点）：与自家后端通信、接收网页唤醒
 */

export function buildManifest(env, store) {
  const webMatches = [...new Set([env.webOrigin, env.siteUrl].map((url) => `${new URL(url).origin}/*`))]
  // 网页侧唤醒插件的来源站点必须能访问插件，因此站点本身也要在 host_permissions 里。
  const hostPermissions = [...TAX_HOSTS, 'https://ebank.hzbank.com.cn/*', ...webMatches]

  // 后端主机也要在 host_permissions 里：service worker 是以扩展自己的源发请求，
  // 目标不在主机权限内时会被 CORS 拦掉（表现为 fetch 报 "Failed to fetch"）。
  // 生产环境 apiBase 与 webOrigin 同源，不会多申请一条权限；开发环境两者不同源，
  // 少了这条本地根本连不上后端。
  const apiOrigin = new URL(env.apiBase).origin
  if (!hostPermissions.includes(`${apiOrigin}/*`)) {
    hostPermissions.push(`${apiOrigin}/*`)
  }

  const manifest = {
    manifest_version: 3,
    // 文案放在 _locales 里，实际内容见 scripts/messages.mjs。
    name: '__MSG_extensionName__',
    version: env.version,
    description: '__MSG_extensionDescription__',
    default_locale: LOCALE,
    action: {
      default_popup: 'popup.html',
      default_title: BRAND_INFO.title,
      default_icon: {
        16: 'icons/icon16.png',
        32: 'icons/icon32.png',
        48: 'icons/icon48.png',
        128: 'icons/icon128.png',
      },
    },
    icons: {
      16: 'icons/icon16.png',
      32: 'icons/icon32.png',
      48: 'icons/icon48.png',
      128: 'icons/icon128.png',
    },
    permissions: ['scripting', 'tabs', 'storage', 'webNavigation'],
    host_permissions: hostPermissions,
    // 网页侧用 chrome.runtime.sendMessage(扩展ID, ...) 主动唤醒插件。
    externally_connectable: {
      matches: [...webMatches],
    },
    background: {
      service_worker: 'background.js',
      type: 'module',
    },
    content_scripts: [
      {
        matches: [...TAX_HOSTS],
        js: ['content.js'],
        // document_start：页面脚本随时可能取数，content script 越早跑，
        // 明文抓手就越早能插进主世界（晚一步就抓不到刚解出来的那份明文）。
        run_at: 'document_start',
      },
      {
        // 云财站点上的桥：让网页知道插件装没装（通道降级的前提）。
        // 只广播「插件在」这一件事，不碰页面业务数据。
        matches: [...webMatches],
        js: ['webBridge.js'],
        run_at: 'document_start',
      },
    ],
  }

  // Edge 的「简短说明」取自 manifest 的 short_description；Chrome 不认这个键。
  // 实测（scripts/probe_manifest_key.mjs）：Chromium 对未知键静默忽略，不产生清单错误，
  // 但 Chrome 商店后台没有「简短说明」对应字段，多写一个键没有收益，所以只给 Edge 包加。
  if (store.shortDescription) {
    manifest.short_description = store.shortDescription
  }

  // 开发环境额外允许本地测试页（既是 P0 自检的假税局页，也是唤醒方）。
  if (env.allowLocalTestPage) {
    // webOrigin 在开发环境就是本地测试页，各处都别重复加。
    const localPage = 'http://localhost:5174/*'
    if (!hostPermissions.includes(localPage)) hostPermissions.push(localPage)
    if (!manifest.externally_connectable.matches.includes(localPage)) {
      manifest.externally_connectable.matches.push(localPage)
    }
    if (!manifest.content_scripts[0].matches.includes(localPage)) {
      manifest.content_scripts[0].matches.push(localPage)
    }
  }

  return manifest
}
