import type { EnterpriseQueryKind } from './enterpriseQueryRows'

export type EnterprisePageResult =
  | { ok: true; rows: unknown[]; total: number; levyType?: string }
  | { ok: false; error: string; needsBusinessSession?: boolean }

/** 由 Chrome 在税局同源首页执行。路径、方法和字段在此固定。 */
export async function queryEnterprisePage(
  taxpayerNumber: string,
  kind: EnterpriseQueryKind | 'taxKinds' | 'identity',
  from: string,
  to: string,
  page: number,
): Promise<EnterprisePageResult> {
  function sameTaxpayer(): boolean {
    if (location.origin !== 'https://etax.zhejiang.chinatax.gov.cn:8443' ||
        location.pathname !== '/loginb/' || !document.body ||
        !/^[0-9A-Z]{18}$/.test(taxpayerNumber)) return false

    const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT)
    while (walker.nextNode()) {
      if (walker.currentNode.textContent?.trim() !== taxpayerNumber) continue
      const element = walker.currentNode.parentElement
      if (!element?.getClientRects().length) continue
      if (getComputedStyle(element).visibility !== 'visible' || element.closest('[aria-hidden="true"], [hidden]')) continue
      return true
    }
    return false
  }

  if (!sameTaxpayer()) return { ok: false, error: '请核对已登录的浙江电子税务局纳税人与当前云财账套。' }
  if (kind === 'identity') return { ok: true, rows: [], total: 0 }

  const prefix = '/szc/szzh/sjswszzh/zhcx'
  const pageSize = 500
  const byKind = {
    taxKinds: {
      title: '纳税人信息查询 → 税费种认定信息',
      path: `/nsrxx/v1/DescribeSfzrdxx?pageNum=${page}&pageSize=${pageSize}&djxh=&zsxm=&zfsbz=&dqsfyx=Y`,
      parameters: undefined,
      fields: ['zsxmmc', 'zsxm', 'zspmmc', 'zspm', 'rdyxqq', 'rdyxqz', 'yxqq', 'yxqz', 'nsqxmc', 'sbqx',
        'sbzlmc', 'sbzl', 'sbxxmc', 'sbxx', 'sbxzmc', 'sbxz', 'slhdwse', 'zsl', 'sl'],
    },
    declarations: {
      title: '申报信息查询',
      path: '/v1/DescribeSbmxcx2',
      parameters: { pageNumber: page, pageSize, skssqq: from, skssqz: to },
      fields: ['yzpzzlMc', 'skssqq', 'skssqz', 'nssbrq', 'ybtse', 'sbjgMc', 'zfbz', 'zfrq', 'gzlx', 'sbuuid'],
    },
    payments: {
      title: '缴款信息查询',
      path: '/jkxx/v1/DescribeJkxxcx',
      parameters: { jkrqq: from, jkrqz: to, skssqq: '', skssqz: '', skzlDm: '', zspmDm: '', zsxmDm: '', pageNum: page, pageSize },
      fields: ['zsxmMc', 'zspmMc', 'skssqq', 'skssqz', 'skzlMc', 'sjje', 'jkrq', 'rkrq', 'skjnfsMc', 'pzzlMc', 'pzhm', 'pzh', 'dzsphm'],
    },
    certificates: {
      title: '证明信息查询',
      path: '/wszm/v1/DescribeWszmxx',
      parameters: { djxh: '', kjrqq: from, kjrqz: to, pageNum: page, pageSize, zmzl: '1' },
      fields: ['zmmx', 'pzhm', 'kjswjgMc', 'skssqq', 'skssqz', 'jkrq', 'kjrq', 'pzzlMc', 'pzzl', 'kjje'],
    },
  }
  const query = byKind[kind]

  try {
    const response = await fetch(prefix + query.path, {
      method: 'POST',
      headers: kind === 'taxKinds'
        ? { Accept: 'application/json;charset=UTF-8', 'X-Client-ID': 'fkh_mall' }
        : { 'Content-Type': 'application/json' },
      credentials: 'same-origin',
      redirect: 'error',
      signal: AbortSignal.timeout(12_000),
      body: JSON.stringify(query.parameters),
    })
    if (!response.ok) return { ok: false, error: '税局暂时无法完成查询，请在电子税务局核对登录和查询权限。' }
    const payload = await response.json() as {
      code?: unknown
      Response?: { Error?: unknown; Data?: { List?: unknown; Total?: unknown; SfzrdxxList?: unknown; zslxmc?: unknown; Zslxmc?: unknown } }
    } | null
    if (String(payload?.code) === '9999') {
      return { ok: false, needsBusinessSession: true, error: `税局的「${query.title}」查询会话未就绪。` }
    }
    if (!sameTaxpayer()) return { ok: false, error: '查询期间税局页面发生变化，请核对纳税人后重试。' }

    const data = payload?.Response?.Data
    if (payload?.Response?.Error || !data) {
      return { ok: false, error: '税局未返回可识别的查询结果，请在税局对应查询页核对。' }
    }
    const rawTotal = data.Total
    const total = typeof rawTotal === 'number' || (typeof rawTotal === 'string' && /^\d+$/.test(rawTotal))
      ? Number(rawTotal)
      : NaN
    const value = kind === 'taxKinds' ? data.List ?? data.SfzrdxxList : data.List
    const list = Array.isArray(value) ? value : value == null && total === 0 ? [] : [value]
    if (!Number.isSafeInteger(total) || total < list.length || list.length > pageSize) {
      return { ok: false, error: '无法确认税局返回的记录数，查询结果未同步。' }
    }
    const rows = list.map((item: unknown) => {
      if (typeof item !== 'object' || !item || Array.isArray(item)) throw new Error()
      const source = item as Record<string, unknown>
      const raw = kind === 'taxKinds'
        ? Object.fromEntries(Object.entries(source).map(([name, value]) => [name.toLowerCase(), value]))
        : source
      const rowTaxpayer = raw.nsrsbh ?? raw.shxydm
      if (typeof rowTaxpayer === 'string' && rowTaxpayer.trim() && rowTaxpayer.trim() !== taxpayerNumber) throw new Error()
      return Object.fromEntries(query.fields.map((field) => {
        const value = raw[field]
        if (value != null && typeof value !== 'number' && (typeof value !== 'string' || value.length > 160)) throw new Error()
        return [field, value]
      }))
    })
    const levy = data.zslxmc ?? data.Zslxmc
    const levyType = kind === 'taxKinds' && typeof levy === 'string' && /^\p{Script=Han}{1,9}型$/u.test(levy.trim())
      ? levy.trim() : undefined
    return { ok: true, rows, total, levyType }
  } catch {
    return { ok: false, error: '无法读取税局查询结果，请核对税局登录状态后重试。' }
  }
}
