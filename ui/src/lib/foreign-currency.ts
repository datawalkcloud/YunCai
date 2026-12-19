/** 按十进制定点计算，正负中点都向远离零的方向舍入到分。 */
export function convertForeign(amount: number, rate: number, convertType: number): number {
    if (!Number.isFinite(amount) || !Number.isFinite(rate) || rate <= 0) return 0
    const cents = BigInt(Math.abs(amount).toFixed(2).replace(".", ""))
    const factor = BigInt(rate.toFixed(8).replace(".", ""))
    if (factor === 0n) return 0
    const scale = 100000000n
    const numerator = cents * (convertType === 2 ? scale : factor)
    const divisor = convertType === 2 ? factor : scale
    return Math.sign(amount) * Number((numerator + divisor / 2n) / divisor) / 100
}

/** 四舍五入到分（2 位）。 */
const round2 = (n: number): number => Math.round(n * 100) / 100
/** 四舍五入到 8 位（汇率精度）。 */
const round8 = (n: number): number => Math.round(n * 1e8) / 1e8

/** 正向：原币 → 本位币（按折算方式 乘/除），四舍五入到分。 */
export const fxBaseOf = (foreign: number, rate: number, convertType: number): number =>
    round2(convertForeign(foreign, rate, convertType))
/** 反推：已知本位币 + 汇率 → 原币（2 位）。 */
export const fxForeignOf = (base: number, rate: number, convertType: number): number =>
    round2(convertType === 2 ? base * rate : base / rate)
/** 反推：已知本位币 + 原币 → 汇率（8 位，令折算自洽）。 */
export const fxRateOf = (base: number, foreign: number, convertType: number): number =>
    round8(convertType === 2 ? foreign / base : base / foreign)

/** 外币三要素（原币 / 汇率 / 本位币）的输入：undefined / null / 0 视为未填。 */
export interface FxInput {
    foreign?: number | null
    rate?: number | null
    base?: number | null
    convertType: number
}
/** 刚被编辑的字段：以其为准，结合已知的第二项反推第三项。 */
export type FxEdited = "foreign" | "rate" | "base"

/**
 * 外币三要素互推：填其中两个，反推第三个，始终保证「本位币 = round(原币 ×/÷ 汇率, 2)」自洽。
 * - 编辑原币：有汇率算本位币；否则有本位币反推汇率。
 * - 编辑汇率：有原币算本位币；否则有本位币反推原币。
 * - 编辑本位币：有原币反推汇率；否则有汇率反推原币（并按原币×汇率回算本位币保证一致）。
 * 缺第二项或除零时，保留能算出的部分，不强推。
 */
export function fxDerive(input: FxInput, edited: FxEdited): { foreign: number; rate: number; base: number } {
    const ct = input.convertType ?? 1
    const foreign = input.foreign ?? 0
    const rate = input.rate ?? 0
    const base = input.base ?? 0
    if (edited === "base") {
        if (base === 0) return { foreign, rate, base }
        if (foreign !== 0) return { foreign, rate: fxRateOf(base, foreign, ct), base }
        if (rate > 0) {
            const nf = fxForeignOf(base, rate, ct)
            return { foreign: nf, rate, base: fxBaseOf(nf, rate, ct) }
        }
        return { foreign, rate, base }
    }
    if (edited === "foreign") {
        if (foreign === 0) return { foreign, rate, base: 0 }
        if (rate > 0) return { foreign, rate, base: fxBaseOf(foreign, rate, ct) }
        if (base > 0) return { foreign, rate: fxRateOf(base, foreign, ct), base }
        return { foreign, rate, base }
    }
    // edited === "rate"
    if (rate <= 0) return { foreign, rate, base }
    if (foreign !== 0) return { foreign, rate, base: fxBaseOf(foreign, rate, ct) }
    if (base > 0) return { foreign: fxForeignOf(base, rate, ct), rate, base }
    return { foreign, rate, base }
}
