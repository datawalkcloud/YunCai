using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Ledgers.Application;
using YunCai.Modules.Reports.Domain;

namespace YunCai.Modules.Reports.Application
{

    /// <summary>
    /// 科目余额表应用服务：按选定期间从账簿数据集合投影各科目的期初、本期发生额与期末余额。
    /// <para>
    /// 口径（设计文档 §0）：只统计**已过账**凭证；查询区间归一到自然月；内部一律以「借 - 贷」净额累计，
    /// 仅在输出层按正负拆回借/贷两栏。期初 = 科目录入的启用期初余额 + 期间起始日之前已过账分录的净额，
    /// 期末 = 期初 + 本期净额。因每张凭证借贷平衡且期初经试算平衡校验，合计恒满足试算平衡。
    /// </para>
    /// <para>
    /// 输出按科目层级铺开：本期有余额或发生额、或本年早些月份用过（本期为空行）的科目连同其全部上级一并列出，
    /// 上级行金额为整棵子树合计（与总账 <see cref="LedgerDataSet.GetAccountBalance"/> 同口径）；
    /// <see cref="TrialBalanceRowDto.Level"/> 与 <see cref="TrialBalanceRowDto.ParentCode"/> 供前端挂成树。
    /// 合计只累加一级科目，避免上下级重复。
    /// </para>
    /// </summary>
    public sealed class TrialBalanceService
    {
        private readonly LedgerDataSetFactory _ledgerDataSetFactory;
        private readonly ICurrencyRepository? _currencies;

        public TrialBalanceService(LedgerDataSetFactory ledgerDataSetFactory, ICurrencyRepository? currencies = null)
        {
            _ledgerDataSetFactory = ledgerDataSetFactory;
            _currencies = currencies;
        }

        /// <summary>
        /// 生成指定账套、指定日期范围的科目余额表。等价于带日期的 <see cref="GetAsync(Guid, LedgerQueryOptions, CancellationToken)"/>
        /// 重载，仅按日期装载、不做其他显示裁剪，保持既有调用与单测不变。
        /// </summary>
        public Task<TrialBalanceDto> GetAsync(Guid accountSetId, DateOnly? startDate, DateOnly? endDate, CancellationToken cancellationToken = default)
            => GetAsync(accountSetId, new LedgerQueryOptions { StartDate = startDate, EndDate = endDate }, cancellationToken);

