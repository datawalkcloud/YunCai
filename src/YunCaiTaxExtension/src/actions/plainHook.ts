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
  /** 这个报文对应的请求地址。 */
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
  /** 同一份报文累计出现过几次。轮询接口会反复返回同一份，合并后能看出「在轮询」。 */
  hits: number
}

interface PlainBuffer {
  rows: PlainRow[]
  /** 解析事件总数：JSON.parse + Response.json() + XHR responseType='json' 三条路径合计。 */
  parseCalls: number
  /** 长度超过门槛、疑似业务报文的次数。 */
  big: number
  /** 因内容重复而被合并掉的报文次数。 */
  dupes: number
  hookError?: string
  installedAt?: number
}

declare global {
  interface Window {
    __yuncaiPlain?: PlainBuffer
    __yuncaiLastUrl?: string
    __yuncaiNextUrl?: string
  }
}

/** 缓冲最多留多少条报文。 */
const MAX_ROWS = 40
/** 缓冲里所有报文正文加起来的上限（字符）。超过就从最旧的开始丢。 */
const MAX_BODY_CHARS = 400000

// 已装过就不再装：重复包装 JSON.parse 会让同一份报文重复入缓冲，也会拖慢页面。
// 全国任意官方 dppt 的全量发票查询页都走直连取票，排除旧抓手。
const officialDpptQueryPage = /^https:\/\/dppt(?:\.[a-z0-9]+)?\.chinatax\.gov\.cn(?::8443)?$/i.test(location.origin) &&
  location.pathname.replace(/\/$/, '') === '/invoice-query/invoice-query'
if (!window.__yuncaiPlain && !officialDpptQueryPage) {
  const P: PlainBuffer = { rows: [], parseCalls: 0, big: 0, dupes: 0, installedAt: Date.now() }
  window.__yuncaiPlain = P

  // 原始 JSON.parse 必须在改写之前取出来，否则 noteText() 里会无限递归。
  const raw = JSON.parse
  const minLength = 120

  /** 正文指纹：地址 + 长度 + 首尾片段。用首尾片段而不是全文哈希，避免每条报文都扫一遍。 */
  const fingerprint = (url: string, len: number, body: string) =>
    `${url}|${len}|${body.slice(0, 120)}|${body.slice(-120)}`

  /** 指纹 → 报文。去重靠它。 */
  const seen = new Map<string, PlainRow>()

  /** 缓冲里正文总字符数。 */
  let bodyChars = 0

  /**
   * 记一条明文报文。text 是报文原文。
   * 门槛：长度 ≥120、首字符是 { 或 [、总长 ≤60000 —— 滤掉配置项、埋点这类小报文。
   */
  const noteText = (url: string, text: unknown) => {
    P.parseCalls += 1
    if (typeof text !== 'string' || text.length < minLength) return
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
    if (!text || text.length < minLength) return
    P.parseCalls += 1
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
    const u = String(url || '').slice(0, 180)
    const fp = fingerprint(u, len, body)

    // 同一份报文重复出现（轮询接口典型行为）：只刷新时间与命中数，不新增一条。
    // 不去重的话，扫码登录页每几秒一次的状态轮询会把整个缓冲刷成同一封信封，
    // 真正有价值的报文全被挤出环形缓冲。
    const exist = seen.get(fp)
    if (exist) {
      exist.hits += 1
      exist.at = Date.now()
      P.dupes += 1
      const i = P.rows.indexOf(exist)
      if (i >= 0) {
        P.rows.splice(i, 1)
        P.rows.push(exist)
      }
      return
    }

    const row: PlainRow = { url: u, at: Date.now(), len, count, keys, body, hits: 1 }
    P.rows.push(row)
    seen.set(fp, row)
    bodyChars += body.length

    // 超量就从最旧的开始丢：先按条数，再按正文字符数。
    while (P.rows.length > MAX_ROWS || bodyChars > MAX_BODY_CHARS) {
      const dropped = P.rows.shift()
      if (!dropped) break
      bodyChars -= dropped.body.length
      seen.delete(fingerprint(dropped.url, dropped.len, dropped.body))
    }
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
          // 这里把已经解析好的对象补记一条。地址用 responseURL——同一个 XHR 的真实
          // 最终地址，比 open() 里传的更准。
          try {
            if (this.responseType === 'json' && this.response && typeof this.response === 'object') {
              noteObject(String(this.responseURL || self.__yuncaiUrl || ''), this.response)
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
  // 地址用 Response.url —— 它是这次响应的真实最终地址，不用猜。
  try {
    if (typeof Response !== 'undefined' && Response.prototype) {
      const origJson = Response.prototype.json
      Response.prototype.json = function (this: Response) {
        const p = origJson.apply(this, arguments as never)
        p.then(
          (v: unknown) => {
            try {
              noteObject(String(this.url || window.__yuncaiLastUrl || ''), v)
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

export {}
