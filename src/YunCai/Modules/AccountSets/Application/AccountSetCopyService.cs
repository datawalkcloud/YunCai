using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.AccountSets.Infrastructure;
using YunCai.Modules.Auditing.Application;
using YunCai.SharedKernel.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using NpgsqlTypes;

namespace YunCai.Modules.AccountSets.Application
{
    /// <summary>账套复制相关业务错误（对外回 400 + 中文文案）。</summary>
    public sealed class AccountSetCopyException : Exception
    {
        public AccountSetCopyException(string message) : base(message)
        {
        }
    }

    /// <summary>
    /// 账套复制服务：把源账套的配置与业务数据复制进一个全新账套。
    ///
    /// 设计要点：
    /// <list type="number">
    /// <item>复用备份恢复的「按 <c>OrderedTables</c> 逐表整行 ADO.NET 读写」骨架，保证不漏字段；</item>
    /// <item>每条业务行重新生成主键，并按下表 <see cref="ForeignRefs"/> 把所有引用重映射到新主键——
    /// 这些引用多数在库里没有声明成外键约束（如 voucher_entries.account_id），必须按列名逐一穷举，否则副本会与源账套串数据；</item>
    /// <item>按模式裁剪复制的表集合、是否在基础资料里抹掉期初；成员 / 角色 / 税局凭据 / 操作日志一律不复制；</item>
    /// <item>目标账套先用正常建账流程创建（拿到自身主键与创建者成员身份），业务表复制在单个数据库事务内完成，
    /// 任何一步失败都回滚事务并删除半成品目标账套，不留孤儿。</item>
    /// </list>
    /// 注意：读写走 Npgsql 专有连接（与备份一致），内存 SQLite 跑不通，数据路径需连真库验收；
    /// 本服务的校验与建账部分可在 SQLite 集成测试中覆盖。
    /// </summary>
    public sealed class AccountSetCopyService
    {
        /// <summary>
        /// 账套业务表全集与依赖顺序（父表/被引用表在前）。据真库实际 schema 枚举，
        /// 覆盖凭证 / 票据 / 附件、资金、发票、无票、资产、工资、预算、档案、辅助核算与科目的外币/辅助类型关联等全部业务表。
        /// 表中若有当前库尚未创建的（dev 漂移），读列返回空会被安全跳过。
        /// </summary>
        private static readonly string[] OrderedTables =
        {
            "accounts", "currencies", "voucher_words", "entry_categories", "assist_categories", "assist_columns",
            "assist_items", "account_assist_types", "account_currencies", "account_opening_assist_lines", "fixed_asset_categories",
            "fixed_asset_voucher_settings", "salary_voucher_settings", "employees", "insurance_items",
            "employee_insurances", "voucher_templates", "voucher_template_lines", "closing_templates",
            "closing_template_lines", "cash_flow_formulas", "custom_reports", "archive_categories", "journals",
            "vouchers", "voucher_entries", "voucher_entry_assists", "voucher_attachments", "journal_entries",
            "transfers", "bills", "bill_attachments", "invoices", "invoice_lines", "uninvoiced_docs",
            "uninvoiced_doc_lines", "salary_bills", "fixed_assets", "asset_card_attachments", "fixed_asset_expense_allocations",
            "fixed_asset_changes", "fixed_asset_change_orders",
            "asset_inventories", "asset_inventory_lines",
            "fa_books", "fa_versions", "fa_allocations", "fa_rules", "fa_periods", "fa_runs",
            "fa_months", "fa_expenses", "fa_documents", "fa_document_lines", "fa_workloads",
            "fa_movements", "fa_postings", "fa_posting_lines", "fa_opening_batches",
            "fa_opening_balances", "fa_openings", "fa_commands",
            "budgets", "budget_lines", "archive_items", "expense_bills",
        };

