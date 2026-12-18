using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Assist.Domain;
using YunCai.Modules.Settlement.Domain;
using YunCai.Modules.Vouchers.Domain;

namespace YunCai.Modules.Settlement.Application
{
    /// <summary>
    /// 往来核销应用服务：列出某往来单位名下的应收 / 应付来源分录及其核销进度，建立 / 删除核销单。
    /// 口径：客户按应收（借方挂账）分录为可核销来源，供应商按应付（贷方挂账）分录为可核销来源；
    /// 核销单累计分摊到来源分录的金额不得超过该分录未核销余额。核销只建台账，不改动凭证。
    /// </summary>
    public sealed class SettlementService
    {
        private readonly ISettlementRepository _settlementRepository;
        private readonly IAccountSetRepository _accountSetRepository;
        private readonly IAccountRepository _accountRepository;
        private readonly IVoucherRepository _voucherRepository;
        private readonly IAssistItemRepository _assistItemRepository;

        public SettlementService(
            ISettlementRepository settlementRepository,
            IAccountSetRepository accountSetRepository,
            IAccountRepository accountRepository,
            IVoucherRepository voucherRepository,
            IAssistItemRepository assistItemRepository)
        {
            _settlementRepository = settlementRepository;
            _accountSetRepository = accountSetRepository;
            _accountRepository = accountRepository;
            _voucherRepository = voucherRepository;
            _assistItemRepository = assistItemRepository;
        }

        /// <summary>某往来单位的未核销来源分录清单。</summary>
        public async Task<OutstandingListDto> GetOutstandingAsync(
            Guid accountSetId, AssistType assistType, Guid assistItemId, CancellationToken cancellationToken = default)
        {
            await LoadAccountSet(accountSetId, cancellationToken);
            var item = await LoadCounterparty(accountSetId, assistType, assistItemId, cancellationToken);

            var (entries, settledByEntry) = await LoadOriginEntries(accountSetId, assistType, assistItemId, cancellationToken);
            var accountsById = await LoadAccountsById(accountSetId, cancellationToken);

            var rows = new List<OutstandingEntryDto>();
            var total = 0m;
            foreach (var (voucher, entry, gross) in entries)
            {
                var settled = settledByEntry.GetValueOrDefault(entry.Id);
                var unsettled = gross - settled;
                if (unsettled < 0m)
                {
                    unsettled = 0m;
                }

                total += unsettled;
                var account = accountsById.GetValueOrDefault(entry.AccountId);
                rows.Add(new OutstandingEntryDto
                {
                    VoucherEntryId = entry.Id,
                    VoucherId = voucher.Id,
                    VoucherLabel = $"{voucher.Word}-{voucher.Number}",
                    Date = voucher.Date,
                    Summary = entry.Summary,
                    AccountId = entry.AccountId,
                    AccountCode = account?.Code ?? string.Empty,
                    AccountName = account?.Name ?? string.Empty,
                    Direction = assistType == AssistType.Customer ? "应收" : "应付",
                    GrossAmount = gross,
                    SettledAmount = settled,
                    UnsettledAmount = unsettled,
                });
            }

            return new OutstandingListDto
            {
                AssistType = assistType,
                AssistTypeText = AssistTypeText.Of(assistType),
                AssistItemId = item.Id,
                AssistItemCode = item.Code,
                AssistItemName = item.Name,
                TotalUnsettled = total,
                Entries = rows.OrderBy(r => r.Date).ToList(),
            };
        }

        /// <summary>某维度下各往来单位的未核销余额汇总（往来列表页）。</summary>
        public async Task<IReadOnlyList<CounterpartyDto>> ListCounterpartiesAsync(
            Guid accountSetId, AssistType assistType, CancellationToken cancellationToken = default)
        {
            await LoadAccountSet(accountSetId, cancellationToken);
            var items = await _assistItemRepository.GetByTypeAsync(accountSetId, assistType, cancellationToken);
            var vouchers = await _voucherRepository.GetAllAsync(accountSetId, cancellationToken);
            var settlements = await _settlementRepository.GetAllAsync(accountSetId, cancellationToken);

            var settledByEntry = SumSettledByEntry(settlements);
            var unsettledByItem = new Dictionary<Guid, decimal>();
            var grossByItem = new Dictionary<Guid, decimal>();

            foreach (var voucher in vouchers)
            {
                if (voucher.Status != VoucherStatus.Posted)
                {
                    continue;
                }

                foreach (var entry in voucher.Entries)
                {
                    if (!IsOrigin(entry, assistType))
                    {
                        continue;
                    }

                    var gross = OriginAmount(entry, assistType);
                    if (gross <= 0m)
                    {
                        continue;
                    }

                    foreach (var assist in entry.Assists.Where(a => a.Type == assistType))
                    {
                        grossByItem[assist.AssistItemId] = grossByItem.GetValueOrDefault(assist.AssistItemId) + gross;
                        var settled = settledByEntry.GetValueOrDefault(entry.Id);
                        unsettledByItem[assist.AssistItemId] = unsettledByItem.GetValueOrDefault(assist.AssistItemId) + gross - settled;
                    }
                }
            }

            var result = new List<CounterpartyDto>();
            foreach (var item in items)
            {
                var unsettled = unsettledByItem.GetValueOrDefault(item.Id);
                if (unsettled < 0m)
                {
                    unsettled = 0m;
                }

                if (!grossByItem.ContainsKey(item.Id) && unsettled == 0m)
                {
                    continue;
                }

                result.Add(new CounterpartyDto
                {
                    Id = item.Id,
                    Code = item.Code,
                    Name = item.Name,
                    UnsettledAmount = unsettled,
                });
            }

            return result.OrderByDescending(r => r.UnsettledAmount).ThenBy(r => r.Code, StringComparer.Ordinal).ToList();
        }

