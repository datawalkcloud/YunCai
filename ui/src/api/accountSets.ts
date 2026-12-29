/** 账套响应，字段与后端 AccountSetDto 对应（camelCase）。 */
export interface AccountSetDto {
  id: string
  name: string
  companyName: string
  baseCurrency: string
  startPeriod: string
  isCurrent: boolean
  /** 科目编码方案，形如 "4-2-2-2"，表示各级科目的编码位数。 */
  accountCodingScheme?: string
  /** 会计准则与纳税人性质（枚举值）：更新账套的接口要求整包提交，缺了会被后端当成 0。 */
  standard?: number
  taxpayerType?: number
  /** 纳税人识别号（统一社会信用代码），未填写为 null；一键登录税局靠它定位企业。 */
  taxpayerNumber?: string | null
  /** 报税地区（省级税务局名称，如「浙江省」）；助手据此决定打开哪个省的电子税务局。 */
  taxRegion?: string | null
  /** 纳税信用等级（电子税务局评价结果，裸字母 A/B/M/C/D）；未设置或已清除为 null。 */
  taxCreditGrade?: string | null
  /** 税局登录方式（如「企业业务登录」）。 */
  taxLoginType?: string | null
  /** 税局身份类型（如「办税员」）。 */
  taxIdentityType?: string | null
  /** 税局实名账号；密码本身不下发，只告知是否已保存。 */
  taxLoginAccount?: string | null
  /** 是否已保存税局实名密码。 */
  taxLoginPasswordSet?: boolean
  /** 个税（自然人电子税务局）实名账号；同样是只告知是否已保存密码。 */
  iitLoginAccount?: string | null
  /** 是否已保存个税实名密码。 */
  iitLoginPasswordSet?: boolean
  /** 个税申报渠道（如「个税网页端」）。 */
  iitChannel?: string | null
  /** 凭证字列表（逗号分隔，如 "记,收,付,转"），制单时只能从中选择。 */
  voucherWords?: string
  /** 启用期间（记账日期不得早于该月）。 */
  startYear?: number
  startMonth?: number
  /** 已结账至期间（"2026-06"），尚未结账为 null。 */
  closedPeriod?: string | null
  /** 已结转损益至期间（"2026-06"），尚未结转为 null。 */
  carriedPeriod?: string | null
  /** 下一个待结账期间。 */
  nextCloseYear?: number
  nextCloseMonth?: number
}

const API_BASE = '/api'

/** 修改启用期间的单条数据检查项，status：0 通过 / 1 需确认 / 2 阻断。 */
export interface StartPeriodCheck {
  key: string
  label: string
  status: number
  detail: string
}

/** 修改启用期间的影响预览（与后端 StartPeriodPreviewDto 对应，camelCase）。 */
export interface StartPeriodPreview {
  currentYear: number
  currentMonth: number
  currentPeriod: string
  proposedYear: number
  proposedMonth: number
  proposedPeriod: string
  allowed: boolean
  hasWarning: boolean
  checks: StartPeriodCheck[]
  blockingReason?: string | null
}

/**
 * 手写 JSON 请求：非 2xx 时抛出的错误带 `status`，
 * 供 `useStepUp().run` 识别 428（需要二次确认）并自动换取令牌后重试。
 */
async function requestJson<T>(path: string, init: RequestInit): Promise<T> {
  const res = await fetch(`${API_BASE}${path}`, init)
  if (!res.ok) {
    let message = `请求失败（${res.status}）`
    try {
      const body = await res.json()
      const text = body?.message || body?.detail || body?.title
      if (typeof text === 'string' && text) message = text
    } catch {
      // 忽略非 JSON 响应体
    }
    throw Object.assign(new Error(message), { status: res.status })
  }
  if (res.status === 204) {
    return undefined as T
  }
  return res.json() as Promise<T>
}

/** 预览修改到指定启用年月的影响（只读，不改动数据）。 */
export function previewStartPeriod(
  token: string | null,
  accountSetId: string,
  year: number,
  month: number,
): Promise<StartPeriodPreview> {
  return requestJson<StartPeriodPreview>(`/accountsets/${accountSetId}/start-period/preview`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: `Bearer ${token}` } : {}) },
    body: JSON.stringify({ year, month }),
  })
}