        /// <summary>
        /// 每张表里需要按引用表新主键重映射的列（列名 → 被引用表）。
        /// 多数不是数据库外键约束、是应用层引用，必须显式列出，否则副本会指向源账套旧主键（串数据）。
        /// </summary>
        internal static readonly Dictionary<string, (string Column, string RefTable)[]> ForeignRefs = new()
        {
            ["accounts"] = [("parent_id", "accounts")],
            ["assist_columns"] = [("category_id", "assist_categories")],
            ["assist_items"] = [("parent_id", "assist_items")],
            ["account_assist_types"] = [("account_id", "accounts")],
            ["account_currencies"] = [("account_id", "accounts"), ("currency_id", "currencies")],
            ["entry_categories"] = [("voucher_subject_id", "accounts"), ("parent_id", "entry_categories")],
            ["fixed_asset_categories"] = [("subject_account_id", "accounts")],
            ["fixed_asset_voucher_settings"] =
            [
                ("depreciation_expense_account_id", "accounts"), ("depreciation_account_id", "accounts"),
                ("amortization_expense_account_id", "accounts"), ("amortization_account_id", "accounts"),
                ("disposal_account_id", "accounts"),
            ],
            ["salary_voucher_settings"] =
            [
                ("payroll_account_id", "accounts"), ("tax_account_id", "accounts"),
                ("insurance_account_id", "accounts"), ("bank_account_id", "accounts"),
            ],
            ["employees"] = [("subject_account_id", "accounts")],
            ["employee_insurances"] = [("employee_id", "employees"), ("insurance_item_id", "insurance_items")],
            ["voucher_template_lines"] = [("template_id", "voucher_templates"), ("account_id", "accounts")],
            ["closing_template_lines"] = [("template_id", "closing_templates"), ("account_id", "accounts"), ("source_account_id", "accounts")],
            ["archive_categories"] = [("parent_id", "archive_categories")],
            ["voucher_entries"] = [("voucher_id", "vouchers"), ("account_id", "accounts")],
            ["voucher_entry_assists"] = [("voucher_entry_id", "voucher_entries"), ("account_id", "accounts"), ("assist_item_id", "assist_items")],
            ["voucher_attachments"] = [("voucher_id", "vouchers")],
            ["journals"] = [("account_id", "accounts")],
            ["journal_entries"] = [("journal_id", "journals"), ("voucher_id", "vouchers")],
            ["transfers"] = [("from_journal_id", "journals"), ("to_journal_id", "journals"), ("from_entry_id", "journal_entries"), ("to_entry_id", "journal_entries"), ("voucher_id", "vouchers")],
            ["bills"] = [("voucher_id", "vouchers")],
            ["bill_attachments"] = [("bill_id", "bills")],
            ["invoices"] = [("voucher_id", "vouchers")],
            ["invoice_lines"] = [("invoice_id", "invoices")],
            ["uninvoiced_docs"] = [("voucher_id", "vouchers")],
            ["uninvoiced_doc_lines"] = [("doc_id", "uninvoiced_docs")],
            ["salary_bills"] = [("employee_id", "employees"), ("accrued_voucher_id", "vouchers"), ("paid_voucher_id", "vouchers")],
            ["fixed_assets"] = [("category_id", "fixed_asset_categories"), ("vendor_assist_item_id", "assist_items")],
            ["asset_card_attachments"] = [("asset_id", "fixed_assets")],
            ["fixed_asset_expense_allocations"] = [
                ("asset_id", "fixed_assets"), ("dept_assist_item_id", "assist_items"), ("expense_account_id", "accounts"),
            ],
            ["fixed_asset_changes"] = [("asset_id", "fixed_assets"), ("voucher_id", "vouchers")],
            ["fixed_asset_change_orders"] = [("asset_id", "fixed_assets"), ("change_id", "fixed_asset_changes")],
            ["asset_inventories"] = [],
            ["asset_inventory_lines"] = [("inventory_id", "asset_inventories"), ("asset_id", "fixed_assets"), ("change_id", "fixed_asset_changes"), ("frozen_version_id", "fa_versions")],
            ["fa_books"] = [],
            ["fa_versions"] = [
                ("asset_id", "fixed_assets"), ("source_line_id", "fa_document_lines"),
                ("category_id", "fixed_asset_categories"), ("dept_id", "assist_items"),
                ("project_id", "assist_items"), ("cost_account_id", "accounts"),
                ("accum_account_id", "accounts"), ("impair_account_id", "accounts"),
            ],
            ["fa_allocations"] = [
                ("version_id", "fa_versions"), ("debit_account_id", "accounts"),
                ("dept_id", "assist_items"), ("project_id", "assist_items"),
            ],
            ["fa_rules"] = [("category_id", "fixed_asset_categories"), ("account_id", "accounts")],
            ["fa_runs"] = [("period_id", "fa_periods")],
            ["fa_months"] = [
                ("run_id", "fa_runs"), ("asset_id", "fixed_assets"),
                ("physical_version_id", "fa_versions"), ("policy_version_id", "fa_versions"),
                ("workload_id", "fa_workloads"),
            ],
            ["fa_documents"] = [("reverses_id", "fa_documents")],
            ["fa_document_lines"] = [
                ("document_id", "fa_documents"), ("asset_id", "fixed_assets"),
                ("inventory_line_id", "asset_inventory_lines"), ("counter_account_id", "accounts"),
                ("target_category_id", "fixed_asset_categories"), ("target_dept_id", "assist_items"),
                ("target_project_id", "assist_items"),
            ],
            ["fa_workloads"] = [("asset_id", "fixed_assets"), ("source_line_id", "fa_document_lines")],
            ["fa_movements"] = [
                ("asset_id", "fixed_assets"), ("document_line_id", "fa_document_lines"),
                ("month_id", "fa_months"), ("before_version_id", "fa_versions"),
                ("after_version_id", "fa_versions"), ("reversal_of", "fa_movements"),
            ],
            ["fa_postings"] = [("voucher_id", "vouchers")],
            ["fa_posting_lines"] = [
                ("posting_id", "fa_postings"), ("movement_id", "fa_movements"),
                ("expense_id", "fa_expenses"), ("rule_id", "fa_rules"), ("account_id", "accounts"),
            ],
            ["fa_opening_batches"] = [("draft_doc_id", "fa_documents"), ("previous_batch_id", "fa_opening_batches")],
            ["fa_opening_balances"] = [("batch_id", "fa_opening_batches"), ("account_id", "accounts")],
            ["fa_openings"] = [
                ("batch_id", "fa_opening_batches"), ("asset_id", "fixed_assets"),
                ("source_line_id", "fa_document_lines"), ("version_id", "fa_versions"),
            ],
            ["budget_lines"] = [("budget_id", "budgets"), ("account_id", "accounts")],
            ["expense_bills"] = [("voucher_id", "vouchers")],
        };

