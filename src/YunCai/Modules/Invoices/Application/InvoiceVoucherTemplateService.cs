using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Invoices.Domain;

namespace YunCai.Modules.Invoices.Application
{
    /// <summary>
    /// 发票凭证模板应用服务：模板的列表 / 新建 / 修改 / 启停用 / 删除，以及供「由发票生成凭证」调用的关键字匹配。
    /// 模板按账套隔离，账套内名称唯一；三档科目（对方 / 收入或商品 / 税额）均可留空，留空即由生成凭证时回落系统默认编码。
    /// 匹配口径与资金模块一致：启用 + 方向匹配 + 三组关键字至少一组命中，多张命中时按「优先级升序、命中得分降序」择一。
    /// </summary>
    public sealed class InvoiceVoucherTemplateService
    {
        private readonly IAccountSetRepository _accountSetRepository;
        private readonly IInvoiceVoucherTemplateRepository _templateRepository;
        private readonly IAccountRepository _accountRepository;

        public InvoiceVoucherTemplateService(
            IAccountSetRepository accountSetRepository,
            IInvoiceVoucherTemplateRepository templateRepository,
            IAccountRepository accountRepository)
        {
            _accountSetRepository = accountSetRepository;
            _templateRepository = templateRepository;
            _accountRepository = accountRepository;
        }

        /// <summary>获取指定账套的全部模板（按优先级、名称排列，并解析三档科目编码 / 名称）。</summary>
        public async Task<IReadOnlyList<InvoiceVoucherTemplateDto>> ListAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            await EnsureAccountSetExistsAsync(accountSetId, cancellationToken);

            var templates = await _templateRepository.GetAllAsync(accountSetId, cancellationToken);
            var accountsById = await LoadAccountsByIdAsync(accountSetId, cancellationToken);

            return templates
                .Select(t => InvoiceVoucherTemplateDto.FromDomain(
                    t,
                    Resolve(t.CounterAccountId, accountsById),
                    Resolve(t.SubjectAccountId, accountsById),
                    Resolve(t.TaxAccountId, accountsById)))
                .ToList();
        }

        /// <summary>新建模板。账套内名称不可重复；三档科目若指定须为账套内已启用末级科目。</summary>
        public async Task<InvoiceVoucherTemplateDto> CreateAsync(Guid accountSetId, CreateInvoiceVoucherTemplateRequest request, CancellationToken cancellationToken = default)
        {
            await EnsureAccountSetExistsAsync(accountSetId, cancellationToken);

            var name = request.Name?.Trim() ?? string.Empty;
            if (await _templateRepository.ExistsByNameAsync(accountSetId, name, cancellationToken: cancellationToken))
            {
                throw new InvoiceException($"凭证模板「{name}」已存在。");
            }

            if (!Enum.IsDefined(typeof(TemplateDirection), request.Direction))
            {
                throw new InvoiceException("适用方向无效。");
            }

            var accountsById = await LoadAccountsByIdAsync(accountSetId, cancellationToken);

            InvoiceVoucherTemplate template;
            try
            {
                template = InvoiceVoucherTemplate.Create(accountSetId, name, (TemplateDirection)request.Direction, request.Priority);
                template.SetGoodsKeywords(request.GoodsKeywords);
                template.SetPartnerKeywords(request.PartnerKeywords);
                template.SetTypeKeywords(request.TypeKeywords);
            }
            catch (ArgumentException ex)
            {
                throw new InvoiceException(ex.Message);
            }

            ApplyAccount(template, AccountRole.Counter, request.CounterAccountId, accountsById);
            ApplyAccount(template, AccountRole.Subject, request.SubjectAccountId, accountsById);
            ApplyAccount(template, AccountRole.Tax, request.TaxAccountId, accountsById);

            await _templateRepository.AddAsync(template, cancellationToken);
            await _templateRepository.SaveChangesAsync(cancellationToken);

            return InvoiceVoucherTemplateDto.FromDomain(
                template,
                Resolve(template.CounterAccountId, accountsById),
                Resolve(template.SubjectAccountId, accountsById),
                Resolve(template.TaxAccountId, accountsById));
        }