/** 执行修改启用期间（高危：需账套管理员 + 二次确认，令牌由 extra 提供）。 */
export function changeStartPeriod(
  token: string | null,
  accountSetId: string,
  year: number,
  month: number,
  extra?: Record<string, string>,
): Promise<AccountSetDto> {
  return requestJson<AccountSetDto>(`/accountsets/${accountSetId}/start-period`, {
    method: 'PUT',
    headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: `Bearer ${token}` } : {}), ...(extra ?? {}) },
    body: JSON.stringify({ year, month }),
  })
}

/** 复制模式：1 基础资料 / 2 带期初 / 3 完整（与后端 AccountSetCopyMode 对应）。 */
export type AccountSetCopyMode = 1 | 2 | 3

/** 复制请求体。 */
export interface CopyAccountSetRequest {
  name: string
  companyName?: string
  mode: AccountSetCopyMode
  /** 仅基础资料模式生效。 */
  startYear?: number
  startMonth?: number
  includePartners: boolean
  includeEmployees: boolean
}

/** 复制预览：各表将复制的行数与口径说明。 */
export interface CopyPreview {
  sourceName: string
  sourcePeriod: string
  allowed: boolean
  blockingReason?: string | null
  counts: Record<string, number>
  effectivePeriod: string
  periodLocked: boolean
}

/** 复制结果。 */
export interface CopyAccountSetResult {
  accountSet: { id: string; name: string; startPeriod: string }
  mode: number
  copied: Record<string, number>
  totalRows: number
}

/** 预览复制规模（走真库统计；内存环境不适用）。 */
export function previewCopyAccountSet(
  token: string | null,
  sourceId: string,
  request: CopyAccountSetRequest,
): Promise<CopyPreview> {
  return requestJson<CopyPreview>(`/accountsets/${sourceId}/copy/preview`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: `Bearer ${token}` } : {}) },
    body: JSON.stringify(request),
  })
}

/** 执行复制（高危：需账套管理员 + 二次确认，令牌由 extra 提供）。 */
export function copyAccountSet(
  token: string | null,
  sourceId: string,
  request: CopyAccountSetRequest,
  extra?: Record<string, string>,
): Promise<CopyAccountSetResult> {
  return requestJson<CopyAccountSetResult>(`/accountsets/${sourceId}/copy`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: `Bearer ${token}` } : {}), ...(extra ?? {}) },
    body: JSON.stringify(request),
  })
}

/** 异步复制作业快照。 */
export interface CopyJob {
  jobId: string
  status: 'running' | 'succeeded' | 'failed'
  totalTables: number
  doneTables: number
  totalRows: number
  currentTable?: string | null
  message?: string | null
  targetAccountSetId?: string | null
}

/** 提交异步复制作业（立即返回作业号，前端轮询进度）。 */
export function submitCopyJob(
  token: string | null,
  sourceId: string,
  request: CopyAccountSetRequest,
  extra?: Record<string, string>,
): Promise<CopyJob> {
  return requestJson<CopyJob>(`/accountsets/${sourceId}/copy/jobs`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: `Bearer ${token}` } : {}), ...(extra ?? {}) },
    body: JSON.stringify(request),
  })
}

/** 轮询复制作业进度（路由挂在源账套下）。 */
export function getCopyJob(token: string | null, sourceId: string, jobId: string): Promise<CopyJob> {
  return requestJson<CopyJob>(`/accountsets/${sourceId}/copy/jobs/${jobId}`, {
    method: 'GET',
    headers: { ...(token ? { Authorization: `Bearer ${token}` } : {}) },
  })
}

/** 重试失败的复制作业（路由挂在源账套下）。 */
export function retryCopyJob(
  token: string | null,
  sourceId: string,
  jobId: string,
  extra?: Record<string, string>,
): Promise<CopyJob> {
  return requestJson<CopyJob>(`/accountsets/${sourceId}/copy/jobs/${jobId}/retry`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: `Bearer ${token}` } : {}), ...(extra ?? {}) },
  })
}

/** 获取全部账套（用于选择导入目标账套等场景）。 */
export async function fetchAccountSets(token?: string): Promise<AccountSetDto[]> {
  const headers = new Headers()
  if (token) {
    headers.set('Authorization', `Bearer ${token}`)
  }

  const res = await fetch(`${API_BASE}/accountsets`, { headers })

  if (!res.ok) {
    let message = `加载账套失败（${res.status}）`
    try {
      const body = await res.json()
      if (body?.message) message = body.message
    } catch {
      // 忽略非 JSON 响应体
    }
    throw new Error(message)
  }

  return res.json() as Promise<AccountSetDto[]>
}
