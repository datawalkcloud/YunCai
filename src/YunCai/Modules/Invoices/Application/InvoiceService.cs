using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Assist.Domain;
using YunCai.Modules.Invoices.Domain;
using YunCai.Modules.Invoices.Infrastructure;
using YunCai.Modules.Funds.Domain;
using YunCai.Modules.Vouchers.Domain;
using Microsoft.EntityFrameworkCore;

namespace YunCai.Modules.Invoices.Application
{
    /// <summary>发票相关业务错误。</summary>
    public sealed class InvoiceException : Exception
    {
        public InvoiceException(string message) : base(message)
        {
        }
    }

    /// <summary>
    /// 发票应用服务：进销项发票池的查询 / 新建 / 修改 / 删除 / 认证 / 入账状态流转，
    /// 以及「发票资金一览表」（销项开票与资金收款的往来单位核对）。
    /// </summary>
    public sealed class InvoiceService
    {
        private readonly IAccountSetRepository _accountSetRepository;
        private readonly IInvoiceRepository _invoiceRepository;
        private readonly IJournalRepository _journalRepository;
        private readonly IVoucherRepository _voucherRepository;
        private readonly BookingAccountResolver _accountResolver;
        private readonly IAccountRepository _accountRepository;
        private readonly IVoucherTemplateRepository? _templateRepository;
        private readonly IInvoiceAttachmentRepository _attachmentRepository;

        public InvoiceService(
            IAccountSetRepository accountSetRepository,
            IInvoiceRepository invoiceRepository,
            IJournalRepository journalRepository,
            IAccountRepository accountRepository,
            IVoucherRepository voucherRepository,
            IInvoiceAttachmentRepository attachmentRepository,
            IVoucherTemplateRepository? templateRepository = null)
        {
            _accountSetRepository = accountSetRepository;
            _invoiceRepository = invoiceRepository;
            _journalRepository = journalRepository;
            _voucherRepository = voucherRepository;
            _accountResolver = new BookingAccountResolver(accountRepository);
            _accountRepository = accountRepository;
            _templateRepository = templateRepository;
            _attachmentRepository = attachmentRepository;
        }

        /// <summary>按方向与日期区间查询发票列表（含明细行）。</summary>
        public async Task<IReadOnlyList<InvoiceDto>> GetRangeAsync(
            Guid accountSetId,
            InvoiceDirection direction,
            DateOnly? startDate = null,
            DateOnly? endDate = null,
            InvoiceStatus? status = null,
            CancellationToken cancellationToken = default)
        {
            await EnsureAccountSetExistsAsync(accountSetId, cancellationToken);
            var invoices = await _invoiceRepository.GetRangeAsync(accountSetId, direction, startDate, endDate, status, cancellationToken);

            // 关联凭证字号需要凭证实体；顺带自愈指向已删除凭证的残留引用。
            var vouchersById = await LoadVouchersByIdAsync(accountSetId, cancellationToken);
            await HealStaleVoucherLinksAsync(invoices, vouchersById, cancellationToken);
            var attachmentCounts = await _attachmentRepository.CountByInvoiceIdsAsync(
                invoices.Select(i => i.Id).ToList(), cancellationToken);

            // 进项未显式指定状态时（正常页签 / 导出 / 打印）排除「暂不入账」，与暂不入账页签互斥。
            var output = direction == InvoiceDirection.Purchase && status is null
                ? invoices.Where(i => i.Status != InvoiceStatus.Suspended)
                : invoices;
            return output
                .Select(i => ToDto(i, VoucherTextOf(i, vouchersById), attachmentCounts.GetValueOrDefault(i.Id)))
                .ToList();
        }

        /// <summary>列表合计（金额 / 税额 / 价税合计）。</summary>
        public async Task<InvoiceSummaryDto> GetSummaryAsync(
            Guid accountSetId,
            InvoiceDirection direction,
            DateOnly? startDate = null,
            DateOnly? endDate = null,
            InvoiceStatus? status = null,
            CancellationToken cancellationToken = default)
        {
            var invoices = await _invoiceRepository.GetRangeAsync(accountSetId, direction, startDate, endDate, status, cancellationToken);

            // 与列表同口径：进项未显式指定状态时排除「暂不入账」，使合计不含暂缓记录。
            if (direction == InvoiceDirection.Purchase && status is null)
            {
                invoices = invoices.Where(i => i.Status != InvoiceStatus.Suspended).ToList();
            }

            return new InvoiceSummaryDto
            {
                Count = invoices.Count,
                TotalAmount = invoices.Sum(i => i.TotalAmount),
                TotalTax = invoices.Sum(i => i.TotalTax),
                TotalWithTax = invoices.Sum(i => i.TotalWithTax),
            };
        }

        /// <summary>新建发票（发票号唯一，明细行整体提交）。</summary>
        public async Task<InvoiceDto> CreateAsync(Guid accountSetId, InvoiceDirection direction, SaveInvoiceRequest request, CancellationToken cancellationToken = default)
        {
            await EnsureAccountSetExistsAsync(accountSetId, cancellationToken);

            // 销项「未开具发票」：顾客不要票 / 跨境不对个人开票的收入，手填票号一律忽略，
            // 由系统按「WK + 开票年月 + 当月序号」生成账套内唯一占位号，保证列表与凭证可追溯。
            var uninvoiced = Invoice.IsUninvoiced(request.InvoiceType);
            var invoiceNo = uninvoiced
                ? await NextUninvoicedNoAsync(accountSetId, direction, request.IssueDate, cancellationToken)
                : request.InvoiceNo?.Trim() ?? string.Empty;
            if (!uninvoiced && await _invoiceRepository.ExistsByInvoiceNoAsync(accountSetId, direction, invoiceNo, cancellationToken: cancellationToken))
            {
                throw new InvoiceException($"发票号码「{invoiceNo}」已存在。");
            }

            Invoice invoice;
            try
            {
                invoice = Invoice.Create(
                    accountSetId,
                    direction,
                    request.InvoiceType,
                    request.InputDate,
                    request.IssueDate,
                    invoiceNo,
                    request.PartnerName,
                    request.BizType,
                    "手工新增",
                    request.Remark);
                invoice.ReplaceLines(request.Lines.Select(ToDraft).ToList());
                invoice.SetBookingContext(request.PartnerTaxNo, request.ProjectId, request.DepartmentId, request.EmployeeId, request.VoucherTemplateId);
                invoice.SetInvoiceCode(request.InvoiceCode);
            }
            catch (ArgumentException ex)
            {
                throw new InvoiceException(ex.Message);
            }

            // 进项登记时勾选「暂不入账」：新建即置暂缓，不进入制证流程；销项忽略该字段。
            if (direction == InvoiceDirection.Purchase && request.Suspended == true)
            {
                invoice.ChangeStatus(InvoiceStatus.Suspended);
            }

            await _invoiceRepository.AddAsync(invoice, cancellationToken);
            await _invoiceRepository.SaveChangesAsync(cancellationToken);
            return ToDto(invoice, await VoucherTextAsync(invoice, cancellationToken));
        }

        /// <summary>修改发票；不存在时返回 null。</summary>
        public async Task<InvoiceDto?> UpdateAsync(Guid accountSetId, Guid id, SaveInvoiceRequest request, CancellationToken cancellationToken = default)
        {
            var invoice = await _invoiceRepository.GetByIdAsync(accountSetId, id, cancellationToken);
            if (invoice is null)
            {
                return null;
            }

            // 未开具发票的占位号只读：编辑时沿用原号，不重新编号、不参与票号判重。
            var uninvoiced = Invoice.IsUninvoiced(request.InvoiceType);
            var invoiceNo = uninvoiced ? invoice.InvoiceNo : request.InvoiceNo?.Trim() ?? string.Empty;
            if (!uninvoiced && await _invoiceRepository.ExistsByInvoiceNoAsync(accountSetId, invoice.Direction, invoiceNo, invoice.Id, cancellationToken))
            {
                throw new InvoiceException($"发票号码「{invoiceNo}」已存在。");
            }

            try
            {
                invoice.Update(
                    request.InvoiceType,
                    request.InputDate,
                    request.IssueDate,
                    invoiceNo,
                    request.PartnerName,
                    request.BizType,
                    request.Remark);
                invoice.ReplaceLines(request.Lines.Select(ToDraft).ToList());
                invoice.SetBookingContext(request.PartnerTaxNo, request.ProjectId, request.DepartmentId, request.EmployeeId, request.VoucherTemplateId);
                invoice.SetInvoiceCode(request.InvoiceCode);
            }
            catch (ArgumentException ex)
            {
                throw new InvoiceException(ex.Message);
            }

            // 进项编辑：随表单勾选在「正常入账 ↔ 暂不入账」间切换。字段为空（未提交）、已挂凭证、
            // 或处于非这两态（如已入账 / 已补票）时保持原状态不变。
            if (request.Suspended is { } sus
                && invoice.Direction == InvoiceDirection.Purchase
                && invoice.VoucherId is null
                && invoice.Status is InvoiceStatus.Pending or InvoiceStatus.Suspended)
            {
                var target = sus ? InvoiceStatus.Suspended : InvoiceStatus.Pending;
                if (invoice.Status != target)
                {
                    invoice.ToggleSuspend(target);
                }
            }

            await _invoiceRepository.SaveChangesAsync(cancellationToken);
            return ToDto(invoice, await VoucherTextAsync(invoice, cancellationToken));
        }