        /// <summary>
        /// 生成指定账套、指定查询条件的科目余额表。startDate/endDate 省略时默认取全部已过账凭证所在月。
        /// <para>
        /// 装载阶段只按「日期区间 + 已过账」裁剪（见 <see cref="LedgerDataSet"/> 的设计约定），科目级次、
        /// 起止科目、余额/发生额过滤等「显示条件」一律在投影成行之后再做，这样上级行的合计口径不受显示条件影响，
        /// 被裁掉的明细若仍挂着某上级，该上级会一并保留以维持树形。
        /// </para>
        /// </summary>
        public async Task<TrialBalanceDto> GetAsync(Guid accountSetId, LedgerQueryOptions options, CancellationToken cancellationToken = default)
        {
            var currencyId = options.CurrencyId;

            // 选中币种时解析其身份：本位币（人民币）走「仅人民币」口径（单栏、无原币列），
            // 其余为具体外币口径（原币 + 本位币四栏）。未注入币别仓储时按外币口径回退，行为与历史一致。
            var selected = currencyId is { } cid && _currencies is not null
                ? await _currencies.GetByIdAsync(accountSetId, cid, cancellationToken)
                : null;
            var isRmb = selected is { IsBase: true };
            var isForeign = currencyId is not null && !isRmb;

            // 装载只传日期 + 币种口径：保全全部科目与完整子树合计，级次/编码过滤放到行级别处理。
            // 仅人民币口径不传 CurrencyId，改以 RmbOnly 让装载带出「全部外币」期初供综合本位币扣减。
            var dataSet = await _ledgerDataSetFactory.LoadAsync(
                accountSetId,
                new LedgerQueryOptions
                {
                    StartDate = options.StartDate,
                    EndDate = options.EndDate,
                    CurrencyId = isForeign ? currencyId : null,
                    RmbOnly = isRmb,
                },
                cancellationToken);

            // 本年累计窗口 [年初, 起始日前一天]：既用于「本年早些月份用过、本期没动」的科目进表，
            // 也用于本年累计发生额（= 该窗口发生额 + 本期发生额）。起始期即一月时无更早窗口。
            var yearStart = new DateOnly(dataSet.StartDate.Year, 1, 1);
            var dayBeforeStart = dataSet.StartDate.AddDays(-1);
            LedgerDataSet? priorSet = dayBeforeStart >= yearStart
                ? await _ledgerDataSetFactory.LoadAsync(
                    accountSetId,
                    dataSet.Options with { StartDate = yearStart, EndDate = dayBeforeStart },
                    cancellationToken)
                : null;

            // 先找出自身有余额或发生额的科目，再沿上级链补齐祖先——上级行要有下级合计才成树，
            // 否则明细科目在表上会凭空出现、看不出挂在哪个一级科目下。
            // 本年早些月份用过、本期没动的科目同样进表（金额为空行），与主流代账软件口径一致：
            // 只看本期会让这些科目在月度余额表上整行消失，本年累计用过的科目必须看得见。
            var visible = new HashSet<Guid>();
            void MarkVisible(Guid accountId)
            {
                var current = dataSet.AccountsById.GetValueOrDefault(accountId);
                while (current is not null && visible.Add(current.Id))
                {
                    current = current.ParentId is { } parentId
                        ? dataSet.AccountsById.GetValueOrDefault(parentId)
                        : null;
                }
            }

            if (isForeign)
            {
                // 按外币查看：只有在该币别上有期初或本期发生的科目才进表（上级随子树合计一并保留）。
                foreach (var account in dataSet.Accounts)
                {
                    if (!CurrencyIsEmpty(dataSet.GetAccountBalanceInCurrency(account, currencyId!.Value)))
                    {
                        MarkVisible(account.Id);
                    }
                }
            }
            else if (isRmb)
            {
                // 仅人民币：只有在该科目上有未挂外币的期初或本期发生才进表（纯外币科目整行不出现）。
                foreach (var account in dataSet.Accounts)
                {
                    if (!dataSet.GetRmbBalance(account).IsEmpty)
                    {
                        MarkVisible(account.Id);
                    }
                }
            }
            else
            {
                foreach (var pair in dataSet.Balances.ByAccount)
                {
                    if (!pair.Value.IsEmpty)
                    {
                        MarkVisible(pair.Key);
                    }
                }
            }

            if (!isForeign && !isRmb)
            {
                foreach (var leaf in dataSet.Accounts.Where(a => a.IsLeaf))
                {
                    if (dataSet.PriorFlows([leaf.Id]) != default ||
                        (options.ShowQtyAmount && dataSet.GetAccountBalanceQty(leaf) != default))
                        MarkVisible(leaf.Id);
                }
            }

            foreach (var accountId in YearToDateActiveAccountIds(dataSet, priorSet, isForeign ? currencyId : null, isRmb))
            {
                MarkVisible(accountId);
            }

            var allRows = new List<TrialBalanceRowDto>(visible.Count);
            foreach (var accountId in visible)
            {
                var account = dataSet.AccountsById[accountId];
                var parent = account.ParentId is { } parentId ? dataSet.AccountsById[parentId] : null;

                // 数量金额式：仅在开启时算子树数量、单位与是否数量核算；否则留默认（0 / null / 假）。
                bool isQty = false;
                string? unit = null;
                decimal openingQty = 0m, inQty = 0m, outQty = 0m, endingQty = 0m;
                if (options.ShowQtyAmount)
                {
                    (isQty, unit) = QuantityScope(dataSet, account);
                    if (isQty && unit is not null)
                        (openingQty, inQty, outQty, endingQty) = dataSet.GetAccountBalanceQty(account);
                    else
                        isQty = false;
                }

                var row = isForeign
                    ? BuildCurrencyRow(account, parent, dataSet, priorSet, currencyId!.Value, isQty, unit, openingQty, inQty, outQty, endingQty)
                    : isRmb
                        ? BuildRmbRow(account, parent, dataSet, priorSet, isQty, unit, openingQty, inQty, outQty, endingQty)
                        : BuildBaseRow(account, parent, dataSet, priorSet, isQty, unit, openingQty, inQty, outQty, endingQty);
                allRows.Add(row);
            }

            // 按显示条件裁剪行：科目级次、起止科目编码、余额为零 / 无发生额。
            // 被裁掉的明细若仍挂在某个上级下，该上级（及其祖先）一并保留，否则前端挂不成树。
            var rowsByCode = allRows.ToDictionary(r => r.Code ?? "", r => r);
            var keep = new HashSet<string>(StringComparer.Ordinal);
            foreach (var row in allRows)
            {
                if (!PassesDisplayFilters(row, options))
                {
                    continue;
                }

                MarkRowWithAncestors(row.Code ?? "", rowsByCode, keep);
            }

            var rows = allRows.Where(r => keep.Contains(r.Code ?? "")).OrderBy(r => r.Code, StringComparer.Ordinal).ToList();

            return new TrialBalanceDto
            {
                StartDate = dataSet.StartDate.ToString("yyyy-MM-dd"),
                EndDate = dataSet.EndDate.ToString("yyyy-MM-dd"),
                PeriodText = dataSet.PeriodText,
                CurrencyId = currencyId,
                IsForeignView = isForeign,
                CurrencyCode = selected?.Code,
                CurrencyName = selected?.Name,
                Rows = rows,
            };
        }

