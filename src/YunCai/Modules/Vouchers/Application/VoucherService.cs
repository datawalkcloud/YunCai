using YunCai.Modules.Accounting.Application;
using YunCai.Modules.Assist.Application;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Assist.Domain;
using YunCai.Modules.Vouchers.Domain;
using Microsoft.EntityFrameworkCore;

namespace YunCai.Modules.Vouchers.Application
{
    /// <summary>凭证业务操作中的可预期错误（如账套不存在、科目无效、借贷不平衡），用于向前端返回友好提示。</summary>
    public sealed class VoucherException : Exception
    {
        public VoucherException(string message) : base(message)
        {
        }
    }

    /// <summary>
    /// 凭证应用服务：面向「凭证管理」页的列表、详情、新增、删除。
    /// 所有凭证均归属于指定账套，无法脱离账套独立存在。
    /// 分录上的辅助核算取值在保存前统一交由 <see cref="AccountAssistGuard"/> 校验（设计文档 A2）。
    /// </summary>
    public sealed class VoucherService
    {
        private readonly IAccountSetRepository _accountSetRepository;
        private readonly IAccountRepository _accountRepository;
        private readonly IAssistItemRepository _assistItemRepository;
        private readonly IVoucherRepository _voucherRepository;
        private readonly AccountAssistGuard _assistGuard;

        private readonly ICurrencyRepository? _currencies;

        private async Task<IReadOnlyDictionary<Guid, Currency>> LoadCurrencies(Guid accountSetId,
            IReadOnlyList<CreateVoucherEntryRequest> entries, CancellationToken cancellationToken)
        {
            if (_currencies == null || !entries.Any(e => e.CurrencyId.HasValue))
                return new Dictionary<Guid, Currency>();
            return (await _currencies.GetAllAsync(accountSetId, cancellationToken)).ToDictionary(c => c.Id);
        }

        private static ForeignMoney? ValidateForeign(Account account, CreateVoucherEntryRequest entry,
            IReadOnlyDictionary<Guid, Currency> currencies)
        {
            if (entry.CurrencyId == null && entry.ForeignAmount == null && entry.ExchangeRate == null && entry.ConvertType == null)
                return null;
            if (entry.CurrencyId is not Guid id || entry.ForeignAmount is not decimal amount ||
                entry.ExchangeRate is not decimal rate || !currencies.TryGetValue(id, out var currency))
                throw new VoucherException("请完整填写本账套币别、原币金额和汇率。");
            var money = new ForeignMoney(id, amount, rate, entry.ConvertType ?? (int)currency.ConvertType);
            if (money.ToLocal(account, currencies) != entry.Debit + entry.Credit)
                throw new VoucherException("原币按汇率折算后与分录本币金额不一致。");
            return money;
        }

        public VoucherService(
            IAccountSetRepository accountSetRepository,
            IAccountRepository accountRepository,
            IAssistItemRepository assistItemRepository,
            IVoucherRepository voucherRepository,
            AccountAssistGuard assistGuard, ICurrencyRepository? currencies = null)
        {
            _accountSetRepository = accountSetRepository;
            _accountRepository = accountRepository;
            _assistItemRepository = assistItemRepository;
            _voucherRepository = voucherRepository;
            _assistGuard = assistGuard;
            _currencies = currencies;
        }

        /// <summary>获取指定账套的凭证（按日期范围过滤，含借贷合计与分录明细）。</summary>
        public Task<IReadOnlyList<VoucherListItemDto>> ListAsync(Guid accountSetId, DateOnly? startDate = null, DateOnly? endDate = null, CancellationToken cancellationToken = default)
        {
            return ListAsync(accountSetId, new VoucherQuery { StartDate = startDate, EndDate = endDate }, cancellationToken);
        }

        /// <summary>
        /// 按筛选条件获取凭证列表。条件之间为「且」关系；科目条件命中该科目及其全部下级科目；
        /// 金额条件按分录金额（借方或贷方的绝对值）比较。
        /// </summary>
        public async Task<IReadOnlyList<VoucherListItemDto>> ListAsync(Guid accountSetId, VoucherQuery query, CancellationToken cancellationToken = default)
        {
            var (vouchers, accountsById, assistItemsById) = await QueryVouchersAsync(accountSetId, query, cancellationToken);
            return vouchers.Select(v => VoucherListItemDto.FromDomain(v, accountsById, assistItemsById)).ToList();
        }

