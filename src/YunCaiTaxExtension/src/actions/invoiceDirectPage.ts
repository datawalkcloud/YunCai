export interface InvoiceQueryTemplate {
  fields: Record<string, string | number | boolean | null>
  envelope?: string
  startKey: string
  endKey: string
  directionKey: string
  pageKey: string
  sizeKey: string
}
export type InvoiceFormatIssue = 'no-json' | 'structure' | 'conditions' | 'date' | 'direction' | 'pagination'
type InvoiceFormat = { template: InvoiceQueryTemplate; issue?: never } | { template?: never; issue: InvoiceFormatIssue }

const origin = 'https://dppt.zhejiang.chinatax.gov.cn:8443'
const endpointPath = '/szzhzz/qlfpcx/v1/queryfpjcxx'

function isInvoiceEndpoint(value: string | URL, base = origin): boolean {
  try {
    const url = new URL(value, base)
    return url.origin === origin && url.pathname.toLowerCase() === endpointPath && !url.username && !url.password
  } catch {
    return false
  }
}

export function readLegacyInvoiceQueryTemplate(value: unknown): InvoiceQueryTemplate | undefined {
  if (!value || typeof value !== 'object') return undefined
  const entry = value as { url?: unknown; method?: unknown; body?: unknown }
  if (typeof entry.url !== 'string' || !isInvoiceEndpoint(entry.url) ||
      typeof entry.method !== 'string' || entry.method.toUpperCase() !== 'POST') return undefined
  return readInvoiceQueryTemplate(entry.body, JSON.parse)
}

export function encodeInvoiceQueryTemplate(template: InvoiceQueryTemplate | undefined): string | undefined {
  if (!template) return undefined
  return JSON.stringify(template.envelope ? { [template.envelope]: template.fields } : template.fields)
}

/** 只保留公开的查询条件。未知的非默认字段或封装结构不参与直查。 */
export function readInvoiceQueryTemplate(body: unknown, parse: (text: string) => unknown): InvoiceQueryTemplate | undefined {
  return inspectInvoiceQueryTemplate(body, parse).template
}

function inspectInvoiceQueryTemplate(body: unknown, parse: (text: string) => unknown): InvoiceFormat {
  if (typeof body !== 'string' || body.length > 8192) return { issue: 'no-json' }
  let value: unknown
  try {
    value = parse(body)
  } catch {
    return { issue: 'no-json' }
  }
  if (!value || typeof value !== 'object' || Array.isArray(value)) return { issue: 'structure' }
  const outer = Object.entries(value)
  const envelope = outer.length === 1 && /^(?:data|params|query|request)$/i.test(outer[0][0]) &&
    outer[0][1] && typeof outer[0][1] === 'object' && !Array.isArray(outer[0][1]) ? outer[0][0] : undefined
  const entries = envelope ? Object.entries(outer[0][1]) : outer
  const fields: InvoiceQueryTemplate['fields'] = {}
  const keys = { startKey: '', endKey: '', directionKey: '', pageKey: '', sizeKey: '' }
  const date = /^\d{4}([-\/]?)\d{2}\1\d{2}(?:[ T]\d{2}:\d{2}:\d{2}(?:\.\d+)?)?$/
  for (const [key, entry] of entries) {
    if (!/^[A-Za-z][A-Za-z0-9_-]{0,39}$/.test(key) || /^(?:constructor|prototype)$/i.test(key)) return { issue: 'structure' }
    const normalized = key.toLowerCase().replace(/[_-]/g, '')
    const slot =
      /^(?:kprq(?:q|qs|qq|qsrq|s|start|from|begin|qz)|(?:start|begin|from)date|(?:start|begin|from)kprq)$/.test(normalized) ? 'startKey' :
      /^(?:kprq(?:z|zz|jz|zjrq|zzrq|js|jsrq|e|end|to)|(?:end|to)date|(?:end|to)kprq)$/.test(normalized) ? 'endKey' :
      normalized === 'gjbq' ? 'directionKey' :
      /^(?:pagenumber|pageno|pagenum|pageindex|page|currentpage|current)$/.test(normalized) ? 'pageKey' :
      /^(?:pagesize|rows|limit|size)$/.test(normalized) ? 'sizeKey' : undefined
    if (!slot) {
      if (entry !== '' && entry !== null && entry !== false && entry !== 0 && entry !== '0') return { issue: 'conditions' }
      fields[key] = entry
      continue
    }
    const scalar = typeof entry === 'string' || typeof entry === 'number'
    const valid = slot === 'startKey' || slot === 'endKey' ? typeof entry === 'string' && date.test(entry) :
      scalar && /^\d+$/.test(String(entry))
    if (!valid || !scalar || keys[slot]) {
      return { issue: slot === 'startKey' || slot === 'endKey' ? 'date' : slot === 'directionKey' ? 'direction' : 'pagination' }
    }
    keys[slot] = key
    fields[key] = entry
  }
  if (!keys.startKey || !keys.endKey) return { issue: 'date' }
  if (!keys.directionKey) return { issue: 'direction' }
  if (!keys.pageKey || !keys.sizeKey) return { issue: 'pagination' }
  return { template: { fields, envelope, ...keys } }
}