        /// <summary>综合本位币口径行：本位币借/贷三组 + 本年累计（本位币），原币列留空。</summary>
        private static TrialBalanceRowDto BuildBaseRow(
            Account account, Account? parent, LedgerDataSet dataSet, LedgerDataSet? priorSet,
            bool isQty, string? unit, decimal openingQty, decimal inQty, decimal outQty, decimal endingQty)
        {
            var balance = dataSet.GetAccountBalance(account);
            var (openingDebit, openingCredit) = BalanceAmounts.SplitBySign(balance.OpeningNet);
            var (endingDebit, endingCredit) = BalanceAmounts.SplitBySign(balance.EndingNet);
            var prior = priorSet?.GetAccountBalance(account) ?? default;
            var history = dataSet.PriorFlows(dataSet.SubtreeAccountIds(account));

            return new TrialBalanceRowDto
            {
                Code = account.Code,
                Name = NameInTree(account.Name, parent?.Name),
                Level = account.Level,
                ParentCode = parent?.Code,
                OpeningDebit = openingDebit,
                OpeningCredit = openingCredit,
                PeriodDebit = balance.PeriodDebit,
                PeriodCredit = balance.PeriodCredit,
                EndingDebit = endingDebit,
                EndingCredit = endingCredit,
                YearDebit = history.Debit + prior.PeriodDebit + balance.PeriodDebit,
                YearCredit = history.Credit + prior.PeriodCredit + balance.PeriodCredit,
                IsQuantityAccounted = isQty,
                Unit = unit,
                OpeningQty = openingQty,
                PeriodInQty = inQty,
                PeriodOutQty = outQty,
                EndingQty = endingQty,
            };
        }

        /// <summary>
        /// 仅人民币口径行：与综合本位币同为单栏借/贷、原币列留空，但金额只取未挂外币的分录
        /// （综合本位币扣减全部外币折算额）。期初 / 本期 / 期末 / 本年累计同 <see cref="BuildBaseRow"/> 结构。
        /// </summary>
        private static TrialBalanceRowDto BuildRmbRow(
            Account account, Account? parent, LedgerDataSet dataSet, LedgerDataSet? priorSet,
            bool isQty, string? unit, decimal openingQty, decimal inQty, decimal outQty, decimal endingQty)
        {
            var balance = dataSet.GetRmbBalance(account);
            var (openingDebit, openingCredit) = BalanceAmounts.SplitBySign(balance.OpeningNet);
            var (endingDebit, endingCredit) = BalanceAmounts.SplitBySign(balance.EndingNet);
            var prior = priorSet?.GetRmbBalance(account) ?? default;
            // 旧账只有本币合计时无法拆出各外币，人民币视图仅取未启用外币的科目。
            var history = dataSet.PriorFlows(dataSet.SubtreeAccountIds(account)
                .Where(id => !dataSet.AccountsById[id].IsForeignCurrencyAccounted));

            return new TrialBalanceRowDto
            {
                Code = account.Code,
                Name = NameInTree(account.Name, parent?.Name),
                Level = account.Level,
                ParentCode = parent?.Code,
                OpeningDebit = openingDebit,
                OpeningCredit = openingCredit,
                PeriodDebit = balance.PeriodDebit,
                PeriodCredit = balance.PeriodCredit,
                EndingDebit = endingDebit,
                EndingCredit = endingCredit,
                YearDebit = history.Debit + prior.PeriodDebit + balance.PeriodDebit,
                YearCredit = history.Credit + prior.PeriodCredit + balance.PeriodCredit,
                IsQuantityAccounted = isQty,
                Unit = unit,
                OpeningQty = openingQty,
                PeriodInQty = inQty,
                PeriodOutQty = outQty,
                EndingQty = endingQty,
            };
        }

