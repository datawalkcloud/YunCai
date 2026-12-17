using System.Globalization;
using YunCai.Modules.Reports.Domain;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Vouchers.Domain;

namespace YunCai.Modules.Reports.Application
{
    /// <summary>
    /// 利润表（会企02表）应用服务：按选定会计期间，从损益类科目的凭证发生额归集各标准行次的
    /// 本期金额与本年累计金额。收入类行次以贷方为正方向，费用类行次以借方为正方向。
    /// 涉及「本年利润」科目的凭证视为期末结转损益凭证，汇总时予以剔除，避免结转后各行清零。
    /// 行次归集与期间解析的共享口径见 <see cref="IncomeLineMapper"/> 与 <see cref="ReportPeriodResolver"/>。
    /// </summary>
    public sealed class IncomeStatementService
    {
        private readonly IAccountSetRepository _accountSetRepository;
        private readonly IAccountRepository _accountRepository;
        private readonly IVoucherRepository _voucherRepository;

        public IncomeStatementService(
            IAccountSetRepository accountSetRepository,
            IAccountRepository accountRepository,
            IVoucherRepository voucherRepository)
        {
            _accountSetRepository = accountSetRepository;
            _accountRepository = accountRepository;
            _voucherRepository = voucherRepository;
        }

        /// <summary>
        /// 生成指定账套、指定会计期间的利润表。year/month 省略时优先取最近有凭证的月份，
        /// 无凭证时回退账套启用期间。本期金额取选定月份，本年累计取本年 1 月 1 日至选定月末。
        /// </summary>
        public async Task<IncomeStatementDto> GetAsync(Guid accountSetId, int? year, int? month, CancellationToken cancellationToken = default)
        {
            var (accountSet, accountsById, vouchers) = await LoadAsync(accountSetId, cancellationToken);
            var (resolvedYear, resolvedMonth) = ReportPeriodResolver.Resolve(accountSet, vouchers, year, month);
            var periodStart = new DateOnly(resolvedYear, resolvedMonth, 1);
            var lines = BuildLines(vouchers, accountsById, accountSet.Standard, resolvedYear, periodStart, periodStart.AddMonths(1));

            return new IncomeStatementDto
            {
                Year = resolvedYear,
                Month = resolvedMonth,
                PeriodText = $"{resolvedYear:D4}年{resolvedMonth:D2}月",
                Lines = lines,
            };
        }

        /// <summary>
        /// 利润表季报：本季金额 + 本年累计金额。year/quarter 省略时取最近有凭证的季度
        /// （无凭证回退账套启用期间所在季度）。
        /// </summary>
        public async Task<IncomeStatementQuarterDto> GetQuarterAsync(Guid accountSetId, int? year, int? quarter, CancellationToken cancellationToken = default)
        {
            var (accountSet, accountsById, vouchers) = await LoadAsync(accountSetId, cancellationToken);
            var (resolvedYear, resolvedQuarter) = ResolveQuarter(accountSet, vouchers, year, quarter);
            var quarterStart = new DateOnly(resolvedYear, (resolvedQuarter - 1) * 3 + 1, 1);
            var lines = BuildLines(vouchers, accountsById, accountSet.Standard, resolvedYear, quarterStart, quarterStart.AddMonths(3));

            return new IncomeStatementQuarterDto
            {
                Year = resolvedYear,
                Quarter = resolvedQuarter,
                PeriodText = $"{resolvedYear:D4}年第{resolvedQuarter}季度",
                Lines = lines,
            };
        }

        /// <summary>
        /// 组装报表行：本期金额、本年累计金额，以及上年同期累计金额（上年 1 月 1 日至上年同期末）。
        /// </summary>
        private static List<IncomeStatementLineDto> BuildLines(
            IReadOnlyList<Voucher> vouchers,
            Dictionary<Guid, Account> accountsById,
            AccountingStandard standard,
            int year,
            DateOnly periodStart,
            DateOnly periodEndExclusive)
        {
            var (current, currentSources) = AccumulateLineNets(
                vouchers, accountsById, new DateOnly(year, 1, 1), periodStart, periodEndExclusive, standard);

            var months = (periodEndExclusive.Year - periodStart.Year) * 12 + periodEndExclusive.Month - periodStart.Month;
            var lastYearStart = new DateOnly(year - 1, 1, 1);
            var lastYear = AccumulateLineNets(
                vouchers,
                accountsById,
                lastYearStart,
                periodStart.AddYears(-1),
                periodStart.AddYears(-1).AddMonths(months), standard).Lines;

            return current.Keys
                .Union(lastYear.Keys)
                .OrderBy(line => line)
                .Select(line => new IncomeStatementLineDto
                {
                    Line = line,
                    Current = current.TryGetValue(line, out var cur) ? cur.current : 0m,
                    YearToDate = current.TryGetValue(line, out var ytd) ? ytd.ytd : 0m,
                    LastYear = lastYear.TryGetValue(line, out var ly) ? ly.ytd : 0m,
                    FormulaCurrent = FormatFormula(currentSources, line, yearToDate: false),
                    FormulaYearToDate = FormatFormula(currentSources, line, yearToDate: true),
                })
                .ToList();
        }

