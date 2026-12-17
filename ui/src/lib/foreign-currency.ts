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
