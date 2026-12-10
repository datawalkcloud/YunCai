/**
 * MAIN world 明文抓手：截住税局页面解密后的明文报文。
 *
 * 为什么需要这个：个税 ITS 与数字账户的接口响应是**整包密文**
 * （`dmnHafHu=…` / `{"Jmbw":…}`），网络层拿到的永远是密文，MV3 的 webRequest
 * 也读不到响应体。但页面画表格之前，必然已经把密文解成明文再交给 `JSON.parse`。
 * 在 `JSON.parse` 外面包一层就能拿到明文——不碰算法、不碰密钥、不碰页面逻辑。
 *
 * 与服务端 `TaxPortalPageScripts.IitPlainHook` 是同一套思路，只有两处差别：
 *   1. 缓冲挂在 `window.__yuncaiPlain`（服务端用 `__kjPlain`，两边互不干扰）；
 *   2. 这里只管「装」，取数据由 background 用 executeScript({ world: 'MAIN' })
 *      直接读 window，避免再走一遍 postMessage 往返。
 *
 * 跑在 MAIN world（页面自己的 JS 上下文）：只能访问 window 上的东西，
 * 不能碰任何 chrome.* API。
 */

/** 缓冲里的一条明文报文。 */
interface PlainRow {
  /** 最近完成的那个请求地址（XHR / fetch 记下来的），带不上就空着。 */
  url: string
  at: number
  /** 报文字符长度。 */
  len: number
  /** 解析后的数组长度；对象则为 null。 */
  count: number | null
  /** 顶层字段名（数组取第一项的字段名），用来对着接口名认人。 */
  keys: string[] | null
  /** 报文原文。 */
  body: string
}

interface PlainBuffer {
  rows: PlainRow[]
  /** JSON.parse 被调用的总次数（含小报文），用来判断「页面到底有没有在取数」。 */
  parseCalls: number
  /** 长度超过门槛、疑似业务报文的次数。 */
  big: number
  hookError?: string
  installedAt?: number
}

declare global {
  interface Window {
    __yuncaiPlain?: PlainBuffer
    __yuncaiLastUrl?: string
  }
}