        /// <summary>加载账套、科目索引与已过账凭证。</summary>
        private async Task<(AccountSet AccountSet, Dictionary<Guid, Account> AccountsById, List<Voucher> PostedVouchers)> LoadAsync(
            Guid accountSetId, CancellationToken cancellationToken)
        {
            var accountSet = await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken)
                             ?? throw new ReportException("指定的账套不存在。");
            var accountsById = (await _accountRepository.GetAllAsync(accountSetId, cancellationToken))
                .ToDictionary(a => a.Id, a => a);
            // 报表只统计已过账凭证（口径 §0.1）：反过账退回的草稿不影响损益。
            var vouchers = (await _voucherRepository.GetAllAsync(accountSetId, cancellationToken))
                .Where(v => v.Status == VoucherStatus.Posted)
                .ToList();
            return (accountSet, accountsById, vouchers);
        }

        /// <summary>
        /// 净利润（本期 + 本年累计）：与利润表同源，取剔除结转凭证后的损益类发生额，
        /// 收入方向行次相加、费用方向行次相减。供现金流量表补充资料等间接法报表复用。
        /// </summary>
        internal static (decimal Current, decimal YearToDate) NetProfit(
            IReadOnlyList<Voucher> vouchers,
            Dictionary<Guid, Account> accountsById,
            DateOnly yearStart,
            DateOnly periodStart,
            DateOnly periodEndExclusive,
            AccountingStandard standard = AccountingStandard.Enterprise)
        {
            var (lines, _) = AccumulateLineNets(vouchers, accountsById, yearStart, periodStart, periodEndExclusive, standard);
            decimal Sum(bool yearToDate) => lines
                .Where(kv => !IncomeLineMapper.IsSubItemLine(standard, kv.Key))
                .Sum(kv => (yearToDate ? kv.Value.ytd : kv.Value.current) * (IncomeLineMapper.IsRevenueLine(standard, kv.Key) ? 1m : -1m));

            return (Sum(false), Sum(true));
        }

        /// <summary>行内单科目来源：科目名 + 已换算为行方向的本期/本年累计金额。</summary>
        private sealed record LineSource(string Code, string Name, decimal Current, decimal Ytd);

        /// <summary>
        /// 逐科目累计借-贷净发生额并按报表行次归集（值已换算为该行的正常方向）。
        /// 本年窗口为 [yearStart, currentEnd)；本期窗口为 [currentStart, currentEnd)；
        /// 含「本年利润」科目的结转凭证剔除，保留结转前损益发生额。
        /// 同时返回每个行次的科目构成，供前端悬浮展示取数公式。
        /// </summary>
        private static (Dictionary<int, (decimal current, decimal ytd)> Lines, Dictionary<int, List<LineSource>> Sources) AccumulateLineNets(
            IReadOnlyList<Voucher> vouchers,
            Dictionary<Guid, Account> accountsById,
            DateOnly yearStart,
            DateOnly currentStart,
            DateOnly currentEndExclusive,
            AccountingStandard? standard = null)
        {
            var effectiveStandard = standard ?? AccountingStandard.Enterprise;
            var (currentNet, ytdNet) = AccumulateAccountNets(
                vouchers, accountsById, yearStart, currentStart, currentEndExclusive);

            var currentByLine = new Dictionary<int, decimal>();
            var ytdByLine = new Dictionary<int, decimal>();
            var sourcesByLine = new Dictionary<int, List<LineSource>>();
            var accountIds = new HashSet<Guid>(currentNet.Keys);
            accountIds.UnionWith(ytdNet.Keys);

            foreach (var accountId in accountIds)
            {
                if (!accountsById.TryGetValue(accountId, out var account)
                    || account.Category != AccountCategory.ProfitAndLoss)
                {
                    continue;
                }

                var line = IncomeLineMapper.MapLine(effectiveStandard, account.Code, account.Direction);
                var signed = IncomeLineMapper.IsRevenueLine(effectiveStandard, line) ? -1m : 1m; // 收入类行取贷-借，费用类行取借-贷。
                var curSigned = currentNet.GetValueOrDefault(accountId) * signed;
                var ytdSigned = ytdNet.GetValueOrDefault(accountId) * signed;
                currentByLine[line] = currentByLine.GetValueOrDefault(line) + curSigned;
                ytdByLine[line] = ytdByLine.GetValueOrDefault(line) + ytdSigned;
                AddSource(sourcesByLine, line, account, curSigned, ytdSigned);

                // 「其中」子项复用所属明细行的金额方向，不重复参与合计。
                if (DetailLine(account, accountsById, line, effectiveStandard) is { } subLine)
                {
                    currentByLine[subLine] = currentByLine.GetValueOrDefault(subLine) + curSigned;
                    ytdByLine[subLine] = ytdByLine.GetValueOrDefault(subLine) + ytdSigned;
                    AddSource(sourcesByLine, subLine, account, curSigned, ytdSigned);
                }
            }

            var result = new Dictionary<int, (decimal current, decimal ytd)>();
            foreach (var line in currentByLine.Keys.Union(ytdByLine.Keys))
            {
                result[line] = (currentByLine.GetValueOrDefault(line), ytdByLine.GetValueOrDefault(line));
            }

            return (result, sourcesByLine);
        }

