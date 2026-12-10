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
  /** 同一份报文累计出现过几次。轮询接口会反复返回同一份，合并后能看出「在轮询」。 */
  hits?: number
}

/** 一次取数看到的缓冲快照。 */
export interface PlainSnapshot {
  /** 抓手是否已装上（false = 页面还没被注入过，或注入失败）。 */
  installed: boolean
  /** 解析事件总数（三条解析路径合计）。 */
  parseCalls: number
  /** 疑似业务报文的次数。 */
  big: number
  /** 因内容重复而被合并掉的报文次数。 */
  dupes: number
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
export async function takePlainRows(tabId: number, limit = 8): Promise<PlainSnapshot> {
  const empty: PlainSnapshot = { installed: false, parseCalls: 0, big: 0, dupes: 0, lastUrl: '', rows: [] }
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
              hits?: number
            }>
            parseCalls?: number
            big?: number
            dupes?: number
            hookError?: string
          }
          __yuncaiLastUrl?: string
        }
        const P = w.__yuncaiPlain
        if (!P) {
          return { installed: false, parseCalls: 0, big: 0, dupes: 0, lastUrl: '', rows: [] }
        }
        return {
          installed: true,
          parseCalls: P.parseCalls || 0,
          big: P.big || 0,
          dupes: P.dupes || 0,
          lastUrl: String(w.__yuncaiLastUrl || '').slice(0, 180),
          hookError: P.hookError || '',
          rows: (P.rows || []).slice(-12),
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
  dupes: number
  lastUrl: string
  hookError?: string
  rows: Array<{ url: string; len: number; count: number | null; keys: string[] | null; hits: number; head: string }>
} {
  return {
    installed: snapshot.installed,
    parseCalls: snapshot.parseCalls,
    big: snapshot.big,
    dupes: snapshot.dupes,
    lastUrl: snapshot.lastUrl,
    hookError: snapshot.hookError || undefined,
    rows: snapshot.rows.map((row) => ({
      url: row.url,
      len: row.len,
      count: row.count,
      keys: row.keys,
      hits: row.hits || 1,
      head: row.body.slice(0, 4000),
    })),
  }
}