        /// <summary>
        /// 凭证查询的领域层实现：按筛选条件返回命中的凭证（含账套隔离），并一并交回科目、辅助档案索引，
        /// 供列表映射与导出组装复用，避免列表与导出两处口径漂移。
        /// </summary>
        private async Task<(List<Voucher> Vouchers, IReadOnlyDictionary<Guid, Account> AccountsById, IReadOnlyDictionary<Guid, AssistItem> AssistItemsById)> QueryVouchersAsync(
            Guid accountSetId, VoucherQuery query, CancellationToken cancellationToken)
        {
            await EnsureAccountSetExists(accountSetId, cancellationToken);

            var accountsById = await LoadAccountsById(accountSetId, cancellationToken);
            var assistItemsById = await LoadAssistItemsById(accountSetId, cancellationToken);
            var vouchers = await _voucherRepository.GetAllAsync(accountSetId, cancellationToken);

            // 收藏站与正式列表互斥：两边不混在一起显示。
            IEnumerable<Voucher> filtered = vouchers.Where(v => v.IsDeleted == query.Deleted);

            if (query.StartDate is { } from)
            {
                filtered = filtered.Where(v => v.Date >= from);
            }

            if (query.EndDate is { } to)
            {
                filtered = filtered.Where(v => v.Date <= to);
            }

            if (!string.IsNullOrWhiteSpace(query.Word))
            {
                var word = query.Word.Trim();
                filtered = filtered.Where(v => v.Word == word);
            }

            if (!string.IsNullOrWhiteSpace(query.Preparer))
            {
                var preparer = query.Preparer.Trim();
                filtered = filtered.Where(v => v.Preparer == preparer);
            }

            if (query.HasAssists is { } hasAssists)
            {
                filtered = filtered.Where(v => v.Entries.Any(e => e.Assists.Count > 0) == hasAssists);
            }

            if (!string.IsNullOrWhiteSpace(query.SummaryContains))
            {
                var keyword = query.SummaryContains.Trim();
                filtered = filtered.Where(v => v.Entries.Any(e => e.Summary.Contains(keyword, StringComparison.OrdinalIgnoreCase)));
            }

            if (!string.IsNullOrWhiteSpace(query.RemarkContains))
            {
                var keyword = query.RemarkContains.Trim();
                filtered = filtered.Where(v => v.Remark is not null && v.Remark.Contains(keyword, StringComparison.OrdinalIgnoreCase));
            }

            if (query.AccountId is { } accountId)
            {
                // 条件里的科目不存在时返回空集，不能退化成「不限」。
                if (!accountsById.TryGetValue(accountId, out var account))
                {
                    return ([], accountsById, assistItemsById);
                }

                var codePrefix = account.Code;
                filtered = filtered.Where(v => v.Entries.Any(e =>
                    accountsById.TryGetValue(e.AccountId, out var entryAccount)
                    && entryAccount.Code.StartsWith(codePrefix, StringComparison.Ordinal)));
            }

            if (query.Direction is { } isDebit)
            {
                filtered = filtered.Where(v => v.Entries.Any(e => isDebit ? e.Debit != 0m : e.Credit != 0m));
            }

            if (query.AmountFrom is { } amountFrom)
            {
                filtered = filtered.Where(v => v.Entries.Any(e => Math.Abs(e.Debit != 0m ? e.Debit : e.Credit) >= amountFrom));
            }

            if (query.AmountTo is { } amountTo)
            {
                filtered = filtered.Where(v => v.Entries.Any(e => Math.Abs(e.Debit != 0m ? e.Debit : e.Credit) <= amountTo));
            }

            if (query.NumberFrom is { } numberFrom)
            {
                filtered = filtered.Where(v => v.Number >= numberFrom);
            }

            if (query.NumberTo is { } numberTo)
            {
                filtered = filtered.Where(v => v.Number <= numberTo);
            }

            var byNumber = string.Equals(query.SortBy, "number", StringComparison.OrdinalIgnoreCase);
            filtered = byNumber
                ? (query.SortDesc
                    ? filtered.OrderByDescending(v => v.Number).ThenByDescending(v => v.Date)
                    : filtered.OrderBy(v => v.Number).ThenBy(v => v.Date))
                : (query.SortDesc
                    ? filtered.OrderByDescending(v => v.Date).ThenByDescending(v => v.Number)
                    : filtered.OrderBy(v => v.Date).ThenBy(v => v.Number));

            return (filtered.ToList(), accountsById, assistItemsById);
        }

        /// <summary>
        /// 摘要历史：按最近使用顺序返回账套内出现过的分录摘要（去重，最多 <paramref name="limit"/> 条），
        /// 供新增凭证的摘要输入框做候选提示。
        /// </summary>
        public async Task<IReadOnlyList<string>> ListSummaryHistoryAsync(Guid accountSetId, int limit = 80, CancellationToken cancellationToken = default)
        {
            await EnsureAccountSetExists(accountSetId, cancellationToken);
            var vouchers = await _voucherRepository.GetAllAsync(accountSetId, cancellationToken);

            return vouchers
                .OrderByDescending(v => v.Date)
                .ThenByDescending(v => v.Number)
                .SelectMany(v => v.Entries.OrderBy(e => e.LineNumber))
                .Select(e => e.Summary?.Trim())
                .Where(summary => !string.IsNullOrEmpty(summary))
                .Distinct()
                .Take(Math.Max(1, limit))
                .ToList()!;
        }

        /// <summary>获取单张凭证详情（含分录、其科目编码/名称与辅助核算取值）；不存在时返回 null。</summary>
        public async Task<VoucherDetailDto?> GetAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            var voucher = await _voucherRepository.GetByIdAsync(accountSetId, id, cancellationToken);
            if (voucher is null)
            {
                return null;
            }

            var accountsById = await LoadAccountsById(accountSetId, cancellationToken);
            var assistItemsById = await LoadAssistItemsById(accountSetId, cancellationToken);
            return VoucherDetailDto.FromDomain(voucher, accountsById, assistItemsById);
        }

