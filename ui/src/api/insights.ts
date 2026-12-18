import { apiRequest } from "./request";

/** 运营报表可选时间窗口（天）。与后端 InsightsService.AllowedRanges 对齐。 */
export const INSIGHT_RANGES = [7, 30, 90] as const;
export type InsightRange = (typeof INSIGHT_RANGES)[number];

/** 顶部 KPI 卡片指标。 */
export interface InsightsSummaryDto {
    totalUsers: number;
    newUsers: number;
    activeUsers: number;
    silentUsers: number;
    disabledUsers: number;
    activeToday: number;
    active7Days: number;
    active30Days: number;
    /** 今日活跃 / 30 天活跃（粘性，百分比 0-100）。 */
    stickinessDauMau: number;
    totalTenants: number;
    newTenants: number;
    totalMembers: number;
    avgMembersPerTenant: number;
}

/** 激活漏斗：注册 → 建账 → 记账。 */
export interface InsightsFunnelDto {
    registered: number;
    createdTenant: number;
    bookedVoucher: number;
    tenantRate: number;
    bookedRate: number;
}

/** 客服工单负载。 */
export interface InsightsSupportDto {
    newInRange: number;
    pending: number;
    total: number;
}

/** 税局助手渗透。 */
export interface InsightsTaxUsageDto {
    activeTenants: number;
    rate: number;
}

/** 账套结账进度健康度分桶。 */
export interface InsightsClosingHealthDto {
    onTrack: number;
    behind1To3: number;
    behindOver3: number;
    neverClosed: number;
}

/** 通用「名称-数值」点。 */
export interface InsightsNameValueDto {
    name: string;
    value: number;
}

/** 客户结构分布。 */
export interface InsightsCompositionDto {
    standards: InsightsNameValueDto[];
    taxpayerTypes: InsightsNameValueDto[];
    regions: InsightsNameValueDto[];
}

/** 增长序列单日点：当天新增 + 截至当天累计。 */
export interface InsightsGrowthPointDto {
    /** 东八区自然日，形如 2026-12-17。 */
    day: string;
    new: number;
    total: number;
}

/** 活跃序列单日点：当日去重活跃用户 + 当日操作次数。 */
export interface InsightsActivityPointDto {
    day: string;
    activeUsers: number;
    operations: number;
}

/** 每日凭证录入量点。 */
export interface InsightsVoucherPointDto {
    day: string;
    count: number;
}

/** 注册当日 cohort 的 7 日留存点。 */
export interface InsightsRetentionPointDto {
    day: string;
    registered: number;
    retained: number;
    rate: number;
}

/** 功能模块使用热度。 */
export interface InsightsFeatureUsageDto {
    module: string;
    operations: number;
    users: number;
}

/** 活跃账套排行。 */
export interface InsightsTenantRankDto {
    id: string;
    name: string;
    operations: number;
    members: number;
}

/** 运营看板总览响应。 */
export interface InsightsOverviewDto {
    rangeDays: number;
    generatedAt: string;
    summary: InsightsSummaryDto;
    activationFunnel: InsightsFunnelDto;
    support: InsightsSupportDto;
    taxUsage: InsightsTaxUsageDto;
    closingHealth: InsightsClosingHealthDto;
    composition: InsightsCompositionDto;
    userGrowth: InsightsGrowthPointDto[];
    tenantGrowth: InsightsGrowthPointDto[];
    userActivity: InsightsActivityPointDto[];
    voucherVolume: InsightsVoucherPointDto[];
    retention: InsightsRetentionPointDto[];
    activityByHour: InsightsNameValueDto[];
    featureUsage: InsightsFeatureUsageDto[];
    topTenants: InsightsTenantRankDto[];
}

export function fetchInsightsOverview(
    token: string,
    range: InsightRange,
    refresh = false,
): Promise<InsightsOverviewDto> {
    return apiRequest<InsightsOverviewDto>(
        `/admin/insights/overview?range=${range}${refresh ? "&refresh=true" : ""}`,
        token,
    );
}