        /// <summary>历史业务数据表：完整模式才复制（基础资料 / 带期初只留结构与配置）。</summary>
        private static readonly HashSet<string> HistoryTables = new(StringComparer.Ordinal)
        {
            "vouchers", "voucher_entries", "voucher_entry_assists", "voucher_attachments", "journal_entries",
            "transfers", "bills", "bill_attachments", "invoices", "invoice_lines", "uninvoiced_docs",
            "uninvoiced_doc_lines", "salary_bills", "fixed_assets", "asset_card_attachments", "fixed_asset_expense_allocations",
            "fixed_asset_changes", "fixed_asset_change_orders",
            "asset_inventories", "asset_inventory_lines", "archive_items",
            "fa_books", "fa_versions", "fa_allocations", "fa_rules", "fa_periods", "fa_runs",
            "fa_months", "fa_expenses", "fa_documents", "fa_document_lines", "fa_workloads",
            "fa_movements", "fa_postings", "fa_posting_lines", "fa_opening_batches",
            "fa_opening_balances", "fa_openings", "fa_commands",
            "expense_bills", "budgets", "budget_lines",
        };

        /// <summary>
        /// 目标账套需要从源账套搬过去的配置列。
        /// 不含主键、当前标记、任何税局凭据；也不含 name / company_name / start_year / start_month——
        /// 这几项是用户建副本时指定的（新名称、新启用期间），绝不能用源账套覆盖回去。
        /// </summary>
        private static readonly string[] ConfigColumns =
        {
            "standard", "taxpayer_type", "base_currency",
            "account_coding_scheme", "taxpayer_number", "vat_rate", "income_tax_rate", "city_build_tax_rate",
            "education_surcharge_rate", "local_education_surcharge_rate", "voucher_words", "enabled_assist_types",
            "assets_module_enabled", "funds_module_enabled", "voucher_audit_required", "balance_assist_scope",
            "unit_decimal_places", "is_export_enterprise", "created_at",
        };

        /// <summary>
        /// 没有 account_set_id 列的明细表：通过「父表 + 指向父表的列」限定归属（父表必须排在其之前）。
        /// 这些表若按 account_set_id 过滤会直接选不到，导致副本漏掉全部明细分录 / 附件。
        /// </summary>
        private static readonly Dictionary<string, (string ParentTable, string ParentColumn)> ChildScope = new()
        {
            ["assist_columns"] = ("assist_categories", "category_id"),
            ["account_assist_types"] = ("accounts", "account_id"),
            ["account_currencies"] = ("accounts", "account_id"),
            ["voucher_template_lines"] = ("voucher_templates", "template_id"),
            ["closing_template_lines"] = ("closing_templates", "template_id"),
            ["voucher_entries"] = ("vouchers", "voucher_id"),
            ["voucher_entry_assists"] = ("voucher_entries", "voucher_entry_id"),
            ["voucher_attachments"] = ("vouchers", "voucher_id"),
            ["journal_entries"] = ("journals", "journal_id"),
            ["bill_attachments"] = ("bills", "bill_id"),
            ["invoice_lines"] = ("invoices", "invoice_id"),
            ["uninvoiced_doc_lines"] = ("uninvoiced_docs", "doc_id"),
        };