        /// <summary>核销单列表（含分摊明细与来源凭证信息）。</summary>
        public async Task<IReadOnlyList<SettlementRecordDto>> ListAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            await LoadAccountSet(accountSetId, cancellationToken);
            var settlements = await _settlementRepository.GetAllAsync(accountSetId, cancellationToken);
            var itemsById = (await _assistItemRepository.GetAllAsync(accountSetId, cancellationToken)).ToDictionary(i => i.Id);
            var (entryInfo, _) = await LoadEntryIndex(accountSetId, cancellationToken);

            var list = new List<SettlementRecordDto>();
            foreach (var record in settlements)
            {
                var item = itemsById.GetValueOrDefault(record.AssistItemId);
                list.Add(new SettlementRecordDto
                {
                    Id = record.Id,
                    AssistType = record.AssistType,
                    AssistTypeText = AssistTypeText.Of(record.AssistType),
                    AssistItemId = record.AssistItemId,
                    AssistItemCode = item?.Code ?? string.Empty,
                    AssistItemName = item?.Name ?? string.Empty,
                    Date = record.Date,
                    Memo = record.Memo,
                    TotalAmount = record.TotalAmount,
                    Allocations = record.Allocations
                        .Select(a =>
                        {
                            var info = entryInfo.GetValueOrDefault(a.VoucherEntryId);
                            return new SettlementAllocationDto
                            {
                                Id = a.Id,
                                VoucherEntryId = a.VoucherEntryId,
                                VoucherLabel = info?.Label ?? "（来源分录已删除）",
                                Date = info?.Date ?? record.Date,
                                Summary = info?.Summary ?? string.Empty,
                                Amount = a.Amount,
                            };
                        })
                        .ToList(),
                });
            }

            return list;
        }

        /// <summary>新建核销单。</summary>
        public async Task<SettlementRecordDto> CreateAsync(Guid accountSetId, SaveSettlementRequest request, CancellationToken cancellationToken = default)
        {
            await LoadAccountSet(accountSetId, cancellationToken);
            await LoadCounterparty(accountSetId, request.AssistType, request.AssistItemId, cancellationToken);

            if (request.Allocations is not { Count: > 0 })
            {
                throw new SettlementException("核销单至少需要一条分摊明细。");
            }

            var vouchers = await _voucherRepository.GetAllAsync(accountSetId, cancellationToken);
            var settlements = await _settlementRepository.GetAllAsync(accountSetId, cancellationToken);
            var settledByEntry = SumSettledByEntry(settlements);
            var originIndex = BuildOriginIndex(vouchers, request.AssistType, request.AssistItemId);

            var allocations = new List<(Guid, decimal)>(request.Allocations.Count);
            foreach (var line in request.Allocations)
            {
                if (!originIndex.TryGetValue(line.VoucherEntryId, out var gross))
                {
                    throw new SettlementException("分摊明细包含不属于该往来单位或方向不符的来源分录，请刷新后重试。");
                }

                var settled = settledByEntry.GetValueOrDefault(line.VoucherEntryId);
                var unsettled = gross - settled;
                if (line.Amount > unsettled + 0.0001m)
                {
                    throw new SettlementException($"某来源分录本次核销 {line.Amount:0.00} 超过其未核销余额 {Math.Max(unsettled, 0m):0.00}。");
                }

                allocations.Add((line.VoucherEntryId, line.Amount));
            }

            SettlementRecord record;
            try
            {
                record = SettlementRecord.Create(
                    accountSetId, request.AssistType, request.AssistItemId, request.Date, request.Memo, allocations);
            }
            catch (ArgumentException ex)
            {
                throw new SettlementException(ex.Message);
            }

            await _settlementRepository.AddAsync(record, cancellationToken);
            await _settlementRepository.SaveChangesAsync(cancellationToken);

            var list = await ListAsync(accountSetId, cancellationToken);
            return list.First(r => r.Id == record.Id);
        }

        /// <summary>删除核销单；不存在时返回 false。</summary>
        public async Task<bool> DeleteAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            var record = await _settlementRepository.GetByIdAsync(accountSetId, id, cancellationToken);
            if (record is null)
            {
                return false;
            }