        /// <summary>明细行请求 → 域录入草稿（带上税务归类 + 规格/单位/数量）。</summary>
        private static Invoice.LineDraft ToDraft(SaveInvoiceLineRequest l) => new(
            l.GoodsName, l.Amount, l.TaxRate, l.TaxAmount,
            l.TaxItem, l.TaxMethod, l.StampTaxItem, l.StampTaxSubitem,
            l.Spec, l.Unit, l.Quantity);

        /// <summary>解析计税方法文本：含「简易」→ 1，否则 → 0（一般）。</summary>
        private static int? ParseTaxMethod(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            return text.Contains("简易") ? 1 : 0;
        }

        /// <summary>
        /// 删除发票；不存在时返回 false。
        /// 删除视为「撤销入账」：若该发票已生成凭证，先反过账再把凭证移入回收站，
        /// 避免账上残留一张无来源凭证（凭证已进回收站，仍可在回收站还原）。
        /// 凭证所属期间已结账时拒绝删除，防止事后改动已结账期间的账面。
        /// </summary>
        public async Task<bool> DeleteAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            var invoice = await _invoiceRepository.GetByIdAsync(accountSetId, id, cancellationToken);
            if (invoice is null)
            {
                return false;
            }

            await DetachLinkedVoucherAsync(accountSetId, invoice, cancellationToken);

            _invoiceRepository.Remove(invoice);
            await _invoiceRepository.SaveChangesAsync(cancellationToken);
            return true;
        }

        /// <summary>
        /// 解除发票与凭证的关联：正常凭证先反过账（删除凭证本身要求非正常态），再软删进回收站。
        /// 草稿凭证直接软删；引用已失效（凭证已被删干净）时只清引用，不报错。
        /// </summary>
        private async Task DetachLinkedVoucherAsync(Guid accountSetId, Invoice invoice, CancellationToken cancellationToken)
        {
            if (invoice.VoucherId is not { } voucherId)
            {
                return;
            }

            var voucher = await _voucherRepository.GetByIdAsync(accountSetId, voucherId, cancellationToken);
            if (voucher is null || voucher.DeletedAt is not null)
            {
                invoice.AttachVoucher(Guid.Empty);
                invoice.ChangeStatus(InvoiceStatus.Pending);
                return;
            }

            var accountSet = await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken)
                             ?? throw new InvoiceException("指定的账套不存在。");
            if (accountSet.IsDateClosed(voucher.Date))
            {
                throw new InvoiceException(
                    $"发票关联的凭证「{voucher.Word}-{voucher.Number}」所属期间已结账，不能删除。");
            }

            if (voucher.Status == VoucherStatus.Posted)
            {
                voucher.Unpost();
            }