        /// <summary>
        /// 制单：校验分录、按需自动续号后创建一张凭证并直接过账入账。
        /// 每条分录须为借贷单边非零，科目须为该账套下已启用的末级科目，
        /// 且分录挂载的辅助核算取值须通过 <see cref="AccountAssistGuard"/> 的维度校验。
        /// </summary>
        public async Task<VoucherDetailDto> CreateAsync(Guid accountSetId, string preparer, CreateVoucherRequest request, CancellationToken cancellationToken = default)
        {
            var accountSet = await LoadAccountSet(accountSetId, cancellationToken);

            if (request.Entries is null || request.Entries.Count == 0)
            {
                throw new VoucherException("凭证至少需要一条分录。");
            }

            var word = string.IsNullOrWhiteSpace(request.Word) ? "记" : request.Word.Trim();

            // 已结账期间与凭证字列表两条判据由账套域统一维护，与单据批量出票共用同一文案。
            try
            {
                accountSet.GuardVoucherBookable(word, request.Date);
            }
            catch (InvalidOperationException ex)
            {
                throw new VoucherException(ex.Message);
            }

            // 凭证号：显式指定则查重，否则按凭证字自动续号。
            int number;
            if (request.Number > 0)
            {
                number = request.Number;
                if (await _voucherRepository.ExistsByWordAndNumberAsync(accountSetId, word, number, cancellationToken))
                {
                    throw new VoucherException($"凭证「{word}-{number}」已存在，请更换凭证号。");
                }
            }
            else
            {
                number = await _voucherRepository.GetMaxNumberAsync(accountSetId, word, cancellationToken) + 1;
            }

            var accountsById = await LoadAccountsById(accountSetId, cancellationToken);
            var assistItemsById = await LoadAssistItemsById(accountSetId, cancellationToken);

            Voucher voucher;
            try
            {
                voucher = Voucher.Create(accountSetId, word, number, request.Date, preparer, request.AttachmentCount, request.Remark);
                var currencies = await LoadCurrencies(accountSetId, request.Entries, cancellationToken);
                var lines = new List<AssistLine>(request.Entries.Count);

                foreach (var entry in request.Entries)
                {
                    if (!accountsById.TryGetValue(entry.AccountId, out var account))
                    {
                        throw new VoucherException("存在无效的会计科目，请重新选择。");
                    }

                    if (!account.IsLeaf)
                    {
                        throw new VoucherException(
                            $"科目「{account.Code} {account.Name}」不是末级科目，不能用于记账，{AccountLeafHint.For(account, accountsById.Values)}。");
                    }

                    if (!account.IsEnabled)
                    {
                        throw new VoucherException($"科目「{account.Code} {account.Name}」已停用，不能用于记账。");
                    }

                    if (!account.IsQuantityAccounted && (entry.Quantity != 0m || entry.UnitPrice != 0m))
                    {
                        throw new VoucherException($"科目「{account.Code} {account.Name}」未设置数量核算，不能录入数量或单价。");
                    }

                    var references = ToAssistReferences(entry.Assists);
                    lines.Add(new AssistLine(account, references));
                    voucher.AddEntry(entry.Summary, entry.AccountId, entry.Debit, entry.Credit, references, entry.Quantity, entry.UnitPrice,
                        ValidateForeign(account, entry, currencies));
                }

                // 末级科目与借贷平衡之外，还要按科目的辅助核算维度配置逐条校验（设计文档 A2）。
                _assistGuard.Validate(accountSet, assistItemsById.Values, lines);
            }
            catch (ArgumentException ex)
            {
                throw new VoucherException(ex.Message);
            }
            catch (AssistanceException ex)
            {
                throw new VoucherException(ex.Message);
            }

            // 保存即入账：制单完成后直接过账登记入账。
            try
            {
                voucher.Post();
            }
            catch (InvalidOperationException ex)
            {
                throw new VoucherException(ex.Message);
            }

            await _voucherRepository.AddAsync(voucher, cancellationToken);
            await _voucherRepository.SaveChangesAsync(cancellationToken);

            return VoucherDetailDto.FromDomain(voucher, accountsById, assistItemsById);
        }

