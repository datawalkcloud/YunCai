namespace YunCai.Modules.Vouchers.Domain
{
    /// <summary>
    /// 金额分摊：以「分」为最小单位，用最大余数法把一笔基准金额按权重拆成多行。
    /// 保证各行合计恰等于基准金额（精确到分），且每行符号与基准金额一致——正数业务不会因逐行四舍五入再灌尾差到单行而变出负数分录，
    /// 负数（红冲）业务同理保持每行为负。供发票模板分摊与日记账模板拆分共用，统一口径，避免各自实现产生的负数或借贷不平。
    /// </summary>
    public static class VoucherAllocator
    {
        /// <summary>
        /// 把 <paramref name="total"/> 按 <paramref name="weights"/> 的相对比例分摊成等长数组（单位：元，两位小数）。
        /// 算法：总额换算成分；每行按权重得到精确分数，先取向下取整的分，再把余下的分按「小数部分从大到小、同分时序号靠前」逐分补齐。
        /// 约定：权重取非负参与（负权重按 0 计）；<paramref name="total"/> 为 0、或权重全部为 0、或数组为空时整组返回 0。
        /// 返回值合计恒等于把 <paramref name="total"/> 四舍五入到分后的金额，且每行与 <paramref name="total"/> 同号。
        /// </summary>
        public static decimal[] Allocate(decimal total, IReadOnlyList<decimal> weights)
        {
            var n = weights.Count;
            var result = new decimal[n];
            if (n == 0)
            {
                return result;
            }

            var totalCents = ToCents(total);
            if (totalCents == 0)
            {
                return result;
            }

            var positive = totalCents > 0;
            var absTotal = positive ? totalCents : -totalCents;

            var weightSum = 0m;
            for (var i = 0; i < n; i++)
            {
                weightSum += weights[i] > 0m ? weights[i] : 0m;
            }

            if (weightSum <= 0m)
            {
                return result;
            }

            var floors = new long[n];
            var remainders = new decimal[n];
            var assigned = 0L;
            for (var i = 0; i < n; i++)
            {
                var w = weights[i] > 0m ? weights[i] : 0m;
                var exact = absTotal * w / weightSum; // 精确份额（分，可能带小数）
                var floor = (long)decimal.Truncate(exact);
                floors[i] = floor;
                remainders[i] = exact - floor;
                assigned += floor;
            }

            // 0 <= 待补分 < n：按小数部分降序、同分按序号升序逐分补齐。
            var leftover = absTotal - assigned;
            var order = Enumerable.Range(0, n)
                .OrderByDescending(i => remainders[i])
                .ThenBy(i => i)
                .ToList();
            for (var k = 0; k < leftover && k < n; k++)
            {
                floors[order[k]] += 1;
            }

            for (var i = 0; i < n; i++)
            {
                var cents = positive ? floors[i] : -floors[i];
                result[i] = cents / 100m;
            }

            return result;
        }

        /// <summary>元 → 分（远离零四舍五入到整数分）。</summary>
        private static long ToCents(decimal amount)
            => (long)Math.Round(amount * 100m, 0, MidpointRounding.AwayFromZero);
    }
}
