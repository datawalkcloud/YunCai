using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Uninvoiced.Domain;
using YunCai.Modules.Vouchers.Domain;

namespace YunCai.Modules.Uninvoiced.Application
{
    /// <summary>无票业务相关错误。</summary>
    public sealed class UninvoicedException : Exception
    {
        public UninvoicedException(string message) : base(message)
        {
        }
    }

    /// <summary>
    /// 无票业务应用服务：不依赖发票的收入确认与成本费用列支（按记账依据入账），
    /// 提供查询 / 新建 / 修改 / 删除 / 状态流转，以及由单据生成记账凭证与按所属期归集的合计。
    /// </summary>
    public sealed class UninvoicedService
    {
        private readonly IAccountSetRepository _accountSetRepository;
        private readonly IUninvoicedDocRepository _docRepository;
        private readonly BookingAccountResolver _accountResolver;
        private readonly IVoucherRepository _voucherRepository;
        private readonly IUninvoicedAttachmentRepository _attachmentRepository;

        public UninvoicedService(
            IAccountSetRepository accountSetRepository,
            IUninvoicedDocRepository docRepository,
            IAccountRepository accountRepository,
            IVoucherRepository voucherRepository,
            IUninvoicedAttachmentRepository attachmentRepository)
        {
            _accountSetRepository = accountSetRepository;
            _docRepository = docRepository;
            _accountResolver = new BookingAccountResolver(accountRepository);
            _voucherRepository = voucherRepository;
            _attachmentRepository = attachmentRepository;
        }

        /// <summary>按方向与业务日期区间查询单据列表（含明细行）。</summary>
        public async Task<IReadOnlyList<UninvoicedDocDto>> GetRangeAsync(
            Guid accountSetId,
            UninvoicedDirection? direction = null,
            DateOnly? startDate = null,
            DateOnly? endDate = null,
            UninvoicedStatus? status = null,
            CancellationToken cancellationToken = default)
        {
            await EnsureAccountSetExistsAsync(accountSetId, cancellationToken);
            var docs = await _docRepository.GetRangeAsync(accountSetId, direction, startDate, endDate, status, cancellationToken);

            // 关联凭证字号需要凭证实体；顺带自愈指向已删除凭证的残留引用。
            var vouchersById = await LoadVouchersByIdAsync(accountSetId, cancellationToken);
            await HealStaleVoucherLinksAsync(docs, vouchersById, cancellationToken);
            var attachmentCounts = await _attachmentRepository.CountByDocIdsAsync(
                docs.Select(d => d.Id).ToList(), cancellationToken);
            return docs
                .Select(d => ToDto(d, VoucherTextOf(d, vouchersById), attachmentCounts.GetValueOrDefault(d.Id)))
                .ToList();
        }

        /// <summary>按标识获取单据；不存在时返回 null。关联凭证已被删除时同样自愈回退未入账。</summary>
        public async Task<UninvoicedDocDto?> GetAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            var doc = await _docRepository.GetByIdAsync(accountSetId, id, cancellationToken);
            if (doc is null)
            {
                return null;
            }

            var vouchersById = await LoadVouchersByIdAsync(accountSetId, cancellationToken);
            await HealStaleVoucherLinksAsync([doc], vouchersById, cancellationToken);
            return ToDto(doc, VoucherTextOf(doc, vouchersById));
        }

        /// <summary>列表合计（金额 / 税额 / 价税合计）与按所属期归集。</summary>
        public async Task<UninvoicedSummaryDto> GetSummaryAsync(
            Guid accountSetId,
            UninvoicedDirection? direction = null,
            DateOnly? startDate = null,
            DateOnly? endDate = null,
            UninvoicedStatus? status = null,
            CancellationToken cancellationToken = default)
        {
            var docs = await _docRepository.GetRangeAsync(accountSetId, direction, startDate, endDate, status, cancellationToken);
            var periods = docs
                .GroupBy(d => d.TaxPeriod)
                .OrderByDescending(g => g.Key)
                .Select(g => new UninvoicedPeriodRowDto
                {
                    TaxPeriod = g.Key,
                    IncomeWithTax = g.Where(d => d.Direction == UninvoicedDirection.Income).Sum(d => d.TotalWithTax),
                    IncomeTax = g.Where(d => d.Direction == UninvoicedDirection.Income).Sum(d => d.TotalTax),
                    ExpenseWithTax = g.Where(d => d.Direction == UninvoicedDirection.Expense).Sum(d => d.TotalWithTax),
                })
                .ToList();

            return new UninvoicedSummaryDto
            {
                Count = docs.Count,
                TotalAmount = docs.Sum(d => d.TotalAmount),
                TotalTax = docs.Sum(d => d.TotalTax),
                TotalWithTax = docs.Sum(d => d.TotalWithTax),
                Periods = periods,
            };
        }