        private static readonly string[] EmployeeTables = ["employees", "employee_insurances"];

        private readonly AppDbContext _context;
        private readonly IAccountSetRepository _accountSetRepository;
        private readonly IAccountSetMemberRepository _memberRepository;
        private readonly MemberService _memberService;
        private readonly OperationLogService _operationLogService;
        private readonly ILogger<AccountSetCopyService> _logger;

        public AccountSetCopyService(
            AppDbContext context,
            IAccountSetRepository accountSetRepository,
            IAccountSetMemberRepository memberRepository,
            MemberService memberService,
            OperationLogService operationLogService,
            ILogger<AccountSetCopyService> logger)
        {
            _context = context;
            _accountSetRepository = accountSetRepository;
            _memberRepository = memberRepository;
            _memberService = memberService;
            _operationLogService = operationLogService;
            _logger = logger;
        }

        /// <summary>预览复制规模（走真库统计各表行数；内存库不适用）。</summary>
        public async Task<CopyPreviewDto> PreviewAsync(Guid sourceId, CopyAccountSetRequest request, CancellationToken cancellationToken = default)
        {
            var source = await _accountSetRepository.GetByIdAsync(sourceId, cancellationToken)
                         ?? throw new AccountSetCopyException("源账套不存在。");

            var effectivePeriod = EffectivePeriod(source, request);
            var tables = TablesFor(request.Mode, request.IncludePartners, request.IncludeEmployees);

            var counts = new Dictionary<string, int>();
            await _context.Database.OpenConnectionAsync(cancellationToken);
            try
            {
                var conn = (NpgsqlConnection)_context.Database.GetDbConnection();
                foreach (var table in tables)
                {
                    counts[table] = await CountAsync(conn, table, sourceId, cancellationToken);
                }
            }
            finally
            {
                await _context.Database.CloseConnectionAsync();
            }

            return new CopyPreviewDto
            {
                SourceName = source.Name,
                SourcePeriod = source.StartPeriodText(),
                Allowed = true,
                Counts = counts,
                EffectivePeriod = effectivePeriod,
                PeriodLocked = request.Mode != AccountSetCopyMode.Basic,
            };
        }