// 已装过就不再装：重复包装 JSON.parse 会让同一份报文重复入缓冲，也会拖慢页面。
if (!window.__yuncaiPlain) {
  const P: PlainBuffer = { rows: [], parseCalls: 0, big: 0, installedAt: Date.now() }
  window.__yuncaiPlain = P

  // 原始 JSON.parse 必须在改写之前取出来，否则 note() 里会无限递归。
  const raw = JSON.parse

  /**
   * 记一条明文报文。text 是报文原文。
   * 门槛：长度 ≥120、首字符是 { 或 [、总长 ≤60000 —— 滤掉配置项、埋点这类小报文。
   */
  const noteText = (url: string, text: unknown) => {
    P.parseCalls += 1
    if (typeof text !== 'string' || text.length < 120) return
    const c = text.charAt(0)
    if (c !== '{' && c !== '[') return
    P.big += 1
    if (text.length > 60000) return
    let keys: string[] | null = null
    let count: number | null = null
    try {
      const v = raw(text)
      if (Array.isArray(v)) {
        count = v.length
        keys = v.length > 0 && v[0] && typeof v[0] === 'object' ? Object.keys(v[0]).slice(0, 40) : []
      } else if (v && typeof v === 'object') {
        keys = Object.keys(v).slice(0, 40)
      }
    } catch {
      // 报文不是合法 JSON（被截断的密文片段等），丢掉即可。
      return
    }
    pushRow(url, text.length, count, keys, text)
  }

  /**
   * 记一条已经是对象的报文。
   *
   * 为什么需要这条：现代 Chromium 的 `Response.json()` 与 XHR 的 `responseType='json'`
   * **不走 JS 可见的 JSON.parse**——它们在 C++ 层自己解析，页面里 hook JSON.parse
   * 完全拦不到。实测过：`await r.json()` 之后 parseCalls 纹丝不动，
   * 而 `JSON.parse(await r.text())` 才会被记上。
   * 页面用哪种写法全看它自己，所以两条路都得堵。
   */
  const noteObject = (url: string, value: unknown) => {
    if (value === null || typeof value !== 'object') return
    let text: string
    try {
      text = JSON.stringify(value)
    } catch {
      return
    }
    if (!text || text.length < 120) return
    P.big += 1
    if (text.length > 60000) return
    const count = Array.isArray(value) ? value.length : null
    const keys = Array.isArray(value)
      ? value.length > 0 && value[0] && typeof value[0] === 'object'
        ? Object.keys(value[0]).slice(0, 40)
        : []
      : Object.keys(value as object).slice(0, 40)
    pushRow(url, text.length, count, keys, text)
  }

  function pushRow(url: string, len: number, count: number | null, keys: string[] | null, body: string) {
    P.rows.push({
      url: String(url || '').slice(0, 180),
      at: Date.now(),
      len,
      count,
      keys,
      body,
    })
    if (P.rows.length > 16) P.rows.shift()
  }

  // 给页面自己的 XHR 打上「最近完成的请求地址」，好把每份明文对回它的接口。
  // 页面侧的伪地址（hash / #table）带不上接口名，取数时退而认正文里的字段名。
  try {
    const XP = XMLHttpRequest.prototype
    const open = XP.open
    const send = XP.send
    XP.open = function (this: XMLHttpRequest, method: string, url: string) {
      try {
        ;(this as XMLHttpRequest & { __yuncaiUrl?: string }).__yuncaiUrl = String(url)
      } catch {
        // 某些宿主对象不可写，忽略即可。
      }
      return open.apply(this, arguments as unknown as Parameters<XMLHttpRequest['open']>)
    }
    XP.send = function (this: XMLHttpRequest) {
      try {
        this.addEventListener('load', () => {
          const self = this as XMLHttpRequest & { __yuncaiUrl?: string }
          window.__yuncaiLastUrl = self.__yuncaiUrl
          // responseType='json' 时浏览器在 C++ 层解析，同样绕开 JS 的 JSON.parse，
          // 这里把已经解析好的对象补记一条。
          try {
            if (this.responseType === 'json' && this.response && typeof this.response === 'object') {
              noteObject(self.__yuncaiUrl || '', this.response)
            }
          } catch {
            // 忽略。
          }
        })
      } catch {
        // 忽略。
      }
      return send.apply(this, arguments as unknown as Parameters<XMLHttpRequest['send']>)
    }
  } catch (e) {
    P.hookError = 'xhr:' + String(e).slice(0, 120)
  }

  try {
    if (typeof window.fetch === 'function') {
      const f = window.fetch
      window.fetch = function (input: RequestInfo | URL) {
        try {
          const u = typeof input === 'string' ? input : input instanceof URL ? input.href : (input as Request).url
          if (u) window.__yuncaiNextUrl = String(u)
        } catch {
          // 忽略。
        }
        return f.apply(this, arguments as never).then((r: Response) => {
          try {
            window.__yuncaiLastUrl = window.__yuncaiNextUrl || window.__yuncaiLastUrl
          } catch {
            // 忽略。
          }
          return r
        })
      }
    }
  } catch (e) {
    P.hookError = (P.hookError || '') + ' fetch:' + String(e).slice(0, 120)
  }

  // Response.prototype.json：现代 Chromium 里它自己解析，hook JSON.parse 拦不到。
  try {
    if (typeof Response !== 'undefined' && Response.prototype) {
      const origJson = Response.prototype.json
      Response.prototype.json = function (this: Response) {
        const p = origJson.apply(this, arguments as never)
        p.then(
          (v: unknown) => {
            try {
              noteObject(window.__yuncaiLastUrl || '', v)
            } catch {
              // 忽略。
            }
          },
          () => {
            // 解析失败（多半是密文），不管。
          },
        )
        return p
      }
    }
  } catch (e) {
    P.hookError = (P.hookError || '') + ' responseJson:' + String(e).slice(0, 120)
  }

  JSON.parse = function (text: string) {
    const v = raw.apply(this, arguments as unknown as [string])
    try {
      noteText(window.__yuncaiLastUrl || '', text)
    } catch {
      // 记报文失败不能影响页面自己的解析。
    }
    return v
  }
}

declare global {
  interface Window {
    __yuncaiNextUrl?: string
  }
}

export {}
