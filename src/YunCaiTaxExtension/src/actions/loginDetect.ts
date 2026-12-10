/**
 * 判断税局页面是不是停在「登录 / 人工验证」环节。
 *
 * 为什么要单独识别：登录态过期时，插件不该自己重登（用户登录更可靠，验证码、人脸都在用户手里），
 * 也不该把任务判成失败——那会让网页显示一条红色报错，而用户其实只需要去浏览器里登录一下。
 * 正确做法是交还控制权（needs_human），提示「请在浏览器中重新登录电子税务局」。
 *
 * 识别依据有两层：
 *  1. URL：跳到 tpass.*（统一身份认证）就一定是登录页；
 *  2. 页面文案：扫码登录 / 密码登录 / 忘记密码 这类只出现在登录页的词。
 *     刻意不用「登录」二字——已登录的首页上常挂着「退出登录」，用宽泛的词会误判。
 */

export interface LoginPageInfo {
  /** 是否停在登录或人工验证环节。 */
  login: boolean
  /** 命中的原因，用于给用户的中文提示。 */
  reason: string
}

/** 只在登录页出现的词；命中任意一个即可判定。 */
const LOGIN_MARKERS = ['扫码登录', '账号密码登录', '密码登录', '手机号登录', '忘记密码', '请输入密码', '统一身份认证']

/** 风控/人机验证：也要交还控制权，但提示语不同。 */
const VERIFY_MARKERS = ['滑动验证', '拖动滑块', '请完成安全验证', '安全验证', '请按住滑块']

/** 在页面主世界读 URL、标题与正文开头，判断是不是登录页。 */
export async function detectLoginPage(tabId: number): Promise<LoginPageInfo> {
  let payload: { url: string; title: string; text: string } | undefined
  try {
    const results = await chrome.scripting.executeScript({
      target: { tabId },
      world: 'MAIN',
      func: () => ({
        url: location.href,
        title: document.title ?? '',
        text: (document.body?.innerText ?? '').slice(0, 4000),
      }),
    })
    payload = results[0]?.result as typeof payload
  } catch {
    // 页面还在跳转或跨域受限：读不到就按「不是登录页」处理，后面执行失败会给出更准的提示。
    return { login: false, reason: '' }
  }

  if (!payload) return { login: false, reason: '' }

  const url = payload.url ?? ''
  const title = payload.title ?? ''
  const text = payload.text ?? ''

  if (/^https:\/\/tpass\./i.test(url)) {
    return { login: true, reason: '页面跳到了统一身份认证登录页' }
  }

  const verify = VERIFY_MARKERS.find((marker) => text.includes(marker))
  if (verify) {
    return { login: true, reason: `页面要求完成安全验证（${verify}）` }
  }

  const marker = LOGIN_MARKERS.find((m) => text.includes(m))
  if (marker || (title.includes('登录') && !text.includes('退出登录'))) {
    return { login: true, reason: marker ? `页面停在登录环节（${marker}）` : '页面标题表明尚未登录' }
  }

  return { login: false, reason: '' }
}

/** 给用户看的人工接管提示。 */
export function humanTakeoverSuggestion(reason: string): string {
  const detail = reason ? `（${reason}）` : ''
  return `请在浏览器里重新登录电子税务局${detail}，登录完成后在云财网页上重新发起取数。`
}