        /// <summary>执行复制：新建目标账套 → 事务内复制配置与业务表（重映射主键）→ 失败整体回滚并清理。</summary>
        public async Task<CopyAccountSetResultDto> CopyAsync(
            Guid sourceId, CopyAccountSetRequest request,
            string userId, string? phone, string displayName,
            IProgress<CopyProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            var source = await _accountSetRepository.GetByIdAsync(sourceId, cancellationToken)
                         ?? throw new AccountSetCopyException("源账套不存在。");

            if (string.IsNullOrWhiteSpace(request.Name))
            {
                throw new AccountSetCopyException("请填写新账套名称。");
            }

            var name = request.Name.Trim();
            var ownedIds = await _memberRepository.GetAccountSetIdsAsync(userId, phone, cancellationToken);
            if (await _accountSetRepository.ExistsByNameInAnyAsync(ownedIds, name, cancellationToken))
            {
                throw new AccountSetCopyException("你已有同名账套。");
            }

            var (startYear, startMonth) = EffectiveStart(source, request);

            // 1) 正常建账流程创建目标账套（自带创建者成员身份），但不预置默认科目——科目整套从源账套复制。
            AccountSet target;
            try
            {
                target = AccountSet.Create(
                    name,
                    string.IsNullOrWhiteSpace(request.CompanyName) ? source.CompanyName : request.CompanyName.Trim(),
                    source.Standard,
                    source.TaxpayerType,
                    source.BaseCurrency,
                    startYear,
                    startMonth,
                    source.AccountCodingScheme);
            }
            catch (ArgumentException ex)
            {
                throw new AccountSetCopyException(ex.Message);
            }

            await _accountSetRepository.AddAsync(target, cancellationToken);
            await _accountSetRepository.SaveChangesAsync(cancellationToken);

            try
            {
                await _memberService.EnsureOwnerAsync(target.Id, displayName, userId, phone, cancellationToken);
            }
            catch (MemberException ex)
            {
                _accountSetRepository.Remove(target);
                await _accountSetRepository.SaveChangesAsync(cancellationToken);
                throw new AccountSetCopyException(ex.Message);
            }

            // 2) 复制业务表与配置。整段在单个事务里，失败回滚并删除半成品目标账套。
            var copied = new Dictionary<string, int>();
            var total = 0;
            try
            {
                await _context.Database.OpenConnectionAsync(cancellationToken);
                try
                {
                    var conn = (NpgsqlConnection)_context.Database.GetDbConnection();
                    await using var tx = (NpgsqlTransaction)await conn.BeginTransactionAsync(cancellationToken);
                    var tables = TablesFor(request.Mode, request.IncludePartners, request.IncludeEmployees);
                    var idMaps = new Dictionary<string, Dictionary<Guid, Guid>>();

                    progress?.Report(new CopyProgress { TotalTables = tables.Count, DoneTables = 0, TotalRows = 0 });

                    for (var index = 0; index < tables.Count; index++)
                    {
                        var table = tables[index];
                        var n = await CopyTableAsync(conn, tx, table, sourceId, target.Id, request.Mode, idMaps, cancellationToken);
                        if (n > 0)
                        {
                            copied[table] = n;
                            total += n;
                        }
                        progress?.Report(new CopyProgress { TotalTables = tables.Count, DoneTables = index + 1, Table = table, Rows = n, TotalRows = total });
                    }

                    await CopyConfigAsync(conn, tx, sourceId, target.Id, request.Mode, cancellationToken);

                    await tx.CommitAsync(cancellationToken);
                }
                finally
                {
                    await _context.Database.CloseConnectionAsync();
                }
            }
            catch (Exception ex)
            {
                // 回滚事务后清掉已建的目标账套，避免留下空壳孤儿。
                await CleanupTargetAsync(target.Id, cancellationToken);
                // 对外只给中文业务提示 + 追踪标识；数据库细节（SQL/列名/堆栈）只进受控日志。
                var traceId = Guid.NewGuid().ToString("N")[..8];
                _logger.LogError(ex, "账套复制失败并已回滚 traceId={TraceId} source={SourceId} target={TargetId}", traceId, sourceId, target.Id);
                throw new AccountSetCopyException($"复制账套失败，已回滚。请稍后重试；若持续失败请联系管理员并提供追踪码 {traceId}。");
            }

            _context.ChangeTracker.Clear();

            await _operationLogService.RecordAsync(
                target.Id, userId, displayName,
                "新增", "复制账套",
                $"从账套「{source.Name}」复制（{ModeLabel(request.Mode)}），共 {total} 行业务数据",
                cancellationToken);

            var reloaded = await _accountSetRepository.GetByIdAsync(target.Id, cancellationToken);
            return new CopyAccountSetResultDto
            {
                AccountSet = AccountSetDto.FromDomain(reloaded!),
                Mode = request.Mode,
                Copied = copied,
                TotalRows = total,
            };
        }

        /// <summary>按模式与可选档案决定要复制的表集合，保持稳定顺序。完整模式一律全量（含关联档案）。</summary>
        private static List<string> TablesFor(AccountSetCopyMode mode, bool includePartners, bool includeEmployees)
        {
            var result = new List<string>();
            foreach (var table in OrderedTables)
            {
                if (mode == AccountSetCopyMode.Basic && table == "account_opening_assist_lines")
                    continue;
                if (mode != AccountSetCopyMode.Full && HistoryTables.Contains(table))
                {
                    continue;
                }

                if (mode != AccountSetCopyMode.Full)
                {
                    // 基础资料 / 带期初：往来档案、人员档案按需；完整模式强制全带上（有业务关联的档案不可缺）。
                    if (!includePartners && table == "assist_items")
                    {
                        continue;
                    }
                    if (!includeEmployees && EmployeeTables.Contains(table))
                    {
                        continue;
                    }
                }

                result.Add(table);
            }

            return result;
        }

        private static string EffectivePeriod(AccountSet source, CopyAccountSetRequest request)
        {
            var (y, m) = EffectiveStart(source, request);
            return $"{y:D4}-{m:D2}";
        }

        private static (int Year, int Month) EffectiveStart(AccountSet source, CopyAccountSetRequest request)
        {
            // 带期初与完整模式必须沿用源启用期间，否则期初口径与历史期间会错位。
            if (request.Mode != AccountSetCopyMode.Basic)
            {
                return (source.StartYear, source.StartMonth);
            }

            if (request.StartYear is { } y && request.StartMonth is { } m)
            {
                return (y, m);
            }

            return (source.StartYear, source.StartMonth);
        }

