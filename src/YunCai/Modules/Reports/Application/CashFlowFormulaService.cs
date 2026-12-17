using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Assist.Domain;
using YunCai.Modules.Reports.Domain;
using YunCai.Modules.Reports.Domain.CashFlow;
using YunCai.Modules.Vouchers.Domain;

namespace YunCai.Modules.Reports.Application
{
    /// <summary>
    /// 现金流量表公式法：每行金额由「行取数公式」计算，支持科目发生额/余额、现金流辅助项目、
    /// 行次引用与系统默认归类（AUTO()）。直接法主表不受影响，这里只提供可配置的另一套口径。
    /// </summary>
    public sealed class CashFlowFormulaService
    {
        private readonly IAccountSetRepository _accountSetRepository;
        private readonly IAccountRepository _accountRepository;
        private readonly IVoucherRepository _voucherRepository;
        private readonly IAssistItemRepository _assistItemRepository;
        private readonly ICashFlowFormulaRepository _formulaRepository;

        public CashFlowFormulaService(
            IAccountSetRepository accountSetRepository,
            IAccountRepository accountRepository,
            IVoucherRepository voucherRepository,
            IAssistItemRepository assistItemRepository,
            ICashFlowFormulaRepository formulaRepository)
        {
            _accountSetRepository = accountSetRepository;
            _accountRepository = accountRepository;
            _voucherRepository = voucherRepository;
            _assistItemRepository = assistItemRepository;
            _formulaRepository = formulaRepository;
        }

        /// <summary>按账套会计准则读取生效公式（自定义优先，否则默认公式）。</summary>
        public async Task<CashFlowFormulaSettingsDto> GetSettingsAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            var accountSet = await RequireAccountSetAsync(accountSetId, cancellationToken);
            return await BuildSettingsAsync(accountSet, cancellationToken);
        }

        /// <summary>
        /// 保存取数公式。只处理请求中出现的行次；公式为空表示删除该行自定义配置、恢复默认公式。
        /// </summary>
        public async Task<CashFlowFormulaSettingsDto> SaveAsync(
            Guid accountSetId,
            SaveCashFlowFormulasRequest request,
            CancellationToken cancellationToken = default)
        {
            var accountSet = await RequireAccountSetAsync(accountSetId, cancellationToken);
            var (rows, _, offset) = GetTemplate(accountSet.Standard);
            var validLines = rows.Select(row => row.Line).ToHashSet();

            var items = request?.Formulas ?? [];
            var seen = new HashSet<int>();
            var normalized = new List<(int Line, string Expression)>();
            foreach (var item in items)
            {
                if (!validLines.Contains(item.Line))
                {
                    throw new ReportException($"现金流量表不存在行次 {item.Line}。");
                }

                if (!seen.Add(item.Line))
                {
                    throw new ReportException($"行次 {item.Line} 重复提交。");
                }

                var expression = (item.Expression ?? string.Empty).Trim();
                if (expression.Length > CashFlowFormula.MaxExpressionLength)
                {
                    throw new ReportException($"第 {item.Line} 行取数公式不能超过 {CashFlowFormula.MaxExpressionLength} 个字符。");
                }

                if (expression.Length > 0)
                {
                    Parse(expression, item.Line);
                }

                normalized.Add((item.Line, expression));
            }

            var existing = await _formulaRepository.GetAllAsync(accountSetId, cancellationToken);
            var byLine = existing.ToDictionary(f => f.Line);
            var now = DateTime.UtcNow;
            foreach (var (line, expression) in normalized)
            {
                var storageLine = line + offset;
                if (expression.Length == 0)
                {
                    if (byLine.TryGetValue(storageLine, out var stale))
                    {
                        _formulaRepository.Remove(stale);
                    }

                    continue;
                }

                if (byLine.TryGetValue(storageLine, out var current))
                {
                    current.Update(expression, now);
                }
                else
                {
                    await _formulaRepository.AddAsync(CashFlowFormula.Create(accountSetId, storageLine, expression, now), cancellationToken);
                }
            }

            await _formulaRepository.SaveChangesAsync(cancellationToken);
            return await BuildSettingsAsync(accountSet, cancellationToken);
        }