        /// <summary>
        /// 编辑：仅暂存状态（反过账退回）可改。凭证字与号保持不变，覆盖日期、附单据数并整体替换全部分录，
        /// 保存后重新过账入账。每条分录须为借贷单边非零，且科目须为该账套下已启用的末级科目；凭证不存在时返回 null。
        /// </summary>
        public async Task<VoucherDetailDto?> UpdateAsync(Guid accountSetId, Guid id, UpdateVoucherRequest request, CancellationToken cancellationToken = default)
        {
            var accountSet = await LoadAccountSet(accountSetId, cancellationToken);

            var voucher = await _voucherRepository.GetByIdAsync(accountSetId, id, cancellationToken);
            if (voucher is null)
            {
                return null;
            }

            if (voucher.IsDeleted) return null;
            if (accountSet.IsDateClosed(voucher.Date) || accountSet.IsDateClosed(request.Date))
            {
                throw new VoucherException("凭证所属期间已结账，不能修改。");
            }

            if (request.Entries is null || request.Entries.Count == 0)
            {
                throw new VoucherException("凭证至少需要一条分录。");
            }

            var accountsById = await LoadAccountsById(accountSetId, cancellationToken);
            var assistItemsById = await LoadAssistItemsById(accountSetId, cancellationToken);

            try
            {
                // 用户明确确认后才反过账。到重新过账成功为止不保存任何中间状态。
                accountSet.GuardVoucherBookable(voucher.Word, request.Date);
                if (request.UnpostAndUpdate)
                    voucher.Unpost();
                voucher.UpdateHeader(request.Date, request.AttachmentCount, request.Remark);

                // 以原地更新方式替换分录，避免 DELETE 操作触发 Npgsql 并发校验。
                var existingEntries = voucher.Entries.ToList();
                var requestEntries = request.Entries;
                var currencies = await LoadCurrencies(accountSetId, request.Entries, cancellationToken);
                var lines = new List<AssistLine>(requestEntries.Count);

                // 更新已有分录（按位置一一对应）
                for (int i = 0; i < Math.Min(existingEntries.Count, requestEntries.Count); i++)
                {
                    var entry = requestEntries[i];
                    if (!accountsById.TryGetValue(entry.AccountId, out var account))
                    {
                        throw new VoucherException("存在无效的会计科目，请重新选择。");
                    }

                    if (!account.IsLeaf)
                    {
                        throw new VoucherException(
                            $"科目「{account.Code} {account.Name}」不是末级科目，不能用于记账，{AccountLeafHint.For(account, accountsById.Values)}。");
                    }

                    if (!account.IsEnabled)
                    {
                        throw new VoucherException($"科目「{account.Code} {account.Name}」已停用，不能用于记账。");
                    }

                    if (!account.IsQuantityAccounted && (entry.Quantity != 0m || entry.UnitPrice != 0m))
                    {
                        throw new VoucherException($"科目「{account.Code} {account.Name}」未设置数量核算，不能录入数量或单价。");
                    }

                    var references = ToAssistReferences(entry.Assists);
                    lines.Add(new AssistLine(account, references));
                    voucher.UpdateEntry(existingEntries[i].Id, entry.Summary, entry.AccountId, entry.Debit, entry.Credit, references, entry.Quantity, entry.UnitPrice,
                        ValidateForeign(account, entry, currencies));
                }

                // 新增多余分录
                for (int i = existingEntries.Count; i < requestEntries.Count; i++)
                {
                    var entry = requestEntries[i];
                    if (!accountsById.TryGetValue(entry.AccountId, out var account))
                    {
                        throw new VoucherException("存在无效的会计科目，请重新选择。");
                    }

                    if (!account.IsLeaf)
                    {
                        throw new VoucherException(
                            $"科目「{account.Code} {account.Name}」不是末级科目，不能用于记账，{AccountLeafHint.For(account, accountsById.Values)}。");
                    }

                    if (!account.IsEnabled)
                    {
                        throw new VoucherException($"科目「{account.Code} {account.Name}」已停用，不能用于记账。");
                    }

                    if (!account.IsQuantityAccounted && (entry.Quantity != 0m || entry.UnitPrice != 0m))
                    {
                        throw new VoucherException($"科目「{account.Code} {account.Name}」未设置数量核算，不能录入数量或单价。");
                    }

                    var references = ToAssistReferences(entry.Assists);
                    lines.Add(new AssistLine(account, references));
                    voucher.AddEntry(entry.Summary, entry.AccountId, entry.Debit, entry.Credit, references, entry.Quantity, entry.UnitPrice,
                        ValidateForeign(account, entry, currencies));
                }

                // 删除多余分录
                for (int i = requestEntries.Count; i < existingEntries.Count; i++)
                {
                    voucher.RemoveEntry(existingEntries[i].Id);
                }

                // 编辑草稿同样要整体校验辅助核算取值；传入空集合即清除该分录原有的取值。
                _assistGuard.Validate(accountSet, assistItemsById.Values, lines);
            }
            catch (ArgumentException ex)
            {
                throw new VoucherException(ex.Message);
            }
            catch (InvalidOperationException ex)
            {
                throw new VoucherException(ex.Message);
            }
            catch (AssistanceException ex)
            {
                throw new VoucherException(ex.Message);
            }

            // 保存即入账：修改完成后重新过账。
            try
            {
                voucher.Post();
            }
            catch (InvalidOperationException ex)
            {
                throw new VoucherException(ex.Message);
            }

            await _voucherRepository.SaveChangesAsync(cancellationToken);
            return VoucherDetailDto.FromDomain(voucher, accountsById, assistItemsById);
        }

        /// <summary>删除凭证（含其全部分录）；不存在时返回 false。正常凭证已登记入账、已结期间凭证均不允许删除。</summary>
        public async Task<bool> DeleteAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            var voucher = await _voucherRepository.GetByIdAsync(accountSetId, id, cancellationToken);
            if (voucher is null)
            {
                return false;
            }

            if (voucher.Status == VoucherStatus.Posted)
            {
                throw new VoucherException($"凭证「{voucher.Word}-{voucher.Number}」已是正常状态，不能删除。");
            }

            var accountSet = await LoadAccountSet(accountSetId, cancellationToken);
            if (accountSet.IsDateClosed(voucher.Date))
            {
                throw new VoucherException($"凭证「{voucher.Word}-{voucher.Number}」所属期间已结账，不能删除。");
            }