        private static string ModeLabel(AccountSetCopyMode mode) => mode switch
        {
            AccountSetCopyMode.Basic => "基础资料",
            AccountSetCopyMode.WithOpening => "带期初",
            _ => "完整",
        };

        /// <summary>复制单表：读出源行 → 重新生成主键并按引用重映射 → 落进目标账套，返回行数。</summary>
        private static async Task<int> CopyTableAsync(
            NpgsqlConnection conn, NpgsqlTransaction tx, string table,
            Guid sourceId, Guid targetId, AccountSetCopyMode mode,
            Dictionary<string, Dictionary<Guid, Guid>> idMaps, CancellationToken cancellationToken)
        {
            var columns = await GetColumnsAsync(conn, tx, table, cancellationToken);
            if (columns.All(c => c != "id"))
            {
                return 0;
            }

            var accountScoped = columns.Contains("account_set_id");

            // 明细表按父表源主键集合限定归属；账套级表按 account_set_id 过滤。
            List<Dictionary<string, object?>> rows;
            if (accountScoped)
            {
                rows = await ReadRowsAsync(conn, tx, table, columns, "account_set_id", new[] { sourceId }, cancellationToken);
            }
            else if (ChildScope.TryGetValue(table, out var scope) && idMaps.TryGetValue(scope.ParentTable, out var parentMap))
            {
                rows = await ReadRowsAsync(conn, tx, table, columns, scope.ParentColumn, parentMap.Keys.ToArray(), cancellationToken);
            }
            else
            {
                return 0;
            }

            if (rows.Count == 0)
            {
                idMaps[table] = new Dictionary<Guid, Guid>();
                return 0;
            }

            // 先给所有行分配新主键，构建本表 old→new 映射（self-FK 需要整表映射齐备才能改写）。
            var map = new Dictionary<Guid, Guid>();
            foreach (var row in rows)
            {
                if (row.TryGetValue("id", out var raw) && raw is Guid id)
                {
                    map[id] = Guid.NewGuid();
                }
            }
            idMaps[table] = map;

            // 改写每行：主键换新、account_set_id 指向目标、引用列按被引用表映射重定向。
            foreach (var row in rows)
            {
                if (row.TryGetValue("id", out var oldRaw) && oldRaw is Guid oldId && map.TryGetValue(oldId, out var newId))
                {
                    row["id"] = newId;
                }
                else
                {
                    row["id"] = Guid.NewGuid();
                }

                if (accountScoped)
                {
                    row["account_set_id"] = targetId;
                }

                if (ForeignRefs.TryGetValue(table, out var refs))
                {
                    foreach (var (column, refTable) in refs)
                    {
                        if (row.TryGetValue(column, out var v) && v is Guid refId)
                        {
                            row[column] = idMaps.TryGetValue(refTable, out var refMap) && refMap.TryGetValue(refId, out var mapped)
                                ? mapped
                                : DBNull.Value;
                        }
                    }
                }

                // 资产 v2：复制账套不继承幂等请求键与源账套来源令牌，须在目标账套重新计算。
                if (table == "fa_commands" && columns.Contains("request_key"))
                {
                    row["request_key"] = $"copy-{Guid.NewGuid():N}";
                }

                if (table == "fa_opening_batches" && columns.Contains("source_token"))
                {
                    row["source_token"] = DBNull.Value;
                    row["fetched_at"] = DBNull.Value;
                }

                if (table == "account_opening_assist_lines")
                {
                    Guid Remap(string source, Guid id) =>
                        idMaps.TryGetValue(source, out var ids) && ids.TryGetValue(id, out var mapped)
                            ? mapped : throw new AccountSetCopyException("辅助期初引用的科目、币别或档案未复制，请检查源数据并勾选往来档案。");

                    row["account_id"] = Remap("accounts", (Guid)row["account_id"]!);
                    if (row["currency_id"] is Guid currency && currency != OpeningAssistCombo.LocalCurrencyId)
                        row["currency_id"] = Remap("currencies", currency);
                    var items = OpeningAssistCombo.Parse((string)row["combo_key"]!);
                    row["combo_key"] = OpeningAssistCombo.Normalize(items.Select(r =>
                        r with { ItemId = Remap("assist_items", r.ItemId) }));
                }

                // 基础资料模式抹掉期初，得到干净的新账；带期初 / 完整保留。
                // accounts 除期初余额/数量外，还有本年累计借贷（opening_debit_accum / opening_credit_accum），一并清零避免新账带旧累计额。
                if (mode == AccountSetCopyMode.Basic)
                {
                    if (table == "accounts")
                    {
                        row["opening_balance"] = 0m;
                        row["opening_quantity"] = 0m;
                        if (columns.Contains("opening_debit_accum"))
                        {
                            row["opening_debit_accum"] = null;
                        }
                        if (columns.Contains("opening_credit_accum"))
                        {
                            row["opening_credit_accum"] = null;
                        }
                    }
                    else if (table == "account_currencies")
                    {
                        row["foreign_amount"] = 0m;
                        row["exchange_rate"] = 0m;
                        row["convert_type"] = 0;
                    }
                    else if (table == "journals")
                    {
                        row["opening_balance"] = 0m;
                    }
                }
            }

            // self-FK：accounts / assist_items 有真实自引用约束，父行须先于子行插入。
            var ordered = RequiresParentFirst(table) ? OrderByLevel(rows) : rows;

            var names = string.Join(", ", columns.Select(c => $"\"{c}\""));
            var parameters = string.Join(", ", columns.Select((c, i) => $"@p{i}"));
            var sql = $"INSERT INTO \"{table}\" ({names}) VALUES ({parameters})";

            // 按目标列的数据类型绑定参数：jsonb/json 列必须显式声明 NpgsqlDbType，
            // 否则 AddWithValue 推断成 text，PostgreSQL 报 42804（text 无法隐式转 jsonb）导致含档案属性的复制失败。
            var columnTypes = await GetColumnTypesAsync(conn, tx, table, cancellationToken);

            foreach (var row in ordered)
            {
                await using var insert = new NpgsqlCommand(sql, conn, tx);
                for (var i = 0; i < columns.Count; i++)
                {
                    var value = row.TryGetValue(columns[i], out var v) ? v ?? DBNull.Value : DBNull.Value;
                    var dataType = columnTypes.GetValueOrDefault(columns[i]);
                    if (value != DBNull.Value && dataType is "jsonb" or "json")
                    {
                        insert.Parameters.Add(new NpgsqlParameter($"p{i}", NpgsqlDbType.Jsonb)
                        {
                            Value = value is string s ? s : System.Text.Json.JsonSerializer.Serialize(value),
                        });
                    }
                    else
                    {
                        insert.Parameters.AddWithValue($"p{i}", value);
                    }
                }
                await insert.ExecuteNonQueryAsync(cancellationToken);
            }

            return rows.Count;
        }