        /// <summary>
        /// 修改模板：名称必填且账套内唯一；方向 / 关键字 / 科目 / 优先级按三态处理（null 保持不变，空串 / Guid.Empty 清除）。
        /// 模板不存在时返回 null。
        /// </summary>
        public async Task<InvoiceVoucherTemplateDto?> UpdateAsync(Guid accountSetId, Guid id, UpdateInvoiceVoucherTemplateRequest request, CancellationToken cancellationToken = default)
        {
            var template = await _templateRepository.GetByIdAsync(accountSetId, id, cancellationToken);
            if (template is null)
            {
                return null;
            }

            var name = request.Name?.Trim() ?? string.Empty;
            if (await _templateRepository.ExistsByNameAsync(accountSetId, name, template.Id, cancellationToken))
            {
                throw new InvoiceException($"凭证模板「{name}」已存在。");
            }

            try
            {
                template.Rename(name);
                if (request.Direction is { } dir)
                {
                    if (!Enum.IsDefined(typeof(TemplateDirection), dir))
                    {
                        throw new InvoiceException("适用方向无效。");
                    }

                    template.SetDirection((TemplateDirection)dir);
                }

                if (request.GoodsKeywords is not null)
                {
                    template.SetGoodsKeywords(request.GoodsKeywords);
                }

                if (request.PartnerKeywords is not null)
                {
                    template.SetPartnerKeywords(request.PartnerKeywords);
                }

                if (request.TypeKeywords is not null)
                {
                    template.SetTypeKeywords(request.TypeKeywords);
                }

                if (request.Priority is { } priority)
                {
                    template.SetPriority(priority);
                }
            }
            catch (ArgumentException ex)
            {
                throw new InvoiceException(ex.Message);
            }

            var accountsById = await LoadAccountsByIdAsync(accountSetId, cancellationToken);
            if (request.CounterAccountId is { } counterId)
            {
                ApplyAccount(template, AccountRole.Counter, counterId, accountsById);
            }

            if (request.SubjectAccountId is { } subjectId)
            {
                ApplyAccount(template, AccountRole.Subject, subjectId, accountsById);
            }

            if (request.TaxAccountId is { } taxId)
            {
                ApplyAccount(template, AccountRole.Tax, taxId, accountsById);
            }

            await _templateRepository.SaveChangesAsync(cancellationToken);
            return InvoiceVoucherTemplateDto.FromDomain(
                template,
                Resolve(template.CounterAccountId, accountsById),
                Resolve(template.SubjectAccountId, accountsById),
                Resolve(template.TaxAccountId, accountsById));
        }

        /// <summary>启用 / 停用模板；不存在时返回 null。</summary>
        public async Task<InvoiceVoucherTemplateDto?> SetEnabledAsync(Guid accountSetId, Guid id, bool enabled, CancellationToken cancellationToken = default)
        {
            var template = await _templateRepository.GetByIdAsync(accountSetId, id, cancellationToken);
            if (template is null)
            {
                return null;
            }

            if (enabled)
            {
                template.Enable();
            }
            else
            {
                template.Disable();
            }

            await _templateRepository.SaveChangesAsync(cancellationToken);
            var accountsById = await LoadAccountsByIdAsync(accountSetId, cancellationToken);
            return InvoiceVoucherTemplateDto.FromDomain(
                template,
                Resolve(template.CounterAccountId, accountsById),
                Resolve(template.SubjectAccountId, accountsById),
                Resolve(template.TaxAccountId, accountsById));
        }

        /// <summary>删除模板；不存在时返回 false。</summary>
        public async Task<bool> DeleteAsync(Guid accountSetId, Guid id, CancellationToken cancellationToken = default)
        {
            var template = await _templateRepository.GetByIdAsync(accountSetId, id, cancellationToken);
            if (template is null)
            {
                return false;
            }

            _templateRepository.Remove(template);
            await _templateRepository.SaveChangesAsync(cancellationToken);
            return true;
        }

        /// <summary>获取指定账套的全部模板（含停用，供批量试算一次加载后逐张匹配）。</summary>
        public async Task<IReadOnlyList<InvoiceVoucherTemplate>> GetAllAsync(Guid accountSetId, CancellationToken cancellationToken = default)
            => await _templateRepository.GetAllAsync(accountSetId, cancellationToken);

