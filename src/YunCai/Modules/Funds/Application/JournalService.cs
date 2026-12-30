using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Funds.Domain;
using YunCai.Modules.Vouchers.Domain;

namespace YunCai.Modules.Funds.Application
{
    /// <summary>日记账业务操作中的可预期错误（如账套/科目无效、重复建账），用于向前端返回友好提示。</summary>
    public sealed class JournalException : Exception
    {
        public JournalException(string message) : base(message)
        {
        }
    }

    /// <summary>
    /// 日记账应用服务：面向「日记账管理」页的列表、详情、建账、改账、删除、分录增删改，
    /// 以及由分录生成凭证。所有日记账均归属于指定账套，无法脱离账套独立存在。
    /// </summary>
    public sealed class JournalService
    {
        /// <summary>货币资金末级科目编码前缀（库存现金 1001 / 银行存款 1002 / 其他货币资金 1012）。</summary>
        private static readonly string[] CashCodePrefixes = ["1001", "1002", "1012"];

        private readonly IAccountSetRepository _accountSetRepository;
        private readonly IAccountRepository _accountRepository;
        private readonly IJournalRepository _journalRepository;
        private readonly IVoucherRepository _voucherRepository;
        private readonly IEntryCategoryRepository _categoryRepository;
        private readonly ICurrencyRepository? _currencyRepository;
        private readonly ICurrencyRateRepository? _currencyRateRepository;
        private readonly Vouchers.Domain.IVoucherTemplateRepository? _templateRepository;

        public JournalService(
            IAccountSetRepository accountSetRepository,
            IAccountRepository accountRepository,
            IJournalRepository journalRepository,
            IVoucherRepository voucherRepository,
            IEntryCategoryRepository categoryRepository,
            ICurrencyRepository? currencyRepository = null,
            ICurrencyRateRepository? currencyRateRepository = null,
            Vouchers.Domain.IVoucherTemplateRepository? templateRepository = null)
        {
            _accountSetRepository = accountSetRepository;
            _accountRepository = accountRepository;
            _journalRepository = journalRepository;
            _voucherRepository = voucherRepository;
            _categoryRepository = categoryRepository;
            _currencyRepository = currencyRepository;
            _currencyRateRepository = currencyRateRepository;
            _templateRepository = templateRepository;
        }

        /// <summary>
        /// 外币日记账的凭证换算上下文：币别档案 + 全部币别字典 + 该币别的「期间 → 汇率」表。
        /// 折算按凭证日期所属期间取汇率表值，取不到回落币别档案默认汇率（对齐成熟系统「设置汇率后按汇率生成凭证」）。
        /// </summary>
        internal sealed record JournalForeign(
            AccountSets.Domain.Currency Currency,
            IReadOnlyDictionary<Guid, AccountSets.Domain.Currency> Map,
            IReadOnlyDictionary<int, (decimal Rate, AccountSets.Domain.CurrencyConvertType ConvertType)> PeriodRates)
        {
            /// <summary>按会计期间 yyyyMM 取有效汇率与折算方式；无期间记录时回落币别档案默认。</summary>
            public (decimal Rate, AccountSets.Domain.CurrencyConvertType ConvertType) Effective(int period) =>
                PeriodRates.TryGetValue(period, out var hit) && hit.Rate > 0m ? hit : (Currency.Rate, Currency.ConvertType);
        }

        /// <summary>获取指定账套的全部日记账（含收支合计与期初/期末余额，按名称排列）。</summary>
        public async Task<IReadOnlyList<JournalListItemDto>> ListAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            await EnsureAccountSetExists(accountSetId, cancellationToken);

            var accountsById = await LoadAccountsById(accountSetId, cancellationToken);
            var journals = await _journalRepository.GetAllAsync(accountSetId, cancellationToken);
            return journals
                .Select(j => JournalListItemDto.FromDomain(j, accountsById.GetValueOrDefault(j.AccountId)))
                .ToList();
        }

        /// <summary>获取单本日记账详情（含分录及关联凭证号）；不存在时返回 null。</summary>
        public async Task<JournalDetailDto?> GetAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            var journal = await _journalRepository.GetByIdAsync(accountSetId, id, cancellationToken);
            if (journal is null)
            {
                return null;
            }

