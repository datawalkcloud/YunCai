/**
 * 插件的两套运行环境配置。
 *
 * dev  → 本地开发：后端 http://localhost:5271，测试页 http://localhost:5174，
 *         允许把本地测试页当「税局页」做 P0 自检。
 * prod → 生产发布：站点 https://yuncai.datawalk.cn，后端走同域名的 /api 反代
 *         （nginx 剥掉 /api 前缀转发到后端），清单里不出现任何 localhost
 *         ——商店审核会把无意义的本机权限当成「权限过宽」直接拒审。
 *
 * 打包上传 Chrome / Edge 商店一律用 prod（npm run package）。
 */

/** 真实税局域名：企业门户与 ITS 都在 chinatax.gov.cn 下（端口由站点自身决定）。 */
export const TAX_HOSTS = ['https://*.chinatax.gov.cn/*']

export const ENVS = {
  dev: {
    name: 'dev',
    version: '0.1.10',
    /** 后端 API 根地址。插件请求形如 `${apiBase}/TaxExtension/...`。 */
    apiBase: 'http://localhost:5271',
    /** 云财网页地址（弹窗「打开云财网页」用）。 */
    siteUrl: 'http://localhost:5173',
    /** 网页侧唤醒插件的来源站点；同时作为 externally_connectable 的白名单。 */
    webOrigin: 'http://localhost:5174',
    /** 允许把本地测试页当税局页（P0 自检），生产版关闭。 */
    allowLocalTestPage: true,
  },
  prod: {
    name: 'prod',
    version: '1.0.0',
    apiBase: 'https://yuncai.datawalk.cn/api',
    siteUrl: 'https://yuncai.datawalk.cn',
    webOrigin: 'https://yuncai.datawalk.cn',
    allowLocalTestPage: false,
  },
}

/**
 * 取环境配置；未知名字直接抛错，避免静默打错包。
 * @param {string} name
 */
export function getEnv(name) {
  const env = ENVS[name]
  if (!env) {
    throw new Error(`未知环境「${name}」，可选：${Object.keys(ENVS).join(' / ')}`)
  }
  return env
}