        internal static bool RequiresParentFirst(string table) => table is "accounts" or "assist_items" or "archive_categories";

        private static List<Dictionary<string, object?>> OrderByLevel(List<Dictionary<string, object?>> rows)
        {
            int Level(Dictionary<string, object?> r) => r.TryGetValue("level", out var v) && v is int l ? l : 0;
            bool HasParent(Dictionary<string, object?> r) => r.TryGetValue("parent_id", out var p) && p is Guid;
            // 一级（无父）在前，其后按层级升序。
            return rows.OrderBy(r => HasParent(r) ? 1 : 0).ThenBy(Level).ToList();
        }

        private static async Task CopyConfigAsync(
            NpgsqlConnection conn, NpgsqlTransaction tx, Guid sourceId, Guid targetId, AccountSetCopyMode mode, CancellationToken cancellationToken)
        {
            var targetColumns = await GetColumnsAsync(conn, tx, "account_sets", cancellationToken);
            var copyable = ConfigColumns.Where(targetColumns.Contains).ToList();
            if (copyable.Count == 0)
            {
                return;
            }

            var setClauses = string.Join(", ", copyable.Select(c => $"\"{c}\" = s.\"{c}\""));
            var sql = $"UPDATE \"account_sets\" t SET {setClauses} FROM \"account_sets\" s WHERE t.\"id\" = @target AND s.\"id\" = @source";
            await using var cmd = new NpgsqlCommand(sql, conn, tx);
            cmd.Parameters.AddWithValue("target", targetId);
            cmd.Parameters.AddWithValue("source", sourceId);
            await cmd.ExecuteNonQueryAsync(cancellationToken);

            // 完整复制须原样带上结转 / 结账进度（历史凭证与进度是配套的）；基础 / 带期初是干净新账，保持 0。
            if (mode == AccountSetCopyMode.Full
                && targetColumns.Contains("carried_period") && targetColumns.Contains("closed_period"))
            {
                await using var progress = new NpgsqlCommand(
                    "UPDATE \"account_sets\" t SET \"carried_period\" = s.\"carried_period\", \"closed_period\" = s.\"closed_period\" "
                    + "FROM \"account_sets\" s WHERE t.\"id\" = @target AND s.\"id\" = @source", conn, tx);
                progress.Parameters.AddWithValue("target", targetId);
                progress.Parameters.AddWithValue("source", sourceId);
                await progress.ExecuteNonQueryAsync(cancellationToken);
            }

            // 目标账套不继承当前标记；是否设为当前由用户后续决定。
            await using var clear = new NpgsqlCommand("UPDATE \"account_sets\" SET \"is_current\" = false WHERE \"id\" = @target", conn, tx);
            clear.Parameters.AddWithValue("target", targetId);
            await clear.ExecuteNonQueryAsync(cancellationToken);
        }