        /// <summary>
        /// 按发票内容匹配最佳模板：候选 = 启用 + 方向匹配 + 三组关键字至少一组命中，
        /// 命中得分取三组「最长命中关键字长度」之和；多张命中时按「优先级升序、得分降序」择一，得分再相同取先加载到的。
        /// 无命中返回 null（生成凭证时回落到系统默认编码）。
        /// </summary>
        public async Task<InvoiceVoucherTemplate?> MatchAsync(Guid accountSetId, Invoice invoice, CancellationToken cancellationToken = default)
        {
            var templates = await _templateRepository.GetAllAsync(accountSetId, cancellationToken);
            return Match(invoice, templates);
        }

        /// <summary>纯匹配逻辑：在已加载的模板集合中为一张发票挑选最佳模板（规则同 <see cref="MatchAsync"/>）。</summary>
        public static InvoiceVoucherTemplate? Match(Invoice invoice, IReadOnlyList<InvoiceVoucherTemplate> templates)
        {
            if (templates.Count == 0)
            {
                return null;
            }

            var goodsText = string.Join(' ', invoice.Lines.Select(l => l.GoodsName));
            var typeText = $"{invoice.InvoiceType} {invoice.BizType}";
            var partnerText = invoice.PartnerName;

            InvoiceVoucherTemplate? best = null;
            var bestScore = 0;
            foreach (var template in templates)
            {
                if (!template.IsEnabled || !template.DirectionMatches(invoice.Direction))
                {
                    continue;
                }

                var score = template.MatchScore(goodsText, partnerText, typeText);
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

        /* ---------------- 内部工具 ---------------- */

        private enum AccountRole
        {
            Counter,
            Subject,
            Tax,
        }

        private static Account? Resolve(Guid? accountId, IReadOnlyDictionary<Guid, Account> accountsById)
            => accountId is { } id ? accountsById.GetValueOrDefault(id) : null;

        /// <summary>
        /// 按三态设置某档科目：null = 保持不变（调用方不处理），Guid.Empty = 清除，其余 = 校验并设置。
        /// 新建时传入的 null 视为「不设置」，与保持不变语义一致。
        /// </summary>
        private static void ApplyAccount(
            InvoiceVoucherTemplate template,
            AccountRole role,
            Guid? accountId,
            IReadOnlyDictionary<Guid, Account> accountsById)
        {
            if (accountId is null)
            {
                return;
            }

            if (accountId == Guid.Empty)
            {
                switch (role)
                {
                    case AccountRole.Counter:
                        template.SetCounterAccount(null);
                        break;
                    case AccountRole.Subject:
                        template.SetSubjectAccount(null);
                        break;
                    case AccountRole.Tax:
                        template.SetTaxAccount(null);
                        break;
                }

                return;
            }

            var accountName = role switch
            {
                AccountRole.Counter => "对方科目",
                AccountRole.Subject => "收入/商品科目",
                _ => "税额科目",
            };

            if (!accountsById.TryGetValue(accountId.Value, out var account))
            {
                throw new InvoiceException($"{accountName}不存在。");
            }

            if (!account.IsLeaf)
            {
                throw new InvoiceException($"{accountName}「{account.Code} {account.Name}」不是末级科目。");
            }

            if (!account.IsEnabled)
            {
                throw new InvoiceException($"{accountName}「{account.Code} {account.Name}」已停用。");
            }

            switch (role)
            {
                case AccountRole.Counter:
                    template.SetCounterAccount(accountId);
                    break;
                case AccountRole.Subject:
                    template.SetSubjectAccount(accountId);
                    break;
                case AccountRole.Tax:
                    template.SetTaxAccount(accountId);
                    break;
            }
        }

        private async Task EnsureAccountSetExistsAsync(Guid accountSetId, CancellationToken cancellationToken)
        {
            if (accountSetId == Guid.Empty || await _accountSetRepository.GetByIdAsync(accountSetId, cancellationToken) is null)
            {
                throw new InvoiceException("指定的账套不存在。");
            }
        }

        private async Task<IReadOnlyDictionary<Guid, Account>> LoadAccountsByIdAsync(Guid accountSetId, CancellationToken cancellationToken)
        {
            var accounts = await _accountRepository.GetAllAsync(accountSetId, cancellationToken);
            return accounts.ToDictionary(a => a.Id, a => a);
        }
    }
}
