namespace YunCai.Modules.FixedAssets.Domain
{
    /// <summary>单卡单期折旧/摊销计算输入（均为已核实的期初与政策参数）。</summary>
    public sealed record FaChargeInput(
        FixedAssetAttr Attr,
        DepreciationMethod Method,
        int Algorithm,
        int? FirstPeriod,
        int Period,
        int? TotalMonths,
        decimal Residual,
        decimal OpeningCost,
        decimal OpeningAccum,
        decimal OpeningImpair,
        int UsedMonths,
        int SegmentUsedMonths,
        decimal? TotalQty,
        decimal UsedQty,
        decimal SegmentUsedQty,
        decimal? WorkloadQty,
        DateOnly? ServiceYearStart,
        decimal? YearOpenBookValue,
        bool Paused,
        bool DisposedThisMonth,
        bool AddedThisMonth,
        decimal? SegmentBaseAmount = null);

    /// <summary>单卡单期折旧/摊销计算结果。</summary>
    public sealed record FaChargeResult(
        decimal Charge,
        bool Chargeable,
        FaZeroReason? ZeroReason,
        int UsedMonths,
        decimal UsedQty,
        string Formula);

    /// <summary>
    /// 资产折旧与摊销的纯领域计算策略（三种资产属性 × 四种方法），不依赖 EF 或应用服务。
    /// 金额按分舍入（中点远离零），各法均以剩余可提额封顶并在最后有效期间结清尾差。
    /// </summary>
    public static class FaDepreciationCalculator
    {
        private static decimal RoundCent(decimal value)
            => decimal.Round(value, 2, MidpointRounding.AwayFromZero);

        public static FaChargeResult Calculate(FaChargeInput input)
        {
            var remaining = Math.Max(0m, input.OpeningCost - input.OpeningAccum - input.OpeningImpair - input.Residual);
            if (input.Paused)
            {
                return new FaChargeResult(0m, false, FaZeroReason.Paused, input.UsedMonths, input.UsedQty, "暂停期间不消耗服务期");
            }

            if (input.AddedThisMonth && input.Attr == FixedAssetAttr.Fixed)
            {
                return new FaChargeResult(0m, false, FaZeroReason.NewThisMonth, input.UsedMonths, input.UsedQty, "固定资产达到可使用状态次月起计提");
            }

            if (input.DisposedThisMonth && input.Attr != FixedAssetAttr.Fixed)
            {
                return new FaChargeResult(0m, false, FaZeroReason.DisposedThisMonth, input.UsedMonths, input.UsedQty, "无形/待摊终止确认当月不续摊");
            }

            if (remaining == 0m || input.TotalMonths is <= 0 && input.Method != DepreciationMethod.Workload)
            {
                return new FaChargeResult(0m, false, FaZeroReason.FullyDepreciated, input.UsedMonths, input.UsedQty, "剩余可提额为零或期限已到");
            }

            if (!IsInChargeWindow(input))
            {
                return new FaChargeResult(0m, false, FaZeroReason.NewThisMonth, input.UsedMonths, input.UsedQty, "不在受益或服务期间内");
            }

            var monthly = input.Method switch
            {
                DepreciationMethod.StraightLine => StraightLine(input, remaining),
                DepreciationMethod.Workload => Workload(input, remaining),
                DepreciationMethod.DoubleDecliningBalance => DoubleDeclining(input, remaining),
                DepreciationMethod.SumOfYearsDigits => SumOfYears(input, remaining),
                _ => throw new ArgumentOutOfRangeException(nameof(input.Method), "不支持的折旧方法。"),
            };

            monthly = Math.Min(RoundCent(monthly), remaining);
            if (monthly < 0m)
            {
                throw new InvalidOperationException("折旧计算结果不能为负。");
            }

            if (monthly == 0m)
            {
                return new FaChargeResult(0m, true, FaZeroReason.WorkloadZero, input.UsedMonths,
                    input.UsedQty, "本期合法零额（明确零工作量或零基数）");
            }

            var nextUsedMonths = input.UsedMonths + (ConsumesServiceMonth(input) ? 1 : 0);
            var nextUsedQty = input.Method == DepreciationMethod.Workload
                ? input.UsedQty + (input.WorkloadQty ?? 0m)
                : input.UsedQty;
            return new FaChargeResult(monthly, true, null, nextUsedMonths, nextUsedQty,
                $"{input.Method}:{input.Algorithm} 基数={remaining:0.00}");
        }

        /// <summary>按正权重归一分摊到分：先向下取整，余分按小数余数降序、行号升序补齐。</summary>
        public static IReadOnlyList<decimal> Allocate(decimal amount, IReadOnlyList<decimal> weights)
        {
            if (weights.Count == 0)
            {
                throw new InvalidOperationException("计提卡缺少费用分配行。");
            }

            if (weights.Any(w => w <= 0m))
            {
                throw new InvalidOperationException("费用分配权重必须大于零。");
            }

            var total = weights.Sum();
            var cents = (long)decimal.Round(amount * 100m, 0, MidpointRounding.AwayFromZero);
            var raw = weights.Select((w, i) =>
            {
                var exact = cents * w / total;
                return (Index: i, Floor: (long)Math.Floor(exact), Fraction: exact - Math.Floor(exact));
            }).ToList();
            var allocated = raw.Select(r => r.Floor).ToArray();
            var left = cents - allocated.Sum();
            foreach (var r in raw.OrderByDescending(r => r.Fraction).ThenBy(r => r.Index).Take((int)left))
            {
                allocated[r.Index]++;
            }

            return allocated.Select(c => c / 100m).ToList();
        }