        /// <summary>新建无票业务单据（明细行整体提交）。</summary>
        public async Task<UninvoicedDocDto> CreateAsync(Guid accountSetId, SaveUninvoicedDocRequest request, CancellationToken cancellationToken = default)
        {
            await EnsureAccountSetExistsAsync(accountSetId, cancellationToken);
            var doc = Build(accountSetId, request, "手工新增");

            await _docRepository.AddAsync(doc, cancellationToken);
            await _docRepository.SaveChangesAsync(cancellationToken);
            return ToDto(doc, null);
        }

        /// <summary>修改单据；不存在时返回 null。已入账的单据不允许改动内容，避免与已生成的凭证不一致。</summary>
        public async Task<UninvoicedDocDto?> UpdateAsync(Guid accountSetId, Guid id, SaveUninvoicedDocRequest request, CancellationToken cancellationToken = default)
        {
            var doc = await _docRepository.GetByIdAsync(accountSetId, id, cancellationToken);
            if (doc is null)
            {
                return null;
            }

            if (doc.Status == UninvoicedStatus.Posted)
            {
                throw new UninvoicedException("该单据已入账，如需修改请先删除本单（删除会一并撤销入账）或在凭证里反过账。");
            }

            try
            {
                doc.Update(
                    (UninvoicedDirection)request.Direction,
                    (UninvoicedTaxTreatment)request.TaxTreatment,
                    request.InputDate,
                    request.BizDate,
                    request.TaxPeriod,
                    request.Counterparty,
                    request.EvidenceType,
                    request.EvidenceNo,
                    request.BizType,
                    request.Remark);
                doc.ReplaceLines(request.Lines.Select(l => (l.GoodsName, l.Amount, l.TaxRate, l.TaxAmount)).ToList());
            }
            catch (ArgumentException ex)
            {
                throw new UninvoicedException(ex.Message);
            }

            await _docRepository.SaveChangesAsync(cancellationToken);
            return ToDto(doc, await VoucherTextAsync(doc, cancellationToken));
        }

        /// <summary>
        /// 删除单据；不存在时返回 false。
        /// 与发票删除同一语义：删除视为撤销入账，已生成的凭证先反过账再移入回收站，
        /// 账上不留无来源凭证；凭证所属期间已结账时拒绝删除。
        /// </summary>
        public async Task<bool> DeleteAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            var doc = await _docRepository.GetByIdAsync(accountSetId, id, cancellationToken);
            if (doc is null)
            {
                return false;
            }

            // 撤销凭证（反过账 + 移入回收站）与删除单据同事务，避免单据已删而凭证仍留在账上。
            // 事务须在 DetachLinkedVoucherAsync 之前开启，其内部对凭证的 SaveChanges 才能并入本事务。
            await using var unit = await _docRepository.BeginUnitOfWorkAsync(cancellationToken);

            await DetachLinkedVoucherAsync(accountSetId, doc, cancellationToken);

