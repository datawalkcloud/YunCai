/**
 * 插件的运行时环境配置。
 *
 * 三个常量在构建期由 scripts/build.mjs 的 Vite define 注入（见 scripts/envs.mjs）：
 *  - dev  → http://localhost:5271 / http://localhost:5173
 *  - prod → https://yuncai.datawalk.cn/api / https://yuncai.datawalk.cn
 *
 * 生产包的默认值就是线上地址，用户装上即连生产，不需要任何手工配置。
 * 「更多设置」里仍可覆盖（私有化部署 / 排障用），存 chrome.storage.local。
 */

declare const __YUNCAI_API_BASE__: string
declare const __YUNCAI_SITE_URL__: string
declare const __YUNCAI_ENV_NAME__: string

/** 后端 API 根地址，不带结尾斜杠。 */
export const DEFAULT_API_BASE = __YUNCAI_API_BASE__

/** 云财网页地址。 */
export const DEFAULT_SITE_URL = __YUNCAI_SITE_URL__

/** 当前构建环境名（dev / prod），仅用于展示与排障。 */
export const ENV_NAME = __YUNCAI_ENV_NAME__

/** 开发环境才把本地测试页当作税局页。 */
export const IS_DEV = ENV_NAME === 'dev'

/** 本地测试页地址（仅 dev 用），生产包不引用。 */
export const LOCAL_TEST_PAGE = 'http://localhost:5174/test.html'