            _settlementRepository.Remove(record);
            await _settlementRepository.SaveChangesAsync(cancellationToken);
            return true;
        }

        /// <summary>某分录是否构成该维度的「可核销来源」：客户取借方挂账，供应商取贷方挂账。</summary>
        private static bool IsOrigin(VoucherEntry entry, AssistType assistType) =>
            assistType == AssistType.Customer ? entry.Debit > 0m : entry.Credit > 0m;

        private static decimal OriginAmount(VoucherEntry entry, AssistType assistType) =>
            assistType == AssistType.Customer ? entry.Debit : entry.Credit;

        /// <summary>累计每张来源分录已被核销的金额。</summary>
        private static Dictionary<Guid, decimal> SumSettledByEntry(IReadOnlyList<SettlementRecord> settlements)
        {
            var map = new Dictionary<Guid, decimal>();
            foreach (var record in settlements)
            {
                foreach (var allocation in record.Allocations)
                {
                    map[allocation.VoucherEntryId] = map.GetValueOrDefault(allocation.VoucherEntryId) + allocation.Amount;
                }
            }

            return map;
        }

        /// <summary>指定往来单位下的来源分录（按维度方向过滤）→ 原始金额。</summary>
        private static Dictionary<Guid, decimal> BuildOriginIndex(
            IReadOnlyList<Voucher> vouchers, AssistType assistType, Guid assistItemId)
        {
            var index = new Dictionary<Guid, decimal>();
            foreach (var voucher in vouchers)
            {
                if (voucher.Status != VoucherStatus.Posted)
                {
                    continue;
                }

                foreach (var entry in voucher.Entries)
                {
                    if (!IsOrigin(entry, assistType) || !entry.Assists.Any(a => a.Type == assistType && a.AssistItemId == assistItemId))
                    {
                        continue;
                    }

                    var gross = OriginAmount(entry, assistType);
                    if (gross > 0m)
                    {
                        index[entry.Id] = gross;
                    }
                }
            }

            return index;
        }

        private async Task<(List<(Voucher Voucher, VoucherEntry Entry, decimal Gross)> Entries, Dictionary<Guid, decimal> SettledByEntry)>
            LoadOriginEntries(Guid accountSetId, AssistType assistType, Guid assistItemId, CancellationToken cancellationToken)
        {
            var vouchers = await _voucherRepository.GetAllAsync(accountSetId, cancellationToken);
            var settlements = await _settlementRepository.GetAllAsync(accountSetId, cancellationToken);
            var settled = SumSettledByEntry(settlements);
            var entries = new List<(Voucher, VoucherEntry, decimal)>();

            foreach (var voucher in vouchers)
            {
                if (voucher.Status != VoucherStatus.Posted)
                {
                    continue;
                }

                foreach (var entry in voucher.Entries)
                {
                    if (!IsOrigin(entry, assistType) || !entry.Assists.Any(a => a.Type == assistType && a.AssistItemId == assistItemId))
                    {
                        continue;
                    }

                    var gross = OriginAmount(entry, assistType);
                    if (gross > 0m)
                    {
                        entries.Add((voucher, entry, gross));
                    }
                }
            }

            return (entries, settled);
        }

        private record EntryInfo(string Label, DateOnly Date, string Summary);

        private async Task<(Dictionary<Guid, EntryInfo> Info, int Count)> LoadEntryIndex(Guid accountSetId, CancellationToken cancellationToken)
        {
            var vouchers = await _voucherRepository.GetAllAsync(accountSetId, cancellationToken);
            var map = new Dictionary<Guid, EntryInfo>();
            foreach (var voucher in vouchers)
            {
                foreach (var entry in voucher.Entries)
                {
                    map[entry.Id] = new EntryInfo($"{voucher.Word}-{voucher.Number}", voucher.Date, entry.Summary);
                }
            }

            return (map, map.Count);
        }

        private async Task<AccountSet> LoadAccountSet(Guid accountSetId, CancellationToken cancellationToken)
        {
            var accountSet = accountSetId == Guid.Empty
                ? null
                : await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken);
            return accountSet ?? throw new SettlementException("指定的账套不存在。");
        }

        private async Task<AssistItem> LoadCounterparty(Guid accountSetId, AssistType assistType, Guid assistItemId, CancellationToken cancellationToken)
        {
            if (assistType != AssistType.Customer && assistType != AssistType.Vendor)
            {
                throw new SettlementException("核销维度只能是客户或供应商。");
            }

            var item = await _assistItemRepository.GetByIdAsync(accountSetId, assistItemId, cancellationToken);
            if (item is null || item.Type != assistType)
            {
                throw new SettlementException("所选往来单位不存在或维度不符。");
            }

            return item;
        }

        private async Task<IReadOnlyDictionary<Guid, Account>> LoadAccountsById(Guid accountSetId, CancellationToken cancellationToken)
        {
            var accounts = await _accountRepository.GetAllAsync(accountSetId, cancellationToken);
            return accounts.ToDictionary(a => a.Id, a => a);
        }
    }
}
