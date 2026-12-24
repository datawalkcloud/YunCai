using YunCai.Modules.Ledgers.Application;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Assist.Domain;
using YunCai.Modules.Vouchers.Domain;
using YunCai.SharedKernel.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace YunCai.Modules.Ledgers.Infrastructure
{
    /// <summary>
    /// 基于 EF Core 投影查询的账簿取数实现。
    /// 不物化 <see cref="Voucher"/> 聚合根：区间内的分录一次查出，期初净额交给数据库聚合，
    /// 避免把全部历史分录读进内存累加。所有取数一律限定已过账凭证（账簿口径 §0.1）。
    /// </summary>
    public sealed class LedgerSource : ILedgerSource
    {
        private readonly AppDbContext _context;

        public LedgerSource(AppDbContext context)
        {
            _context = context;
        }

        public Task<string?> GetAssistCategoryNameAsync(Guid accountSetId, AssistType type, CancellationToken cancellationToken = default)
            => _context.AssistCategories.AsNoTracking()
                .Where(category => category.AccountSetId == accountSetId && category.Type == (int)type)
                .Select(category => category.Name)
                .SingleOrDefaultAsync(cancellationToken);

        public async Task<IReadOnlyList<LedgerFact>> GetFactsAsync(
            Guid accountSetId, DateOnly startDate, DateOnly endDate, CancellationToken cancellationToken = default)
        {
            // 不在 SQL 里排序：凭证字是中文，数据库排序规则与序号语义不一致，统一由装载工厂在内存排序。
            var rows = await EntriesInPeriod(accountSetId, startDate, endDate)
                .Select(x => new
                {
                    x.EntryId,
                    x.VoucherId,
                    x.Date,
                    x.Word,
                    x.Number,
                    x.LineNumber,
                    x.Summary,
                    x.AccountId,
                    x.Debit,
                    x.Credit,
                    x.Quantity,
                    x.UnitPrice,
                    x.CurrencyId,
                    x.ForeignAmount,
                    x.Preparer,
                    x.Reviewer,
                    x.AttachmentCount,
                    x.Remark,
                })
                .ToListAsync(cancellationToken);

            var assistsByEntry = (await AssistsInPeriod(accountSetId, startDate, endDate).ToListAsync(cancellationToken))
                .GroupBy(a => a.EntryId)
                .ToDictionary(g => g.Key, g => g.Select(a => new AssistRef(a.Type, a.AssistItemId)).ToList());

            var facts = new List<LedgerFact>(rows.Count);
            foreach (var row in rows)
            {
                facts.Add(new LedgerFact
                {
                    VoucherId = row.VoucherId,
                    Date = row.Date,
                    Period = LedgerDataSet.PeriodOf(row.Date),
                    Word = row.Word,
                    Number = row.Number,
                    LineNumber = row.LineNumber,
                    Summary = row.Summary,
                    AccountId = row.AccountId,
                    Debit = row.Debit,
                    Credit = row.Credit,
                    Quantity = row.Quantity,
                    UnitPrice = row.UnitPrice,
                    CurrencyId = row.CurrencyId,
                    ForeignAmount = row.ForeignAmount ?? 0m,
                    Preparer = row.Preparer,
                    Reviewer = row.Reviewer,
                    AttachmentCount = row.AttachmentCount,
                    Remark = row.Remark,
                    Assists = assistsByEntry.TryGetValue(row.EntryId, out var assists) ? assists : [],
                });
            }

            return facts;
        }

        public async Task<IReadOnlyDictionary<Guid, decimal>> GetOpeningNetByAccountAsync(
            Guid accountSetId, DateOnly beforeDate, CancellationToken cancellationToken = default)
        {
            // 聚合必须直接对实体查询做 GroupBy：先投影成私有记录再分组，EF 无法翻译。
            var rows = await (
                from entry in _context.VoucherEntries.AsNoTracking()
                join voucher in _context.Vouchers.AsNoTracking() on entry.VoucherId equals voucher.Id
                where voucher.AccountSetId == accountSetId
                      && voucher.Status == VoucherStatus.Posted
                      && voucher.Date < beforeDate
                group entry by entry.AccountId into grouped
                select new
                {
                    AccountId = grouped.Key,
                    Net = grouped.Sum(e => e.Debit) - grouped.Sum(e => e.Credit),
                })
                .ToListAsync(cancellationToken);

            return rows.ToDictionary(r => r.AccountId, r => r.Net);
        }

        public async Task<IReadOnlyDictionary<Guid, decimal>> GetOpeningNetQtyByAccountAsync(
            Guid accountSetId, DateOnly beforeDate, CancellationToken cancellationToken = default)
        {
            // 净数量口径与净额一致：借方分录数量为正、贷方分录数量为负，由数据库端聚合。
            var rows = await (
                from entry in _context.VoucherEntries.AsNoTracking()
                join voucher in _context.Vouchers.AsNoTracking() on entry.VoucherId equals voucher.Id
                where voucher.AccountSetId == accountSetId
                      && voucher.Status == VoucherStatus.Posted
                      && voucher.Date < beforeDate
                      && entry.Quantity != 0m
                group entry by entry.AccountId into grouped
                select new
                {
                    AccountId = grouped.Key,
                    NetQty = grouped.Sum(e => e.Debit != 0m ? e.Quantity : -e.Quantity),
                })
                .ToListAsync(cancellationToken);

            return rows.ToDictionary(r => r.AccountId, r => r.NetQty);
        }

        public async Task<IReadOnlyDictionary<CurrencyBalanceKey, ForeignNet>> GetOpeningNetByAccountCurrencyAsync(
            Guid accountSetId, DateOnly beforeDate, CancellationToken cancellationToken = default)
        {
            // 仅外币核算分录（币别非空）参与；原币净额按借贷侧取正负，本位币净额 = 借 - 贷。
            var rows = await (
                from entry in _context.VoucherEntries.AsNoTracking()
                join voucher in _context.Vouchers.AsNoTracking() on entry.VoucherId equals voucher.Id
                where voucher.AccountSetId == accountSetId
                      && voucher.Status == VoucherStatus.Posted
                      && voucher.Date < beforeDate
                      && entry.CurrencyId != null
                group entry by new { entry.AccountId, entry.CurrencyId } into grouped
                select new
                {
                    grouped.Key.AccountId,
                    grouped.Key.CurrencyId,
                    Foreign = grouped.Sum(e => e.Debit != 0m ? e.ForeignAmount ?? 0m : -(e.ForeignAmount ?? 0m)),
                    Local = grouped.Sum(e => e.Debit) - grouped.Sum(e => e.Credit),
                })
                .ToListAsync(cancellationToken);

            return rows
                .Where(r => r.CurrencyId is not null)
                .ToDictionary(
                    r => new CurrencyBalanceKey(r.AccountId, r.CurrencyId!.Value),
                    r => new ForeignNet(r.Foreign, r.Local));
        }

        /// <summary>启用期初辅助明细行的外币投影（原币、折本后的本币金额），带科目余额方向以便换算为「借 - 贷」。</summary>
        private sealed record EnablementForeignLine(Guid AccountId, BalanceDirection Direction, Guid CurrencyId, decimal ForeignAmount, decimal LocalAmount);

        /// <summary>
        /// 载入有数据的「启用期初」辅助明细行（排除待分配空组合），本方法只取外币部分：
        /// 币别非本币哨兵且原币非零的行。
        /// </summary>
        private async Task<List<EnablementForeignLine>> LoadEnablementForeignLinesAsync(Guid accountSetId, CancellationToken cancellationToken)
        {
            var rows = await (
                from l in _context.AccountOpeningAssistLines.AsNoTracking()
                where l.AccountSetId == accountSetId
                      && l.CurrencyId != Guid.Empty
                join a in _context.Accounts.AsNoTracking() on l.AccountId equals a.Id
                select new EnablementForeignLine(l.AccountId, a.Direction, l.CurrencyId, l.ForeignAmount, l.OpeningBalance))
                .ToListAsync(cancellationToken);

            return rows;
        }

        public async Task<IReadOnlyDictionary<CurrencyBalanceKey, ForeignNet>> GetEnabledForeignOpeningAsync(
            Guid accountSetId, CancellationToken cancellationToken = default)
        {
            // 辅助核算科目把外币启用期初按档案组合逐行登记（原币 + 已折本币），科目上的汇总外币期初
            // 只是这些明细行的合计：一旦存在明细行就改用明细行聚合，否则会与旧数据重复计入。
            var assistLines = await LoadEnablementForeignLinesAsync(accountSetId, cancellationToken);
            var result = new Dictionary<CurrencyBalanceKey, ForeignNet>();
            foreach (var line in assistLines)
            {
                var sign = line.Direction == BalanceDirection.Debit ? 1m : -1m;
                var key = new CurrencyBalanceKey(line.AccountId, line.CurrencyId);
                var current = result.GetValueOrDefault(key);
                result[key] = new ForeignNet(
                    current.Foreign + sign * line.ForeignAmount,
                    current.Local + sign * line.LocalAmount);
            }

            // 按科目取数后在内存里排除「已按档案录入」的科目：join 里带集合条件 EF 翻译不稳。
            var rows = await (
                from account in _context.Accounts.AsNoTracking()
                where account.AccountSetId == accountSetId
                from currency in account.Currencies
                where currency.ForeignAmount != 0m
                select new
                {
                    account.Id,
                    currency.CurrencyId,
                    account.Direction,
                    currency.ForeignAmount,
                    currency.ExchangeRate,
                    currency.ConvertType,
                })
                .ToListAsync(cancellationToken);

            foreach (var row in rows)
            {
                if (result.ContainsKey(new CurrencyBalanceKey(row.Id, row.CurrencyId)))
                {
                    continue;
                }

                var sign = row.Direction == BalanceDirection.Debit ? 1m : -1m;
                var foreignNet = sign * row.ForeignAmount;
                var localNet = sign * ConvertForeignToLocal(row.ForeignAmount, row.ExchangeRate, row.ConvertType);
                result[new CurrencyBalanceKey(row.Id, row.CurrencyId)] = new ForeignNet(foreignNet, localNet);
            }

            return result;
        }

        /// <summary>原币按折算方式换成本位币（2 = 除汇率、其余乘汇率），逐笔四舍五入到分。</summary>
        private static decimal ConvertForeignToLocal(decimal foreignAmount, decimal rate, int convertType)
        {
            if (rate <= 0m)
            {
                return 0m;
            }

            var local = convertType == (int)CurrencyConvertType.Divide ? foreignAmount / rate : foreignAmount * rate;
            return decimal.Round(local, 2, MidpointRounding.AwayFromZero);
        }

        public async Task<IReadOnlyDictionary<BalanceKey, decimal>> GetOpeningNetByAssistAsync(
            Guid accountSetId, DateOnly beforeDate, CancellationToken cancellationToken = default)
        {
            var rows = await (
                from assist in _context.VoucherEntryAssists.AsNoTracking()
                join entry in _context.VoucherEntries.AsNoTracking() on assist.VoucherEntryId equals entry.Id
                join voucher in _context.Vouchers.AsNoTracking() on entry.VoucherId equals voucher.Id
                where voucher.AccountSetId == accountSetId
                      && voucher.Status == VoucherStatus.Posted
                      && voucher.Date < beforeDate
                group entry by new { assist.AccountId, assist.Type, assist.AssistItemId } into grouped
                select new
                {
                    grouped.Key.AccountId,
                    grouped.Key.Type,
                    grouped.Key.AssistItemId,
                    Net = grouped.Sum(e => e.Debit) - grouped.Sum(e => e.Credit),
                })
                .ToListAsync(cancellationToken);

            var dict = rows.ToDictionary(
                r => new BalanceKey(r.AccountId, r.Type, r.AssistItemId),
                r => r.Net);

            foreach (var (key, net) in await GetEnablementAssistNetAsync(accountSetId, quantity: false, cancellationToken))
            {
                dict[key] = dict.GetValueOrDefault(key) + net;
            }

            return dict;
        }

        public async Task<IReadOnlyDictionary<BalanceKey, decimal>> GetOpeningNetQtyByAssistAsync(
            Guid accountSetId, DateOnly beforeDate, CancellationToken cancellationToken = default)
        {
            var rows = await (
                from assist in _context.VoucherEntryAssists.AsNoTracking()
                join entry in _context.VoucherEntries.AsNoTracking() on assist.VoucherEntryId equals entry.Id
                join voucher in _context.Vouchers.AsNoTracking() on entry.VoucherId equals voucher.Id
                where voucher.AccountSetId == accountSetId
                      && voucher.Status == VoucherStatus.Posted
                      && voucher.Date < beforeDate
                      && entry.Quantity != 0m
                group entry by new { assist.AccountId, assist.Type, assist.AssistItemId } into grouped
                select new
                {
                    grouped.Key.AccountId,
                    grouped.Key.Type,
                    grouped.Key.AssistItemId,
                    NetQty = grouped.Sum(e => e.Debit != 0m ? e.Quantity : -e.Quantity),
                })
                .ToListAsync(cancellationToken);

            var qtyDict = rows.ToDictionary(
                r => new BalanceKey(r.AccountId, r.Type, r.AssistItemId),
                r => r.NetQty);

            foreach (var (key, net) in await GetEnablementAssistNetAsync(accountSetId, quantity: true, cancellationToken))
            {
                qtyDict[key] = qtyDict.GetValueOrDefault(key) + net;
            }

            return qtyDict;
        }

        public async Task<IReadOnlyDictionary<AssistPairKey, decimal>> GetOpeningNetByAssistPairAsync(
            Guid accountSetId, AssistType primaryType, AssistType secondaryType, DateOnly beforeDate, CancellationToken cancellationToken = default)
        {
            // 同一分录在主、次两个维度各挂多个档案时按笛卡尔组合展开，与组合表逐笔的发生额口径一致。
            // 聚合直接对实体做 GroupBy：先投影成记录类型再分组，EF 无法翻译。
            var rows = await (
                from primary in _context.VoucherEntryAssists.AsNoTracking()
                from secondary in _context.VoucherEntryAssists.AsNoTracking()
                where primary.Type == primaryType
                      && secondary.Type == secondaryType
                      && primary.VoucherEntryId == secondary.VoucherEntryId
                join entry in _context.VoucherEntries.AsNoTracking() on primary.VoucherEntryId equals entry.Id
                join voucher in _context.Vouchers.AsNoTracking() on entry.VoucherId equals voucher.Id
                where voucher.AccountSetId == accountSetId
                      && voucher.Status == VoucherStatus.Posted
                      && voucher.Date < beforeDate
                group entry by new { AccountId = entry.AccountId, Primary = primary.AssistItemId, Secondary = secondary.AssistItemId } into grouped
                select new
                {
                    grouped.Key.AccountId,
                    grouped.Key.Primary,
                    grouped.Key.Secondary,
                    Net = grouped.Sum(e => e.Debit) - grouped.Sum(e => e.Credit),
                })
                .ToListAsync(cancellationToken);

            var pairDict = rows.ToDictionary(
                r => new AssistPairKey(r.AccountId, r.Primary, r.Secondary),
                r => r.Net);

            foreach (var (key, net) in await GetEnablementAssistPairNetAsync(accountSetId, primaryType, secondaryType, quantity: false, cancellationToken))
            {
                pairDict[key] = pairDict.GetValueOrDefault(key) + net;
            }

            return pairDict;
        }

        public async Task<IReadOnlyDictionary<AssistPairKey, decimal>> GetOpeningNetQtyByAssistPairAsync(
            Guid accountSetId, AssistType primaryType, AssistType secondaryType, DateOnly beforeDate, CancellationToken cancellationToken = default)
        {
            var rows = await (
                from primary in _context.VoucherEntryAssists.AsNoTracking()
                from secondary in _context.VoucherEntryAssists.AsNoTracking()
                where primary.Type == primaryType
                      && secondary.Type == secondaryType
                      && primary.VoucherEntryId == secondary.VoucherEntryId
                join entry in _context.VoucherEntries.AsNoTracking() on primary.VoucherEntryId equals entry.Id
                join voucher in _context.Vouchers.AsNoTracking() on entry.VoucherId equals voucher.Id
                where voucher.AccountSetId == accountSetId
                      && voucher.Status == VoucherStatus.Posted
                      && voucher.Date < beforeDate
                      && entry.Quantity != 0m
                group entry by new { AccountId = entry.AccountId, Primary = primary.AssistItemId, Secondary = secondary.AssistItemId } into grouped
                select new
                {
                    grouped.Key.AccountId,
                    grouped.Key.Primary,
                    grouped.Key.Secondary,
                    NetQty = grouped.Sum(e => e.Debit != 0m ? e.Quantity : -e.Quantity),
                })
                .ToListAsync(cancellationToken);

            var pairQtyDict = rows.ToDictionary(
                r => new AssistPairKey(r.AccountId, r.Primary, r.Secondary),
                r => r.NetQty);

            foreach (var (key, net) in await GetEnablementAssistPairNetAsync(accountSetId, primaryType, secondaryType, quantity: true, cancellationToken))
            {
                pairQtyDict[key] = pairQtyDict.GetValueOrDefault(key) + net;
            }

            return pairQtyDict;
        }

        public async Task<decimal?> GetVoucherAssistEnabledOpeningNetAsync(
            Guid accountSetId, Guid accountId, string comboKey, CancellationToken cancellationToken = default)
        {
            var account = await _context.Accounts.AsNoTracking()
                .Where(a => a.Id == accountId && a.AccountSetId == accountSetId)
                .Select(a => new
                {
                    a.Direction,
                    Amount = a.OpeningAssistLines
                        .Where(l => l.AccountSetId == accountSetId && l.ComboKey == comboKey)
                        .Sum(l => l.OpeningBalance),
                })
                .SingleOrDefaultAsync(cancellationToken);

            return account is null ? null : account.Direction == BalanceDirection.Debit ? account.Amount : -account.Amount;
        }

        public async Task<decimal> GetVoucherAssistPostedNetAsync(
            Guid accountSetId, Guid accountId, IReadOnlyList<AssistRef> comboRefs, DateOnly endDate, CancellationToken cancellationToken = default)
        {
            var cutoff = new DateOnly(endDate.Year, endDate.Month, DateTime.DaysInMonth(endDate.Year, endDate.Month));

            // 完全匹配 = 分录挂的档案数与组合恰好相等，且组合里每个档案都能挂上（缺档由逐条 Any 排除）。
            IQueryable<VoucherEntry> entries = _context.VoucherEntries.AsNoTracking()
                .Where(e => e.AccountId == accountId && e.Assists.Count == comboRefs.Count);
            foreach (var reference in comboRefs)
            {
                entries = entries.Where(e => e.Assists.Any(a => a.Type == reference.Type && a.AssistItemId == reference.ItemId));
            }

            return await (
                from entry in entries
                join voucher in _context.Vouchers.AsNoTracking() on entry.VoucherId equals voucher.Id
                where voucher.AccountSetId == accountSetId
                      && voucher.Status == VoucherStatus.Posted
                      && voucher.Date <= cutoff
                select entry.Debit - entry.Credit)
                .SumAsync(cancellationToken);
        }

        public async Task<int> CountUnpostedAsync(
            Guid accountSetId, DateOnly startDate, DateOnly endDate, CancellationToken cancellationToken = default)
        {
            return await _context.Vouchers
                .AsNoTracking()
                .CountAsync(v => v.AccountSetId == accountSetId
                                 && v.DeletedAt == null
                                 && v.Status != VoucherStatus.Posted
                                 && v.Date >= startDate && v.Date <= endDate, cancellationToken);
        }

        public async Task<(DateOnly? First, DateOnly? Last)> GetVoucherDateBoundsAsync(
            Guid accountSetId, CancellationToken cancellationToken = default)
        {
            // 边界取全部凭证（含未过账），使缺省查询区间与实际录入范围一致。
            var dates = _context.Vouchers
                .AsNoTracking()
                .Where(v => v.AccountSetId == accountSetId)
                .Select(v => v.Date);

            if (!await dates.AnyAsync(cancellationToken))
            {
                return (null, null);
            }

            return (await dates.MinAsync(cancellationToken), await dates.MaxAsync(cancellationToken));
        }

        /// <summary>
        /// 区间内已过账分录（含展平的凭证头字段）。
        /// 日期条件必须写在查询表达式的 where 里：投影成记录类型之后再过滤，EF 无法翻译。
        /// </summary>
        private IQueryable<EntryRow> EntriesInPeriod(Guid accountSetId, DateOnly startDate, DateOnly endDate)
        {
            return from entry in _context.VoucherEntries.AsNoTracking()
                   join voucher in _context.Vouchers.AsNoTracking() on entry.VoucherId equals voucher.Id
                   where voucher.AccountSetId == accountSetId
                         && voucher.Status == VoucherStatus.Posted
                         && voucher.Date >= startDate && voucher.Date <= endDate
                   select new EntryRow(
                       entry.Id,
                       voucher.Id,
                       voucher.Date,
                       voucher.Word,
                       voucher.Number,
                       entry.LineNumber,
                       entry.Summary,
                       entry.AccountId,
                       entry.Debit,
                       entry.Credit,
                       entry.Quantity,
                       entry.UnitPrice,
                       entry.CurrencyId,
                       entry.ForeignAmount,
                       voucher.Preparer,
                       voucher.Reviewer,
                       voucher.AttachmentCount,
                       voucher.Remark);
        }

        /// <summary>区间内已过账分录上的辅助核算取值（按分录标识与凭证日期关联）。</summary>
        private sealed record EnablementLine(Guid AccountId, BalanceDirection Direction, string ComboKey, decimal Amount, decimal Qty);

        /// <summary>载入本账套「启用期初」辅助明细（排除待分配空组合），带科目方向，供单维/组合投影。</summary>
        private async Task<List<EnablementLine>> LoadEnablementLinesAsync(Guid accountSetId, CancellationToken cancellationToken)
        {
            return await (
                from l in _context.AccountOpeningAssistLines.AsNoTracking()
                where l.AccountSetId == accountSetId && l.ComboKey != ""
                join a in _context.Accounts.AsNoTracking() on l.AccountId equals a.Id
                select new EnablementLine(l.AccountId, a.Direction, l.ComboKey, l.OpeningBalance, l.OpeningQuantity))
                .ToListAsync(cancellationToken);
        }

        /// <summary>启用期初辅助明细按单一维度投影出的净额（借-贷视角）：一行多档案时同时计入每个维度，符合分维度口径。</summary>
        private async Task<Dictionary<BalanceKey, decimal>> GetEnablementAssistNetAsync(Guid accountSetId, bool quantity, CancellationToken cancellationToken)
        {
            var result = new Dictionary<BalanceKey, decimal>();
            foreach (var line in await LoadEnablementLinesAsync(accountSetId, cancellationToken))
            {
                var raw = quantity ? line.Qty : line.Amount;
                var signed = line.Direction == BalanceDirection.Debit ? raw : -raw;
                if (signed == 0m)
                {
                    continue;
                }

                foreach (var r in OpeningAssistCombo.Parse(line.ComboKey))
                {
                    var key = new BalanceKey(line.AccountId, r.Type, r.ItemId);
                    result[key] = result.GetValueOrDefault(key) + signed;
                }
            }

            return result;
        }

        /// <summary>启用期初辅助明细按主/次两维组合投影出的净额：仅当该行组合同时含两维档案时计入该组合。</summary>
        private async Task<Dictionary<AssistPairKey, decimal>> GetEnablementAssistPairNetAsync(
            Guid accountSetId, AssistType primaryType, AssistType secondaryType, bool quantity, CancellationToken cancellationToken)
        {
            var result = new Dictionary<AssistPairKey, decimal>();
            foreach (var line in await LoadEnablementLinesAsync(accountSetId, cancellationToken))
            {
                var refs = OpeningAssistCombo.Parse(line.ComboKey);
                // 同一维度可挂多个档案（组合键允许），与凭证分录的口径一致地按笛卡尔组合展开，
                // 只取首个档案会让同组合下的其余档案漏计期初。
                var primaries = refs.Where(r => r.Type == primaryType).Select(r => r.ItemId).Distinct().ToList();
                var secondaries = refs.Where(r => r.Type == secondaryType).Select(r => r.ItemId).Distinct().ToList();
                if (primaries.Count == 0 || secondaries.Count == 0)
                {
                    continue;
                }

                var raw = quantity ? line.Qty : line.Amount;
                var signed = line.Direction == BalanceDirection.Debit ? raw : -raw;
                if (signed == 0m)
                {
                    continue;
                }

                foreach (var p in primaries)
                {
                    foreach (var s in secondaries)
                    {
                        var key = new AssistPairKey(line.AccountId, p, s);
                        result[key] = result.GetValueOrDefault(key) + signed;
                    }
                }
            }

            return result;
        }

        private IQueryable<AssistRow> AssistsInPeriod(Guid accountSetId, DateOnly startDate, DateOnly endDate)
        {
            return from assist in _context.VoucherEntryAssists.AsNoTracking()
                   join entry in _context.VoucherEntries.AsNoTracking() on assist.VoucherEntryId equals entry.Id
                   join voucher in _context.Vouchers.AsNoTracking() on entry.VoucherId equals voucher.Id
                   where voucher.AccountSetId == accountSetId
                         && voucher.Status == VoucherStatus.Posted
                         && voucher.Date >= startDate && voucher.Date <= endDate
                   select new AssistRow(
                       entry.Id,
                       assist.Type,
                       assist.AssistItemId,
                       voucher.Date);
        }

        /// <summary>分录与凭证头展平后的查询投影行。</summary>
        private sealed record EntryRow(
            Guid EntryId,
            Guid VoucherId,
            DateOnly Date,
            string Word,
            int Number,
            int LineNumber,
            string Summary,
            Guid AccountId,
            decimal Debit,
            decimal Credit,
            decimal Quantity,
            decimal UnitPrice,
            Guid? CurrencyId,
            decimal? ForeignAmount,
            string Preparer,
            string? Reviewer,
            int AttachmentCount,
            string? Remark);

        /// <summary>辅助核算取值投影行，日期取自所属凭证以便按区间过滤。</summary>
        private sealed record AssistRow(
            Guid EntryId,
            AssistType Type,
            Guid AssistItemId,
            DateOnly Date);
    }
}