            voucher.SoftDelete(DateTimeOffset.UtcNow);
            await _voucherRepository.SaveChangesAsync(cancellationToken);
        }

        /// <summary>
        /// 删除发票关联的凭证（凭证反过账后进回收站，所属期间已结账时拒绝），
        /// 发票解除关联并恢复为「未入账」，可重新生成凭证。发票不存在时返回 null。
        /// </summary>
        public async Task<InvoiceDto?> DetachVoucherAsync(
            Guid accountSetId,
            Guid id,
            CancellationToken cancellationToken = default)
        {
            var invoice = await _invoiceRepository.GetByIdAsync(accountSetId, id, cancellationToken);
            if (invoice is null)
            {
                return null;
            }

            await DetachLinkedVoucherAsync(accountSetId, invoice, cancellationToken);

            invoice.AttachVoucher(Guid.Empty);
            invoice.ChangeStatus(InvoiceStatus.Pending);
            await _invoiceRepository.SaveChangesAsync(cancellationToken);

            return ToDto(invoice, null);
        }

        /// <summary>批量删除发票；不存在的计入跳过。已结账期间等单条受阻也计入跳过，不整批失败。</summary>
        public async Task<BulkInvoiceResultDto> DeleteManyAsync(
            Guid accountSetId,
            IReadOnlyList<Guid> ids,
            CancellationToken cancellationToken = default)
        {
            var affected = 0;
            var skipped = 0;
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
                catch (InvoiceException)
                {
                    // 与批量出票同一口径：受阻的那张留下，其余照常处理。
                    skipped++;
                }
            }

            return new BulkInvoiceResultDto { Affected = affected, Skipped = skipped };
        }

        /// <summary>批量变更入账状态；不存在的计入跳过。状态非法时整批拒绝。</summary>
        public async Task<BulkInvoiceResultDto> ChangeStatusManyAsync(
            Guid accountSetId,
            IReadOnlyList<Guid> ids,
            InvoiceStatus status,
            CancellationToken cancellationToken = default)
        {
            if (status != InvoiceStatus.Pending && status != InvoiceStatus.Suspended)
            {
                throw new InvoiceException("入账状态只能在「正常入账」与「暂不入账」之间切换。");
            }

            var affected = 0;
            var skipped = 0;
            foreach (var id in ids.Distinct())
            {
                var invoice = await _invoiceRepository.GetByIdAsync(accountSetId, id, cancellationToken);
                // 不存在 / 跨账套（取不到）/ 销项 / 已生成凭证 / 已是目标态：计入跳过，不整批失败。
                if (invoice is null || !invoice.CanToggleSuspend() || invoice.Status == status)
                {
                    skipped++;
                    continue;
                }

                invoice.ToggleSuspend(status);
                affected++;
            }

            if (affected > 0)
            {
                await _invoiceRepository.SaveChangesAsync(cancellationToken);
            }

            return new BulkInvoiceResultDto { Affected = affected, Skipped = skipped };
        }

        /// <summary>批量认证进项发票；销项发票与不存在的计入跳过（不整批失败）。</summary>
        public async Task<BulkInvoiceResultDto> AuthenticateManyAsync(
            Guid accountSetId,
            IReadOnlyList<Guid> ids,
            DateOnly authDate,
            int? taxPeriod,
            CancellationToken cancellationToken = default)
        {
            var affected = 0;
            var skipped = 0;
            foreach (var id in ids.Distinct())
            {
                var invoice = await _invoiceRepository.GetByIdAsync(accountSetId, id, cancellationToken);

                // 仅进项发票可认证；销项发票跳过而不是抛错，避免整批失败。
                if (invoice is null || invoice.Direction != InvoiceDirection.Purchase)
                {
                    skipped++;
                    continue;
                }

                invoice.Authenticate(authDate, taxPeriod);
                affected++;
            }

            if (affected > 0)
            {
                await _invoiceRepository.SaveChangesAsync(cancellationToken);
            }

            return new BulkInvoiceResultDto { Affected = affected, Skipped = skipped };
        }

        /// <summary>
        /// 导入发票：按「发票号码」把多个商品明细行聚合成一张发票，
        /// 发票号在同一方向内重复时整张跳过并告警；金额非正数、缺往来单位的行同样跳过。
        /// 明细行税率或税额缺失时按税率反算税额。
        /// </summary>
        public async Task<InvoiceImportResult> ImportAsync(
            Guid accountSetId,
            InvoiceDirection direction,
            IReadOnlyList<InvoiceImportRow> rows,
            CancellationToken cancellationToken = default)
        {
            await EnsureAccountSetExistsAsync(accountSetId, cancellationToken);
            if (rows.Count == 0)
            {
                return new InvoiceImportResult();
            }

            var warnings = new List<string>();
            var skipped = 0;
            var imported = 0;
            // 成功导入发票的开票日期范围，供前端把列表期间自动切到数据所在月份。
            DateOnly? firstDate = null;
            DateOnly? lastDate = null;

            // 同一方向内已有的发票号 → 开票日期，既避免与库中数据冲突，
            // 又能在「已存在」时把视图定位到那张票真正所在的月份。
            var existing = new Dictionary<string, DateOnly>(StringComparer.OrdinalIgnoreCase);
            foreach (var i in await _invoiceRepository.GetRangeAsync(accountSetId, direction, null, null, null, cancellationToken))
            {
                existing[i.InvoiceNo] = i.IssueDate;
            }

            // 按发票号聚合（保持首次出现的顺序）。
            var grouped = new List<(string InvoiceNo, List<InvoiceImportRow> Lines)>();
            var order = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in rows)
            {
                var no = row.InvoiceNo?.Trim() ?? string.Empty;
                if (no.Length == 0)
                {
                    skipped++;
                    warnings.Add("存在发票号码为空的行，已跳过。");
                    continue;
                }

                if (!order.TryGetValue(no, out var idx))
                {
                    idx = grouped.Count;
                    order[no] = idx;
                    grouped.Add((no, []));
                }

                grouped[idx].Lines.Add(row);
            }

            foreach (var (invoiceNo, lines) in grouped)
            {
                // 票头取该发票首行的值；缺开票日期时退回录入日期。
                var head = lines[0];
                var issueDate = head.IssueDate ?? head.InputDate;
                var inputDate = head.InputDate ?? issueDate;
                var partner = head.PartnerName?.Trim();

                if (issueDate is null)
                {
                    skipped += lines.Count;
                    warnings.Add($"发票「{invoiceNo}」缺少开票日期，已跳过。");
                    continue;
                }

                if (string.IsNullOrWhiteSpace(partner))
                {
                    skipped += lines.Count;
                    warnings.Add($"发票「{invoiceNo}」缺少{directionText(direction)}名称，已跳过。");
                    continue;
                }

                if (existing.TryGetValue(invoiceNo, out var dupDate))
                {
                    skipped += lines.Count;
                    warnings.Add($"发票号码「{invoiceNo}」已存在，已跳过。");
                    // 记录已存在发票的日期，让前端把视图切到那张票所在月份，
                    // 否则会出现「提示已存在、列表里却看不到」。
                    if (firstDate is null || dupDate < firstDate)
                    {
                        firstDate = dupDate;
                    }

                    if (lastDate is null || dupDate > lastDate)
                    {
                        lastDate = dupDate;
                    }

                    continue;
                }

                var parsed = new List<Invoice.LineDraft>();
                var invalid = false;
                foreach (var line in lines)
                {
                    if (line.Amount <= 0m)
                    {
                        invalid = true;
                        warnings.Add($"发票「{invoiceNo}」存在金额不是正数的明细行，已跳过整张发票。");
                        break;
                    }

                    var taxAmount = line.TaxAmount ?? Math.Round(line.Amount * line.TaxRate / 100m, 2, MidpointRounding.AwayFromZero);
                    var taxMethod = ParseTaxMethod(line.TaxMethodText);
                    parsed.Add(new Invoice.LineDraft(
                        line.GoodsName?.Trim() ?? "商品", line.Amount, line.TaxRate, taxAmount,
                        line.TaxItem, taxMethod, line.StampTaxItem, line.StampTaxSubitem,
                        line.Spec, line.Unit, line.Quantity));
                }

                if (invalid)
                {
                    skipped += lines.Count;
                    continue;
                }

                try
                {
                    var invoice = Invoice.Create(
                        accountSetId,
                        direction,
                        string.IsNullOrWhiteSpace(head.InvoiceType) ? "增值税专用发票" : head.InvoiceType.Trim(),
                        inputDate.Value,
                        issueDate.Value,
                        invoiceNo,
                        partner,
                        head.BizType,
                        "导入",
                        head.Remark);
                    invoice.ReplaceLines(parsed);
                    invoice.SetBookingContext(head.PartnerTaxNo, null, null, null, null);
                    invoice.SetInvoiceCode(head.InvoiceCode);

                    if (direction == InvoiceDirection.Purchase && head.AuthDate is { } authDate)
                    {
                        invoice.Authenticate(authDate, head.TaxPeriod);
                    }

                    await _invoiceRepository.AddAsync(invoice, cancellationToken);
                    existing[invoiceNo] = issueDate.Value;
                    imported++;
                    var issued = issueDate.Value;
                    if (firstDate is null || issued < firstDate)
                    {
                        firstDate = issued;
                    }

                    if (lastDate is null || issued > lastDate)
                    {
                        lastDate = issued;
                    }
                }
                catch (ArgumentException ex)
                {
                    skipped += lines.Count;
                    warnings.Add($"发票「{invoiceNo}」导入失败：{ex.Message}");
                }
            }

            if (imported > 0)
            {
                await _invoiceRepository.SaveChangesAsync(cancellationToken);
            }

            // 告警去重，避免同一条提示重复几十行。
            return new InvoiceImportResult
            {
                TotalRows = rows.Count,
                Imported = imported,
                Skipped = skipped,
                Warnings = warnings.Distinct().Take(20).ToList(),
                FirstDate = firstDate,
                LastDate = lastDate,
            };

            static string directionText(InvoiceDirection direction)
                => direction == InvoiceDirection.Sales ? "客户" : "供应商";
        }

        /// <summary>
        /// 由发票生成一张已过账凭证并回写关联：
        /// 销项 借 对方科目 价税合计 / 贷 收入科目 金额、贷 销项税额科目 税额；
        /// 进项 借 商品科目 金额、借 进项税额科目 税额 / 贷 对方科目 价税合计。
        /// 已入账（已生成凭证）或暂不入账的发票不再重复出票；税额为 0 时不产生税额行。
        /// </summary>
        public async Task<InvoiceVoucherResultDto> GenerateVoucherAsync(
            Guid accountSetId,
            Guid id,
            string preparer,
            GenerateInvoiceVoucherRequest request,
            CancellationToken cancellationToken = default)
        {
            // 并发防重：在同一事务内先锁住发票行（SELECT … FOR UPDATE）再读取状态，
            // 令「读状态 → 建凭证 → 回写已入账」整段串行——后到者会阻塞到前者提交，重读即见「已入账」而被拒，
            // 不再出现两个并发请求各读到「未入账」、各自生成一张凭证。凭证写入共用同一 DbContext 事务。
            await _invoiceRepository.EnsureTransactionAsync(cancellationToken);
            try
            {
                await _invoiceRepository.LockForUpdateAsync(accountSetId, id, cancellationToken);
                var result = await GenerateVoucherLockedAsync(accountSetId, id, preparer, request, cancellationToken);
                await _invoiceRepository.CommitTransactionAsync(cancellationToken);
                return result;
            }
            catch (DbUpdateConcurrencyException)
            {
                // 并发令牌冲突：该发票已被另一请求入账，回滚本次凭证，绝不重复入账。
                await _invoiceRepository.RollbackTransactionAsync(cancellationToken);
                throw new InvoiceException("该发票已被其他操作入账，请刷新后重试，避免重复生成凭证。");
            }
            catch
            {
                await _invoiceRepository.RollbackTransactionAsync(cancellationToken);
                throw;
            }
        }

        private async Task<InvoiceVoucherResultDto> GenerateVoucherLockedAsync(
            Guid accountSetId,
            Guid id,
            string preparer,
            GenerateInvoiceVoucherRequest request,
            CancellationToken cancellationToken)
        {
            var invoice = await _invoiceRepository.GetByIdAsync(accountSetId, id, cancellationToken)
                          ?? throw new InvoiceException("指定的发票不存在。");

            if (invoice.Status == InvoiceStatus.Posted)
            {
                throw new InvoiceException("该发票已入账，请勿重复生成凭证。");
            }

            if (invoice.Status == InvoiceStatus.Suspended)
            {
                throw new InvoiceException("该发票已标记暂不入账，如需入账请先恢复为未入账。");
            }

            if (invoice.Status == InvoiceStatus.Offset)
            {
                throw new InvoiceException("该未开票收入已由真实发票补票冲销，收入改由该发票确认，无需再单独生成凭证。");
            }

            var amount = invoice.TotalAmount;
            var tax = invoice.TotalTax;
            if (amount == 0m && tax == 0m)
            {
                throw new InvoiceException("发票金额为 0，无法生成凭证。");
            }

            var isSales = invoice.Direction == InvoiceDirection.Sales;
            var accountSet = await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken)
                             ?? throw new InvoiceException("指定的账套不存在。");
            var word = string.IsNullOrWhiteSpace(request.Word) ? "记" : request.Word.Trim();
            var date = request.Date ?? invoice.IssueDate;

            // 凭证过账后即进入账簿与报表，已结账期间与凭证字列表必须与手工制单同样受控。
            EnsureBookable(accountSet, word, date);

            // 未显式指定科目时，先按发票内容命中凭证模板；未命中则由科目解析器按业务角色解析（税额绝不只按编码猜）。
            var accounts = await _accountRepository.GetAllAsync(accountSetId, cancellationToken);
            var templates = _templateRepository is null
                ? []
                : await _templateRepository.GetAllAsync(accountSetId, cancellationToken);
            var (template, templateError) = ResolveTemplate(invoice, templates);
            if (templateError is not null)
            {
                throw new InvoiceException(templateError);
            }

            var counter = ResolveRequiredAccount(accounts, request.CounterAccountId ?? template?.CounterAccountId,
                isSales ? "1122" : "2202", isSales ? "应收账款" : "应付账款");
            var subject = ResolveRequiredAccount(accounts, request.SubjectAccountId ?? template?.SubjectAccountId,
                isSales ? "5001" : "1405", isSales ? "主营业务收入" : "库存商品");

            Account? taxAccount = null;
            if (tax != 0m)
            {
                taxAccount = ResolveRequiredAccount(accounts, request.TaxAccountId ?? template?.TaxAccountId,
                    isSales ? "222100105" : "222100101", isSales ? "销项税额" : "进项税额");
            }

            // 请求未显式指定任一档科目时，才允许命中模板按取值来源 + 比例多行分摊；否则以手工指定的三档全额出票。
            var honorTemplateLines = request.CounterAccountId is null && request.SubjectAccountId is null && request.TaxAccountId is null;
            return await CreateVoucherAsync(
                accountSet, invoice, preparer, counter, subject, taxAccount,
                honorTemplateLines ? template : null,
                accounts.ToDictionary(a => a.Id),
                word, date, cancellationToken);
        }

        /// <summary>
        /// 生成凭证前的智能试算（只读）：逐张发票给出可出票性、命中的模板、按角色解析后的真实三档科目
        /// 以及预览标识；失败项保留原因而不抛错，供弹窗逐张提示并改选科目。
        /// </summary>
        public async Task<InvoiceVoucherPreviewResultDto> PreviewVouchersAsync(
            Guid accountSetId,
            IReadOnlyList<Guid> ids,
            CancellationToken cancellationToken = default)
        {
            var accountSet = await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken)
                             ?? throw new InvoiceException("指定的账套不存在。");
            var accounts = await _accountRepository.GetAllAsync(accountSet.Id, cancellationToken);
            var templates = _templateRepository is null
                ? []
                : await _templateRepository.GetAllAsync(accountSet.Id, cancellationToken);

            var invoices = new List<Invoice>();
            foreach (var id in (ids ?? []).Distinct())
            {
                var invoice = await _invoiceRepository.GetByIdAsync(accountSet.Id, id, cancellationToken);
                if (invoice is not null)
                {
                    invoices.Add(invoice);
                }
            }

            var suggestions = invoices.Select(i => BuildSuggestion(i, accounts, templates)).ToList();
            return new InvoiceVoucherPreviewResultDto
            {
                Token = InvoiceVoucherPlanner.Token(accountSet.Id, suggestions),
                Suggestions = suggestions.Select(InvoiceVoucherPlanner.ToDto).ToList(),
                Accounts = accounts
                    .Where(a => a.IsEnabled && a.IsLeaf)
                    .OrderBy(a => a.Code, StringComparer.Ordinal)
                    .Select(a => new InvoiceVoucherAccountOptionDto { Id = a.Id, Code = a.Code, Name = a.Name })
                    .ToList(),
            };
        }

        /// <summary>
        /// 批量由发票生成凭证：逐条出票，单条失败不影响其余。
        /// 已入账 / 暂不入账的发票计入跳过而非失败（幂等，重复勾选不报错）。
        /// 兼容旧调用：无预览标识时按统一科目 / 模板 / 默认科目逐张出票。
        /// </summary>
        public Task<InvoiceVoucherBatchResultDto> GenerateVouchersAsync(
            Guid accountSetId,
            IReadOnlyList<Guid> ids,
            string preparer,
            GenerateInvoiceVoucherRequest options,
            CancellationToken cancellationToken = default)
            => GenerateVouchersAsync(
                accountSetId,
                ids ?? [],
                preparer,
                new GenerateInvoiceVouchersRequest { Ids = ids ?? [], Options = options ?? new GenerateInvoiceVoucherRequest() },
                cancellationToken);

        /// <summary>
        /// 批量由发票生成凭证（智能模式）：带预览标识时先重新试算并校验科目建议未过期，
        /// 再按逐张改选 / 建议科目出票；同一请求内既有逐张改选又有统一科目视为非法。
        /// </summary>
        public async Task<InvoiceVoucherBatchResultDto> GenerateVouchersAsync(
            Guid accountSetId,
            IReadOnlyList<Guid> ids,
            string preparer,
            GenerateInvoiceVouchersRequest request,
            CancellationToken cancellationToken = default)
        {
            var options = request.Options ?? new GenerateInvoiceVoucherRequest();
            var smart = !string.IsNullOrWhiteSpace(request.PreviewToken);
            var uniformGiven = options.CounterAccountId is not null
                               || options.SubjectAccountId is not null
                               || options.TaxAccountId is not null;
            if (request.Overrides is { Count: > 0 } && (!smart || uniformGiven))
            {
                throw new InvoiceException("逐张指定科目需要使用智能预览，且不能同时指定统一科目。");
            }

            if (smart && uniformGiven)
            {
                throw new InvoiceException("使用智能预览时不能同时指定统一科目。");
            }

            return smart
                ? await GenerateSmartBatchAsync(accountSetId, ids ?? [], preparer, request, options, cancellationToken)
                : await GenerateLegacyBatchAsync(accountSetId, ids ?? [], preparer, options, cancellationToken);
        }

        private async Task<InvoiceVoucherBatchResultDto> GenerateLegacyBatchAsync(
            Guid accountSetId,
            IReadOnlyList<Guid> ids,
            string preparer,
            GenerateInvoiceVoucherRequest options,
            CancellationToken cancellationToken)
        {
            var skipped = 0;
            var failures = new List<InvoiceVoucherFailureDto>();
            var vouchers = new List<InvoiceVoucherResultDto>();

            foreach (var id in ids.Distinct())
            {
                var invoice = await _invoiceRepository.GetByIdAsync(accountSetId, id, cancellationToken);

                // 不存在、已入账、暂不入账：不重复出票，计入跳过。
                if (invoice is null || invoice.Status != InvoiceStatus.Pending)
                {
                    skipped++;
                    continue;
                }

                try
                {
                    vouchers.Add(await GenerateVoucherAsync(accountSetId, id, preparer, options, cancellationToken));
                }
                catch (InvoiceException ex)
                {
                    failures.Add(new InvoiceVoucherFailureDto
                    {
                        InvoiceId = id,
                        InvoiceNo = invoice.InvoiceNo,
                        Reason = ex.Message,
                    });
                }
            }

            return new InvoiceVoucherBatchResultDto
            {
                Created = vouchers.Count,
                Skipped = skipped,
                Failures = failures,
                Vouchers = vouchers,
            };
        }

        private async Task<InvoiceVoucherBatchResultDto> GenerateSmartBatchAsync(
            Guid accountSetId,
            IReadOnlyList<Guid> ids,
            string preparer,
            GenerateInvoiceVouchersRequest request,
            GenerateInvoiceVoucherRequest options,
            CancellationToken cancellationToken)
        {
            // 批量出票同样防并发重复：整批置于一个事务内，逐张加行锁后再读状态，
            // 与单张 <see cref="GenerateVoucherAsync" /> 同一口径，避免并发请求同时读到「未入账」各出一张。
            await _invoiceRepository.EnsureTransactionAsync(cancellationToken);
            try
            {
                var result = await GenerateSmartBatchLockedAsync(
                    accountSetId, ids, preparer, request, options, cancellationToken);
                await _invoiceRepository.CommitTransactionAsync(cancellationToken);
                return result;
            }
            catch (DbUpdateConcurrencyException)
            {
                // 并发令牌冲突：整批回滚，避免与并发请求对同一发票重复出票（绝不留下幽灵凭证继续提交）。
                await _invoiceRepository.RollbackTransactionAsync(cancellationToken);
                throw new InvoiceException("存在发票已被其他操作入账，本次批量出票已回滚，请刷新后重试。");
            }
            catch
            {
                await _invoiceRepository.RollbackTransactionAsync(cancellationToken);
                throw;
            }
        }

        private async Task<InvoiceVoucherBatchResultDto> GenerateSmartBatchLockedAsync(
            Guid accountSetId,
            IReadOnlyList<Guid> ids,
            string preparer,
            GenerateInvoiceVouchersRequest request,
            GenerateInvoiceVoucherRequest options,
            CancellationToken cancellationToken)
        {
            var accountSet = await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken)
                              ?? throw new InvoiceException("指定的账套不存在。");
            var accounts = await _accountRepository.GetAllAsync(accountSetId, cancellationToken);
            var accountsById = accounts.ToDictionary(a => a.Id);
            var templates = _templateRepository is null
                ? []
                : await _templateRepository.GetAllAsync(accountSetId, cancellationToken);

            var invoices = new List<Invoice>();
            foreach (var id in ids.Distinct())
            {
                await _invoiceRepository.LockForUpdateAsync(accountSetId, id, cancellationToken);
                var invoice = await _invoiceRepository.GetByIdAsync(accountSetId, id, cancellationToken);
                if (invoice is not null)
                {
                    invoices.Add(invoice);
                }
            }

            var suggestions = invoices.Select(i => BuildSuggestion(i, accounts, templates)).ToList();
            if (!string.Equals(
                    InvoiceVoucherPlanner.Token(accountSetId, suggestions),
                    request.PreviewToken,
                    StringComparison.Ordinal))
            {
                throw new InvoiceException("发票或科目建议已变化，请重新预览后确认。");
            }

            var selectedIds = invoices.Select(i => i.Id).ToHashSet();
            var overrides = new Dictionary<Guid, InvoiceVoucherAccountOverride>();
            foreach (var item in request.Overrides ?? [])
            {
                if (item is null || !selectedIds.Contains(item.InvoiceId) || !overrides.TryAdd(item.InvoiceId, item))
                {
                    throw new InvoiceException("存在无效的逐张科目选择，请重新预览。");
                }

                ValidateOverrideAccount(accountsById, item.CounterAccountId, "对方");
                ValidateOverrideAccount(accountsById, item.SubjectAccountId, "收入或商品");
                ValidateOverrideAccount(accountsById, item.TaxAccountId, "税额");
            }

            var word = string.IsNullOrWhiteSpace(options.Word) ? "记" : options.Word.Trim();
            var skipped = 0;
            var failures = new List<InvoiceVoucherFailureDto>();
            var vouchers = new List<InvoiceVoucherResultDto>();

            foreach (var suggestion in suggestions)
            {
                var invoice = suggestion.Invoice;
                if (invoice.Status != InvoiceStatus.Pending)
                {
                    skipped++;
                    continue;
                }

                if (!suggestion.Eligible)
                {
                    failures.Add(Failure(invoice, suggestion.IneligibleReason ?? "不满足出票条件。"));
                    continue;
                }

                overrides.TryGetValue(invoice.Id, out var item);
                var counter = item?.CounterAccountId is { } counterId
                    ? accountsById[counterId]
                    : suggestion.Counter;
                if (counter is null)
                {
                    failures.Add(Failure(invoice, suggestion.CounterError ?? "未能确定对方科目，请改选科目。"));
                    continue;
                }

                var subject = item?.SubjectAccountId is { } subjectId
                    ? accountsById[subjectId]
                    : suggestion.Subject;
                if (subject is null)
                {
                    failures.Add(Failure(invoice, suggestion.SubjectError ?? "未能确定收入或商品科目，请改选科目。"));
                    continue;
                }

                Account? taxAccount = null;
                if (invoice.TotalTax != 0m)
                {
                    taxAccount = item?.TaxAccountId is { } taxId ? accountsById[taxId] : suggestion.Tax;
                    if (taxAccount is null)
                    {
                        failures.Add(Failure(invoice, suggestion.TaxError ?? "未能确定税额科目，请改选科目。"));
                        continue;
                    }
                }

                var date = options.Date ?? invoice.IssueDate;
                try
                {
                    EnsureBookable(accountSet, word, date);
                    // 未人工改选科目时沿用命中模板的多行分摊；一旦逐张改选了任一档科目，则按改选后的三档全额出票。
                    vouchers.Add(await CreateVoucherAsync(
                        accountSet, invoice, preparer, counter, subject, taxAccount,
                        item is null ? suggestion.Template : null, accountsById, word, date, cancellationToken));
                }
                catch (InvoiceException ex)
                {
                    failures.Add(Failure(invoice, ex.Message));
                }
            }

            return new InvoiceVoucherBatchResultDto
            {
                Created = vouchers.Count,
                Skipped = skipped,
                Failures = failures,
                Vouchers = vouchers,
            };
        }

        /// <summary>逐张试算一张发票：不可出票的返回原因；可出票的解析模板与三档科目（失败项保留中文提示）。</summary>
        private InvoiceVoucherPlanner.Suggestion BuildSuggestion(
            Invoice invoice,
            IReadOnlyCollection<Account> accounts,
            IReadOnlyList<VoucherTemplate> templates)
        {
            var statusReason = invoice.Status switch
            {
                InvoiceStatus.Pending => null,
                InvoiceStatus.Posted => "已入账，跳过（不重复生成凭证）。",
                InvoiceStatus.Suspended => "暂不入账，跳过。",
                InvoiceStatus.Offset => "已补票冲销，收入改由真实发票确认，无需再单独生成凭证。",
                _ => "当前状态不可生成凭证。",
            };
            if (statusReason is null && invoice.TotalAmount == 0m && invoice.TotalTax == 0m)
            {
                statusReason = "发票金额为 0，无法生成凭证。";
            }

            if (statusReason is not null)
            {
                return new(invoice, false, statusReason, null, null, null, null, null, null, null, statusReason);
            }

            var isSales = invoice.Direction == InvoiceDirection.Sales;
            var (template, templateError) = ResolveTemplate(invoice, templates);
            if (templateError is not null)
            {
                return new(invoice, false, templateError, null, null, null, null, null, null, null, templateError);
            }

            var (counter, counterError) = _accountResolver.TryResolve(accounts, template?.CounterAccountId,
                isSales ? "1122" : "2202", isSales ? "应收账款" : "应付账款");
            var (subject, subjectError) = _accountResolver.TryResolve(accounts, template?.SubjectAccountId,
                isSales ? "5001" : "1405", isSales ? "主营业务收入" : "库存商品");
            Account? taxAccount = null;
            string? taxError = null;
            if (invoice.TotalTax != 0m)
            {
                (taxAccount, taxError) = _accountResolver.TryResolve(accounts, template?.TaxAccountId,
                    isSales ? "222100105" : "222100101", isSales ? "销项税额" : "进项税额");
            }

            // 预览即把模板分摊展开成完整分录行（若成立），让弹窗所见即最终入账，并供预览标识覆盖全部内容。
            // 比例合计不为 100% 属模板配置错误：预览阶段即标记不可出票并给出原因，避免「预览显示可出票、正式生成才拒绝」。
            var apply = VoucherTemplate.TemplateApplyResult.NotApplicable;
            List<VoucherTemplate.VoucherTemplateAllocationLine>? allocationLines = null;
            string? composeInvalid = null;
            if (template is not null)
            {
                apply = template.TryComposeInvoiceEntries(
                    invoice.TotalAmount, invoice.TotalTax,
                    $"{invoice.PartnerName}{(string.IsNullOrWhiteSpace(invoice.BizType) ? "" : $"-{invoice.BizType}")}",
                    out allocationLines, out composeInvalid);
            }

            var composed = apply == VoucherTemplate.TemplateApplyResult.Applied ? allocationLines : null;

            var source = template is null ? "自动匹配默认科目" : $"模板「{template.Name}」";
            var errors = new[] { counterError, subjectError, taxError }
                .Where(e => !string.IsNullOrWhiteSpace(e))
                .Distinct()
                .ToList();
            var reason = errors.Count == 0 ? source : $"{source}；{string.Join("；", errors)}";

            if (apply == VoucherTemplate.TemplateApplyResult.Invalid)
            {
                var invalidReason = composeInvalid ?? "凭证模板配置有误，无法生成凭证。";
                return new(invoice, false, invalidReason, template?.Name, counter, counterError, subject, subjectError, taxAccount, taxError, invalidReason)
                {
                    Template = template,
                };
            }

            return new(invoice, true, null, template?.Name, counter, counterError, subject, subjectError, taxAccount, taxError, reason)
            {
                Template = template,
                ComposedLines = composed,
            };
        }

        /// <summary>按统一规则创建一张已过账凭证并回写发票；调用方负责确认发票状态、金额与期间可记账。</summary>
        private async Task<InvoiceVoucherResultDto> CreateVoucherAsync(
            AccountSet accountSet,
            Invoice invoice,
            string preparer,
            Account counter,
            Account subject,
            Account? taxAccount,
            VoucherTemplate? template,
            IReadOnlyDictionary<Guid, Account> accountsById,
            string word,
            DateOnly date,
            CancellationToken cancellationToken)
        {
            var isSales = invoice.Direction == InvoiceDirection.Sales;
            var amount = invoice.TotalAmount;
            var tax = invoice.TotalTax;
            var number = await _voucherRepository.GetMaxNumberAsync(accountSet.Id, word, cancellationToken) + 1;

            Voucher voucher;
            try
            {
                voucher = Voucher.Create(accountSet.Id, word, number, date, preparer);
            }
            catch (ArgumentException ex)
            {
                throw new InvoiceException(ex.Message);
            }

            var summary = $"{invoice.PartnerName}{(string.IsNullOrWhiteSpace(invoice.BizType) ? "" : $"-{invoice.BizType}")}";

            // 表头辅助核算（项目 / 部门 / 职员）挂到收入 / 成本行，往来行与税额行不带。
            List<AssistRef>? assists = null;
            if (invoice.ProjectId is not null || invoice.DepartmentId is not null || invoice.EmployeeId is not null)
            {
                assists = [];
                if (invoice.ProjectId is { } pid) assists.Add(new AssistRef(AssistType.Project, pid));
                if (invoice.DepartmentId is { } did) assists.Add(new AssistRef(AssistType.Department, did));
                if (invoice.EmployeeId is { } eid) assists.Add(new AssistRef(AssistType.Employee, eid));
            }

            // 命中模板且构成「合法分摊」（每个用到来源比例合计 100%、借贷平衡且两侧齐备）时，按模板行逐行产出分录，
            // 让取值比例与多行分摊真正落到凭证上；辅助核算只挂主体（发票金额）行。
            // 比例合计不为 100% 的模板视为配置错误，直接阻止出票（绝不静默退回默认规则）；
            // 未构成完整分摊的（如模板只覆盖一侧科目）视为合法的部分覆盖，沿用固定三档全额逻辑。
            var composedByTemplate = false;
            if (template is not null)
            {
                var apply = template.TryComposeInvoiceEntries(amount, tax, summary, out var allocationLines, out var invalidReason);
                if (apply == VoucherTemplate.TemplateApplyResult.Invalid)
                {
                    throw new InvoiceException(invalidReason ?? "凭证模板配置有误，无法生成凭证。");
                }

                if (apply == VoucherTemplate.TemplateApplyResult.Applied)
                {
                    // 分摊行可能引用模板里除三档以外的任意科目，逐行校验账套归属 / 末级 / 启用，绕过出票前校验的缺口在此补齐。
                    foreach (var line in allocationLines)
                    {
                        ValidateAllocationAccount(accountsById, line.AccountId, template.Name);
                    }

                    foreach (var line in allocationLines)
                    {
                        var lineAssists = line.Source == TemplateValueSource.InvoiceAmount ? assists : null;
                        voucher.AddEntry(
                            line.Summary,
                            line.AccountId,
                            line.IsDebit ? line.Amount : 0m,
                            line.IsDebit ? 0m : line.Amount,
                            lineAssists);
                    }

                    composedByTemplate = true;
                }
            }

            if (!composedByTemplate)
            {
                BookingEntries.Compose(voucher,
                    isSales ? BookingDirection.Sales : BookingDirection.Purchase,
                    summary,
                    counter.Id, subject.Id, taxAccount?.Id,
                    amount, tax,
                    assists);
            }

            // 制单即入账，与手工凭证、日记账批量出票同一口径。
            // 草稿凭证不参与账簿与报表（只统计 VoucherStatus.Posted），
            // 不在此过账的话，「发票已入账」但收入/成本实际进不了利润表。
            try
            {
                voucher.Post();
            }
            catch (InvalidOperationException ex)
            {
                throw new InvoiceException(ex.Message);
            }

            await _voucherRepository.AddAsync(voucher, cancellationToken);
            invoice.AttachVoucher(voucher.Id);
            invoice.ChangeStatus(InvoiceStatus.Posted);
            await _voucherRepository.SaveChangesAsync(cancellationToken);

            return new InvoiceVoucherResultDto
            {
                InvoiceId = invoice.Id,
                VoucherId = voucher.Id,
                VoucherNo = $"{voucher.Word}-{voucher.Number}",
            };
        }

        /// <summary>
        /// 在已加载的统一凭证模板中为一张发票挑选最佳模板：候选＝启用 + 方向匹配 + 商品/客户/种类三组关键字至少一组命中，
        /// 命中得分取三组「最长命中关键字长度」之和；多张命中时按「优先级升序、得分降序」择一。无命中返回 null（回落默认科目）。
        /// </summary>
        private static VoucherTemplate? MatchInvoiceTemplate(Invoice invoice, IReadOnlyList<VoucherTemplate> templates)
        {
            if (templates.Count == 0)
            {
                return null;
            }

            var goodsText = string.Join(' ', invoice.Lines.Select(l => l.GoodsName));
            var typeText = $"{invoice.InvoiceType} {invoice.BizType} {invoice.Remark}";
            var partnerText = invoice.PartnerName;
            var direction = (int)invoice.Direction;

            VoucherTemplate? best = null;
            var bestScore = 0;
            foreach (var template in templates)
            {
                if (!template.IsEnabled || !template.InvoiceDirectionMatches(direction))
                {
                    continue;
                }

                var score = template.InvoiceMatchScore(goodsText, partnerText, typeText);
                if (score == 0)
                {
                    continue;
                }

                if (best is null
                    || template.Priority < best.Priority
                    || (template.Priority == best.Priority && score > bestScore))
                {
                    best = template;
                    bestScore = score;
                }
            }

            return best;
        }

        /// <summary>
        /// 解析一张发票应采用的凭证模板，落实优先级：录入页手工指定的模板（<see cref="Invoice.VoucherTemplateId" />）优先于自动匹配。
        /// 指定模板不存在 / 已停用 / 方向不符时返回错误并阻止出票，绝不悄悄改走自动匹配或默认规则；未指定时回落关键字自动匹配。
        /// </summary>
        private static (VoucherTemplate? Template, string? Error) ResolveTemplate(
            Invoice invoice, IReadOnlyList<VoucherTemplate> templates)
        {
            if (invoice.VoucherTemplateId is { } templateId && templateId != Guid.Empty)
            {
                var specified = templates.FirstOrDefault(t => t.Id == templateId);
                if (specified is null)
                {
                    return (null, "指定的凭证模板已不存在（可能已被删除），请在录入页重新选择或删除该指定。");
                }

                if (!specified.IsEnabled)
                {
                    return (null, $"指定的凭证模板「{specified.Name}」已停用，无法用于出票，请启用模板或改选其它模板。");
                }

                if (!specified.InvoiceDirectionMatches((int)invoice.Direction))
                {
                    var want = invoice.Direction == InvoiceDirection.Sales ? "销项" : "进项";
                    return (null, $"指定的凭证模板「{specified.Name}」不用于{want}发票，请改选匹配方向的模板。");
                }

                return (specified, null);
            }

            return (MatchInvoiceTemplate(invoice, templates), null);
        }

        /// <summary>校验模板分摊行引用的科目：须在本账套内、末级且启用；否则阻止生成（堵住分摊行绕过出票前校验的缺口）。</summary>
        private static void ValidateAllocationAccount(
            IReadOnlyDictionary<Guid, Account> accountsById, Guid accountId, string templateName)
        {
            if (!accountsById.TryGetValue(accountId, out var account))
            {
                throw new InvoiceException($"模板「{templateName}」引用的科目不存在或不属于本账套，请修正模板。");
            }

            if (!account.IsLeaf)
            {
                throw new InvoiceException($"模板「{templateName}」中的科目「{account.Code} {account.Name}」不是末级科目，不能用于记账。");
            }

            if (!account.IsEnabled)
            {
                throw new InvoiceException($"模板「{templateName}」中的科目「{account.Code} {account.Name}」已停用，请启用该科目或修正模板。");
            }
        }

        private static void EnsureBookable(AccountSet accountSet, string word, DateOnly date)
        {
            try
            {
                accountSet.GuardVoucherBookable(word, date);
            }
            catch (InvalidOperationException ex)
            {
                throw new InvoiceException(ex.Message);
            }
        }

        private static void ValidateOverrideAccount(
            IReadOnlyDictionary<Guid, Account> accountsById, Guid? accountId, string roleLabel)
        {
            if (accountId is not { } id)
            {
                return;
            }

            if (id == Guid.Empty)
            {
                throw new InvoiceException($"逐张指定的{roleLabel}科目无效，请重新选择。");
            }

            if (!accountsById.TryGetValue(id, out var account))
            {
                throw new InvoiceException($"逐张指定的{roleLabel}科目不存在，请重新选择。");
            }

            if (!account.IsLeaf)
            {
                throw new InvoiceException($"{roleLabel}科目「{account.Code} {account.Name}」不是末级科目，不能用于记账。");
            }

            if (!account.IsEnabled)
            {
                throw new InvoiceException($"{roleLabel}科目「{account.Code} {account.Name}」已停用，不能用于记账。");
            }
        }

        private static InvoiceVoucherFailureDto Failure(Invoice invoice, string reason) => new()
        {
            InvoiceId = invoice.Id,
            InvoiceNo = invoice.InvoiceNo,
            Reason = reason,
        };

        /// <summary>
        /// 补票冲销建议：找出「真实发票」与「未开具发票」中同客户 + 同属期（开票年月）+ 同价税合计、
        /// 且未开票行尚未被承接的配对，供前端提示确认，避免补开发票后收入被重复确认。
        /// </summary>
        public async Task<IReadOnlyList<InvoiceOffsetSuggestionDto>> GetOffsetSuggestionsAsync(
            Guid accountSetId,
            DateOnly? startDate = null,
            DateOnly? endDate = null,
            CancellationToken cancellationToken = default)
        {
            await EnsureAccountSetExistsAsync(accountSetId, cancellationToken);
            var sales = await _invoiceRepository.GetRangeAsync(accountSetId, InvoiceDirection.Sales, startDate, endDate, null, cancellationToken);

            // 可被承接的未开票收入：未被冲销，且处于未入账 / 已入账（已入账的冲销时先反过账）。
            var uninvoiced = sales
                .Where(i => i.IsUninvoicedRecord && i.OffsetByInvoiceId is null
                    && i.Status is InvoiceStatus.Pending or InvoiceStatus.Posted)
                .ToList();

            var suggestions = new List<InvoiceOffsetSuggestionDto>();
            foreach (var real in sales.Where(i => !i.IsUninvoicedRecord && i.Status is InvoiceStatus.Pending or InvoiceStatus.Posted))
            {
                var candidates = uninvoiced
                    .Where(u => string.Equals(u.PartnerName, real.PartnerName, StringComparison.Ordinal)
                        && u.IssueDate.Year == real.IssueDate.Year && u.IssueDate.Month == real.IssueDate.Month
                        && u.TotalWithTax == real.TotalWithTax)
                    .Select(u => new UninvoicedMatchDto
                    {
                        InvoiceId = u.Id,
                        InvoiceNo = u.InvoiceNo,
                        TotalWithTax = u.TotalWithTax,
                        StatusText = InvoiceDto.StatusTextOf(u.Status),
                    })
                    .ToList();

                if (candidates.Count > 0)
                {
                    suggestions.Add(new InvoiceOffsetSuggestionDto
                    {
                        RealInvoiceId = real.Id,
                        RealInvoiceNo = real.InvoiceNo,
                        PartnerName = real.PartnerName,
                        IssueDate = real.IssueDate,
                        TotalWithTax = real.TotalWithTax,
                        Candidates = candidates,
                    });
                }
            }

            return suggestions;
        }

        /// <summary>
        /// 执行补票冲销：把选中的未开票收入标记为已被某张真实发票承接（置为已补票、记录来源发票），
        /// 不再单独出凭证。未开票行若已生成凭证，先反过账回收，避免与真实发票重复确认收入；
        /// 已结账期间无法反过账的计入跳过，不动其余、也不破坏已关账的账面。
        /// </summary>
        public async Task<BulkInvoiceResultDto> OffsetAsync(
            Guid accountSetId,
            OffsetInvoiceRequest request,
            CancellationToken cancellationToken = default)
        {
            await EnsureAccountSetExistsAsync(accountSetId, cancellationToken);
            var real = await _invoiceRepository.GetByIdAsync(accountSetId, request.RealInvoiceId, cancellationToken)
                       ?? throw new InvoiceException("承接收入的发票不存在。");

            if (real.IsUninvoicedRecord)
            {
                throw new InvoiceException("承接收入的发票不能是「未开具发票」记录。");
            }

            var affected = 0;
            var skipped = 0;
            foreach (var id in request.UninvoicedIds.Distinct())
            {
                var target = await _invoiceRepository.GetByIdAsync(accountSetId, id, cancellationToken);

                // 必须是一条尚未被承接的未开票收入；否则跳过（重复冲销幂等，不报错）。
                if (target is null || !target.IsUninvoicedRecord || target.OffsetByInvoiceId is not null)
                {
                    skipped++;
                    continue;
                }

                // 已入账：先反过账并回收其凭证、清引用，收入改由真实发票确认。已结账期间抛错→跳过该条。
                if (target.Status == InvoiceStatus.Posted)
                {
                    try
                    {
                        await DetachLinkedVoucherAsync(accountSetId, target, cancellationToken);
                    }
                    catch (InvoiceException)
                    {
                        skipped++;
                        continue;
                    }

                    target.AttachVoucher(Guid.Empty);
                }

                target.MarkOffset(real.Id);
                _invoiceRepository.Update(target);
                affected++;
            }

            if (affected > 0)
            {
                await _invoiceRepository.SaveChangesAsync(cancellationToken);
            }

            return new BulkInvoiceResultDto { Affected = affected, Skipped = skipped };
        }

        /// <summary>
        /// 解析科目：显式指定时按 Id 取（须为末级且未停用）；
        /// 未指定时按业务角色 / 科目编码解析，失败时抛出可操作的提示。
        /// 规则本身由 <see cref="BookingAccountResolver"/> 承载，与无票业务入账共用一套默认编码与提示口径。
        /// </summary>
        private Account ResolveRequiredAccount(
            IReadOnlyCollection<Account> accounts,
            Guid? explicitId,
            string defaultCode,
            string roleName)
        {
            var (account, error) = _accountResolver.TryResolve(accounts, explicitId, defaultCode, roleName);
            if (account is null)
            {
                throw new InvoiceException(error ?? $"未能确定{roleName}科目，请在生成凭证时手动指定。");
            }

            return account;
        }

        /// <summary>
        /// 为「未开具发票」生成账套 + 方向内唯一的占位票号：<c>WK</c> + 开票年月 + 当月最小空闲序号。
        /// 真实票号是纯数字，不会与 <c>WK…</c> 前缀相撞；这里按已占用的占位号找第一个空位。
        /// </summary>
        private async Task<string> NextUninvoicedNoAsync(
            Guid accountSetId,
            InvoiceDirection direction,
            DateOnly issueDate,
            CancellationToken cancellationToken)
        {
            var prefix = $"{Invoice.UninvoicedNoPrefix}{issueDate:yyyyMM}-";
            var used = (await _invoiceRepository.GetRangeAsync(accountSetId, direction, null, null, null, cancellationToken))
                .Select(i => i.InvoiceNo)
                .ToHashSet(System.StringComparer.Ordinal);
            var seq = 1;
            while (used.Contains($"{prefix}{seq}"))
            {
                seq++;
            }

            return $"{prefix}{seq}";
        }

        /// <summary>进项发票认证（登记认证日期与税款所属期）。</summary>
        public async Task<InvoiceDto?> AuthenticateAsync(Guid accountSetId, Guid id, AuthenticateInvoiceRequest request, CancellationToken cancellationToken = default)
        {
            var invoice = await _invoiceRepository.GetByIdAsync(accountSetId, id, cancellationToken);
            if (invoice is null)
            {
                return null;
            }

            try
            {
                invoice.Authenticate(request.AuthDate, request.TaxPeriod);
            }
            catch (InvalidOperationException ex)
            {
                throw new InvoiceException(ex.Message);
            }

            await _invoiceRepository.SaveChangesAsync(cancellationToken);
            return ToDto(invoice, await VoucherTextAsync(invoice, cancellationToken));
        }

        /// <summary>变更入账状态（入账 / 暂不入账）。</summary>
        public async Task<InvoiceDto?> ChangeStatusAsync(Guid accountSetId, Guid id, ChangeInvoiceStatusRequest request, CancellationToken cancellationToken = default)
        {
            var invoice = await _invoiceRepository.GetByIdAsync(accountSetId, id, cancellationToken);
            if (invoice is null)
            {
                return null;
            }

            try
            {
                invoice.ToggleSuspend((InvoiceStatus)request.Status);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                throw new InvoiceException(ex.Message);
            }

            await _invoiceRepository.SaveChangesAsync(cancellationToken);
            return ToDto(invoice, await VoucherTextAsync(invoice, cancellationToken));
        }

        /// <summary>
        /// 发票资金一览表：按往来单位归集期间内销项发票价税合计与资金日记账收款金额，
        /// 差额拆分为未开票金额 / 未收款金额。口径：收款 = 现金 + 银行存款日记账收入分录按往来单位归集。
        /// </summary>
        public async Task<IReadOnlyList<InvoiceFundOverviewRowDto>> GetFundOverviewAsync(Guid accountSetId, DateOnly? startDate = null, DateOnly? endDate = null, CancellationToken cancellationToken = default)
        {
            await EnsureAccountSetExistsAsync(accountSetId, cancellationToken);
            var sales = await _invoiceRepository.GetRangeAsync(accountSetId, InvoiceDirection.Sales, startDate, endDate, cancellationToken: cancellationToken);
            var salesByPartner = sales
                .GroupBy(i => i.PartnerName)
                .ToDictionary(g => g.Key, g => g.Sum(i => i.TotalWithTax));

            var entries = await _journalRepository.GetFundEntriesRangeAsync(accountSetId, startDate, endDate, cancellationToken);
            var receivedByPartner = entries
                .Where(x => x.Entry.Income > 0m && !string.IsNullOrWhiteSpace(x.Entry.Counterparty))
                .GroupBy(x => x.Entry.Counterparty!.Trim())
                .ToDictionary(g => g.Key, g => g.Sum(x => x.Entry.Income));

            var partners = salesByPartner.Keys.Union(receivedByPartner.Keys);
            return partners
                .OrderBy(p => p)
                .Select(p =>
                {
                    salesByPartner.TryGetValue(p, out var salesAmount);
                    receivedByPartner.TryGetValue(p, out var received);
                    return new InvoiceFundOverviewRowDto
                    {
                        PartnerName = p,
                        SalesWithTax = salesAmount,
                        Received = received,
                    };
                })
                .ToList();
        }

        /// <summary>导出发票（.xlsx）；按商品明细行展开，方向与列表一致。</summary>
        public async Task<byte[]> ExportAsync(
            Guid accountSetId,
            InvoiceDirection direction,
            DateOnly? startDate = null,
            DateOnly? endDate = null,
            InvoiceStatus? status = null,
            CancellationToken cancellationToken = default)
        {
            var invoices = await GetRangeAsync(accountSetId, direction, startDate, endDate, status, cancellationToken);
            return InvoiceExportBuilder.Build(invoices, direction);
        }

        /// <summary>导出「发票资金一览表」（.xlsx）。</summary>
        public async Task<byte[]> ExportFundOverviewAsync(
            Guid accountSetId,
            DateOnly? startDate = null,
            DateOnly? endDate = null,
            CancellationToken cancellationToken = default)
        {
            var rows = await GetFundOverviewAsync(accountSetId, startDate, endDate, cancellationToken);
            return InvoiceExportBuilder.BuildFundOverview(rows);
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
        /// 自愈：清除发票中指向已删除凭证的残留引用，有变更时落库（无变更为零开销）。
        /// 否则发票会因「已入账」被永久排除，既看不到关联凭证也无法重新生成。
        /// </summary>
        private async Task HealStaleVoucherLinksAsync(
            IReadOnlyList<Invoice> invoices,
            IReadOnlyDictionary<Guid, Voucher> vouchersById,
            CancellationToken cancellationToken)
        {
            // 列表查询是 AsNoTracking，须显式标记修改，否则自愈结果不会落库。
            var stale = invoices.Where(i => i.ClearStaleVoucher(vouchersById.Keys.ToHashSet())).ToList();
            if (stale.Count > 0)
            {
                foreach (var invoice in stale)
                {
                    _invoiceRepository.Update(invoice);
                }

                await _invoiceRepository.SaveChangesAsync(cancellationToken);
            }
        }

        /// <summary>关联凭证字号文本（形如「记-12」）；未关联或凭证已删除时为 null。</summary>
        private static string? VoucherTextOf(Invoice invoice, IReadOnlyDictionary<Guid, Voucher> vouchersById)
            => invoice.VoucherId is { } id && vouchersById.TryGetValue(id, out var voucher)
                ? $"{voucher.Word}-{voucher.Number}"
                : null;

        /// <summary>
        /// 单条发票的关联凭证字号：只查这一张凭证，供新建 / 修改 / 认证 / 状态变更等
        /// 单条写操作回填，避免逐条循环时反复加载全部凭证。
        /// </summary>
        private async Task<string?> VoucherTextAsync(Invoice invoice, CancellationToken cancellationToken)
        {
            if (invoice.VoucherId is not { } id)
            {
                return null;
            }

            var voucher = await _voucherRepository.GetByIdAsync(invoice.AccountSetId, id, cancellationToken);
            return voucher is null || voucher.DeletedAt is not null ? null : $"{voucher.Word}-{voucher.Number}";
        }

        private static InvoiceDto ToDto(Invoice invoice, string? voucherText = null, int attachmentCount = 0) => new()
        {
            Id = invoice.Id,
            InvoiceType = invoice.InvoiceType,
            InputDate = invoice.InputDate,
            IssueDate = invoice.IssueDate,
            InvoiceCode = invoice.InvoiceCode,
            InvoiceNo = invoice.InvoiceNo,
            PartnerName = invoice.PartnerName,
            PartnerTaxNo = invoice.PartnerTaxNo,
            ProjectId = invoice.ProjectId,
            DepartmentId = invoice.DepartmentId,
            EmployeeId = invoice.EmployeeId,
            VoucherTemplateId = invoice.VoucherTemplateId,
            BizType = invoice.BizType,
            AuthDate = invoice.AuthDate,
            TaxPeriod = invoice.TaxPeriod,
            TotalAmount = invoice.TotalAmount,
            TotalTax = invoice.TotalTax,
            TotalWithTax = invoice.TotalWithTax,
            Source = invoice.Source,
            Remark = invoice.Remark,
            VoucherId = invoice.VoucherId,
            VoucherText = voucherText,
            StatusText = InvoiceDto.StatusTextOf(invoice.Status),
            AttachmentCount = attachmentCount,
            Lines = invoice.Lines
                .Select(l => new InvoiceLineDto
                {
                    Id = l.Id,
                    LineNumber = l.LineNumber,
                    GoodsName = l.GoodsName,
                    Amount = l.Amount,
                    TaxRate = l.TaxRate,
                    TaxAmount = l.TaxAmount,
                    TaxItem = l.TaxItem,
                    TaxMethod = l.TaxMethod,
                    StampTaxItem = l.StampTaxItem,
                    StampTaxSubitem = l.StampTaxSubitem,
                    Spec = l.Spec,
                    Unit = l.Unit,
                    Quantity = l.Quantity,
                })
                .ToList(),
        };

        private async Task EnsureAccountSetExistsAsync(Guid accountSetId, CancellationToken cancellationToken)
        {
            if (accountSetId == Guid.Empty || await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken) is null)
            {
                throw new InvoiceException("指定的账套不存在。");
            }
        }
    }
}
