import { LOCALE } from './manifest.mjs'
import { BRAND_INFO } from './stores.mjs'

/**
 * 生成 _locales/<locale>/messages.json。
 *
 * 为什么需要它：Edge 按 manifest 声明的语言识别商店 listing。
 * 包里若没有 _locales，Edge 会把默认语言当成 English (United States)，
 * 并强制要求提供一份英文 listing。声明 zh_CN 后，listing 只需维护中文一套。
 *
 * 键名必须与 manifest 里的 __MSG_xxx__ 占位符一一对应：
 *   __MSG_extensionName__        → extensionName
 *   __MSG_extensionDescription__ → extensionDescription
 */
export function buildMessages(store) {
  return {
    extensionName: {
      message: BRAND_INFO.name,
    },
    extensionDescription: {
      message: store.description,
    },
  }
}

/** _locales 目录下的相对路径（打包时按这个路径写进产物）。 */
export function messagesPath() {
  return `_locales/${LOCALE}/messages.json`
}