            _docRepository.Remove(doc);
            await _docRepository.SaveChangesAsync(cancellationToken);
            await unit.CommitAsync(cancellationToken);
            return true;
        }

        /// <summary>解除单据与凭证的关联：正常凭证先反过账再软删进回收站；引用已失效时只清引用。</summary>
        private async Task DetachLinkedVoucherAsync(Guid accountSetId, UninvoicedDoc doc, CancellationToken cancellationToken)
        {
            if (doc.VoucherId is not { } voucherId)
            {
                return;
            }

            var voucher = await _voucherRepository.GetByIdAsync(accountSetId, voucherId, cancellationToken);
            if (voucher is null || voucher.DeletedAt is not null)
            {
                doc.AttachVoucher(Guid.Empty);
                doc.ChangeStatus(UninvoicedStatus.Pending);
                return;
            }

            var accountSet = await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken)
                             ?? throw new UninvoicedException("指定的账套不存在。");
            if (accountSet.IsDateClosed(voucher.Date))
            {
                throw new UninvoicedException(
                    $"单据关联的凭证「{voucher.Word}-{voucher.Number}」所属期间已结账，不能删除。");
            }

            if (voucher.Status == VoucherStatus.Posted)
            {
                voucher.Unpost();
            }

            voucher.SoftDelete(DateTimeOffset.UtcNow);
            await _voucherRepository.SaveChangesAsync(cancellationToken);
        }

        /// <summary>批量删除单据；不存在的计入跳过，受阻的（如凭证所属期间已结账）计入失败明细。</summary>
        public async Task<BulkUninvoicedResultDto> DeleteManyAsync(Guid accountSetId, IReadOnlyList<Guid> ids, CancellationToken cancellationToken = default)
        {
            var affected = 0;
            var skipped = 0;
            var failures = new List<string>();
            foreach (var id in ids.Distinct())
            {
                try
                {
                    if (await DeleteAsync(accountSetId, id, cancellationToken))
                    {
                        affected++;
                    }
                    else
                    {
                        skipped++;
                    }
                }
                catch (UninvoicedException ex)
                {
                    failures.Add(ex.Message);
                    skipped++;
                }
            }

            return new BulkUninvoicedResultDto { Affected = affected, Skipped = skipped, Failures = failures };
        }

        /// <summary>变更入账状态（未入账 / 暂不入账）；已入账只能由删除凭证回退，不开放直接改写。</summary>
        public async Task<UninvoicedDocDto?> ChangeStatusAsync(Guid accountSetId, Guid id, ChangeUninvoicedStatusRequest request, CancellationToken cancellationToken = default)
        {
            var doc = await _docRepository.GetByIdAsync(accountSetId, id, cancellationToken);
            if (doc is null)
            {
                return null;
            }

            if ((UninvoicedStatus)request.Status == UninvoicedStatus.Posted)
            {
                throw new UninvoicedException("已入账状态由生成凭证自动登记，不能手工设置。");
            }

            // 已入账单据的状态只能由「删除本单」或「反过账」联动回退，不开放手工改写，
            // 否则把已入账改回未入账后可再次生成凭证，导致收入与应收重复入账。
            if (doc.Status == UninvoicedStatus.Posted)
            {
                throw new UninvoicedException("该单据已入账，不能手工变更状态。如需撤销入账，请删除本单（会一并撤销关联凭证）或在凭证管理中反过账。");
            }

            try
            {
                doc.ChangeStatus((UninvoicedStatus)request.Status);
            }
            catch (ArgumentException ex)
            {
                throw new UninvoicedException(ex.Message);
            }

            await _docRepository.SaveChangesAsync(cancellationToken);
            return ToDto(doc, await VoucherTextAsync(doc, cancellationToken));
        }

        /// <summary>
        /// 由单据生成一张已过账凭证并回写关联：
        /// 收入端 借 对方科目 价税合计 / 贷 收入科目 金额、贷 销项税额科目 税额（免征口径不出税额行）；
        /// 成本费用端 借 科目 金额 / 贷 对方科目 价税合计（非扣税凭证不计进项税额）。
        /// 已入账或暂不入账的单据不再重复出票；凭证按「保存即入账」约定直接过账，立即进入账簿与报表。
        /// </summary>
        public async Task<UninvoicedVoucherResultDto> GenerateVoucherAsync(
            Guid accountSetId,
            Guid id,
            string preparer,
            GenerateUninvoicedVoucherRequest request,
            CancellationToken cancellationToken = default)
        {
            var doc = await _docRepository.GetByIdAsync(accountSetId, id, cancellationToken)
                      ?? throw new UninvoicedException("指定的单据不存在。");

            if (doc.Status == UninvoicedStatus.Posted)
            {
                throw new UninvoicedException("该单据已入账，请勿重复生成凭证。");
            }

            if (doc.Status == UninvoicedStatus.Suspended)
            {
                throw new UninvoicedException("该单据已标记暂不入账，如需入账请先恢复为未入账。");
            }

            var amount = doc.TotalAmount;
            var tax = doc.TotalTax;
            if (amount == 0m && tax == 0m)
            {
                throw new UninvoicedException("单据金额为 0，无法生成凭证。");
            }

            var isIncome = doc.Direction == UninvoicedDirection.Income;
            var accountSet = await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken)
                             ?? throw new UninvoicedException("指定的账套不存在。");
            var word = string.IsNullOrWhiteSpace(request.Word) ? "记" : request.Word.Trim();
            var date = request.Date ?? doc.BizDate;

            // 已结账期间与凭证字列表的判据由账套域统一维护，与手工制单、发票入账同一口径。
            try
            {
                accountSet.GuardVoucherBookable(word, date);
            }
            catch (InvalidOperationException ex)
            {
                throw new UninvoicedException(ex.Message);
            }

            try
            {
                var counter = await _accountResolver.ResolveAsync(accountSetId, request.CounterAccountId,
                    isIncome ? "1122" : "2202", isIncome ? "应收账款" : "应付账款", cancellationToken);
                var subject = await _accountResolver.ResolveAsync(accountSetId, request.SubjectAccountId,
                    isIncome ? "5001" : "1405", isIncome ? "主营业务收入" : "库存商品", cancellationToken);

                // 免征与不得抵扣两种口径都不产生税额行，也不解析税额科目。
                Account? taxAccount = null;
                if (tax != 0m)
                {
                    taxAccount = await _accountResolver.ResolveAsync(accountSetId, request.TaxAccountId,
                        "222100105", "销项税额", cancellationToken);
                }

                var number = await _voucherRepository.GetMaxNumberAsync(accountSetId, word, cancellationToken) + 1;

                var voucher = Voucher.Create(accountSetId, word, number, date, preparer);
                BookingEntries.Compose(voucher,
                    isIncome ? BookingDirection.Sales : BookingDirection.Purchase,
                    doc.BuildSummary(),
                    counter.Id, subject.Id, taxAccount?.Id,
                    amount, tax);

                // 制单即入账，与手工凭证同一口径，否则凭证停在草稿态进不了账簿与报表。
                voucher.Post();

                // 凭证写入与单据回写放在同一事务：任一步失败整体回滚，
                // 不会留下「凭证已入账、单据仍显示未入账」的半截状态而诱发重复入账。
                await using var unit = await _docRepository.BeginUnitOfWorkAsync(cancellationToken);

                await _voucherRepository.AddAsync(voucher, cancellationToken);
                await _voucherRepository.SaveChangesAsync(cancellationToken);

                // 条件更新兜住并发：两个请求同时通过上面的状态检查时，只有单据仍为未入账的一方翻得动，
                // 另一方受影响 0 行 → 抛错回滚、凭证不落库，杜绝一张单出两张已过账凭证。
                var flipped = await _docRepository.MarkPostedIfPendingAsync(accountSetId, doc.Id, voucher.Id, cancellationToken);
                if (flipped == 0)
                {
                    throw new UninvoicedException("该单据已入账或状态已变更，请勿重复生成凭证。");
                }

                await unit.CommitAsync(cancellationToken);

                return new UninvoicedVoucherResultDto
                {
                    DocId = doc.Id,
                    VoucherId = voucher.Id,
                    VoucherNo = $"{voucher.Word}-{voucher.Number}",
                };
            }
            catch (InvalidOperationException ex)
            {
                throw new UninvoicedException(ex.Message);
            }
            catch (ArgumentException ex)
            {
                throw new UninvoicedException(ex.Message);
            }
        }

        /// <summary>
        /// 批量由单据生成凭证：逐条出票，单条失败不影响其余。
        /// 已入账 / 暂不入账的单据计入跳过而非失败（幂等，重复勾选不报错）。
        /// </summary>
        public async Task<UninvoicedVoucherBatchResultDto> GenerateVouchersAsync(
            Guid accountSetId,
            IReadOnlyList<Guid> ids,
            string preparer,
            GenerateUninvoicedVoucherRequest request,
            CancellationToken cancellationToken = default)
        {
            var created = 0;
            var skipped = 0;
            var failures = new List<UninvoicedVoucherFailureDto>();

            foreach (var id in ids.Distinct())
            {
                var doc = await _docRepository.GetByIdAsync(accountSetId, id, cancellationToken);

                // 不存在、已入账、暂不入账：不重复出票，计入跳过。
                if (doc is null || doc.Status != UninvoicedStatus.Pending)
                {
                    skipped++;
                    continue;
                }

                try
                {
                    await GenerateVoucherAsync(accountSetId, id, preparer, request, cancellationToken);
                    created++;
                }
                catch (UninvoicedException ex)
                {
                    failures.Add(new UninvoicedVoucherFailureDto
                    {
                        DocId = id,
                        EvidenceNo = doc.EvidenceNo,
                        Reason = ex.Message,
                    });
                }
            }

            return new UninvoicedVoucherBatchResultDto
            {
                Created = created,
                Skipped = skipped,
                Failures = failures,
            };
        }

        private UninvoicedDoc Build(Guid accountSetId, SaveUninvoicedDocRequest request, string? source)
        {
            try
            {
                var doc = UninvoicedDoc.Create(
                    accountSetId,
                    (UninvoicedDirection)request.Direction,
                    (UninvoicedTaxTreatment)request.TaxTreatment,
                    request.InputDate,
                    request.BizDate,
                    request.TaxPeriod,
                    request.Counterparty,
                    request.EvidenceType,
                    request.EvidenceNo,
                    request.BizType,
                    source,
                    request.Remark);
                doc.ReplaceLines(request.Lines.Select(l => (l.GoodsName, l.Amount, l.TaxRate, l.TaxAmount)).ToList());
                return doc;
            }
            catch (ArgumentException ex)
            {
                throw new UninvoicedException(ex.Message);
            }
        }

        /// <summary>
        /// 加载仍在册的凭证（按 Id 索引）。只认 DeletedAt 为空的凭证：
        /// 回收站中的凭证不算有效关联，否则「关联凭证」列会显示空白。
        /// </summary>
        private async Task<IReadOnlyDictionary<Guid, Voucher>> LoadVouchersByIdAsync(Guid accountSetId, CancellationToken cancellationToken)
        {
            var vouchers = await _voucherRepository.GetAllAsync(accountSetId, cancellationToken);
            return vouchers.Where(v => v.DeletedAt is null).ToDictionary(v => v.Id, v => v);
        }

        /// <summary>
        /// 自愈：清除单据中指向已删除凭证的残留引用，有变更时落库（无变更为零开销）。
        /// 否则单据会因「已入账」被永久排除，既看不到关联凭证也无法重新生成。
        /// </summary>
        private async Task HealStaleVoucherLinksAsync(
            IReadOnlyList<UninvoicedDoc> docs,
            IReadOnlyDictionary<Guid, Voucher> vouchersById,
            CancellationToken cancellationToken)
        {
            // 列表查询是 AsNoTracking，须显式标记修改，否则自愈结果不会落库。
            var stale = docs.Where(d => d.ClearStaleVoucher(vouchersById.Keys.ToHashSet())).ToList();
            if (stale.Count > 0)
            {
                foreach (var doc in stale)
                {
                    _docRepository.Update(doc);
                }

                await _docRepository.SaveChangesAsync(cancellationToken);
            }
        }

        /// <summary>关联凭证字号文本（形如「记-12」）；未关联或凭证已删除时为 null。</summary>
        private static string? VoucherTextOf(UninvoicedDoc doc, IReadOnlyDictionary<Guid, Voucher> vouchersById)
            => doc.VoucherId is { } id && vouchersById.TryGetValue(id, out var voucher)
                ? $"{voucher.Word}-{voucher.Number}"
                : null;

        /// <summary>单条单据的关联凭证字号：只查这一张凭证，避免逐条循环时反复加载全部凭证。</summary>
        private async Task<string?> VoucherTextAsync(UninvoicedDoc doc, CancellationToken cancellationToken)
        {
            if (doc.VoucherId is not { } id)
            {
                return null;
            }

            var voucher = await _voucherRepository.GetByIdAsync(doc.AccountSetId, id, cancellationToken);
            return voucher is null || voucher.DeletedAt is not null ? null : $"{voucher.Word}-{voucher.Number}";
        }

        private static UninvoicedDocDto ToDto(UninvoicedDoc doc, string? voucherText, int attachmentCount = 0) => new()
        {
            Id = doc.Id,
            Direction = (int)doc.Direction,
            DirectionText = UninvoicedDocDto.DirectionTextOf(doc.Direction),
            TaxTreatment = (int)doc.TaxTreatment,
            TaxTreatmentText = UninvoicedDocDto.TaxTreatmentTextOf(doc.TaxTreatment),
            InputDate = doc.InputDate,
            BizDate = doc.BizDate,
            TaxPeriod = doc.TaxPeriod,
            Counterparty = doc.Counterparty,
            EvidenceType = doc.EvidenceType,
            EvidenceNo = doc.EvidenceNo,
            BizType = doc.BizType,
            Remark = doc.Remark,
            Source = doc.Source,
            TotalAmount = doc.TotalAmount,
            TotalTax = doc.TotalTax,
            TotalWithTax = doc.TotalWithTax,
            VoucherText = voucherText,
            Status = (int)doc.Status,
            StatusText = UninvoicedDocDto.StatusTextOf(doc.Status),
            AttachmentCount = attachmentCount,
            Lines = doc.Lines
                .Select(l => new UninvoicedLineDto
                {
                    Id = l.Id,
                    LineNumber = l.LineNumber,
                    GoodsName = l.GoodsName,
                    Amount = l.Amount,
                    TaxRate = l.TaxRate,
                    TaxAmount = l.TaxAmount,
                })
                .ToList(),
        };

        private async Task EnsureAccountSetExistsAsync(Guid accountSetId, CancellationToken cancellationToken)
        {
            if (accountSetId == Guid.Empty || await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken) is null)
            {
                throw new UninvoicedException("指定的账套不存在。");
            }
        }
    }
}
