using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Reports.Domain;
using YunCai.SharedKernel.Infrastructure.Excel;

namespace YunCai.Modules.Reports.Application
{
    /// <summary>
    /// 现金 / 银行存款日记账导出：与页面同一取数口径（<see cref="CashJournalService"/>），
    /// 投影成通用 <see cref="FlatWorkbook"/> 输出 .xlsx（期初余额、逐笔流水含余额、本期合计）。
    /// </summary>
    public sealed class CashJournalExportService
    {
        private readonly IAccountSetRepository _accountSetRepository;
        private readonly IAccountRepository _accountRepository;
        private readonly CashJournalService _cashJournalService;

        public CashJournalExportService(
            IAccountSetRepository accountSetRepository,
            IAccountRepository accountRepository,
            CashJournalService cashJournalService)
        {
            _accountSetRepository = accountSetRepository;
            _accountRepository = accountRepository;
            _cashJournalService = cashJournalService;
        }

        /// <summary>导出指定账簿。bank=false 为现金日记账，bank=true 为银行存款日记账。</summary>
        public async Task<(byte[] Content, string FileName)> ExportAsync(
            Guid accountSetId,
            bool bank,
            DateOnly? startDate,
            DateOnly? endDate,
            Guid? accountId,
            CancellationToken cancellationToken = default)
        {
            var accountSet = await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken)
                             ?? throw new ReportException("指定的账套不存在。");

            var journal = bank
                ? await _cashJournalService.GetBankAsync(accountSetId, startDate, endDate, accountId, cancellationToken)
                : await _cashJournalService.GetAsync(accountSetId, startDate, endDate, accountId, cancellationToken);

            var reportName = bank ? "银行存款日记账" : "现金日记账";
            var setName = string.IsNullOrWhiteSpace(accountSet.Name) ? "账套" : accountSet.Name!;

            string accountText;
            if (journal.AccountId is { } selectedId)
            {
                var account = await _accountRepository.GetByIdAsync(accountSetId, selectedId, cancellationToken);
                accountText = account is null ? selectedId.ToString() : $"{account.Code} {account.Name}";
            }
            else
            {
                accountText = "全部";
            }

            var columns = new List<string> { "日期", "凭证字号", "摘要", "对方科目", "收入（借方）", "支出（贷方）", "余额" };
            var rows = new List<IReadOnlyList<object?>>();
            var balance = journal.OpeningBalance;

            rows.Add([journal.StartDate, "", "期初余额", "", null, null, balance]);
            foreach (var row in journal.Rows)
            {
                balance += row.Income - row.Expense;
                rows.Add([row.Date, row.VoucherNo, row.Summary, row.ContraAccount, row.Income, row.Expense, balance]);
            }
            rows.Add(["", "", "本期合计", "", journal.TotalIncome, journal.TotalExpense, journal.ClosingBalance]);

            var info = new List<(string Label, string Value)>
            {
                ("账套", setName),
                ("账簿", reportName),
                ("科目", accountText),
                ("期间", journal.PeriodText),
                ("说明", "由已过账凭证自动派生；凭证反过账后不再计入本账簿。"),
            };

            var period = $"{journal.StartDate}_{journal.EndDate}";
            var fileName = $"{reportName}_{Sanitize(setName)}_{period}.xlsx";
            var book = new FlatWorkbook("账簿信息", info, reportName, columns, rows, fileName);
            return (FlatWorkbookBuilder.Build(book), fileName);
        }

        /// <summary>去掉文件名中的非法字符，避免下载失败。</summary>
        private static string Sanitize(string text)
        {
            var invalid = Path.GetInvalidFileNameChars();
            return new string(text.Select(ch => invalid.Contains(ch) || ch is '_' or ' ' ? '-' : ch).ToArray());
        }
    }
}
