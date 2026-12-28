/**
 * 资产管理重构 v2 的前端 API 封装：统一注入账套标识、Bearer 令牌与幂等键，
 * 页面只使用生成的 FixedAssetsV2Api，禁止手改 apis-gen。
 */
import { FixedAssetsV2Api } from "@/apis-gen"
import { apiConfig, apiErrorMessage } from "@/lib/api-client"

export function faV2Api(token: string | null): FixedAssetsV2Api {
    return new FixedAssetsV2Api(apiConfig(token))
}

export function faV2IdempotencyKey(scope: string): string {
    return `${scope}-${Date.now()}-${Math.random().toString(36).slice(2, 10)}`
}

/** 提取后端 Problem Details / 业务文案，并触发统一的 401 处理。 */
export async function faV2Error(err: unknown): Promise<string> {
    return apiErrorMessage(err, "资产操作失败，请稍后重试")
}

/**
 * 生成客户端按 DateOnly 处理日期字段并序列化为 yyyy-MM-dd，
 * 这里统一用 UTC 零点构造，避免本地时区导致日期回退一天。
 */
export function faV2Date(value: string | Date | null | undefined): Date {
    if (value instanceof Date) {
        return Number.isNaN(value.getTime()) ? new Date(Date.UTC(2000, 0, 1)) : value
    }
    const text = String(value ?? "").trim()
    const match = /^(\d{4})-(\d{1,2})-(\d{1,2})/.exec(text)
    if (match) {
        return new Date(Date.UTC(Number(match[1]), Number(match[2]) - 1, Number(match[3])))
    }
    const parsed = new Date(text)
    return Number.isNaN(parsed.getTime()) ? new Date(Date.UTC(2000, 0, 1)) : parsed
}

/** 期间 yyyyMM 的最后一天 yyyy-MM-dd（用于生成凭证日期）。 */
export function faV2MonthEnd(period: number): string {
    const year = Math.floor(period / 100)
    const month = period % 100
    const day = new Date(Date.UTC(year, month, 0)).getUTCDate()
    return `${String(year).padStart(4, "0")}-${String(month).padStart(2, "0")}-${String(day).padStart(2, "0")}`
}