export function observeInvoiceQuery(parse: (text: string) => unknown): void {
  if (location.origin !== origin) return
  const state = window as Window & {
    __yuncaiInvoiceQuery?: InvoiceQueryTemplate
    __yuncaiInvoiceObserver?: true | 2 | 3
    __yuncaiInvoiceObserved?: true
    __yuncaiInvoiceFormatIssue?: InvoiceFormatIssue
    __yuncaiReq?: unknown[]
  }
  if (!state.__yuncaiInvoiceQuery && Array.isArray(state.__yuncaiReq)) {
    for (const entry of state.__yuncaiReq.slice(-10).reverse()) {
      const template = readLegacyInvoiceQueryTemplate(entry)
      if (template) {
        state.__yuncaiInvoiceQuery = template
        break
      }
    }
  }
  if (state.__yuncaiInvoiceObserver === 3) return
  const remember = (body: unknown) => {
    state.__yuncaiInvoiceObserved = true
    const { template, issue } = inspectInvoiceQueryTemplate(body, parse)
    if (template) state.__yuncaiInvoiceQuery = template
    state.__yuncaiInvoiceFormatIssue = issue
  }
  const requests = new WeakSet<XMLHttpRequest>()
  const proto = XMLHttpRequest.prototype
  const open = proto.open
  const send = proto.send
  proto.open = function (method: string, url: string | URL) {
    if (method.toUpperCase() === 'POST' && isInvoiceEndpoint(url, location.href)) requests.add(this)
    else requests.delete(this)
    return Reflect.apply(open, this, arguments)
  }
  proto.send = function (body) {
    if (requests.has(this)) remember(body)
    return Reflect.apply(send, this, arguments)
  }
  const fetchPage = window.fetch
  window.fetch = function (input, init) {
    const url = typeof input === 'string' || input instanceof URL ? input : input.url
    const request = input instanceof Request ? input : undefined
    if ((init?.method ?? request?.method)?.toUpperCase() === 'POST' && isInvoiceEndpoint(url, location.href)) {
      if (init?.body !== undefined) {
        remember(init.body)
      } else if (request?.headers.get('content-type')?.includes('application/json') && !request.bodyUsed) {
        try {
          void request.clone().text().then(remember).catch(() => undefined)
        } catch {
          // 页面请求照常发送。
        }
      }
    }
    return Reflect.apply(fetchPage, this, arguments)
  }
  state.__yuncaiInvoiceObserver = 3
}

export async function requestInvoiceDirectPage(start: string, end: string, direction: 1 | 2, page: number, query: InvoiceQueryTemplate) {
  const origin = 'https://dppt.zhejiang.chinatax.gov.cn:8443'
  const path = '/szzhzz/qlfpcx/v1/queryFpjcxx'
  if (location.origin !== origin) return undefined

  const fields = { ...query.fields }
  for (const [key, target] of [[query.startKey, start], [query.endKey, end]]) {
    const match = /^\d{4}([-\/]?)\d{2}\1\d{2}(.*)$/.exec(String(fields[key]))
    if (!match) return undefined
    fields[key] = target.replace(/-/g, match[1]) + match[2]
  }
  for (const [key, target] of [[query.directionKey, direction], [query.pageKey, page], [query.sizeKey, 200]] as const) {
    fields[key] = typeof fields[key] === 'number' ? target : String(target)
  }
  return new Promise<{ status: number; url: string; body: string }>((resolve) => {
    const xhr = new XMLHttpRequest()
    xhr.open('POST', path)
    xhr.timeout = 4500
    xhr.setRequestHeader('Content-Type', 'application/json;charset=UTF-8')
    xhr.onload = () => {
      const matches = xhr.responseURL.split('?')[0] === origin + path
      resolve({ status: xhr.status, url: matches ? xhr.responseURL : '', body: matches && xhr.status === 200 && xhr.responseText.length <= 1_000_000 ? xhr.responseText : '' })
    }
    xhr.ontimeout = xhr.onerror = xhr.onabort = () => resolve({ status: 0, url: '', body: '' })
    xhr.send(JSON.stringify(query.envelope ? { [query.envelope]: fields } : fields))
  })
}