            var accountsById = await LoadAccountsById(accountSetId, cancellationToken);
            var vouchersById = await LoadVouchersById(accountSetId, cancellationToken);
            await HealStaleVoucherLinksAsync(journal, vouchersById, cancellationToken);
            return JournalDetailDto.FromDomain(journal, accountsById.GetValueOrDefault(journal.AccountId), vouchersById);
        }

        /// <summary>
        /// 建账：指定科目时校验其为货币资金末级科目且尚未建账；
        /// 省略科目时按类型自动在 1001 / 1002 下创建与账簿同名的明细科目并绑定。
        /// </summary>
        public async Task<JournalDetailDto> CreateAsync(Guid accountSetId, CreateJournalRequest request, CancellationToken cancellationToken = default)
        {
            var accountSet = accountSetId == Guid.Empty
                ? null
                : await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken);
            if (accountSet is null)
            {
                throw new JournalException("指定的账套不存在。");
            }

            if (!Enum.IsDefined(typeof(JournalType), request.Type))
            {
                throw new JournalException("日记账类型无效。");
            }

            if (string.IsNullOrWhiteSpace(request.Name))
            {
                throw new JournalException("账簿名称不能为空。");
            }

            var type = (JournalType)request.Type;

            Account account;
            if (request.AccountId is { } accountId)
            {
                account = await _accountRepository.GetByIdAsync(accountSetId, accountId, cancellationToken)
                          ?? throw new JournalException("指定的会计科目不存在。");

                if (!account.IsLeaf)
                {
                    throw new JournalException($"科目「{account.Code} {account.Name}」不是末级科目，不能建立日记账。");
                }

                if (!CashCodePrefixes.Any(p => account.Code.StartsWith(p, StringComparison.Ordinal)))
                {
                    throw new JournalException("日记账只能对应货币资金科目（库存现金 1001 / 银行存款 1002 / 其他货币资金 1012）。");
                }

                if (await _journalRepository.GetByAccountIdAsync(accountSetId, accountId, cancellationToken) is not null)
                {
                    throw new JournalException($"科目「{account.Code} {account.Name}」已建立日记账，不能重复建账。");
                }
            }
            else
            {
                account = await EnsureMoneyAccountAsync(accountSet, type, request.Name.Trim(), cancellationToken);
            }

            // 账户编码：显式传入则校验唯一性，否则按同类型下一个可用序号生成。
            string code;
            if (!string.IsNullOrWhiteSpace(request.Code))
            {
                code = request.Code.Trim();
                if (await _journalRepository.ExistsByCodeAsync(accountSetId, type, code, null, cancellationToken))
                {
                    throw new JournalException($"账户编码「{code}」已被占用，请换一个。");
                }
            }
            else
            {
                code = await _journalRepository.NextCodeAsync(accountSetId, type, cancellationToken);
            }

            var currency = string.IsNullOrWhiteSpace(request.Currency)
                ? Journal.DefaultCurrency
                : request.Currency.Trim();

            Journal journal;
            try
            {
                journal = Journal.Create(accountSetId, type, request.Name, account.Id, request.OpeningBalance, code, currency);
                journal.SetBankInfo(request.BankName, request.BankAccountNo);
                journal.SetBankCode(request.BankCode);
            }
            catch (ArgumentException ex)
            {
                throw new JournalException(ex.Message);
            }
            catch (InvalidOperationException ex)
            {
                throw new JournalException(ex.Message);
            }

            await _journalRepository.AddAsync(journal, cancellationToken);
            // 与自动创建的明细科目共享同一工作单元，一次提交保证原子性。
            await _journalRepository.SaveChangesAsync(cancellationToken);

            return await BuildDetail(accountSetId, journal, cancellationToken);
        }

        /// <summary>
        /// 确保账簿对应的货币资金明细科目存在：同名且未建账的明细科目直接复用；
        /// 否则按编码方案在上级科目（现金 1001 / 银行存款 1002）下顺序取号新建明细科目。
        /// </summary>
        private async Task<Account> EnsureMoneyAccountAsync(AccountSet accountSet, JournalType type, string name, CancellationToken cancellationToken)
        {
            var parentCode = type == JournalType.Cash ? "1001" : "1002";
            var parent = await _accountRepository.GetByCodeAsync(accountSet.Id, parentCode, cancellationToken)
                         ?? throw new JournalException($"账套中不存在科目「{parentCode}」，无法自动创建明细科目，请先在科目管理中补建。");

            var siblings = await _accountRepository.GetChildrenAsync(accountSet.Id, parent.Id, cancellationToken);

            // 同名明细科目：未建账则复用，已建账则视为重复账户。
            var sameName = siblings.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.Ordinal));
            if (sameName is not null)
            {
                if (!sameName.IsLeaf)
                {
                    throw new JournalException($"科目「{sameName.Code} {sameName.Name}」不是末级科目，不能建立日记账。");
                }

                if (await _journalRepository.GetByAccountIdAsync(accountSet.Id, sameName.Id, cancellationToken) is not null)
                {
                    throw new JournalException($"账户「{name}」已存在（科目 {sameName.Code}），请换一个名称。");
                }

                return sameName;
            }

            // 按编码方案确定明细科目编码长度，并在兄弟科目中顺序取下一个可用号。
            var scheme = AccountSet.ParseCodingScheme(accountSet.AccountCodingScheme);
            var childLevel = parent.Level + 1;
            if (childLevel > scheme.Length)
            {
                throw new JournalException($"科目编码方案「{accountSet.AccountCodingScheme}」不支持在「{parent.Code} {parent.Name}」下创建明细科目。");
            }

            var suffixLength = scheme[childLevel - 1];
            var maxSuffix = siblings
                .Select(a => a.Code.Length > parent.Code.Length && int.TryParse(a.Code[parent.Code.Length..], out var n) ? n : 0)
                .DefaultIfEmpty(0)
                .Max();
            var next = maxSuffix + 1;
            if (next >= Math.Pow(10, suffixLength))
            {
                throw new JournalException($"科目「{parent.Code} {parent.Name}」下的明细科目编号已用尽，无法再创建新账户。");
            }

            var code = parent.Code + next.ToString($"D{suffixLength}");

            Account child;
            try
            {
                child = parent.AddChild(code, name);
            }
            catch (ArgumentException ex)
            {
                throw new JournalException(ex.Message);
            }

            await _accountRepository.AddAsync(child, cancellationToken);
            return child;
        }

        /// <summary>改账：修改账簿名称与期初余额；不存在时返回 null。</summary>
        public async Task<JournalDetailDto?> UpdateAsync(Guid accountSetId, Guid id, UpdateJournalRequest request, CancellationToken cancellationToken = default)
        {
            var journal = await _journalRepository.GetByIdAsync(accountSetId, id, cancellationToken);
            if (journal is null)
            {
                return null;
            }

            try
            {
                journal.ValidateBankConfiguration(request.BankCode ?? journal.BankCode, request.BankName ?? journal.BankName, request.BankAccountNo ?? journal.BankAccountNo);
                journal.Rename(request.Name);

                // 改绑会计科目：仅无流水时允许；新科目须为本账套货币资金末级科目且未被其它账户占用。
                if (request.AccountId is { } newAccountId && newAccountId != journal.AccountId)
                {
                    if (journal.Entries.Count > 0)
                    {
                        throw new JournalException("该账户已有流水，不能更改绑定的会计科目。");
                    }

                    var target = await _accountRepository.GetByIdAsync(accountSetId, newAccountId, cancellationToken)
                                 ?? throw new JournalException("指定的会计科目不存在。");

                    if (!target.IsLeaf)
                    {
                        throw new JournalException($"科目「{target.Code} {target.Name}」不是末级科目，不能绑定日记账。");
                    }

                    if (!CashCodePrefixes.Any(p => target.Code.StartsWith(p, StringComparison.Ordinal)))
                    {
                        throw new JournalException("日记账只能对应货币资金科目（库存现金 1001 / 银行存款 1002 / 其他货币资金 1012）。");
                    }

                    if (await _journalRepository.GetByAccountIdAsync(accountSetId, newAccountId, cancellationToken) is not null)
                    {
                        throw new JournalException($"科目「{target.Code} {target.Name}」已建立日记账，不能重复绑定。");
                    }

                    journal.RebindAccount(newAccountId);
                }

                if (request.Code is { } code)
                {
                    if (await _journalRepository.ExistsByCodeAsync(accountSetId, journal.Type, code, journal.Id, cancellationToken))
                    {
                        throw new JournalException($"账户编码「{code.Trim()}」已被占用，请换一个。");
                    }

                    journal.ChangeCode(code);
                }

                if (request.Currency is { } currency)
                {
                    journal.ChangeCurrency(currency);
                }

                journal.ChangeOpeningBalance(request.OpeningBalance);
                if (request.IsEnabled is { } enabled)
                {
                    journal.SetEnabled(enabled);
                }

                // null = 保持原值；空串 = 清除（SetBankInfo 会把空白规整为 null）。
                if (request.BankCode is not null) journal.SetBankCode(request.BankCode);
                if (request.BankName is not null || request.BankAccountNo is not null)
                {
                    journal.SetBankInfo(
                        request.BankName ?? journal.BankName,
                        request.BankAccountNo ?? journal.BankAccountNo);
                }
            }
            catch (ArgumentException ex)
            {
                throw new JournalException(ex.Message);
            }
            catch (InvalidOperationException ex)
            {
                throw new JournalException(ex.Message);
            }

            await _journalRepository.SaveChangesAsync(cancellationToken);
            return await BuildDetail(accountSetId, journal, cancellationToken);
        }

        /// <summary>启用/停用账户；不存在时返回 null。</summary>
        public async Task<JournalDetailDto?> SetEnabledAsync(Guid accountSetId, Guid id, bool enabled, CancellationToken cancellationToken = default)
        {
            var journal = await _journalRepository.GetByIdAsync(accountSetId, id, cancellationToken);
            if (journal is null)
            {
                return null;
            }

            journal.SetEnabled(enabled);
            await _journalRepository.SaveChangesAsync(cancellationToken);
            return await BuildDetail(accountSetId, journal, cancellationToken);
        }

        /// <summary>删除日记账（含其全部分录）；不存在时返回 false。</summary>
        public async Task<bool> DeleteAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            var journal = await _journalRepository.GetByIdAsync(accountSetId, id, cancellationToken);
            if (journal is null)
            {
                return false;
            }

            _journalRepository.Remove(journal);
            await _journalRepository.SaveChangesAsync(cancellationToken);
            return true;
        }

        /// <summary>新增一笔分录；日记账不存在时返回 null。</summary>
        public async Task<JournalDetailDto?> AddEntryAsync(Guid accountSetId, Guid id, JournalEntryRequest request, CancellationToken cancellationToken = default)
        {
            var journal = await _journalRepository.GetByIdAsync(accountSetId, id, cancellationToken);
            if (journal is null)
            {
                return null;
            }

            EnsureJournalEnabled(journal);

            try
            {
                journal.AddEntry(
                    request.Date,
                    request.Summary,
                    request.Income,
                    request.Expense,
                    request.Category,
                    request.Counterparty,
                    request.Project,
                    request.Department,
                    settlementMethod: request.SettlementMethod,
                    billNo: request.BillNo,
                    remark: request.Remark,
                    source: request.Source ?? "手工登记",
                    transactionNo: request.TransactionNo);
            }
            catch (ArgumentException ex)
            {
                throw new JournalException(ex.Message);
            }

            await _journalRepository.SaveChangesAsync(cancellationToken);
            return await BuildDetail(accountSetId, journal, cancellationToken);
        }

        /// <summary>修改一笔分录；日记账不存在时返回 null。保留分录原有的关联凭证。</summary>
        public async Task<JournalDetailDto?> UpdateEntryAsync(Guid accountSetId, Guid id, Guid entryId, JournalEntryRequest request, CancellationToken cancellationToken = default)
        {
            var journal = await _journalRepository.GetByIdAsync(accountSetId, id, cancellationToken);
            if (journal is null)
            {
                return null;
            }

            var existing = journal.Entries.FirstOrDefault(e => e.Id == entryId)
                           ?? throw new JournalException("日记账分录不存在。");

            try
            {
                journal.UpdateEntry(entryId, request.Date, request.Summary, request.Income, request.Expense, request.Category, request.Counterparty, request.Project, request.Department, existing.VoucherId);
                // 附加字段：请求未带时保持原值；显式传空字符串表示清空。
                journal.SetEntryExtras(
                    entryId,
                    request.SettlementMethod ?? existing.SettlementMethod,
                    request.BillNo ?? existing.BillNo,
                    request.Remark ?? existing.Remark,
                    request.Source ?? existing.Source ?? "手工登记",
                    request.TransactionNo ?? existing.TransactionNo);
            }
            catch (ArgumentException ex)
            {
                throw new JournalException(ex.Message);
            }
            catch (InvalidOperationException ex)
            {
                throw new JournalException(ex.Message);
            }

            await _journalRepository.SaveChangesAsync(cancellationToken);
            return await BuildDetail(accountSetId, journal, cancellationToken);
        }

        /// <summary>
        /// 分录批量操作：批量删除 / 批量修改摘要 / 指定收支类别 / 指定往来单位 / 指定项目 / 指定部门 / 删除关联凭证。
        /// 返回受影响条数；日记账不存在时返回 null。
        /// </summary>
        public async Task<int?> BulkEntriesAsync(Guid accountSetId, Guid id, BulkJournalEntryRequest request, CancellationToken cancellationToken = default)
        {
            var journal = await _journalRepository.GetByIdAsync(accountSetId, id, cancellationToken);
            if (journal is null)
            {
                return null;
            }

            var action = (request.Action ?? string.Empty).Trim().ToLowerInvariant();
            var ids = request.EntryIds.Distinct().ToArray();
            if (ids.Length == 0)
            {
                throw new JournalException("请先勾选要操作的流水。");
            }

            int affected;
            switch (action)
            {
                case "delete":
                    affected = journal.RemoveEntries(ids);
                    break;
                case "summary":
                    if (string.IsNullOrWhiteSpace(request.Summary))
                    {
                        throw new JournalException("摘要不能为空。");
                    }

                    affected = journal.PatchEntries(ids, summary: request.Summary);
                    break;
                case "category":
                    affected = journal.PatchEntries(ids, category: request.Category ?? string.Empty);
                    break;
                case "counterparty":
                    affected = journal.PatchEntries(ids, counterparty: request.Counterparty ?? string.Empty);
                    break;
                case "project":
                    affected = journal.PatchEntries(ids, project: request.Project ?? string.Empty);
                    break;
                case "department":
                    affected = journal.PatchEntries(ids, department: request.Department ?? string.Empty);
                    break;
                case "unlink-voucher":
                    affected = journal.PatchEntries(ids, clearVoucher: true);
                    break;
                case "link-voucher":
                    if (request.VoucherId is not { } voucherId)
                    {
                        throw new JournalException("请选择要关联的凭证。");
                    }

                    affected = journal.PatchEntries(ids, voucherId: voucherId);
                    break;
                default:
                    throw new JournalException($"不支持的批量操作：{request.Action}。");
            }

            await _journalRepository.SaveChangesAsync(cancellationToken);
            return affected;
        }

        /// <summary>删除一笔分录；日记账不存在时返回 null。</summary>
        public async Task<JournalDetailDto?> RemoveEntryAsync(Guid accountSetId, Guid id, Guid entryId, CancellationToken cancellationToken = default)
        {
            var journal = await _journalRepository.GetByIdAsync(accountSetId, id, cancellationToken);
            if (journal is null)
            {
                return null;
            }

            journal.RemoveEntry(entryId);
            await _journalRepository.SaveChangesAsync(cancellationToken);
            return await BuildDetail(accountSetId, journal, cancellationToken);
        }

        /// <summary>
        /// 由指定分录生成一张凭证：收入按「借 货币资金 / 贷 对方科目」、支出按「借 对方科目 / 贷 货币资金」
        /// 组装一借一贷分录，保存后回写分录的关联凭证。返回生成的凭证标识。
        /// </summary>
        public Task<Guid> GenerateVoucherAsync(Guid accountSetId, Guid id, Guid entryId, string preparer, GenerateVoucherRequest request, CancellationToken cancellationToken = default) =>
            _journalRepository.ExecuteVoucherGenerationAsync(
                () => GenerateSingleAsync(accountSetId, id, entryId, preparer, request, cancellationToken), cancellationToken);

        private async Task<Guid> GenerateSingleAsync(Guid accountSetId, Guid id, Guid entryId, string preparer, GenerateVoucherRequest request, CancellationToken cancellationToken)
        {
            var journal = await _journalRepository.GetByIdAsync(accountSetId, id, cancellationToken)
                          ?? throw new JournalException("指定的日记账不存在。");

            var entry = journal.Entries.FirstOrDefault(e => e.Id == entryId)
                        ?? throw new JournalException("日记账分录不存在。");

            if (await HasActiveVoucherAsync(accountSetId, entry, cancellationToken))
            {
                throw new JournalException("该分录已生成凭证，请勿重复生成。");
            }

            var accountSet = await GetVoucherAccountSetAsync(accountSetId, cancellationToken);
            ValidateVoucherEntry(accountSet, entry, "该分录");

            // 外币判断要看科目已启用的币别（Currencies 导航），必须用带设置的加载，否则外币日记账出票会误判「未启用外币核算」。
            var moneyAccount = await _accountRepository.GetByIdWithSettingsAsync(accountSetId, journal.AccountId, cancellationToken)
                               ?? throw new JournalException("日记账对应的货币资金科目不存在。");

            var counter = await _accountRepository.GetByIdWithSettingsAsync(accountSetId, request.CounterAccountId, cancellationToken)
                          ?? throw new JournalException("指定的对方科目不存在。");

            if (counter.Id == moneyAccount.Id)
            {
                throw new JournalException("对方科目不能与日记账的货币资金科目相同。");
            }

            if (!counter.IsLeaf)
            {
                throw new JournalException($"对方科目「{counter.Code} {counter.Name}」不是末级科目，不能用于记账。");
            }

            if (!counter.IsEnabled)
            {
                throw new JournalException($"对方科目「{counter.Code} {counter.Name}」已停用，不能用于记账。");
            }

            var word = ResolveVoucherWord(accountSet, [entry], request.Word);

            try
            {
                accountSet.GuardVoucherBookable(word, entry.Date);
            }
            catch (InvalidOperationException ex)
            {
                throw new JournalException(ex.Message);
            }

            var number = await _voucherRepository.GetMaxNumberAsync(accountSetId, word, cancellationToken) + 1;

            var foreign = await ResolveForeignAsync(accountSet, journal, moneyAccount, cancellationToken);
            var entryPeriod = entry.Date.Year * 100 + entry.Date.Month;

            Voucher voucher;
            try
            {
                voucher = Voucher.Create(accountSetId, word, number, entry.Date, preparer);

                if (entry.Income > 0m)
                {
                    // 收入：借 货币资金 / 贷 对方科目。外币账簿按「原币 × 期间汇率」折算，货币资金分录挂外币信息；
                    // 对方科目若同为该币别的外币科目，也挂原币，两侧本位币与原币都平衡。
                    var local = ToLocalAmount(foreign, entryPeriod, moneyAccount, entry.Income);
                    voucher.AddEntry(entry.Summary, moneyAccount.Id, local, 0m,
                        foreign: ForeignOf(foreign, entryPeriod, entry.Income));
                    voucher.AddEntry(entry.Summary, counter.Id, 0m, local,
                        foreign: CounterCarriesForeign(foreign, counter) ? ForeignOf(foreign, entryPeriod, entry.Income) : null);
                }
                else
                {
                    // 支出：借 对方科目 / 贷 货币资金。
                    var local = ToLocalAmount(foreign, entryPeriod, moneyAccount, entry.Expense);
                    voucher.AddEntry(entry.Summary, counter.Id, local, 0m,
                        foreign: CounterCarriesForeign(foreign, counter) ? ForeignOf(foreign, entryPeriod, entry.Expense) : null);
                    voucher.AddEntry(entry.Summary, moneyAccount.Id, 0m, local,
                        foreign: ForeignOf(foreign, entryPeriod, entry.Expense));
                }

                voucher.Post();
            }
            catch (ArgumentException ex)
            {
                throw new JournalException(ex.Message);
            }
            catch (InvalidOperationException ex)
            {
                throw new JournalException(ex.Message);
            }

            await _voucherRepository.AddAsync(voucher, cancellationToken);
            journal.PatchEntries([entry.Id], voucherId: voucher.Id);
            await _journalRepository.SaveChangesAsync(cancellationToken);

            return voucher.Id;
        }

        public async Task<JournalVoucherPreviewDto> PreviewVouchersAsync(
            Guid accountSetId, Guid id, IReadOnlyList<Guid> entryIds, CancellationToken cancellationToken = default)
        {
            var journal = await _journalRepository.GetByIdAsync(accountSetId, id, cancellationToken)
                          ?? throw new JournalException("指定的日记账不存在。");
            var accountSet = await GetVoucherAccountSetAsync(accountSetId, cancellationToken);
            var selected = await SelectVoucherEntriesAsync(accountSet, journal, entryIds, cancellationToken);
            var accounts = await LoadVoucherAccountsAsync(accountSetId, withSettings: true, cancellationToken);
            var moneyAccount = GetVoucherMoneyAccount(journal, accounts);
            var previewForeign = await ResolveForeignAsync(accountSet, journal, moneyAccount, cancellationToken);
            EnsureMoneyAccountAccounting(moneyAccount, previewForeign);
            var suggestions = await BuildSmartSuggestionsAsync(accountSet, journal, selected, accounts, cancellationToken);
            var options = accounts.Values.Where(a => a.Id != moneyAccount.Id && JournalVoucherPlanner.CanUseAsCounter(a, previewForeign?.Currency.Id))
                .Select(a => new JournalVoucherAccountDto(a.Id, a.Code, a.Name)).ToList();
            return new(JournalVoucherPlanner.Token(journal, moneyAccount, suggestions), suggestions.Select(s => s.ToDto()).ToList(), options);
        }

        /// <summary>
        /// 由多笔流水批量生成凭证：按合并方式分组（全部 / 日期 / 收支类别 / 收支方向），
        /// 同一张凭证内相同科目与方向的行自动汇总。智能模式会校验已确认的科目预览。
        /// </summary>
        public Task<GenerateVouchersBatchResultDto> GenerateVouchersBatchAsync(
            Guid accountSetId, Guid id, string preparer, GenerateVouchersBatchRequest request, CancellationToken cancellationToken = default) =>
            _journalRepository.ExecuteVoucherGenerationAsync(
                () => GenerateBatchAsync(accountSetId, id, preparer, request, cancellationToken), cancellationToken);

        private async Task<GenerateVouchersBatchResultDto> GenerateBatchAsync(
            Guid accountSetId, Guid id, string preparer, GenerateVouchersBatchRequest request, CancellationToken cancellationToken)
        {
            var journal = await _journalRepository.GetByIdAsync(accountSetId, id, cancellationToken)
                          ?? throw new JournalException("指定的日记账不存在。");
            var accountSet = await GetVoucherAccountSetAsync(accountSetId, cancellationToken);
            var selected = await SelectVoucherEntriesAsync(accountSet, journal, request.EntryIds, cancellationToken);

            var smart = request.PreviewToken is not null;
            if (request.MergeBy < 1 || request.MergeBy > (smart ? 5 : 4))
            {
                throw new JournalException("合并方式不合法。");
            }

            var uniformCounter = request.CounterAccountId is { } uid && uid != Guid.Empty ? uid : (Guid?)null;
            if (request.CounterAccountOverrides is { Count: > 0 } && (!smart || uniformCounter is not null))
            {
                throw new JournalException("逐笔指定科目需要使用智能预览，且不能同时指定统一科目。");
            }

            // 外币判断需要科目已启用币别（Currencies），统一按带设置加载，避免外币日记账在「统一对方科目」模式下误判。
            var accounts = await LoadVoucherAccountsAsync(accountSetId, true, cancellationToken);
            var moneyAccount = GetVoucherMoneyAccount(journal, accounts);
            // 日记账金额始终按账簿币种登记；外币账簿生成凭证时按「原币 × 汇率」折算为本位币并挂外币信息。
            var foreign = await ResolveForeignAsync(accountSet, journal, moneyAccount, cancellationToken);
            EnsureMoneyAccountAccounting(moneyAccount, foreign);
            var plan = smart
                ? await ResolveSmartAccountsAsync(accountSet, journal, selected, accounts, moneyAccount, request, cancellationToken)
                : await ResolveBatchAccountsAsync(accountSetId, selected, accounts, moneyAccount, uniformCounter, cancellationToken);

            // 不跨会计期间合并，以免其他月份的流水被记入同一个月。
            var groups = selected.GroupBy(e => e.Date.Year * 100 + e.Date.Month).OrderBy(group => group.Key)
                .SelectMany(period => request.MergeBy switch
            {
                2 => period.GroupBy(e => e.Date).OrderBy(g => g.Key).Select(g => g.ToList()),
                3 => period.GroupBy(e => e.Category, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => g.ToList()),
                4 => period.GroupBy(e => e.Income > 0m ? 0 : 1).OrderBy(g => g.Key).Select(g => g.ToList()),
                5 => period.Select(e => new List<JournalEntry> { e }),
                _ => [period.ToList()],
            });

            // 凭证字按每张凭证的流水方向逐张推导（收入→收、支出→付），账套未维护对应收付字时回落「记」/列表首字。
            // 编号按凭证字分别取号，避免不同凭证字共用一个序号。
            var nextNumbers = new Dictionary<string, int>(StringComparer.Ordinal);
            var created = new List<(Voucher Voucher, List<JournalEntry> Entries)>();
            foreach (var group in groups)
            {
                var word = ResolveVoucherWord(accountSet, group, request.Word);
                try
                {
                    accountSet.GuardVoucherBookable(word, group[0].Date);
                }
                catch (InvalidOperationException ex)
                {
                    throw new JournalException(ex.Message);
                }

                if (!nextNumbers.TryGetValue(word, out var number))
                {
                    number = await _voucherRepository.GetMaxNumberAsync(accountSetId, word, cancellationToken) + 1;
                }
                nextNumbers[word] = number + 1;

                var voucher = BuildBatchVoucher(accountSetId, word, number, preparer, moneyAccount, group, plan, accounts, foreign);
                created.Add((voucher, group));
            }

            foreach (var (voucher, entries) in created)
            {
                await _voucherRepository.AddAsync(voucher, cancellationToken);
                journal.PatchEntries(entries.Select(e => e.Id).ToHashSet(), voucherId: voucher.Id);
            }

            await _journalRepository.SaveChangesAsync(cancellationToken);

            return new GenerateVouchersBatchResultDto
            {
                EntryCount = selected.Count,
                Vouchers = created
                    .Select(x => new BatchVoucherRefDto
                    {
                        Id = x.Voucher.Id,
                        Label = $"{x.Voucher.Word}-{x.Voucher.Number}",
                        EntryCount = x.Entries.Count,
                    })
                    .ToList(),
            };
        }

        private async Task<AccountSet> GetVoucherAccountSetAsync(Guid accountSetId, CancellationToken cancellationToken) =>
            await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken)
            ?? throw new JournalException("指定的账套不存在。");

        /// <summary>
        /// 推导凭证字：调用方显式指定时优先采用。否则按账套凭证字体系——
        /// 含「记」字（通用记账凭证体系）时统一用「记」，保持既有口径；
        /// 不含「记」字（收付转体系）时按流水方向取「收／付」，混合收支或列表未含对应字时回落列表首字。
        /// 如此既兼容「记」字账套，又修复「转付收」账套出票时报「凭证字『记』不在列表」的问题。
        /// </summary>
        private static string ResolveVoucherWord(AccountSet accountSet, IReadOnlyList<JournalEntry> group, string? explicitWord)
        {
            if (!string.IsNullOrWhiteSpace(explicitWord))
            {
                return explicitWord.Trim();
            }

            var allowed = accountSet.VoucherWordList();
            if (allowed.Count == 0 || allowed.Contains("记"))
            {
                return "记";
            }

            var hasIncome = group.Any(e => e.Income > 0m);
            var hasExpense = group.Any(e => e.Expense > 0m);
            var preferred = hasIncome && !hasExpense ? "收" : hasExpense && !hasIncome ? "付" : null;
            return preferred is not null && allowed.Contains(preferred) ? preferred : allowed[0];
        }

        /// <summary>
        /// 解析日记账的外币换算上下文：账簿币别即本位币时返回 null；
        /// 否则按名称或代码在币别档案中唯一匹配，并要求货币资金科目已启用该币别的外币核算。
        /// 日记账金额始终按账簿币种登记，凭证在保存时按「原币 × 汇率」折算为本位币。
        /// </summary>
        private async Task<JournalForeign?> ResolveForeignAsync(
            AccountSet accountSet, Journal journal, Account moneyAccount, CancellationToken cancellationToken)
        {
            static string Normalize(string? value) => (value ?? string.Empty).Trim().ToUpperInvariant();
            if (Normalize(journal.Currency) == Normalize(accountSet.BaseCurrency))
            {
                return null;
            }

            var currencies = _currencyRepository is null
                ? []
                : await _currencyRepository.GetAllAsync(accountSet.Id, cancellationToken);
            var map = currencies.ToDictionary(c => c.Id);
            var matches = currencies
                .Where(c => !c.IsBase
                    && (Normalize(c.Code) == Normalize(journal.Currency) || Normalize(c.Name) == Normalize(journal.Currency)))
                .ToList();
            if (matches.Count != 1)
            {
                throw new JournalException($"账户币别「{journal.Currency}」未在币别档案中唯一匹配，请检查币别设置。");
            }

            var currency = matches[0];
            if (!moneyAccount.IsForeignCurrencyAccounted || !moneyAccount.Currencies.Any(c => c.CurrencyId == currency.Id))
            {
                throw new JournalException(
                    $"货币资金科目「{moneyAccount.Code} {moneyAccount.Name}」未启用「{journal.Currency}」外币核算，请先在科目设置中开启。");
            }

            // 载入该币别的期间汇率表；仓储缺失或无记录时为空字典，折算自动回落币别档案默认汇率。
            IReadOnlyDictionary<int, (decimal Rate, CurrencyConvertType ConvertType)> periodRates =
                _currencyRateRepository is null
                    ? new Dictionary<int, (decimal, CurrencyConvertType)>()
                    : (await _currencyRateRepository.GetByCurrencyAsync(accountSet.Id, currency.Id, cancellationToken))
                        .GroupBy(r => r.Period)
                        .ToDictionary(g => g.Key, g => (g.First().Rate, g.First().ConvertType));

            return new JournalForeign(currency, map, periodRates);
        }

        /// <summary>外币上下文下的原币 → 本位币折算（按凭证期间取汇率，逐笔四舍五入到分）。</summary>
        private static decimal ToLocalAmount(JournalForeign? foreign, int period, Account moneyAccount, decimal foreignAmount) =>
            foreign is null
                ? foreignAmount
                : new ForeignMoney(foreign.Currency.Id, foreignAmount, foreign.Effective(period).Rate, (int)foreign.Effective(period).ConvertType)
                    .ToLocal(moneyAccount, foreign.Map);

        /// <summary>货币资金分录的外币信息（原币金额 + 按期间取用的汇率）；非外币账簿返回 null。</summary>
        private static ForeignMoney? ForeignOf(JournalForeign? foreign, int period, decimal foreignAmount) =>
            foreign is null
                ? null
                : new ForeignMoney(foreign.Currency.Id, foreignAmount, foreign.Effective(period).Rate, (int)foreign.Effective(period).ConvertType);

        /// <summary>
        /// 外币账簿下，某对方科目是否应挂外币信息：仅当该科目已启用与日记账相同的币别时为真。
        /// 满足时对方行与货币资金行同挂「原币 × 汇率」，两侧原币与本位币都平衡（对齐主流代账软件双币出票）。
        /// </summary>
        private static bool CounterCarriesForeign(JournalForeign? foreign, Account counter) =>
            foreign is not null && counter.IsForeignCurrencyAccounted
            && counter.Currencies.Any(c => c.CurrencyId == foreign.Currency.Id);

        private async Task<bool> HasActiveVoucherAsync(Guid accountSetId, JournalEntry entry, CancellationToken cancellationToken) =>
            entry.VoucherId is { } voucherId
            && await _voucherRepository.GetByIdAsync(accountSetId, voucherId, cancellationToken) is { DeletedAt: null };

        private async Task<IReadOnlyList<JournalEntry>> SelectVoucherEntriesAsync(
            AccountSet accountSet, Journal journal, IReadOnlyList<Guid>? entryIds, CancellationToken cancellationToken)
        {
            if (entryIds is null || entryIds.Count == 0)
            {
                throw new JournalException("请先勾选要生成凭证的流水。");
            }

            var entriesById = journal.Entries.ToDictionary(e => e.Id);
            var selected = new List<JournalEntry>();
            foreach (var id in entryIds.Distinct())
            {
                if (!entriesById.TryGetValue(id, out var entry))
                {
                    throw new JournalException("存在无效的流水记录，请刷新后重试。");
                }

                if (await HasActiveVoucherAsync(accountSet.Id, entry, cancellationToken))
                {
                    throw new JournalException($"第 {entry.Sequence} 笔流水已生成凭证，请勿重复生成。");
                }

                ValidateVoucherEntry(accountSet, entry, $"第 {entry.Sequence} 笔流水");
                selected.Add(entry);
            }

            return selected.OrderBy(e => e.Sequence).ToList();
        }

        private static void ValidateVoucherEntry(AccountSet accountSet, JournalEntry entry, string label)
        {
            if (entry.Income == 0m && entry.Expense == 0m)
            {
                throw new JournalException($"{label}收支金额为零，无法生成凭证。");
            }

            if (entry.Income > 0m && entry.Expense > 0m)
            {
                throw new JournalException($"{label}同时有收入与支出，无法生成凭证。");
            }

            if (entry.Source == TransferService.TransferCategory)
            {
                throw new JournalException($"{label}来自内部转账，请在「内部转账」中生成凭证。");
            }

            if (accountSet.IsDateClosed(entry.Date))
            {
                throw new JournalException($"{label}所属的 {entry.Date:yyyy-MM} 期间已结账，无法生成凭证。");
            }
        }

        private async Task<IReadOnlyDictionary<Guid, Account>> LoadVoucherAccountsAsync(
            Guid accountSetId, bool withSettings, CancellationToken cancellationToken) =>
            withSettings
                ? (await _accountRepository.GetAllWithSettingsAsync(accountSetId, cancellationToken)).ToDictionary(a => a.Id)
                : await LoadAccountsById(accountSetId, cancellationToken);

        private static Account GetVoucherMoneyAccount(Journal journal, IReadOnlyDictionary<Guid, Account> accounts)
        {
            var account = accounts.GetValueOrDefault(journal.AccountId)
                          ?? throw new JournalException("日记账对应的货币资金科目不存在。");
            if (!account.IsLeaf || !account.IsEnabled)
            {
                throw new JournalException($"货币资金科目「{account.Code} {account.Name}」必须是已启用的末级科目。");
            }

            return account;
        }

        /// <summary>
        /// 校验货币资金科目的核算方式与本账簿匹配：外币账簿要求科目已启用对应币别的外币核算；
        /// 本位币账簿要求科目为普通科目（不含外币、数量或辅助核算），否则引导到凭证录入。
        /// </summary>
        private static void EnsureMoneyAccountAccounting(Account moneyAccount, JournalForeign? foreign)
        {
            if (foreign is null && !JournalVoucherPlanner.CanUse(moneyAccount))
            {
                throw new JournalException("资金科目需要外币、数量或辅助核算，请在凭证录入中补齐核算信息。");
            }
        }

        private async Task<IReadOnlyList<JournalVoucherPlanner.Suggestion>> BuildSmartSuggestionsAsync(
            AccountSet accountSet, Journal journal, IReadOnlyList<JournalEntry> selected,
            IReadOnlyDictionary<Guid, Account> accounts, CancellationToken cancellationToken)
        {
            var categories = await _categoryRepository.GetAllAsync(accountSet.Id, cancellationToken);
            var templates = _templateRepository is null
                ? []
                : await _templateRepository.GetAllAsync(accountSet.Id, cancellationToken);
            return await JournalVoucherPlanner.BuildAsync(accountSet, journal, selected, accounts, categories, templates, _voucherRepository, cancellationToken);
        }

        /// <summary>批量出票的科目方案：每笔的单一对方科目、命中模板（用于多行按比例拆分）、被人工/统一改选覆盖的笔。</summary>
        private sealed record VoucherPlan(
            Dictionary<Guid, Guid> CounterByEntry,
            Dictionary<Guid, VoucherTemplate> TemplateByEntry,
            HashSet<Guid> Overridden);

        private async Task<VoucherPlan> ResolveSmartAccountsAsync(
            AccountSet accountSet, Journal journal, IReadOnlyList<JournalEntry> selected,
            IReadOnlyDictionary<Guid, Account> accounts, Account moneyAccount,
            GenerateVouchersBatchRequest request, CancellationToken cancellationToken)
        {
            var suggestions = await BuildSmartSuggestionsAsync(accountSet, journal, selected, accounts, cancellationToken);
            if (request.PreviewToken != JournalVoucherPlanner.Token(journal, moneyAccount, suggestions))
            {
                throw new JournalException("流水或科目建议已变化，请重新预览后确认。");
            }

            var journalCurrencyId = (await ResolveForeignAsync(accountSet, journal, moneyAccount, cancellationToken))?.Currency.Id;

            var selectedIds = selected.Select(e => e.Id).ToHashSet();
            var overrides = new Dictionary<Guid, Guid>();
            foreach (var item in request.CounterAccountOverrides ?? [])
            {
                if (item is null || item.AccountId == Guid.Empty || !selectedIds.Contains(item.EntryId)
                    || !overrides.TryAdd(item.EntryId, item.AccountId))
                {
                    throw new JournalException("存在无效的逐笔科目选择，请重新预览。");
                }
            }

            var resolved = new Dictionary<Guid, Account>();
            var templateByEntry = new Dictionary<Guid, VoucherTemplate>();
            var overridden = new HashSet<Guid>();
            var missing = new List<JournalEntry>();
            foreach (var suggestion in suggestions)
            {
                var entryId = suggestion.Entry.Id;
                var overrideId = request.CounterAccountId is { } uniform && uniform != Guid.Empty
                    ? uniform : overrides.GetValueOrDefault(entryId);
                if (overrideId != Guid.Empty)
                {
                    var account = ValidateCounterAccount(accounts, moneyAccount, overrideId);
                    if (!JournalVoucherPlanner.CanUseAsCounter(account, journalCurrencyId))
                    {
                        throw new JournalException($"对方科目「{account.Code} {account.Name}」需要数量或辅助核算，或不是本账簿币别的外币科目，请改选科目。");
                    }
                    resolved.Add(entryId, account);
                    // 人工 / 统一改选覆盖模板：该笔按单一对方科目出票，不再走模板多行拆分。
                    overridden.Add(entryId);
                }
                else if (suggestion.Account is { } account)
                {
                    resolved.Add(entryId, account);
                    if (suggestion.Template is { } tpl)
                    {
                        templateByEntry[entryId] = tpl;
                    }
                }
                else if (suggestion.NewAccount is null)
                {
                    missing.Add(suggestion.Entry);
                }
            }

            RejectMissingAccounts(missing);
            var accountsToCreate = suggestions.Where(s => !resolved.ContainsKey(s.Entry.Id)).ToList();
            var parentIds = accountsToCreate.Select(s => s.NewAccount!.Parent.Id).ToHashSet();
            if (resolved.Values.FirstOrDefault(a => parentIds.Contains(a.Id)) is { } parent)
            {
                throw new JournalException($"科目「{parent.Code} {parent.Name}」将在本次生成中增设下级，请为使用该科目的流水改选末级科目。");
            }

            var created = new Dictionary<string, Account>(StringComparer.Ordinal);
            foreach (var suggestion in accountsToCreate)
            {
                var proposal = suggestion.NewAccount!;
                if (!created.TryGetValue(proposal.Code, out var account))
                {
                    account = proposal.Parent.AddChild(proposal.Code, proposal.Name);
                    created.Add(proposal.Code, account);
                    await _accountRepository.AddAsync(account, cancellationToken);
                }
                resolved.Add(suggestion.Entry.Id, account);
            }

            return new VoucherPlan(
                resolved.ToDictionary(pair => pair.Key, pair => pair.Value.Id),
                templateByEntry,
                overridden);
        }

        private async Task<VoucherPlan> ResolveBatchAccountsAsync(
            Guid accountSetId, IReadOnlyList<JournalEntry> entries, IReadOnlyDictionary<Guid, Account> accounts,
            Account moneyAccount, Guid? uniformCounter, CancellationToken cancellationToken)
        {
            if (uniformCounter is { } uniform)
            {
                ValidateCounterAccount(accounts, moneyAccount, uniform);
                return new VoucherPlan(
                    entries.ToDictionary(e => e.Id, _ => uniform),
                    [],
                    entries.Select(e => e.Id).ToHashSet());
            }

            var categories = await _categoryRepository.GetAllAsync(accountSetId, cancellationToken);
            var templates = _templateRepository is null
                ? []
                : await _templateRepository.GetAllAsync(accountSetId, cancellationToken);
            var result = new Dictionary<Guid, Guid>();
            var templateByEntry = new Dictionary<Guid, VoucherTemplate>();
            var missing = new List<JournalEntry>();
            foreach (var entry in entries)
            {
                // 优先按「摘要 + 备注」命中统一凭证模板（与智能试算同口径），其次回落收支类别默认对方科目。
                var matched = JournalVoucherPlanner.MatchTemplateForEntry(entry, templates);
                var candidate = matched?.JournalCounterAccountId(moneyAccount.Id) ?? ResolveCategorySubject(categories, entry);
                if (candidate is { } subject && accounts.ContainsKey(subject))
                {
                    result.Add(entry.Id, ValidateCounterAccount(accounts, moneyAccount, subject).Id);
                    if (matched is { } tpl)
                    {
                        templateByEntry[entry.Id] = tpl;
                    }
                }
                else
                {
                    missing.Add(entry);
                }
            }
            RejectMissingAccounts(missing);
            return new VoucherPlan(result, templateByEntry, []);
        }

        private static void RejectMissingAccounts(IReadOnlyList<JournalEntry> missing)
        {
            if (missing.Count > 0)
            {
                var detail = string.Join("、", missing.Take(5).Select(e => $"第 {e.Sequence} 笔（{e.Summary}）"))
                    + (missing.Count > 5 ? $" 等 {missing.Count} 笔" : string.Empty);
                throw new JournalException($"以下流水未能确定对方科目，请选择科目或在「收支类别」中配置默认对方科目：{detail}");
            }
        }

        private static Account ValidateCounterAccount(IReadOnlyDictionary<Guid, Account> accountsById, Account moneyAccount, Guid accountId)
        {
            if (!accountsById.TryGetValue(accountId, out var account))
            {
                throw new JournalException("统一对方科目不存在。");
            }

            if (!account.IsLeaf)
            {
                throw new JournalException($"对方科目「{account.Code} {account.Name}」不是末级科目，不能用于记账。");
            }

            if (!account.IsEnabled)
            {
                throw new JournalException($"对方科目「{account.Code} {account.Name}」已停用，不能用于记账。");
            }

            if (account.Id == moneyAccount.Id)
            {
                throw new JournalException("对方科目不能与日记账的货币资金科目相同。");
            }

            return account;
        }

        /// <summary>按流水的收支类别（名称 + 方向）查找「默认对方科目」。</summary>
        private static Guid? ResolveCategorySubject(IReadOnlyList<EntryCategory> categories, JournalEntry entry)
        {
            if (string.IsNullOrWhiteSpace(entry.Category))
            {
                return null;
            }

            var expectedType = entry.Income > 0m ? EntryCategoryType.Income : EntryCategoryType.Expense;
            var matched = categories.FirstOrDefault(c =>
                c.Type == expectedType && string.Equals(c.Name, entry.Category, StringComparison.Ordinal));
            return matched?.VoucherSubjectId;
        }

        /// <summary>
        /// 把一组流水组装为一张凭证：收入 借货币/贷对方、支出 借对方/贷货币；
        /// 相同（科目, 方向）的行汇总为一行，摘要取首笔、多笔时追加「等 N 笔」。
        /// 外币账簿（<paramref name="foreign"/> 非空）的货币资金行按「原币 × 汇率」折算为本位币并挂外币信息，
        /// 对方科目行始终按本位币金额记账，保证凭证借贷平衡。
        /// </summary>
        private static Voucher BuildBatchVoucher(
            Guid accountSetId,
            string word,
            int number,
            string preparer,
            Account moneyAccount,
            IReadOnlyList<JournalEntry> entries,
            VoucherPlan plan,
            IReadOnlyDictionary<Guid, Account> accountsById,
            JournalForeign? foreign = null)
        {
            var date = entries.Min(e => e.Date);
            var period = date.Year * 100 + date.Month;
            Voucher voucher;
            try
            {
                voucher = Voucher.Create(accountSetId, word, number, date, preparer);
            }
            catch (ArgumentException ex)
            {
                throw new JournalException(ex.Message);
            }

            var lines = new Dictionary<(Guid AccountId, bool IsDebit), (decimal Amount, decimal ForeignAmount, List<string> Summaries)>();
            void Accumulate(Guid accountId, bool isDebit, decimal amount, string summary, bool carriesForeign)
            {
                var key = (accountId, isDebit);
                var current = lines.GetValueOrDefault(key);
                var summaries = current.Summaries ?? [];
                summaries.Add(summary);
                lines[key] = (
                    current.Amount + ToLocalAmount(foreign, period, moneyAccount, amount),
                    current.ForeignAmount + (carriesForeign && foreign is not null ? amount : 0m),
                    summaries);
            }

            foreach (var entry in entries)
            {
                var isIncome = entry.Income > 0m;
                var baseAmount = isIncome ? entry.Income : entry.Expense;

                // 命中模板且模板有多个非货币资金行（且未被人工 / 统一改选覆盖）→ 按取值比例拆成多行；
                // 货币资金那一侧始终由流水金额全额承接，其余行按各自比例分摊到对方科目。
                if (!plan.Overridden.Contains(entry.Id)
                    && plan.TemplateByEntry.TryGetValue(entry.Id, out var template)
                    && template.JournalSplitLines(moneyAccount.Id) is { Count: >= 2 } splitLines)
                {
                    // 与发票同一口径：拆分比例合计须恰为 100%，否则视为模板配置错误、拒绝出票，绝不按相对权重静默归一。
                    if (template.ValidateJournalSplit(moneyAccount.Id) is { } splitError)
                    {
                        throw new JournalException(splitError);
                    }

                    Accumulate(moneyAccount.Id, isIncome, baseAmount, entry.Summary, foreign is not null);
                    // 以分为单位、最大余数法把整笔流水金额按各行比例分摊：各行合计恰等于流水金额，
                    // 与货币资金侧全额对齐，杜绝逐行四舍五入导致的尾差不平；每行与原始金额同号，正数支出不产出负数分录。
                    var splitValues = VoucherAllocator.Allocate(baseAmount, splitLines.Select(s => s.Ratio).ToList());
                    for (var i = 0; i < splitLines.Count; i++)
                    {
                        var amount = splitValues[i];
                        if (amount == 0m)
                        {
                            continue; // 比例 0 或未分摊到金额，不产生零额分录
                        }

                        var (accountId, isDebit, _, lineSummary) = splitLines[i];
                        // 逐行校验对方科目（账套归属 / 末级 / 启用 / 不与货币资金相同），补齐首行之外分摊行绕过的出票前校验。
                        ValidateCounterAccount(accountsById, moneyAccount, accountId);
                        Accumulate(accountId, isDebit, amount, string.IsNullOrWhiteSpace(lineSummary) ? entry.Summary : lineSummary, false);
                    }
                    continue;
                }

                var counterId = plan.CounterByEntry[entry.Id];
                var counterCarries = foreign is not null
                    && accountsById.TryGetValue(counterId, out var counterAccount)
                    && CounterCarriesForeign(foreign, counterAccount);
                if (isIncome)
                {
                    Accumulate(moneyAccount.Id, true, entry.Income, entry.Summary, foreign is not null);
                    Accumulate(counterId, false, entry.Income, entry.Summary, counterCarries);
                }
                else
                {
                    Accumulate(counterId, true, entry.Expense, entry.Summary, counterCarries);
                    Accumulate(moneyAccount.Id, false, entry.Expense, entry.Summary, foreign is not null);
                }
            }

            try
            {
                foreach (var pair in lines)
                {
                    var summary = Summarize(pair.Value.Summaries);
                    var foreignMoney = foreign is not null && pair.Value.ForeignAmount != 0m
                        ? new ForeignMoney(foreign.Currency.Id, pair.Value.ForeignAmount, foreign.Effective(period).Rate, (int)foreign.Effective(period).ConvertType)
                        : null;
                    if (pair.Key.IsDebit)
                    {
                        voucher.AddEntry(summary, pair.Key.AccountId, pair.Value.Amount, 0m, foreign: foreignMoney);
                    }
                    else
                    {
                        voucher.AddEntry(summary, pair.Key.AccountId, 0m, pair.Value.Amount, foreign: foreignMoney);
                    }
                }
            }
            catch (ArgumentException ex)
            {
                throw new JournalException(ex.Message);
            }

            try
            {
                voucher.Post();
            }
            catch (InvalidOperationException ex)
            {
                // 多行模板各行取值比例之和不等于 100%（或借贷方向配错）会在此暴露，给出可操作的中文提示。
                throw new JournalException($"凭证借贷不平衡，无法过账：请检查命中模板的多行取值比例是否合计为 100%（{ex.Message}）");
            }
            return voucher;
        }

        private static string Summarize(List<string> summaries)
        {
            var first = summaries.FirstOrDefault() ?? string.Empty;
            return summaries.Count > 1 ? $"{first} 等 {summaries.Count} 笔" : first;
        }

        private async Task<JournalDetailDto> BuildDetail(Guid accountSetId, Journal journal, CancellationToken cancellationToken)
        {
            var accountsById = await LoadAccountsById(accountSetId, cancellationToken);
            var vouchersById = await LoadVouchersById(accountSetId, cancellationToken);
            await HealStaleVoucherLinksAsync(journal, vouchersById, cancellationToken);
            return JournalDetailDto.FromDomain(journal, accountsById.GetValueOrDefault(journal.AccountId), vouchersById);
        }

        private async Task EnsureAccountSetExists(Guid accountSetId, CancellationToken cancellationToken)
        {
            if (accountSetId == Guid.Empty || await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken) is null)
            {
                throw new JournalException("指定的账套不存在。");
            }
        }

        /// <summary>停用的账户不允许再登记新流水；历史数据保留、报表照常参与。</summary>
        internal static void EnsureJournalEnabled(Journal journal)
        {
            if (!journal.IsEnabled)
            {
                throw new JournalException($"账户「{journal.Name}」已停用，请先启用后再登记流水。");
            }
        }

        private async Task<IReadOnlyDictionary<Guid, Account>> LoadAccountsById(Guid accountSetId, CancellationToken cancellationToken)
        {
            var accounts = await _accountRepository.GetAllAsync(accountSetId, cancellationToken);
            return accounts.ToDictionary(a => a.Id, a => a);
        }

        private async Task<IReadOnlyDictionary<Guid, Voucher>> LoadVouchersById(Guid accountSetId, CancellationToken cancellationToken)
        {
            var vouchers = await _voucherRepository.GetAllAsync(accountSetId, cancellationToken);
            // 只认仍在册的凭证：回收站中的凭证不算有效关联，否则流水会显示空白凭证号。
            return vouchers.Where(v => v.DeletedAt is null).ToDictionary(v => v.Id, v => v);
        }

        /// <summary>
        /// 自愈：清除流水中指向已删除凭证的残留引用。
        /// 凭证被删除（进回收站或彻底删除）后，流水仍保留 VoucherId，会导致
        /// 账页「关联凭证」列空白，且该流水因「已生成凭证」被永久排除、无法再次出票。
        /// 有变更时落库，使修复一次生效；无变更时为零开销。
        /// </summary>
        private async Task HealStaleVoucherLinksAsync(
            Journal journal,
            IReadOnlyDictionary<Guid, Voucher> vouchersById,
            CancellationToken cancellationToken)
        {
            if (journal.ClearStaleVouchers(vouchersById.Keys.ToHashSet()) > 0)
            {
                await _journalRepository.SaveChangesAsync(cancellationToken);
            }
        }
    }
}