        private static int? DetailLine(
            Account account,
            IReadOnlyDictionary<Guid, Account> accounts,
            int parentLine,
            AccountingStandard? standard)
        {
            var effectiveStandard = standard ?? AccountingStandard.Enterprise;
            for (Account? item = account; item is not null;
                 item = item.ParentId is { } id ? accounts.GetValueOrDefault(id) : null)
            {
                if (IncomeLineMapper.SubLine(effectiveStandard, item) is { } existing)
                {
                    return existing;
                }

                if (effectiveStandard == AccountingStandard.SmallBusiness
                    && IncomeLineMapper.SmallBusinessSubLine(parentLine, item.Name) is { } detail)
                {
                    return detail;
                }
            }

            return null;
        }

        private static void AddSource(
            Dictionary<int, List<LineSource>> sourcesByLine, int line, Account account, decimal current, decimal ytd)
        {
            if (!sourcesByLine.TryGetValue(line, out var list))
            {
                list = new List<LineSource>();
                sourcesByLine[line] = list;
            }

            list.Add(new LineSource(account.Code, account.Name, current, ytd));
        }

        /// <summary>
        /// 行次取数公式文本：该行各科目按编码排序，逐行「科目名(发生额, 金额)」；
        /// 指定窗口内全部为零时返回 null（悬浮不展示公式）。
        /// </summary>
        private static string? FormatFormula(Dictionary<int, List<LineSource>> sourcesByLine, int line, bool yearToDate)
        {
            if (!sourcesByLine.TryGetValue(line, out var sources))
            {
                return null;
            }

            var rows = sources
                .OrderBy(s => s.Code, StringComparer.Ordinal)
                .Select(s =>
                {
                    var v = yearToDate ? s.Ytd : s.Current;
                    return v != 0m ? $"{s.Name}(发生额, {v.ToString("0.##", CultureInfo.InvariantCulture)})" : null;
                })
                .Where(text => text != null)
                .ToList();
            return rows.Count > 0 ? string.Join("\n", rows) : null;
        }

        /// <summary>
        /// 逐科目的「借-贷」净发生额（报表与下钻共用）。本年窗口为 [yearStart, currentEnd)；
        /// 本期窗口为 [currentStart, currentEnd)；含「本年利润」科目的结转凭证整张剔除，
        /// 保留结转前损益发生额，避免结转后各行清零。
        /// </summary>
        private static (Dictionary<Guid, decimal> CurrentNet, Dictionary<Guid, decimal> YtdNet) AccumulateAccountNets(
            IReadOnlyList<Voucher> vouchers,
            Dictionary<Guid, Account> accountsById,
            DateOnly yearStart,
            DateOnly currentStart,
            DateOnly currentEndExclusive)
        {
            // 结转损益凭证识别：凭证内出现「本年利润」科目（4103，兼容旧准则 3103）即视为结转凭证。
            var profitCarryAccountIds = accountsById.Values
                .Where(a => IncomeLineMapper.Prefix(a.Code) is "4103" or "3103")
                .Select(a => a.Id)
                .ToHashSet();

            var currentNet = new Dictionary<Guid, decimal>();
            var ytdNet = new Dictionary<Guid, decimal>();

            foreach (var voucher in vouchers)
            {
                if (voucher.Date < yearStart || voucher.Date >= currentEndExclusive)
                {
                    continue;
                }

                if (voucher.Entries.Any(e => profitCarryAccountIds.Contains(e.AccountId)))
                {
                    continue;
                }

                foreach (var entry in voucher.Entries)
                {
                    var delta = entry.Debit - entry.Credit;
                    ytdNet[entry.AccountId] = ytdNet.GetValueOrDefault(entry.AccountId) + delta;
                    if (voucher.Date >= currentStart)
                    {
                        currentNet[entry.AccountId] = currentNet.GetValueOrDefault(entry.AccountId) + delta;
                    }
                }
            }

            return (currentNet, ytdNet);
        }