            // 删除先移入回收站（软删除），回收站里可还原，也可彻底删除。
            voucher.SoftDelete(DateTimeOffset.UtcNow);
            await _voucherRepository.SaveChangesAsync(cancellationToken);
            return true;
        }

        /// <summary>从回收站还原一张凭证。</summary>
        public async Task<VoucherDetailDto?> RestoreAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            var voucher = await _voucherRepository.GetByIdAsync(accountSetId, id, cancellationToken);
            if (voucher is null)
            {
                return null;
            }

            voucher.Restore();
            await _voucherRepository.SaveChangesAsync(cancellationToken);

            var accountsById = await LoadAccountsById(accountSetId, cancellationToken);
            var assistItemsById = await LoadAssistItemsById(accountSetId, cancellationToken);
            return VoucherDetailDto.FromDomain(voucher, accountsById, assistItemsById);
        }

        /// <summary>从回收站彻底删除一张凭证（不可恢复）。</summary>
        public async Task<bool> PurgeAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            var voucher = await _voucherRepository.GetByIdAsync(accountSetId, id, cancellationToken);
            if (voucher is null)
            {
                return false;
            }

            if (!voucher.IsDeleted)
            {
                throw new VoucherException("只有回收站中的凭证才能彻底删除，请先移入回收站。");
            }

            _voucherRepository.Remove(voucher);
            await _voucherRepository.SaveChangesAsync(cancellationToken);
            return true;
        }

        /// <summary>清空回收站，返回彻底删除的张数。</summary>
        public async Task<int> ClearRecycleBinAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            await EnsureAccountSetExists(accountSetId, cancellationToken);
            var vouchers = await _voucherRepository.GetAllAsync(accountSetId, cancellationToken);
            var deleted = vouchers.Where(v => v.IsDeleted).ToList();
            foreach (var voucher in deleted)
            {
                _voucherRepository.Remove(voucher);
            }

            if (deleted.Count > 0)
            {
                await _voucherRepository.SaveChangesAsync(cancellationToken);
            }

            return deleted.Count;
        }

        /// <summary>复制凭证：生成同凭证字下的新凭证并直接入账，凭证号取当前最大号 +1；未指定日期时沿用原凭证日期。</summary>
        public async Task<VoucherDetailDto> CopyAsync(Guid accountSetId, Guid id, string preparer, DateOnly? date = null, CancellationToken cancellationToken = default)
        {
            var source = await _voucherRepository.GetByIdAsync(accountSetId, id, cancellationToken)
                         ?? throw new VoucherException("凭证不存在。");

            if (source.IsDeleted)
            {
                throw new VoucherException("回收站中的凭证不能复制，请先还原。");
            }

            var targetDate = date ?? source.Date;
            var accountSet = await LoadAccountSet(accountSetId, cancellationToken);
            if (accountSet.IsDateClosed(targetDate))
            {
                throw new VoucherException($"期间 {targetDate:yyyy-MM} 已结账，不能新增凭证。");
            }

            var number = await _voucherRepository.GetMaxNumberAsync(accountSetId, source.Word, cancellationToken) + 1;
            var copy = Voucher.Duplicate(source, number, targetDate, preparer);
            if (copy.IsBalanced)
            {
                copy.Post();
            }

            await _voucherRepository.AddAsync(copy, cancellationToken);
            await _voucherRepository.SaveChangesAsync(cancellationToken);

            var accountsById = await LoadAccountsById(accountSetId, cancellationToken);
            var assistItemsById = await LoadAssistItemsById(accountSetId, cancellationToken);
            return VoucherDetailDto.FromDomain(copy, accountsById, assistItemsById);
        }

        /// <summary>
        /// 红冲：生成一张金额取反的凭证并直接入账，摘要统一加「冲销&lt;期间&gt;&lt;凭证字&gt;-&lt;号&gt;_」前缀，
        /// 用于冲销原凭证的账务影响（原凭证保留，符合红字冲销的习惯做法）。
        /// 只接受本账套内有效且已过账的原凭证；同一原单至多一张有效红字单（重复请求幂等返回已有红字单）。
        /// 关联字段与凭证创建在同一事务落库，并发重复由数据库唯一约束兜底。
        /// </summary>
        public async Task<VoucherDetailDto> ReverseAsync(Guid accountSetId, Guid id, string preparer, DateOnly? date = null, CancellationToken cancellationToken = default)
        {
            var source = await _voucherRepository.GetByIdAsync(accountSetId, id, cancellationToken)
                         ?? throw new VoucherException("凭证不存在。");

            if (source.IsDeleted)
            {
                throw new VoucherException("回收站中的凭证不能红冲，请先还原。");
            }

            if (source.Status != VoucherStatus.Posted)
            {
                throw new VoucherException("暂存凭证尚未入账，无需红冲；如需修改请直接编辑。");
            }

            // 幂等：同一原单已有有效红字单时直接返回，不再新增（连续点击 / 响应丢失重试安全）。
            var existing = await _voucherRepository.GetActiveReversalOfAsync(accountSetId, id, cancellationToken);
            if (existing is not null)
            {
                var accountsById0 = await LoadAccountsById(accountSetId, cancellationToken);
                var assistItemsById0 = await LoadAssistItemsById(accountSetId, cancellationToken);
                return VoucherDetailDto.FromDomain(existing, accountsById0, assistItemsById0);
            }

            var targetDate = date ?? source.Date;
            var accountSet = await LoadAccountSet(accountSetId, cancellationToken);
            if (accountSet.IsDateClosed(targetDate))
            {
                throw new VoucherException($"期间 {targetDate:yyyy-MM} 已结账，不能新增凭证。");
            }

            var number = await _voucherRepository.GetMaxNumberAsync(accountSetId, source.Word, cancellationToken) + 1;
            var prefix = $"冲销{source.Date:yyyyMM}{source.Word}-{source.Number}_";
            var reversal = Voucher.Duplicate(source, number, targetDate, preparer, prefix, negateAmounts: true);
            reversal.MarkAsReversalOf(source.Id);
            if (reversal.IsBalanced)
            {
                reversal.Post();
            }

            await _voucherRepository.AddAsync(reversal, cancellationToken);
            try
            {
                // 关联 + 创建 + 入账状态同一事务提交，保证不产生无关联的孤立红字单。
                await _voucherRepository.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                // 并发重复：唯一约束拦下本次写入，返回并发会话已创建的红字单。
                var raced = await _voucherRepository.GetActiveReversalOfAsync(accountSetId, id, cancellationToken);
                if (raced is null)
                {
                    throw;
                }

                var accountsById1 = await LoadAccountsById(accountSetId, cancellationToken);
                var assistItemsById1 = await LoadAssistItemsById(accountSetId, cancellationToken);
                return VoucherDetailDto.FromDomain(raced, accountsById1, assistItemsById1);
            }

            var accountsById = await LoadAccountsById(accountSetId, cancellationToken);
            var assistItemsById = await LoadAssistItemsById(accountSetId, cancellationToken);
            return VoucherDetailDto.FromDomain(reversal, accountsById, assistItemsById);
        }

        /// <summary>
        /// 整理凭证 / 凭证号重排：按凭证号或凭证日期重新顺次编号，并重新拼接断号。
        /// 只处理暂存（反过账退回）的凭证（正常凭证号不允许变动）。
        /// </summary>
        /// <summary>
        /// 合并暂存凭证：把所选凭证全部分录并入凭证号最小的一张，其余凭证删除。
        /// 要求同凭证字、同日期、均未过账，且被合并的凭证不带附件；合并结果保持暂存。
        /// </summary>
        public async Task<VoucherDetailDto> MergeAsync(Guid accountSetId, MergeVouchersRequest request,
            CancellationToken cancellationToken = default)
        {
            await EnsureAccountSetExists(accountSetId, cancellationToken);
            var ids = request.Ids?.Distinct().ToList() ?? [];
            if (ids.Count < 2)
            {
                throw new VoucherException("请至少选择两张凭证进行合并。");
            }

            var vouchers = new List<Voucher>(ids.Count);
            foreach (var id in ids)
            {
                var voucher = await _voucherRepository.GetByIdAsync(accountSetId, id, cancellationToken);
                if (voucher is null || voucher.IsDeleted)
                {
                    throw new VoucherException("所选凭证不存在或已删除，请刷新后重试。");
                }

                vouchers.Add(voucher);
            }

            if (vouchers.Any(v => v.Status != VoucherStatus.Draft))
            {
                throw new VoucherException("只能合并暂存凭证，正常凭证请先反过账。");
            }

            var accountSet = await LoadAccountSet(accountSetId, cancellationToken);
            if (vouchers.Any(v => accountSet.IsDateClosed(v.Date)))
            {
                throw new VoucherException("所选凭证所在期间已结账，不能合并。");
            }

            var target = vouchers.OrderBy(v => v.Number).First();
            if (vouchers.Any(v => v.Id != target.Id && v.AttachmentCount > 0))
            {
                throw new VoucherException("被合并的凭证带有附件，请先移除附件后再合并。");
            }

            var sources = vouchers.Where(v => v.Id != target.Id).ToList();
            try
            {
                foreach (var source in sources)
                {
                    target.MergeFrom(source);
                }
            }
            catch (InvalidOperationException ex)
            {
                throw new VoucherException(ex.Message);
            }

            foreach (var source in sources)
            {
                _voucherRepository.Remove(source);
            }

            await _voucherRepository.SaveChangesAsync(cancellationToken);

            var accountsById = await LoadAccountsById(accountSetId, cancellationToken);
            var assistItemsById = await LoadAssistItemsById(accountSetId, cancellationToken);
            return VoucherDetailDto.FromDomain(target, accountsById, assistItemsById);
        }

        /// <summary>
        /// 批量修改暂存凭证的安全字段：摘要（覆盖全部分录）与指定科目的辅助核算取值。
        /// 不影响金额、科目与期间，改完仍保持暂存状态，由用户检查后再保存入账。
        /// </summary>
        public async Task<int> BatchUpdateAsync(Guid accountSetId, BatchUpdateVouchersRequest request,
            CancellationToken cancellationToken = default)
        {
            await EnsureAccountSetExists(accountSetId, cancellationToken);
            var ids = request.Ids?.Distinct().ToList() ?? [];
            if (ids.Count == 0)
            {
                throw new VoucherException("请先选择要修改的凭证。");
            }

            var summary = request.Summary?.Trim();
            if (string.IsNullOrEmpty(summary) && request.Assist is null)
            {
                throw new VoucherException("请至少选择一项要修改的内容。");
            }

            var accountSet = await LoadAccountSet(accountSetId, cancellationToken);
            var accountsById = await LoadAccountsById(accountSetId, cancellationToken);
            var assistItemsById = await LoadAssistItemsById(accountSetId, cancellationToken);

            Account? assistAccount = null;
            if (request.Assist is { } assistUpdate)
            {
                if (!accountsById.TryGetValue(assistUpdate.AccountId, out assistAccount) || !assistAccount.IsLeaf)
                {
                    throw new VoucherException("辅助核算只能设置在末级科目上。");
                }

                if (assistUpdate.ItemId is Guid itemId
                    && (!assistItemsById.TryGetValue(itemId, out var item) || item.Type != assistUpdate.Type))
                {
                    throw new VoucherException("辅助核算档案不存在或类别不匹配，请刷新后重试。");
                }
            }

            var vouchers = new List<Voucher>(ids.Count);
            foreach (var id in ids)
            {
                var voucher = await _voucherRepository.GetByIdAsync(accountSetId, id, cancellationToken);
                if (voucher is null || voucher.IsDeleted)
                {
                    throw new VoucherException("所选凭证不存在或已删除，请刷新后重试。");
                }

                if (voucher.Status != VoucherStatus.Draft)
                {
                    throw new VoucherException("只能批量修改暂存凭证，正常凭证请先反过账。");
                }

                if (accountSet.IsDateClosed(voucher.Date))
                {
                    throw new VoucherException("所选凭证所在期间已结账，不能修改。");
                }

                vouchers.Add(voucher);
            }

            var lines = new List<AssistLine>();
            try
            {
                foreach (var voucher in vouchers)
                {
                    if (!string.IsNullOrEmpty(summary))
                    {
                        voucher.ApplySummary(summary);
                    }

                    if (request.Assist is { } assistPatch)
                    {
                        voucher.ApplyAssist(assistPatch.AccountId, assistPatch.Type, assistPatch.ItemId);
                        foreach (var entry in voucher.Entries.Where(e => e.AccountId == assistPatch.AccountId))
                        {
                            lines.Add(new AssistLine(
                                assistAccount!,
                                entry.Assists.Select(a => new AssistRef(a.Type, a.AssistItemId)).ToList()));
                        }
                    }
                }

                if (lines.Count > 0)
                {
                    _assistGuard.Validate(accountSet, assistItemsById.Values, lines);
                }
            }
            catch (ArgumentException ex)
            {
                throw new VoucherException(ex.Message);
            }
            catch (InvalidOperationException ex)
            {
                throw new VoucherException(ex.Message);
            }
            catch (AssistanceException ex)
            {
                throw new VoucherException(ex.Message);
            }

            await _voucherRepository.SaveChangesAsync(cancellationToken);
            return vouchers.Count;
        }

        public async Task<int> RenumberAsync(
            Guid accountSetId,
            string? word,
            DateOnly? periodStart,
            DateOnly? periodEnd,
            bool byDate,
            CancellationToken cancellationToken = default)
        {
            await EnsureAccountSetExists(accountSetId, cancellationToken);
            var vouchers = await _voucherRepository.GetAllAsync(accountSetId, cancellationToken);

            var targets = vouchers
                .Where(v => !v.IsDeleted)
                .Where(v => string.IsNullOrWhiteSpace(word) || v.Word == word.Trim())
                .Where(v => periodStart is null || v.Date >= periodStart)
                .Where(v => periodEnd is null || v.Date <= periodEnd)
                .ToList();

            var posted = targets.Where(v => v.Status == VoucherStatus.Posted).ToList();
            if (posted.Count > 0)
            {
                throw new VoucherException("所选范围内存在正常凭证，凭证号不能重排，请先反过账。");
            }

            // 按凭证字分组独立编号：不同凭证字各自一条序列。
            // 列表查询走的是 AsNoTracking，改号必须重新取受跟踪的实体，否则改动不会落库。
            var changed = 0;
            foreach (var group in targets.GroupBy(v => v.Word))
            {
                // 限定区间重排时不能从 1 重新开始，否则会与区间之前的同字凭证撞号：
                // 从区间开始前的最大号继续编号，跨期整理也保持全局唯一。
                var beforeRangeMax = vouchers
                    .Where(v => !v.IsDeleted && v.Word == group.Key && periodStart is not null && v.Date < periodStart)
                    .Select(v => v.Number)
                    .DefaultIfEmpty(0)
                    .Max();

                var ordered = byDate
                    ? group.OrderBy(v => v.Date).ThenBy(v => v.Number)
                    : group.OrderBy(v => v.Number).ThenBy(v => v.Date);

                var next = beforeRangeMax + 1;
                foreach (var item in ordered)
                {
                    var voucher = await _voucherRepository.GetByIdAsync(accountSetId, item.Id, cancellationToken);
                    if (voucher is null)
                    {
                        next++;
                        continue;
                    }

                    if (voucher.Number != next)
                    {
                        voucher.SetNumber(next);
                        changed++;
                    }

                    next++;
                }
            }

            if (changed > 0)
            {
                await _voucherRepository.SaveChangesAsync(cancellationToken);
            }

            return changed;
        }

        /// <summary>
        /// 反过账凭证：正常 → 暂存（撤销登记入账，退回可修改状态）。
        /// 已结账期间内的凭证不允许反过账；不存在时返回 null。
        /// </summary>
        public async Task<VoucherDetailDto?> UnpostAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            return await TransitionAsync(accountSetId, id, v => v.Unpost(), cancellationToken, forbidInClosedPeriod: true);
        }

        /// <summary>执行凭证状态流转并持久化；域层校验失败时统一转换为友好提示。</summary>
        private async Task<VoucherDetailDto?> TransitionAsync(Guid accountSetId, Guid id, Action<Voucher> transition, CancellationToken cancellationToken, bool forbidInClosedPeriod = false)
        {
            var voucher = await _voucherRepository.GetByIdAsync(accountSetId, id, cancellationToken);
            if (voucher is null)
            {
                return null;
            }

            if (forbidInClosedPeriod)
            {
                var accountSet = await LoadAccountSet(accountSetId, cancellationToken);
                if (accountSet.IsDateClosed(voucher.Date))
                {
                    throw new VoucherException($"凭证「{voucher.Word}-{voucher.Number}」所属期间已结账，不能反过账。");
                }
            }

            try
            {
                transition(voucher);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                throw new VoucherException(ex.Message);
            }

            await _voucherRepository.SaveChangesAsync(cancellationToken);
            var accountsById = await LoadAccountsById(accountSetId, cancellationToken);
            var assistItemsById = await LoadAssistItemsById(accountSetId, cancellationToken);
            return VoucherDetailDto.FromDomain(voucher, accountsById, assistItemsById);
        }

        /// <summary>
        /// 导出：将凭证展开为扁平行（每条分录一行），按「日期 → 字 → 号 → 行号」排序。
        /// 列与凭证导入解析列同构，导出文件可回传导入。
        /// </summary>
        public Task<IReadOnlyList<VoucherExportRow>> ExportRowsAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            return ExportRowsAsync(accountSetId, new VoucherQuery(), null, cancellationToken);
        }

        /// <summary>
        /// 按筛选条件导出：<paramref name="ids"/> 非空时只导出这些凭证（导出「选中凭证」），
        /// 否则导出该查询命中的全部凭证（导出「当前查询」或「全部」）。
        /// </summary>
        public async Task<IReadOnlyList<VoucherExportRow>> ExportRowsAsync(
            Guid accountSetId,
            VoucherQuery query,
            IReadOnlyCollection<Guid>? ids,
            CancellationToken cancellationToken = default)
        {
            // 复用列表筛选条件，保证导出的行集与列表一致；但装订顺序固定为「日期→字号→凭证号」升序，
            // 不跟随列表页的排序方向，避免降序查看时导出明细倒排。
            var (vouchers, accountsById, assistItemsById) = await QueryVouchersAsync(accountSetId, query, cancellationToken);
            var selected = (ids is { Count: > 0 }
                    ? vouchers.Where(v => ids.Contains(v.Id))
                    : vouchers)
                .OrderBy(v => v.Date)
                .ThenBy(v => v.Word, StringComparer.Ordinal)
                .ThenBy(v => v.Number);

            var rows = new List<VoucherExportRow>();
            foreach (var voucher in selected)
            {
                foreach (var entry in voucher.Entries.OrderBy(e => e.LineNumber))
                {
                    var account = accountsById.GetValueOrDefault(entry.AccountId);
                    rows.Add(new VoucherExportRow
                    {
                        Date = voucher.Date,
                        VoucherNo = $"{voucher.Word}-{voucher.Number}",
                        LineNumber = entry.LineNumber,
                        Summary = entry.Summary,
                        AccountCode = account?.Code ?? string.Empty,
                        AccountName = account?.Name ?? string.Empty,
                        Debit = entry.Debit,
                        Credit = entry.Credit,
                        Quantity = entry.Quantity,
                        UnitPrice = entry.UnitPrice,
                        AssistText = BuildAssistText(entry, assistItemsById),
                        Preparer = voucher.Preparer,
                        Reviewer = voucher.Reviewer ?? string.Empty,
                        AttachmentCount = voucher.AttachmentCount,
                    });
                }
            }

            return rows;
        }

        /// <summary>
        /// 把分录的辅助核算取值编码为「类别编号:档案编码」串。档案已删除或不在本账套档案表中的取值会被跳过，
        /// 以免导出无法回读的悬空引用。
        /// </summary>
        private static string BuildAssistText(VoucherEntry entry, IReadOnlyDictionary<Guid, AssistItem> assistItemsById)
        {
            if (entry.Assists.Count == 0)
            {
                return string.Empty;
            }

            var parts = new List<string>(entry.Assists.Count);
            foreach (var assist in entry.Assists)
            {
                if (assistItemsById.TryGetValue(assist.AssistItemId, out var item))
                {
                    parts.Add(VoucherAssistCodec.EncodeItem((int)assist.Type, item.Code));
                }
            }

            return string.Join(VoucherAssistCodec.ItemSeparator, parts);
        }

        private async Task EnsureAccountSetExists(Guid accountSetId, CancellationToken cancellationToken)
        {
            await LoadAccountSet(accountSetId, cancellationToken);
        }

        /// <summary>加载账套（用于结账期间、凭证字等校验）；不存在时抛出友好错误。</summary>
        private async Task<AccountSet> LoadAccountSet(Guid accountSetId, CancellationToken cancellationToken)
        {
            var accountSet = accountSetId == Guid.Empty
                ? null
                : await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken);
            return accountSet ?? throw new VoucherException("指定的账套不存在。");
        }

        private async Task<IReadOnlyDictionary<Guid, Account>> LoadAccountsById(Guid accountSetId, CancellationToken cancellationToken)
        {
            // 制单校验需要科目上已设置的辅助核算维度，故一并载入 AssistTypes（未 Include 时它是空集合）。
            var accounts = await _accountRepository.GetAllWithSettingsAsync(accountSetId, cancellationToken);
            return accounts.ToDictionary(a => a.Id, a => a);
        }

        /// <summary>装载该账套的辅助核算档案：既要供校验取档案的类别/末级/启用状态，也要在详情里回显编码与名称。</summary>
        private async Task<IReadOnlyDictionary<Guid, AssistItem>> LoadAssistItemsById(Guid accountSetId, CancellationToken cancellationToken)
        {
            var items = await _assistItemRepository.GetAllAsync(accountSetId, cancellationToken);
            return items.ToDictionary(i => i.Id, i => i);
        }

        /// <summary>把分录请求里的辅助核算取值转成领域引用；空集合表示该分录不挂维度。</summary>
        private static IReadOnlyCollection<AssistRef> ToAssistReferences(IReadOnlyList<VoucherEntryAssistRequest>? assists)
        {
            if (assists is null || assists.Count == 0)
            {
                return [];
            }

            return assists.Select(item => item.ToReference()).ToList();
        }
    }
}