        private static async Task<int> CountAsync(NpgsqlConnection conn, string table, Guid accountSetId, CancellationToken cancellationToken)
        {
            var where = await BuildScopeFilterAsync(conn, table, cancellationToken);
            if (where is null)
            {
                return 0;
            }

            await using var cmd = new NpgsqlCommand($"SELECT count(*) FROM \"{table}\" WHERE {where}", conn);
            cmd.Parameters.AddWithValue("id", accountSetId);
            var scalar = await cmd.ExecuteScalarAsync(cancellationToken);
            return scalar is long l ? (int)l : Convert.ToInt32(scalar);
        }

        /// <summary>
        /// 生成把某表限定到单个账套的 WHERE 片段：账套级表直接用 account_set_id；
        /// 明细表沿父链展开成子查询（@id 参数在整段里复用）。表不可归属时返回 null。
        /// </summary>
        private static async Task<string?> BuildScopeFilterAsync(NpgsqlConnection conn, string table, CancellationToken cancellationToken)
        {
            var columns = await GetColumnsAsync(conn, null, table, cancellationToken);
            if (columns.Contains("account_set_id"))
            {
                return $"\"account_set_id\" = @id";
            }

            if (ChildScope.TryGetValue(table, out var scope))
            {
                var parentFilter = await BuildScopeFilterAsync(conn, scope.ParentTable, cancellationToken);
                if (parentFilter is null)
                {
                    return null;
                }
                return $"\"{scope.ParentColumn}\" IN (SELECT \"id\" FROM \"{scope.ParentTable}\" WHERE {parentFilter})";
            }

            return null;
        }

        private static async Task<List<string>> GetColumnsAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, string table, CancellationToken cancellationToken)
        {
            await using var cmd = new NpgsqlCommand(
                "SELECT column_name FROM information_schema.columns WHERE table_schema = 'public' AND table_name = @t ORDER BY ordinal_position", conn, tx);
            cmd.Parameters.AddWithValue("t", table);
            var result = new List<string>();
            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                result.Add(reader.GetString(0));
            }
            return result;
        }

        /// <summary>取目标表各列的数据类型（列名 → data_type），供按目标列类型绑定参数，避免 text→jsonb 这类隐式转换失败。</summary>
        private static async Task<Dictionary<string, string>> GetColumnTypesAsync(NpgsqlConnection conn, NpgsqlTransaction? tx, string table, CancellationToken cancellationToken)
        {
            await using var cmd = new NpgsqlCommand(
                "SELECT column_name, data_type FROM information_schema.columns WHERE table_schema = 'public' AND table_name = @t", conn, tx);
            cmd.Parameters.AddWithValue("t", table);
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                result[reader.GetString(0)] = reader.GetString(1);
            }
            return result;
        }

        private static async Task<List<Dictionary<string, object?>>> ReadRowsAsync(
            NpgsqlConnection conn, NpgsqlTransaction tx, string table, List<string> columns, string filterColumn, Guid[] filterValues, CancellationToken cancellationToken)
        {
            var rows = new List<Dictionary<string, object?>>();
            var list = string.Join(", ", columns.Select(c => $"\"{c}\""));
            await using var cmd = new NpgsqlCommand($"SELECT {list} FROM \"{table}\" WHERE \"{filterColumn}\" = ANY(@ids)", conn, tx);
            cmd.Parameters.AddWithValue("ids", filterValues);
            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var row = new Dictionary<string, object?>(StringComparer.Ordinal);
                for (var i = 0; i < reader.FieldCount; i++)
                {
                    row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
                }
                rows.Add(row);
            }
            return rows;
        }

        private async Task CleanupTargetAsync(Guid targetId, CancellationToken cancellationToken)
        {
            try
            {
                var scope = new ReinitRepository(_context);
                await scope.DeleteAccountSetAsync(targetId, cancellationToken);
            }
            catch
            {
                // 清理失败不再抛出，原始复制异常才是关键信息。
            }
        }
    }
}