        /// <summary>
        /// 利润表行下钻：某行次由哪些损益类科目组成、各科目本期/本年累计发生额多少。
        /// 与 <see cref="GetAsync"/> 共用逐科目净额与行次归集，合计天然等于报表行金额；
        /// 「其中」子项行（利息费用 33、政府补助 34）只列真正落到该子项的科目。
        /// </summary>
        public async Task<ReportDrilldownDto> GetLineDrilldownAsync(
            Guid accountSetId, int? year, int? month, int line, CancellationToken cancellationToken = default)
        {
            if (line <= 0)
            {
                throw new ReportException("报表行次不合法。");
            }

            var (accountSet, accountsById, vouchers) = await LoadAsync(accountSetId, cancellationToken);
            var (resolvedYear, resolvedMonth) = ReportPeriodResolver.Resolve(accountSet, vouchers, year, month);
            var periodStart = new DateOnly(resolvedYear, resolvedMonth, 1);
            var (currentNet, ytdNet) = AccumulateAccountNets(
                vouchers, accountsById, new DateOnly(resolvedYear, 1, 1), periodStart, periodStart.AddMonths(1));

            var subItemLine = IncomeLineMapper.IsSubItemLine(accountSet.Standard, line);
            var accountIds = new HashSet<Guid>(currentNet.Keys);
            accountIds.UnionWith(ytdNet.Keys);

            var rows = new List<ReportDrilldownAccountDto>();
            foreach (var accountId in accountIds)
            {
                if (!accountsById.TryGetValue(accountId, out var account)
                    || account.Category != AccountCategory.ProfitAndLoss)
                {
                    continue;
                }

                var mainLine = IncomeLineMapper.MapLine(accountSet.Standard, account.Code, account.Direction);
                var matches = subItemLine
                    ? DetailLine(account, accountsById, mainLine, accountSet.Standard) == line
                    : mainLine == line;
                if (!matches)
                {
                    continue;
                }

                var signed = IncomeLineMapper.IsRevenueLine(accountSet.Standard, mainLine) ? -1m : 1m;
                rows.Add(new ReportDrilldownAccountDto
                {
                    AccountId = account.Id,
                    Code = account.Code,
                    Name = account.Name,
                    Current = currentNet.GetValueOrDefault(accountId) * signed,
                    YearToDate = ytdNet.GetValueOrDefault(accountId) * signed,
                });
            }

            var ordered = rows.OrderBy(r => r.Code, StringComparer.Ordinal).ToList();
            return new ReportDrilldownDto
            {
                Line = line,
                Year = resolvedYear,
                Month = resolvedMonth,
                PeriodText = $"{resolvedYear:D4}年{resolvedMonth:D2}月",
                Accounts = ordered,
                TotalCurrent = ordered.Sum(r => r.Current),
                TotalYearToDate = ordered.Sum(r => r.YearToDate),
            };
        }

        /// <summary>解析季度：显式给定 year/quarter 时校验后采用；否则取最近凭证或账套启用期间所在季度。</summary>
        private static (int Year, int Quarter) ResolveQuarter(
            AccountSet accountSet,
            IReadOnlyList<Voucher> vouchers,
            int? year,
            int? quarter)
        {
            if (year is { } y && quarter is { } q)
            {
                if (q < 1 || q > 4)
                {
                    throw new ReportException("季度必须在 1 到 4 之间。");
                }

                if (y < 1900 || y > 9999)
                {
                    throw new ReportException("年份不合法。");
                }

                return (y, q);
            }

            if (vouchers.Count > 0)
            {
                var latest = vouchers.Max(v => v.Date);
                return (latest.Year, (latest.Month - 1) / 3 + 1);
            }

            return (accountSet.StartYear, (accountSet.StartMonth - 1) / 3 + 1);
        }
    }
}
