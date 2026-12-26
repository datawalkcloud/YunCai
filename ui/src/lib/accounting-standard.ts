/** 会计准则枚举值（与后端 AccountingStandard 对应）。 */
export const STANDARD_SMALL_BUSINESS = 2
/** 企业会计准则（2019年）：2019 版一般企业财务报表格式。 */
export const STANDARD_CURRENT = 5
/** 民间非营利组织会计制度（2004 / 2024），报表用会民非01/02/03表。 */
export const STANDARD_NON_PROFIT_2004 = 3
export const STANDARD_NON_PROFIT_2024 = 6

export function isSmallBusiness(standard?: number | null): boolean {
    return standard === STANDARD_SMALL_BUSINESS
}

export function isCurrentStandard(standard?: number | null): boolean {
    return standard === STANDARD_CURRENT
}

export function isNonProfit(standard?: number | null): boolean {
    return standard === STANDARD_NON_PROFIT_2004 || standard === STANDARD_NON_PROFIT_2024
}