        private static bool IsInChargeWindow(FaChargeInput input)
        {
            if (input.FirstPeriod is not { } first)
            {
                return true;
            }

            if (input.Attr == FixedAssetAttr.Fixed && input.Period < first)
            {
                return false;
            }

            if (input.Attr != FixedAssetAttr.Fixed && input.Period < first)
            {
                return false;
            }

            if (input.TotalMonths is { } total && total > 0)
            {
                var consumed = input.UsedMonths;
                if (consumed >= total && input.Method != DepreciationMethod.Workload)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool ConsumesServiceMonth(FaChargeInput input)
            => input.Attr == FixedAssetAttr.Fixed
                ? !input.AddedThisMonth
                : input.Attr == FixedAssetAttr.Intangible || input.Attr == FixedAssetAttr.LongTermExpense;

        private static decimal StraightLine(FaChargeInput input, decimal remaining)
        {
            var total = input.TotalMonths ?? 0;
            if (total <= 0)
            {
                return 0m;
            }

            var leftPeriods = Math.Max(1, total - input.UsedMonths);
            return leftPeriods <= 1 ? remaining : decimal.Round(remaining / leftPeriods, 2, MidpointRounding.AwayFromZero);
        }

        private static decimal Workload(FaChargeInput input, decimal remaining)
        {
            if (input.WorkloadQty is null)
            {
                throw new InvalidOperationException("工作量法缺本期工作量，请先在开放月录入。");
            }

            if (input.WorkloadQty < 0m)
            {
                throw new InvalidOperationException("本期工作量不能为负。");
            }

            var remainingQty = (input.TotalQty ?? 0m) - input.UsedQty;
            if (input.WorkloadQty > remainingQty)
            {
                throw new InvalidOperationException($"本期工作量 {input.WorkloadQty} 超过剩余总量 {remainingQty}。");
            }

            if (remainingQty <= 0m)
            {
                return 0m;
            }

            var baseAmount = Math.Max(0m, input.OpeningCost - input.OpeningAccum - input.OpeningImpair - input.Residual);
            if (input.WorkloadQty == remainingQty)
            {
                return remaining;
            }

            return decimal.Round(baseAmount * input.WorkloadQty.Value / remainingQty, 2, MidpointRounding.AwayFromZero);
        }

        private static decimal DoubleDeclining(FaChargeInput input, decimal remaining)
        {
            var total = input.TotalMonths ?? 0;
            if (total <= 0)
            {
                return 0m;
            }

            var leftPeriods = total - input.UsedMonths;
            if (leftPeriods <= 24)
            {
                return decimal.Round(remaining / Math.Max(1, leftPeriods), 2, MidpointRounding.AwayFromZero);
            }

            if (input.Algorithm >= 2)
            {
                // 服务年内月额固定。期中接账时按已消耗月份还原服务年初净值，月数已包含年转月。
                var elapsed = input.UsedMonths % 12;
                var book = input.OpeningCost - input.OpeningAccum - input.OpeningImpair;
                var annualBase = input.YearOpenBookValue ?? book * total / (total - 2m * elapsed);
                return RoundCent(annualBase * 2m / total);
            }

            var yearBook = input.YearOpenBookValue ?? Math.Max(0m, input.OpeningCost - input.OpeningAccum - input.OpeningImpair);
            return decimal.Round(yearBook * 2m / total / 12m, 2, MidpointRounding.AwayFromZero);
        }

        private static decimal SumOfYears(FaChargeInput input, decimal remaining)
        {
            var totalMonths = input.TotalMonths ?? 0;
            if (totalMonths <= 0)
            {
                return 0m;
            }

            if (input.Algorithm >= 2)
            {
                // 以接账时点的剩余可提金额为基数，按服务年权重计算累计目标，差额按分结清。
                decimal WeightLeft(int used)
                {
                    var left = totalMonths - used;
                    if (left <= 0) return 0m;
                    var current = Math.Min(left, 12 - used % 12);
                    var later = left - current;
                    var years = Math.Ceiling(later / 12m);
                    return current * (years + 1m) + 6m * years * (years + 1m) - (12m * years - later);
                }

                var basis = input.SegmentBaseAmount ?? input.OpeningCost - input.OpeningImpair - input.Residual;
                var initial = WeightLeft(input.SegmentBaseAmount.HasValue ? input.SegmentUsedMonths : 0);
                if (initial == 0m) return remaining;
                var targetRemaining = RoundCent(basis * WeightLeft(input.UsedMonths + 1) / initial);
                return Math.Max(0m, remaining - targetRemaining);
            }

            var totalYears = Math.Max(1m, totalMonths / 12m);
            var leftMonths = totalMonths - input.UsedMonths;
            var leftYears = Math.Max(1m, Math.Ceiling(leftMonths / 12m));
            var denominator = totalYears * (totalYears + 1m) / 2m;
            return decimal.Round(remaining * leftYears / denominator / 12m, 2, MidpointRounding.AwayFromZero);
        }
    }
}