        /// <summary>
        /// 按币种查看行：本位币列取该币别分录折算额、原币列取该币别原币发生额；
        /// 期初 = 该币别启用期初 + 起始日前该币别分录，期末 = 期初 + 本期。本年累计 = 更早窗口 + 本期。
        /// </summary>
        private static TrialBalanceRowDto BuildCurrencyRow(
            Account account, Account? parent, LedgerDataSet dataSet, LedgerDataSet? priorSet, Guid currencyId,
            bool isQty, string? unit, decimal openingQty, decimal inQty, decimal outQty, decimal endingQty)
        {
            var cur = dataSet.GetAccountBalanceInCurrency(account, currencyId);
            var priorCur = priorSet?.GetAccountBalanceInCurrency(account, currencyId) ?? default;
            var (openingDebit, openingCredit) = BalanceAmounts.SplitBySign(cur.OpeningLocalNet);
            var (endingDebit, endingCredit) = BalanceAmounts.SplitBySign(cur.EndingLocalNet);
            var (openingDebitF, openingCreditF) = BalanceAmounts.SplitBySign(cur.OpeningForeignNet);
            var (endingDebitF, endingCreditF) = BalanceAmounts.SplitBySign(cur.EndingForeignNet);

            return new TrialBalanceRowDto
            {
                Code = account.Code,
                Name = NameInTree(account.Name, parent?.Name),
                Level = account.Level,
                ParentCode = parent?.Code,
                OpeningDebit = openingDebit,
                OpeningCredit = openingCredit,
                PeriodDebit = cur.PeriodLocalDebit,
                PeriodCredit = cur.PeriodLocalCredit,
                EndingDebit = endingDebit,
                EndingCredit = endingCredit,
                YearDebit = priorCur.PeriodLocalDebit + cur.PeriodLocalDebit,
                YearCredit = priorCur.PeriodLocalCredit + cur.PeriodLocalCredit,
                OpeningDebitForeign = openingDebitF,
                OpeningCreditForeign = openingCreditF,
                PeriodDebitForeign = cur.PeriodForeignDebit,
                PeriodCreditForeign = cur.PeriodForeignCredit,
                YearDebitForeign = priorCur.PeriodForeignDebit + cur.PeriodForeignDebit,
                YearCreditForeign = priorCur.PeriodForeignCredit + cur.PeriodForeignCredit,
                EndingDebitForeign = endingDebitF,
                EndingCreditForeign = endingCreditF,
                IsQuantityAccounted = isQty,
                Unit = unit,
                OpeningQty = openingQty,
                PeriodInQty = inQty,
                PeriodOutQty = outQty,
                EndingQty = endingQty,
            };
        }

        /// <summary>币种口径下余额是否全空（期初 / 本期原币与本位币皆零）。</summary>
        private static bool CurrencyIsEmpty(CurrencyBalance b)
            => b.OpeningForeignNet == 0m && b.OpeningLocalNet == 0m
               && b.PeriodForeignDebit == 0m && b.PeriodForeignCredit == 0m
               && b.PeriodLocalDebit == 0m && b.PeriodLocalCredit == 0m;