        /// <summary>
        /// 按公式口径生成月度现金流量表：本期 / 本年累计 / 上年同期三列分别用同一套公式
        /// 在各自时间窗口内取值；行次引用只允许指向更小的行次。
        /// </summary>
        public async Task<CashFlowDto> GetPeriodAsync(
            Guid accountSetId,
            int? year,
            int? month,
            CancellationToken cancellationToken = default)
        {
            var accountSet = await RequireAccountSetAsync(accountSetId, cancellationToken);
            var accounts = await _accountRepository.GetAllAsync(accountSetId, cancellationToken);
            var vouchers = (await _voucherRepository.GetAllAsync(accountSetId, cancellationToken))
                .Where(v => v.Status == VoucherStatus.Posted)
                .ToList();

            var (resolvedYear, resolvedMonth) = ReportPeriodResolver.Resolve(accountSet, vouchers, year, month);
            var monthStart = new DateOnly(resolvedYear, resolvedMonth, 1);
            var monthEnd = new DateOnly(resolvedYear, resolvedMonth, DateTime.DaysInMonth(resolvedYear, resolvedMonth));
            var yearStart = new DateOnly(resolvedYear, 1, 1);
            var lastYearStart = new DateOnly(resolvedYear - 1, 1, 1);
            var lastYearEnd = new DateOnly(resolvedYear - 1, resolvedMonth, 1).AddMonths(1).AddDays(-1);

            var stored = await _formulaRepository.GetAllAsync(accountSetId, cancellationToken);
            var (rows, defaults, offset) = GetTemplate(accountSet.Standard);
            var expressions = defaults.ToDictionary(pair => pair.Key, pair => pair.Value);
            foreach (var formula in stored)
            {
                var line = formula.Line - offset;
                if (defaults.ContainsKey(line))
                {
                    expressions[line] = formula.Expression;
                }
            }
            var formulas = rows.ToDictionary(row => row.Line, row => Parse(expressions[row.Line], row.Line));
            var assistItems = await _assistItemRepository.GetByTypeAsync(accountSetId, AssistType.CashFlow, cancellationToken);

            var current = EvaluateWindow(accountSet.Standard, accounts, vouchers, assistItems, formulas, monthStart, monthEnd);
            var yearToDate = EvaluateWindow(accountSet.Standard, accounts, vouchers, assistItems, formulas, yearStart, monthEnd);
            var lastYear = EvaluateWindow(accountSet.Standard, accounts, vouchers, assistItems, formulas, lastYearStart, lastYearEnd);

            return new CashFlowDto
            {
                Year = resolvedYear,
                Month = resolvedMonth,
                PeriodText = $"{resolvedYear:D4}年{resolvedMonth:D2}月",
                Lines = rows.Select(def => new CashFlowLineDto
                {
                    Line = def.Line,
                    Name = def.Name,
                    Section = def.Section,
                    Kind = def.Kind,
                    Current = Round(current.GetValueOrDefault(def.Line)),
                    YearToDate = Round(yearToDate.GetValueOrDefault(def.Line)),
                    LastYear = Round(lastYear.GetValueOrDefault(def.Line)),
                    Formula = expressions.GetValueOrDefault(def.Line),
                }).ToList(),
            };
        }

        private async Task<AccountSet> RequireAccountSetAsync(Guid accountSetId, CancellationToken cancellationToken)
        {
            return await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken)
                   ?? throw new ReportException("指定的账套不存在。");
        }

        private async Task<CashFlowFormulaSettingsDto> BuildSettingsAsync(AccountSet accountSet, CancellationToken cancellationToken)
        {
            var (rows, defaults, offset) = GetTemplate(accountSet.Standard);
            var stored = await _formulaRepository.GetAllAsync(accountSet.Id, cancellationToken);
            var byLine = stored.ToDictionary(f => f.Line);
            return new CashFlowFormulaSettingsDto
            {
                Lines = rows.Select(def => new CashFlowFormulaDto
                {
                    Line = def.Line,
                    Name = def.Name,
                    Expression = byLine.TryGetValue(def.Line + offset, out var custom)
                        ? custom.Expression
                        : defaults[def.Line],
                    DefaultExpression = defaults[def.Line],
                    IsCustomized = custom is not null,
                }).ToList(),
            };
        }

        private static (IReadOnlyList<CashFlowRowDef> Rows, IReadOnlyDictionary<int, string> Defaults, int Offset)
            GetTemplate(AccountingStandard standard) => standard switch
            {
                AccountingStandard.NonProfit or AccountingStandard.NonProfit2024
                    => (CashFlowNonProfitRows.All, CashFlowFormulaDefaults.NonProfit, CashFlowFormula.NonProfitLineOffset),
                AccountingStandard.SmallBusiness
                    => (CashFlowSmallBusinessRows.All, CashFlowFormulaDefaults.SmallBusiness, CashFlowFormula.SmallBusinessLineOffset),
                _ => (CashFlowStandardRows.All, CashFlowFormulaDefaults.All, 0),
            };

        private static CashFlowFormulaNode Parse(string expression, int line)
        {
            try
            {
                var node = CashFlowFormulaParser.Parse(expression);
                CashFlowFormulaParser.EnsureRowOrder(node, line);
                return node;
            }
            catch (ReportException ex)
            {
                throw new ReportException($"第 {line} 行取数公式无效：{ex.Message}");
            }
        }

        private static Dictionary<int, decimal> EvaluateWindow(
            AccountingStandard standard,
            IReadOnlyList<Account> accounts,
            IReadOnlyList<Voucher> vouchers,
            IReadOnlyList<AssistItem> assistItems,
            IReadOnlyDictionary<int, CashFlowFormulaNode> formulas,
            DateOnly start,
            DateOnly end)
        {
            var data = CashFlowFormulaData.Build(standard, accounts, vouchers, assistItems, start, end);
            return CashFlowFormulaEvaluator.Evaluate(formulas, data);
        }

        private static decimal Round(decimal value)
        {
            return Math.Round(value, 2, MidpointRounding.ToEven);
        }
    }
}
