using Microsoft.EntityFrameworkCore;
using YunCai.Modules.Funds.Application;
using YunCai.Modules.Funds.Domain;
using YunCai.Modules.Vouchers.Domain;
using YunCai.SharedKernel.Infrastructure.Data;

namespace YunCai.Modules.Funds.Infrastructure
{
    /// <summary>
    /// 出纳流水重复登记只读投影：在数据库端把未关联凭证的出纳流水与已过账凭证分录按
    /// 「科目相同、日期相同、收入=借方 或 支出=贷方」连接，只返回匹配到的少量行。
    /// 同一笔流水命中多张凭证时只保留日期凭证号最靠前的一张作为提示代表。
    /// </summary>
    public sealed class JournalDuplicateQuery : IJournalDuplicateQuery
    {
        private readonly AppDbContext _context;

        public JournalDuplicateQuery(AppDbContext context)
        {
            _context = context;
        }

        public async Task<IReadOnlyList<JournalDuplicateMatchDto>> FindAsync(
            Guid accountSetId,
            JournalType type,
            IReadOnlyCollection<Guid> accountIds,
            DateOnly? startDate,
            DateOnly? endDate,
            CancellationToken cancellationToken = default)
        {
            if (accountIds.Count == 0)
            {
                return [];
            }

            var ids = accountIds.ToList();
            // 导航集合 j.Entries 自动翻译为 journal_entries 连接，无需把账簿整棵聚合拉进内存。
            var query =
                from j in _context.Journals.AsNoTracking()
                where j.AccountSetId == accountSetId && j.Type == type && ids.Contains(j.AccountId)
                from e in j.Entries
                where e.VoucherId == null
                    && (e.Income > 0m || e.Expense > 0m)
                join ve in _context.VoucherEntries.AsNoTracking() on j.AccountId equals ve.AccountId
                join v in _context.Vouchers.AsNoTracking() on ve.VoucherId equals v.Id
                where v.AccountSetId == accountSetId
                    && v.Status == VoucherStatus.Posted
                    && v.DeletedAt == null
                    && v.Date == e.Date
                    && ((e.Income > 0m && ve.Debit == e.Income)
                        || (e.Expense > 0m && ve.Credit == e.Expense))
                select new
                {
                    JournalId = j.Id,
                    JournalName = j.Name,
                    EntryId = e.Id,
                    e.Date,
                    e.Summary,
                    e.Income,
                    e.Expense,
                    VoucherId = v.Id,
                    v.Word,
                    v.Number,
                };

            if (startDate is { } start)
            {
                query = query.Where(x => x.Date >= start);
            }

            if (endDate is { } end)
            {
                query = query.Where(x => x.Date <= end);
            }

            var matched = await query
                .OrderBy(x => x.Date)
                .ThenBy(x => x.Number)
                .ThenBy(x => x.Word)
                .ThenBy(x => x.EntryId)
                .ToListAsync(cancellationToken);

            return matched
                .GroupBy(x => x.EntryId)
                .Select(group =>
                {
                    var first = group.First();
                    return new JournalDuplicateMatchDto
                    {
                        JournalId = first.JournalId,
                        JournalName = first.JournalName,
                        EntryId = first.EntryId,
                        Date = first.Date,
                        Summary = first.Summary,
                        Income = first.Income,
                        Expense = first.Expense,
                        VoucherId = first.VoucherId,
                        VoucherNo = $"{first.Word}-{first.Number:000}",
                    };
                })
                .ToList();
        }
    }
}