        /// <summary>
        /// 起始期之前、本年之内登记过已过账分录的科目。综合本位币口径取全部；
        /// 按外币口径只取该币别有发生额的科目；仅人民币口径只取有未挂外币发生额的科目。
        /// </summary>
        private static IEnumerable<Guid> YearToDateActiveAccountIds(LedgerDataSet dataSet, LedgerDataSet? priorSet, Guid? currencyId, bool isRmb)
        {
            if (priorSet is null)
            {
                return [];
            }

            if (currencyId is { } cid)
            {
                var foreignIds = new List<Guid>();
                foreach (var account in priorSet.Accounts)
                {
                    var priorCur = priorSet.GetAccountBalanceInCurrency(account, cid);
                    if (priorCur.PeriodForeignDebit != 0m || priorCur.PeriodForeignCredit != 0m
                        || priorCur.PeriodLocalDebit != 0m || priorCur.PeriodLocalCredit != 0m)
                    {
                        foreignIds.Add(account.Id);
                    }
                }

                return foreignIds;
            }

            if (isRmb)
            {
                var rmbIds = new List<Guid>();
                foreach (var account in priorSet.Accounts)
                {
                    var prior = priorSet.GetRmbBalance(account);
                    if (prior.PeriodDebit != 0m || prior.PeriodCredit != 0m)
                    {
                        rmbIds.Add(account.Id);
                    }
                }

                return rmbIds;
            }

            return priorSet.Facts.Select(fact => fact.AccountId).Distinct().ToList();
        }

        /// <summary>科目子树的数量核算范围：是否含数量核算的明细科目；单位在子树内唯一时给出，跨单位返回 null。</summary>
        private static (bool IsQuantityAccounted, string? Unit) QuantityScope(LedgerDataSet dataSet, Account account)
        {
            var any = false;
            var distinct = new HashSet<string>(StringComparer.Ordinal);
            foreach (var id in dataSet.SubtreeAccountIds(account))
            {
                var leaf = dataSet.AccountsById.GetValueOrDefault(id);
                if (leaf is { IsLeaf: true, IsQuantityAccounted: true })
                {
                    any = true;
                    if (!string.IsNullOrWhiteSpace(leaf.Unit))
                    {
                        distinct.Add(leaf.Unit!);
                    }
                }
            }

            return (any, distinct.Count == 1 ? distinct.First() : null);
        }

        private static string NameInTree(string name, string? parentName)
        {
            if (string.IsNullOrEmpty(parentName)
                || name.Length <= parentName.Length
                || !name.StartsWith(parentName, StringComparison.Ordinal)
                || name[parentName.Length] is not ('-' or '－' or '—' or '/' or '／' or '_'))
            {
                return name;
            }

            var childName = name[(parentName.Length + 1)..].Trim();
            return childName.Length > 0 ? childName : name;
        }

        /// <summary>科目余额表的行级显示裁剪：级次区间、编码区间、余额为 0、无发生额且余额为 0。</summary>
        private static bool PassesDisplayFilters(TrialBalanceRowDto row, LedgerQueryOptions options)
        {
            var level = row.Level;
            if (options.MinLevel is { } min && level < min)
            {
                return false;
            }

            if (options.MaxLevel is { } max && level > max)
            {
                return false;
            }

            var code = row.Code ?? "";
            if (!string.IsNullOrWhiteSpace(options.AccountFrom)
                && string.Compare(code, options.AccountFrom, StringComparison.Ordinal) < 0)
            {
                return false;
            }

            var upper = string.IsNullOrWhiteSpace(options.AccountTo) ? "999999" : options.AccountTo;
            if (string.Compare(code, upper, StringComparison.Ordinal) > 0)
            {
                return false;
            }

            var openingNet = row.OpeningDebit - row.OpeningCredit;
            var endingNet = row.EndingDebit - row.EndingCredit;
            var hasQuantity = options.ShowQtyAmount && (row.OpeningQty != 0 || row.EndingQty != 0);
            if (options.HideZeroBalance && openingNet == 0 && endingNet == 0 && !hasQuantity)
            {
                return false;
            }

            if (options.HideNoActivity
                && row.PeriodDebit == 0 && row.PeriodCredit == 0
                && openingNet == 0 && endingNet == 0 && !hasQuantity)
            {
                return false;
            }

            return true;
        }

        /// <summary>把行及其全部祖先标记为保留（已标记过的节点其祖先也已就位，直接截断上溯）。</summary>
        private static void MarkRowWithAncestors(string code, Dictionary<string, TrialBalanceRowDto> rowsByCode, HashSet<string> keep)
        {
            var current = code;
            while (current is not null && rowsByCode.TryGetValue(current, out var row))
            {
                if (!keep.Add(current))
                {
                    break;
                }

                current = row.ParentCode;
            }
        }
    }
}
