/**
 * 读税局页面里的明文缓冲。
 *
 * 明文抓手装在 MAIN world（页面的 JS 上下文），background 读不到它的变量，
 * 但可以用 executeScript({ world: 'MAIN', func }) 在同一个上下文里执行一段代码并拿回返回值——
 * 这比 postMessage 往返简单，也不用改 content script。
 */

/** 缓冲里的一条明文报文（与 MAIN world 里的结构一一对应）。 */
export interface PlainRow {
  url: string
  at: number
  len: number
  count: number | null
  keys: string[] | null
  body: string
}

/** 一次取数看到的缓冲快照。 */
export interface PlainSnapshot {
  /** 抓手是否已装上（false = 页面还没被注入过，或注入失败）。 */
  installed: boolean
  /** JSON.parse 总调用次数。 */
  parseCalls: number
  /** 疑似业务报文的次数。 */
  big: number
  /** 最近完成的请求地址。 */
  lastUrl: string
  hookError?: string
  rows: PlainRow[]
}

/**
 * 读取目标 tab 的明文缓冲。
 * @param tabId 税局标签页
 * @param limit 最多返回几条（从最新的往前取）
 */
export async function takePlainRows(tabId: number, limit = 6): Promise<PlainSnapshot> {
  const empty: PlainSnapshot = { installed: false, parseCalls: 0, big: 0, lastUrl: '', rows: [] }
  try {
    const results = await chrome.scripting.executeScript({
      target: { tabId },
      world: 'MAIN',
      func: () => {
        const w = window as unknown as {
          __yuncaiPlain?: {
            rows?: Array<{
              url: string
              at: number
              len: number
              count: number | null
              keys: string[] | null
              body: string
            }>
            parseCalls?: number
            big?: number
            hookError?: string
          }
          __yuncaiLastUrl?: string
        }
        const P = w.__yuncaiPlain
        if (!P) {
          return { installed: false, parseCalls: 0, big: 0, lastUrl: '', rows: [] }
        }
        return {
          installed: true,
          parseCalls: P.parseCalls || 0,
          big: P.big || 0,
          lastUrl: String(w.__yuncaiLastUrl || '').slice(0, 180),
          hookError: P.hookError || '',
          rows: (P.rows || []).slice(-8),
        }
      },
    })
    const result = results[0]?.result as Omit<PlainSnapshot, 'rows'> & { rows: PlainRow[] } | undefined
    if (!result) return empty
    return { ...result, rows: (result.rows || []).slice(-limit) }
  } catch {
    // 页面正在跳转、被关掉、或没有注入权限时都可能失败；调用方按「没取到」处理。
    return empty
  }
}

/**
 * 把快照压成一行行摘要，便于塞进任务结果里回传给网页/后端。
 * 报文正文只截前 4000 字符：验证「拿到的确实是税局业务数据」够用了，
 * 完整报文留给后端解析器按需取。
 */
export function summarizePlain(snapshot: PlainSnapshot): {
  installed: boolean
  parseCalls: number
  big: number
  lastUrl: string
  hookError?: string
  rows: Array<{ url: string; len: number; count: number | null; keys: string[] | null; head: string }>
} {
  return {
    installed: snapshot.installed,
    parseCalls: snapshot.parseCalls,
    big: snapshot.big,
    lastUrl: snapshot.lastUrl,
    hookError: snapshot.hookError || undefined,
    rows: snapshot.rows.map((row) => ({
      url: row.url,
      len: row.len,
      count: row.count,
      keys: row.keys,
      head: row.body.slice(0, 4000),
    })),
  }
}
