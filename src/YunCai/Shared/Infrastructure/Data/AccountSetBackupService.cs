using System.Text.Json;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.AccountSets.Application;
using YunCai.Modules.Auditing.Application;
using YunCai.SharedKernel.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace YunCai.SharedKernel.Infrastructure.Data
{
    /// <summary>备份恢复结果。</summary>
    public sealed class BackupRestoreResultDto
    {
        /// <summary>各表恢复行数。</summary>
        public IReadOnlyDictionary<string, int> Restored { get; init; } = new Dictionary<string, int>();

        /// <summary>恢复的总行数。</summary>
        public int TotalRows { get; init; }

        /// <summary>备份创建时间。</summary>
        public DateTime? BackedUpAt { get; init; }
    }

    /// <summary>
    /// 账套备份恢复服务：把账套内全部业务表按行导出为 JSON 数据包，
    /// 恢复时先清空再按外键依赖顺序原样写回（保留原主键与期初余额）。
    /// 直接走 ADO.NET 读写，避免实体私有 setter 反序列化问题。
    /// </summary>
    public sealed class AccountSetBackupService
    {
        /// <summary>按外键依赖排序（父表在前）；恢复删除时倒序执行。含无 account_set_id 的明细表（按父表作用域取数）。</summary>
        private static readonly string[] OrderedTables =
        {
            "accounts",
            "account_opening_assist_lines",
            "account_assist_types",
            "currencies",
            "account_currencies",
            "voucher_words",
            "entry_categories",
            "assist_categories",
            "assist_columns",
            "assist_items",
            "fixed_asset_categories",
            "fixed_asset_voucher_settings",
            "salary_voucher_settings",
            "employees",
            "insurance_items",
            "employee_insurances",
            "voucher_templates",
            "voucher_template_lines",
            "closing_templates",
            "closing_template_lines",
            "cash_flow_formulas",
            "custom_reports",
            "archive_categories",
            "vouchers",
            "voucher_entries",
            "voucher_entry_assists",
            "voucher_attachments",
            "journals",
            "journal_entries",
            "transfers",
            "bills",
            "bill_attachments",
            "invoices",
            "invoice_lines",
            "tax_browser_snapshots",
            "uninvoiced_docs",
            "uninvoiced_doc_lines",
            "salary_bills",
            "fixed_assets",
            "asset_card_attachments",
            "fixed_asset_expense_allocations",
            "fixed_asset_changes",
            "fixed_asset_change_orders",
            "asset_inventories",
            "asset_inventory_lines",
            "fa_books",
            "fa_documents",
            "fa_document_lines",
            "fa_workloads",
            "fa_periods",
            "fa_runs",
            "fa_months",
            "fa_expenses",
            "fa_versions",
            "fa_allocations",
            "fa_rules",
            "fa_movements",
            "fa_postings",
            "fa_posting_lines",
            "fa_opening_batches",
            "fa_opening_balances",
            "fa_openings",
            "fa_commands",
            "budgets",
            "budget_lines",
            "archive_items",
            "expense_bills",
        };

        /// <summary>
        /// 没有 account_set_id 列的明细表 → 「父表 + 指向父表的列」。这些表只能按父表归属限定取数，
        /// 不能按 account_set_id 过滤（否则整表被漏，备份包缺全部明细分录 / 附件）。父表须排在子表之前。
        /// </summary>
        private static readonly Dictionary<string, (string ParentTable, string ParentColumn)> ChildScope = new()
        {
            ["account_assist_types"] = ("accounts", "account_id"),
            ["account_currencies"] = ("accounts", "account_id"),
            ["assist_columns"] = ("assist_categories", "category_id"),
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

        /// <summary>
        /// 跨账套恢复到空白账套时，全部业务行要换新主键并重映射引用列（原主键仍被来源账套占用，不能原样写回）。
        /// 复用账套复制已穷举的引用表，并补齐备份恢复涉及、复制表未列出的引用列（退款冲销、外币、发票关联、资产 v2 费用等）。
        /// "*" 表示引用目标不固定，按本次备份全部行的「旧主键→新主键」总表查找。
        /// </summary>
        private static readonly Dictionary<(string Table, string Column), string> CrossRestoreRefLookup = BuildCrossRestoreRefLookup();

        private static Dictionary<(string Table, string Column), string> BuildCrossRestoreRefLookup()
        {
            var lookup = new Dictionary<(string Table, string Column), string>();
            foreach (var (table, refs) in AccountSetCopyService.ForeignRefs)
            {
                foreach (var (column, refTable) in refs)
                {
                    lookup[(table, column)] = refTable;
                }
            }

            var extraRefs = new (string Table, string Column, string RefTable)[]
            {
                ("vouchers", "reversal_of_voucher_id", "vouchers"),
                ("voucher_entries", "currency_id", "currencies"),
                ("fixed_assets", "dept_assist_item_id", "assist_items"),
                ("fixed_assets", "project_assist_item_id", "assist_items"),
                ("invoices", "project_id", "assist_items"),
                ("invoices", "department_id", "assist_items"),
                ("invoices", "employee_id", "employees"),
                ("invoices", "voucher_template_id", "voucher_templates"),
                ("invoices", "offset_by_invoice_id", "invoices"),
                ("fa_expenses", "month_id", "fa_months"),
                ("fa_expenses", "allocation_id", "fa_allocations"),
                ("fa_commands", "resource_id", "*"),
            };
            foreach (var (table, column, refTable) in extraRefs)
            {
                lookup[(table, column)] = refTable;
            }

            return lookup;
        }

        private readonly AppDbContext _context;
        private readonly OperationLogService _operationLogService;

        public AccountSetBackupService(AppDbContext context, OperationLogService operationLogService)
        {
            _context = context;
            _operationLogService = operationLogService;
        }

        /// <summary>导出账套全部业务数据为 JSON 数据包。</summary>
        public async Task<byte[]> ExportAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            await _context.Database.OpenConnectionAsync(cancellationToken);
            try
            {
                var conn = (NpgsqlConnection)_context.Database.GetDbConnection();
                var package = new Dictionary<string, object?>
                {
                    ["version"] = 1,
                    ["accountSetId"] = accountSetId,
                    ["createdAt"] = DateTime.UtcNow,
                    ["tables"] = new Dictionary<string, List<Dictionary<string, object?>>>(),
                };
                var tables = (Dictionary<string, List<Dictionary<string, object?>>>)package["tables"]!;

                // 账套主表单独导（恢复时只取结账期间进度）。
                tables["account_sets"] = await DumpAsync(conn, "account_sets", "id", accountSetId, cancellationToken);
                foreach (var table in OrderedTables)
                {
                    var where = await BuildScopeWhereAsync(conn, table, cancellationToken);
                    if (where is null)
                    {
                        continue; // 无法归属到该账套的表不参与备份
                    }

                    tables[table] = await DumpScopedAsync(conn, table, where, accountSetId, cancellationToken);
                }

                return JsonSerializer.SerializeToUtf8Bytes(package,
                    new JsonSerializerOptions { WriteIndented = false, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            }
            finally
            {
                await _context.Database.CloseConnectionAsync();
            }
        }

        /// <summary>从备份数据包恢复：清空账套现有业务数据后按依赖顺序写回。</summary>
        public async Task<BackupRestoreResultDto> RestoreAsync(Guid accountSetId, Stream backupStream, string operatorUserId, string operatorUserName, CancellationToken cancellationToken = default)
        {
            JsonDocument document;
            try
            {
                document = await JsonDocument.ParseAsync(backupStream, cancellationToken: cancellationToken);
            }
            catch (JsonException)
            {
                throw new ReinitException("备份文件格式不正确，请上传本系统导出的账套备份数据包。");
            }

            using var _ = document;
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("tables", out var tablesElement) || tablesElement.ValueKind != JsonValueKind.Object)
            {
                throw new ReinitException("备份文件缺少数据表内容，请确认是本系统导出的备份数据包。");
            }

            // 手改过的或别的工具产出的包里 accountSetId 可能不是字符串，直接 GetString() 会把解析异常甩成 500。
            var backupIdText = root.TryGetProperty("accountSetId", out var backupIdElement)
                               && backupIdElement.ValueKind == JsonValueKind.String
                ? backupIdElement.GetString()
                : null;
            var sameAccountSet = backupIdText == accountSetId.ToString();
            var crossAccountSet = !sameAccountSet && backupIdText is not null && Guid.TryParse(backupIdText, out var parsedBackupId);
            if (!sameAccountSet && !crossAccountSet)
            {
                throw new ReinitException("备份文件属于其他账套，不能恢复到当前账套。");
            }

            // 其他账套的备份只允许恢复到空白账套（没做过账的账套）：否则等于把在用账套的账整套换掉。
            if (crossAccountSet && !await IsBlankAccountSetAsync(accountSetId, cancellationToken))
            {
                throw new ReinitException("备份文件属于其他账套，只能恢复到空白账套；当前账套已有业务数据，不能恢复到当前账套。");
            }

            DateTime? backedUpAt = null;
            if (root.TryGetProperty("createdAt", out var createdAtElement) && createdAtElement.ValueKind == JsonValueKind.String
                && createdAtElement.TryGetDateTime(out var createdAt))
            {
                backedUpAt = createdAt;
            }

            await _context.Database.OpenConnectionAsync(cancellationToken);
            try
            {
                var conn = (NpgsqlConnection)_context.Database.GetDbConnection();
                await using var tx = await conn.BeginTransactionAsync(cancellationToken);
                var restored = new Dictionary<string, int>();
                var total = 0;

                // 1. 倒序清空现有业务数据（含账套行外的所有表）。倒序保证子表先于父表删除，
                //    无 account_set_id 的明细表按父作用域删除（不依赖外键级联，杜绝残留或漏删）。
                foreach (var table in OrderedTables.Reverse())
                {
                    var where = await BuildScopeWhereAsync(conn, table, cancellationToken);
                    if (where is null)
                    {
                        continue;
                    }

                    await using var delete = new NpgsqlCommand($"DELETE FROM \"{table}\" WHERE {where}", conn, (NpgsqlTransaction)tx);
                    delete.Parameters.AddWithValue("id", accountSetId);
                    await delete.ExecuteNonQueryAsync(cancellationToken);
                }

                // 跨账套恢复：来源账套的主键仍被原账套占用，写回前给所有行重新生成主键并重映射引用列。
                Dictionary<string, Dictionary<Guid, Guid>>? idMaps = null;
                Dictionary<Guid, Guid>? allNewIds = null;
                if (crossAccountSet)
                {
                    idMaps = BuildRestoreIdMaps(tablesElement);
                    allNewIds = new Dictionary<Guid, Guid>();
                    foreach (var map in idMaps.Values)
                    {
                        foreach (var (oldId, newId) in map)
                        {
                            allNewIds[oldId] = newId;
                        }
                    }
                }

                // 2. 按依赖顺序写回备份数据。
                foreach (var table in OrderedTables)
                {
                    if (!tablesElement.TryGetProperty(table, out var rowsElement) || rowsElement.ValueKind != JsonValueKind.Array)
                    {
                        continue;
                    }

                    var rows = rowsElement.EnumerateArray().ToList();
                    if (rows.Count == 0)
                    {
                        restored[table] = 0;
                        continue;
                    }

                    if (crossAccountSet && AccountSetCopyService.RequiresParentFirst(table))
                    {
                        // 自引用父子树（科目 / 辅助档案 / 档案分类）在有真实外键约束，父行必须先于子行插入。
                        rows = OrderRowsParentFirst(rows);
                    }

                    var columns = await GetColumnsAsync(conn, table, cancellationToken);
                    var first = rows[0].EnumerateObject().Select(p => p.Name).ToList();
                    if (first.Count == 0)
                    {
                        continue;
                    }

                    var names = string.Join(", ", first.Select(c => $"\"{c}\""));
                    var parameters = string.Join(", ", first.Select((c, i) =>
                    {
                        var type = columns.FirstOrDefault(x => x.Name == c).Type ?? "text";
                        return $"@p{i}{Cast(type)}";
                    }));
                    var sql = $"INSERT INTO \"{table}\" ({names}) VALUES ({parameters})";

                    foreach (var row in rows)
                    {
                        await using var insert = new NpgsqlCommand(sql, conn, (NpgsqlTransaction)tx);
                        var i = 0;
                        foreach (var name in first)
                        {
                            var value = row.ValueKind == JsonValueKind.Object && row.TryGetProperty(name, out var v) ? v : (JsonElement?)null;
                            var columnType = columns.FirstOrDefault(column => column.Name == name).Type;
                            var parameter = BuildRestoreParameter(
                                table, name, value, columnType, accountSetId, crossAccountSet, idMaps, allNewIds);
                            insert.Parameters.AddWithValue($"p{i}", parameter);
                            i++;
                        }

                        await insert.ExecuteNonQueryAsync(cancellationToken);
                    }

                    restored[table] = rows.Count;
                    total += rows.Count;
                }

                // 3. 恢复账套结账进度；跨账套恢复到空白账套时，连同与备份数据配套的账套配置一起带过来。
                if (tablesElement.TryGetProperty("account_sets", out var setsElement) && setsElement.ValueKind == JsonValueKind.Array
                    && setsElement.GetArrayLength() > 0 && setsElement[0].ValueKind == JsonValueKind.Object)
                {
                    if (crossAccountSet)
                    {
                        await CopyAccountSetConfigAsync(conn, (NpgsqlTransaction)tx, accountSetId, setsElement[0], cancellationToken);
                    }

                    var carried = ReadPeriod(setsElement[0], "carried_period");
                    var closed = ReadPeriod(setsElement[0], "closed_period");
                    await using var update = new NpgsqlCommand(
                        "UPDATE \"account_sets\" SET \"carried_period\" = @c, \"closed_period\" = @cl WHERE \"id\" = @id", conn, (NpgsqlTransaction)tx);
                    update.Parameters.AddWithValue("c", carried);
                    update.Parameters.AddWithValue("cl", closed);
                    update.Parameters.AddWithValue("id", accountSetId);
                    await update.ExecuteNonQueryAsync(cancellationToken);
                }

                await tx.CommitAsync(cancellationToken);
                _context.ChangeTracker.Clear();

                await _operationLogService.RecordAsync(
                    accountSetId,
                    operatorUserId,
                    operatorUserName,
                    "新增",
                    "备份恢复",
                    $"从备份数据包恢复 {total} 行业务数据",
                    cancellationToken);

                return new BackupRestoreResultDto { Restored = restored, TotalRows = total, BackedUpAt = backedUpAt };
            }
            finally
            {
                await _context.Database.CloseConnectionAsync();
            }
        }

        /// <summary>跨账套恢复：为备份包内每张表的每一行分配新主键（旧主键仍被来源账套占用）。</summary>
        private static Dictionary<string, Dictionary<Guid, Guid>> BuildRestoreIdMaps(JsonElement tables)
        {
            var maps = new Dictionary<string, Dictionary<Guid, Guid>>(StringComparer.Ordinal);
            foreach (var table in OrderedTables)
            {
                if (!tables.TryGetProperty(table, out var rowsElement) || rowsElement.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                var map = new Dictionary<Guid, Guid>();
                foreach (var row in rowsElement.EnumerateArray())
                {
                    if (row.ValueKind == JsonValueKind.Object
                        && row.TryGetProperty("id", out var idElement)
                        && idElement.ValueKind == JsonValueKind.String
                        && Guid.TryParse(idElement.GetString(), out var oldId))
                    {
                        map[oldId] = Guid.NewGuid();
                    }
                }

                maps[table] = map;
            }

            return maps;
        }

        /// <summary>自引用树按「顶级在前，其后层级升序」排列，保证挂外键的父行先插。</summary>
        private static List<JsonElement> OrderRowsParentFirst(List<JsonElement> rows)
        {
            int Level(JsonElement row)
                => row.ValueKind == JsonValueKind.Object && row.TryGetProperty("level", out var levelElement)
                   && levelElement.ValueKind == JsonValueKind.Number && levelElement.TryGetInt32(out var level)
                    ? level
                    : 0;
            bool HasParent(JsonElement row)
                => row.ValueKind == JsonValueKind.Object && row.TryGetProperty("parent_id", out var parentElement)
                   && parentElement.ValueKind == JsonValueKind.String;

            return rows.OrderBy(row => HasParent(row) ? 1 : 0).ThenBy(Level).ToList();
        }

        /// <summary>
        /// 组装写回单个列的参数：account_set_id 一律改写为当前账套；跨账套恢复时主键换新、引用列按新主键重映射。
        /// </summary>
        private static object BuildRestoreParameter(
            string table,
            string column,
            JsonElement? value,
            string? columnType,
            Guid accountSetId,
            bool crossAccountSet,
            Dictionary<string, Dictionary<Guid, Guid>>? idMaps,
            Dictionary<Guid, Guid>? allNewIds)
        {
            if (column == "account_set_id")
            {
                // 恢复进当前账套的数据一律归属当前账套：其他账套的备份包里带着来源账套标识，写回前统一改写。
                return accountSetId.ToString();
            }

            if (crossAccountSet && value is { ValueKind: JsonValueKind.String } text)
            {
                var raw = text.GetString();

                if (column == "id")
                {
                    return Guid.TryParse(raw, out var oldRowId)
                           && idMaps!.TryGetValue(table, out var ownMap)
                           && ownMap.TryGetValue(oldRowId, out var newRowId)
                        ? newRowId.ToString()
                        : Guid.NewGuid().ToString();
                }

                if (table == "account_opening_assist_lines" && column == "combo_key" && !string.IsNullOrEmpty(raw))
                {
                    // 辅助期初组合键内嵌档案主键（type:itemId;...），随新主键一起重写。
                    idMaps!.TryGetValue("assist_items", out var assistMap);
                    var mapped = OpeningAssistCombo.Parse(raw).Select(r =>
                        assistMap is not null && assistMap.TryGetValue(r.ItemId, out var newItemId)
                            ? r with { ItemId = newItemId }
                            : throw new ReinitException("备份包缺少辅助核算档案，无法恢复到当前账套。"));
                    return OpeningAssistCombo.Normalize(mapped);
                }

                if (Guid.TryParse(raw, out var oldRefId))
                {
                    if (table == "account_opening_assist_lines" && column == "account_id")
                    {
                        return idMaps!.TryGetValue("accounts", out var accountMap) && accountMap.TryGetValue(oldRefId, out var newAccountId)
                            ? newAccountId.ToString()
                            : throw new ReinitException("备份包缺少科目数据，无法恢复到当前账套。");
                    }

                    if (table == "account_opening_assist_lines" && column == "currency_id" && oldRefId != OpeningAssistCombo.LocalCurrencyId)
                    {
                        return idMaps!.TryGetValue("currencies", out var currencyMap) && currencyMap.TryGetValue(oldRefId, out var newCurrencyId)
                            ? newCurrencyId.ToString()
                            : throw new ReinitException("备份包缺少币别数据，无法恢复到当前账套。");
                    }

                    if (CrossRestoreRefLookup.TryGetValue((table, column), out var refTable))
                    {
                        if (refTable == "*")
                        {
                            return allNewIds is not null && allNewIds.TryGetValue(oldRefId, out var anyNewId) ? anyNewId.ToString() : raw;
                        }

                        return idMaps!.TryGetValue(refTable, out var refMap) && refMap.TryGetValue(oldRefId, out var refNewId)
                            ? refNewId.ToString()
                            : DBNull.Value;
                    }
                }
            }

            if (columnType == "bytea" && value is { ValueKind: JsonValueKind.String } binary)
            {
                return binary.GetBytesFromBase64();
            }

            return ToDbValue(value);
        }

        /// <summary>
        /// 判断账套是否为空白账套：除建账预置的科目、收支类别、默认现金账户外，没有任何凭证 / 流水 / 单据 / 期初余额等业务数据。
        /// 其他账套的备份只允许恢复到空白账套，避免把在用账套的账整套覆盖。
        /// </summary>
        internal async Task<bool> IsBlankAccountSetAsync(Guid accountSetId, CancellationToken cancellationToken = default)
        {
            var db = _context;
            if (await db.Vouchers.AnyAsync(e => e.AccountSetId == accountSetId, cancellationToken)) return false;
            if (await db.Set<Modules.Funds.Domain.JournalEntry>()
                    .AnyAsync(e => db.Journals.Any(j => j.Id == e.JournalId && j.AccountSetId == accountSetId), cancellationToken)) return false;
            if (await db.Journals.AnyAsync(j => j.AccountSetId == accountSetId && j.OpeningBalance != 0m, cancellationToken)) return false;
            if (await db.Transfers.AnyAsync(e => e.AccountSetId == accountSetId, cancellationToken)) return false;
            if (await db.Bills.AnyAsync(e => e.AccountSetId == accountSetId, cancellationToken)) return false;
            if (await db.Invoices.AnyAsync(e => e.AccountSetId == accountSetId, cancellationToken)) return false;
            if (await db.SalaryBills.AnyAsync(e => e.AccountSetId == accountSetId, cancellationToken)) return false;
            if (await db.ExpenseBills.AnyAsync(e => e.AccountSetId == accountSetId, cancellationToken)) return false;
            if (await db.FixedAssets.AnyAsync(e => e.AccountSetId == accountSetId, cancellationToken)) return false;
            if (await db.FixedAssetChanges.AnyAsync(e => e.AccountSetId == accountSetId, cancellationToken)) return false;
            if (await db.FixedAssetChangeOrders.AnyAsync(e => e.AccountSetId == accountSetId, cancellationToken)) return false;
            if (await db.AssetInventories.AnyAsync(e => e.AccountSetId == accountSetId, cancellationToken)) return false;
            if (await db.ArchiveItems.AnyAsync(e => e.AccountSetId == accountSetId, cancellationToken)) return false;
            if (await db.Budgets.AnyAsync(e => e.AccountSetId == accountSetId, cancellationToken)) return false;
            if (await db.AmortizationPlans.AnyAsync(e => e.AccountSetId == accountSetId, cancellationToken)) return false;
            if (await db.Settlements.AnyAsync(e => e.AccountSetId == accountSetId, cancellationToken)) return false;
            if (await db.FaDocuments.AnyAsync(e => e.AccountSetId == accountSetId, cancellationToken)) return false;
            if (await db.FaOpenings.AnyAsync(e => e.AccountSetId == accountSetId, cancellationToken)) return false;
            if (await db.FaOpeningBatches.AnyAsync(e => e.AccountSetId == accountSetId, cancellationToken)) return false;
            if (await db.FaRuns.AnyAsync(e => e.AccountSetId == accountSetId, cancellationToken)) return false;
            if (await db.FaMonths.AnyAsync(e => e.AccountSetId == accountSetId, cancellationToken)) return false;
            if (await db.FaExpenses.AnyAsync(e => e.AccountSetId == accountSetId, cancellationToken)) return false;
            if (await db.FaMovements.AnyAsync(e => e.AccountSetId == accountSetId, cancellationToken)) return false;
            if (await db.FaPostings.AnyAsync(e => e.AccountSetId == accountSetId, cancellationToken)) return false;
            if (await db.FaCommands.AnyAsync(e => e.AccountSetId == accountSetId, cancellationToken)) return false;
            if (await db.TaxBrowserSnapshots.AnyAsync(e => e.AccountSetId == accountSetId, cancellationToken)) return false;
            if (await db.AccountOpeningAssistLines.AnyAsync(e => e.AccountSetId == accountSetId, cancellationToken)) return false;

            // 账套已有自定义科目，或预置科目上录了期初 / 累计，说明建账已经动过，不再算空白账套。
            var hasAccountOpening = await db.Accounts.AnyAsync(
                a => a.AccountSetId == accountSetId
                     && (!a.IsPreset || a.OpeningBalance != 0m || a.OpeningQuantity != 0m
                         || a.OpeningDebitAccum != null || a.OpeningCreditAccum != null),
                cancellationToken);
            if (hasAccountOpening) return false;

            var hasForeignOpening = await db.Set<Modules.Accounting.Domain.AccountCurrency>().AnyAsync(
                c => (c.ForeignAmount != 0m || c.ExchangeRate != 0m || c.ConvertType != 0)
                     && db.Accounts.Any(a => a.Id == c.AccountId && a.AccountSetId == accountSetId),
                cancellationToken);
            return !hasForeignOpening;
        }

        /// <summary>
        /// 跨账套恢复到空白账套时，把备份包里账套行的配置列带到目标账套（报表准则、科目编码方案、启用期间、凭证字、
        /// 模块开关、税率等与备份数据配套的设置）。不改账套名称 / 单位名称、税局登录资料与当前标记；
        /// 结转 / 结账期间由调用方按 <see cref="ReadPeriod"/> 单独恢复。
        /// </summary>
        private static readonly string[] CrossAccountSetConfigColumns =
        {
            "standard", "taxpayer_type", "base_currency", "account_coding_scheme",
            "start_year", "start_month", "taxpayer_number", "tax_credit_grade",
            "vat_rate", "income_tax_rate", "city_build_tax_rate", "education_surcharge_rate",
            "local_education_surcharge_rate", "voucher_words", "enabled_assist_types",
            "assets_module_enabled", "funds_module_enabled", "voucher_audit_required",
            "balance_assist_scope", "unit_decimal_places", "is_export_enterprise",
            "opening_write_closed_at",
        };

        private static async Task CopyAccountSetConfigAsync(
            NpgsqlConnection conn, NpgsqlTransaction tx, Guid accountSetId, JsonElement accountSetRow, CancellationToken cancellationToken)
        {
            var columns = await GetColumnsAsync(conn, "account_sets", cancellationToken);
            var assignments = new List<string>();
            var parameters = new List<(string Name, object Value)>();
            var index = 0;
            foreach (var column in CrossAccountSetConfigColumns)
            {
                var dataType = columns.FirstOrDefault(c => c.Name == column).Type;
                if (dataType is null || !accountSetRow.TryGetProperty(column, out var value) || value.ValueKind == JsonValueKind.Null)
                {
                    continue;
                }

                var pname = $"c{index++}";
                assignments.Add($"\"{column}\" = @{pname}{Cast(dataType)}");
                parameters.Add((pname, ToDbValue(value)));
            }

            if (assignments.Count == 0)
            {
                return;
            }

            await using var update = new NpgsqlCommand(
                $"UPDATE \"account_sets\" SET {string.Join(", ", assignments)} WHERE \"id\" = @id", conn, tx);
            foreach (var (name, value) in parameters)
            {
                update.Parameters.AddWithValue(name, value);
            }

            update.Parameters.AddWithValue("id", accountSetId);
            await update.ExecuteNonQueryAsync(cancellationToken);
        }

        /// <summary>按账套把整表导出为行字典列表（account_set_id 直接过滤）。</summary>
        private static async Task<List<Dictionary<string, object?>>> DumpAsync(NpgsqlConnection conn, string table, string filterColumn, Guid filterValue, CancellationToken cancellationToken)
        {
            var rows = new List<Dictionary<string, object?>>();
            await using var cmd = new NpgsqlCommand($"SELECT * FROM \"{table}\" WHERE \"{filterColumn}\" = @id", conn);
            cmd.Parameters.AddWithValue("id", filterValue);
            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var row = new Dictionary<string, object?>();
                for (var i = 0; i < reader.FieldCount; i++)
                {
                    row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
                }

                rows.Add(row);
            }

            return rows;
        }

        /// <summary>按给定的账套作用域 WHERE 片段导出整表（@id 为该账套）。用于无 account_set_id 的明细表。</summary>
        private static async Task<List<Dictionary<string, object?>>> DumpScopedAsync(NpgsqlConnection conn, string table, string whereSql, Guid accountSetId, CancellationToken cancellationToken)
        {
            var rows = new List<Dictionary<string, object?>>();
            await using var cmd = new NpgsqlCommand($"SELECT * FROM \"{table}\" WHERE {whereSql}", conn);
            cmd.Parameters.AddWithValue("id", accountSetId);
            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var row = new Dictionary<string, object?>();
                for (var i = 0; i < reader.FieldCount; i++)
                {
                    row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
                }

                rows.Add(row);
            }

            return rows;
        }

        /// <summary>
        /// 生成把某表限定到单个账套的 WHERE 片段：有 account_set_id 直接用；
        /// 无该列的明细表沿父链展开成子查询（@id 参数在整段里复用）。无法归属时返回 null（跳过该表）。
        /// </summary>
        private async Task<string?> BuildScopeWhereAsync(NpgsqlConnection conn, string table, CancellationToken cancellationToken)
        {
            var columns = await GetColumnsAsync(conn, table, cancellationToken);
            if (columns.Any(c => c.Name == "account_set_id"))
            {
                return "\"account_set_id\" = @id";
            }

            if (ChildScope.TryGetValue(table, out var scope))
            {
                var parentWhere = await BuildScopeWhereAsync(conn, scope.ParentTable, cancellationToken);
                if (parentWhere is null)
                {
                    return null;
                }

                return $"\"{scope.ParentColumn}\" IN (SELECT \"id\" FROM \"{scope.ParentTable}\" WHERE {parentWhere})";
            }

            return null;
        }

        private static async Task<List<(string Name, string Type)>> GetColumnsAsync(NpgsqlConnection conn, string table, CancellationToken cancellationToken)
        {
            var columns = new List<(string Name, string Type)>();
            await using var cmd = new NpgsqlCommand(
                "SELECT column_name, data_type FROM information_schema.columns WHERE table_schema = 'public' AND table_name = @t ORDER BY ordinal_position", conn);
            cmd.Parameters.AddWithValue("t", table);
            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                columns.Add((reader.GetString(0), reader.GetString(1)));
            }

            return columns;
        }

        /// <summary>按列类型生成显式转换（参数一律以文本传入）。</summary>
        private static string Cast(string dataType) => dataType switch
        {
            "uuid" => "::uuid",
            "date" => "::date",
            "timestamp with time zone" => "::timestamptz",
            "timestamp without time zone" => "::timestamp",
            "numeric" => "::numeric",
            "integer" => "::int",
            "bigint" => "::bigint",
            "smallint" => "::smallint",
            "boolean" => "::boolean",
            "jsonb" => "::jsonb",
            "json" => "::json",
            _ => "",
        };

        /// <summary>会计期间（yyyyMM）只有整数形态才可信，null、字符串等异常值按 0（未结转/未结账）处理，不能让解析异常打断恢复。</summary>
        private static int ReadPeriod(JsonElement row, string property)
            => row.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var period)
                ? period
                : 0;

        /// <summary>JSON 值 → 数据库参数（null 之外一律转文本，靠显式 cast 落到目标类型）。</summary>
        private static object ToDbValue(JsonElement? element)
        {
            if (element is not { } value || value.ValueKind == JsonValueKind.Null)
            {
                return DBNull.Value;
            }

            return value.ValueKind switch
            {
                JsonValueKind.String => value.GetString() ?? (object)DBNull.Value,
                JsonValueKind.Number => value.GetRawText(),
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                _ => value.GetRawText(),
            };
        }
    }
}
