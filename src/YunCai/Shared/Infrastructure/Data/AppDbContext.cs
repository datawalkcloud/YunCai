using System.Text.Json;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.Accounting.Domain;
using YunCai.Modules.Assist.Domain;
using YunCai.Modules.Closing.Domain;
using YunCai.Modules.Funds.Domain;
using YunCai.Modules.Archives.Domain;
using YunCai.Modules.FixedAssets.Domain;
using YunCai.Modules.Expenses.Domain;
using YunCai.Modules.Invoices.Domain;
using YunCai.Modules.Auditing.Domain;
using YunCai.Modules.Reports.Domain;
using YunCai.Modules.Reports.Domain.CashFlow;
using YunCai.Modules.Salary.Domain;
using YunCai.Modules.Tax.Domain;
using YunCai.TaxGateway.Contracts;
using YunCai.Modules.Identity.Domain;
using YunCai.Modules.Diagnostics.Domain;
using YunCai.Modules.Announcements.Domain;
using YunCai.Modules.Tickets.Domain;
using YunCai.Modules.Vouchers.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace YunCai.SharedKernel.Infrastructure.Data
{
    public partial class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
        {
        }

        public DbSet<User> Users { get; set; } = null!;

        /// <summary>登录审计事件（平台级，不挂账套）：运营报表活跃 / 留存的严格登录口径数据源。</summary>
        public DbSet<LoginLog> LoginLogs { get; set; } = null!;

        /// <summary>异常日志（平台级）：Serilog Error/Fatal 经批量 sink 入库，管理后台查询。</summary>
        public DbSet<ErrorLog> ErrorLogs { get; set; } = null!;

        public DbSet<Ticket> Tickets { get; set; } = null!;

        public DbSet<Announcement> Announcements { get; set; } = null!;

        public DbSet<AnnouncementRead> AnnouncementReads { get; set; } = null!;

        public DbSet<AccountSet> AccountSets { get; set; } = null!;

        public DbSet<Account> Accounts { get; set; } = null!;

        public DbSet<AccountOpeningAssistLine> AccountOpeningAssistLines { get; set; } = null!;

        /// <summary>各会计准则的建账预置科目清单（参考数据，不挂账套）。</summary>
        public DbSet<PresetAccount> PresetAccounts { get; set; } = null!;

        public DbSet<Journal> Journals { get; set; } = null!;

        public DbSet<EntryCategory> EntryCategories { get; set; } = null!;

        public DbSet<Transfer> Transfers { get; set; } = null!;

        public DbSet<Voucher> Vouchers { get; set; } = null!;

        public DbSet<VoucherEntry> VoucherEntries { get; set; } = null!;

        /// <summary>凭证附件（原始单据影像）。</summary>
        public DbSet<VoucherAttachment> VoucherAttachments { get; set; } = null!;

        public DbSet<VoucherEntryAssist> VoucherEntryAssists { get; set; } = null!;

        public DbSet<AssistItem> AssistItems { get; set; } = null!;

        /// <summary>辅助核算类别元数据（账套级，含内置类别的懒播种行）。</summary>
        public DbSet<AssistCategory> AssistCategories { get; set; } = null!;

        /// <summary>辅助核算类别的列定义。</summary>
        public DbSet<AssistColumn> AssistColumns { get; set; } = null!;

        public DbSet<ClosingTemplate> ClosingTemplates { get; set; } = null!;

        public DbSet<ClosingTemplateLine> ClosingTemplateLines { get; set; } = null!;

        public DbSet<AmortizationPlan> AmortizationPlans { get; set; } = null!;

        public DbSet<AmortizationRun> AmortizationRuns { get; set; } = null!;

        public DbSet<YunCai.Modules.Settlement.Domain.SettlementRecord> Settlements { get; set; } = null!;

        public DbSet<YunCai.Modules.Settlement.Domain.SettlementAllocation> SettlementAllocations { get; set; } = null!;

        public DbSet<Currency> Currencies { get; set; } = null!;

        /// <summary>币别期间汇率表（对齐三大系统浮动汇率按期维护）。</summary>
        public DbSet<CurrencyRate> CurrencyRates { get; set; } = null!;

        public DbSet<VoucherWord> VoucherWords { get; set; } = null!;

        public DbSet<VoucherTemplate> VoucherTemplates { get; set; } = null!;

        public DbSet<VoucherTemplateLine> VoucherTemplateLines { get; set; } = null!;

        public DbSet<Bill> Bills { get; set; } = null!;

        public DbSet<BillAttachment> BillAttachments { get; set; } = null!;

        public DbSet<FixedAssetCategory> FixedAssetCategories { get; set; } = null!;

        public DbSet<FixedAsset> FixedAssets { get; set; } = null!;

        public DbSet<FixedAssetChange> FixedAssetChanges { get; set; } = null!;

        public DbSet<FixedAssetExpenseAllocation> FixedAssetExpenseAllocations { get; set; } = null!;

        public DbSet<FixedAssetChangeOrder> FixedAssetChangeOrders { get; set; } = null!;

        public DbSet<AssetInventory> AssetInventories { get; set; } = null!;

        public DbSet<AssetInventoryLine> AssetInventoryLines { get; set; } = null!;

        public DbSet<FixedAssetVoucherSetting> FixedAssetVoucherSettings { get; set; } = null!;

        public DbSet<ExpenseBill> ExpenseBills { get; set; } = null!;

        public DbSet<AccountSetMember> AccountSetMembers { get; set; } = null!;

        /// <summary>账套角色（预置 + 自建），权限以「模块.操作」键文本保存。</summary>
        public DbSet<AccountSetRole> AccountSetRoles { get; set; } = null!;

        /// <summary>账套成员邀请（手机号邀请 + 自助接受设密）。</summary>
        public DbSet<AccountSetInvitation> AccountSetInvitations { get; set; } = null!;

        public DbSet<Invoice> Invoices { get; set; } = null!;

        public DbSet<InvoiceLine> InvoiceLines { get; set; } = null!;

        /// <summary>发票附件（原始单据影像）。</summary>
        public DbSet<InvoiceAttachment> InvoiceAttachments { get; set; } = null!;

        public DbSet<Employee> Employees { get; set; } = null!;

        public DbSet<InsuranceItem> InsuranceItems { get; set; } = null!;

        public DbSet<EmployeeInsurance> EmployeeInsurances { get; set; } = null!;

        public DbSet<SalaryBill> SalaryBills { get; set; } = null!;

        public DbSet<SalaryVoucherSetting> SalaryVoucherSettings { get; set; } = null!;

        public DbSet<ArchiveItem> ArchiveItems { get; set; } = null!;

        /// <summary>会计电子档案分类树节点。</summary>
        public DbSet<ArchiveCategory> ArchiveCategories { get; set; } = null!;

        public DbSet<OperationLog> OperationLogs { get; set; } = null!;

        /// <summary>年度预算单与预算行（科目 × 12 个月金额）。</summary>
        public DbSet<YunCai.Modules.Budgets.Domain.Budget> Budgets { get; set; } = null!;

        public DbSet<YunCai.Modules.Budgets.Domain.BudgetLine> BudgetLines { get; set; } = null!;

        public DbSet<CustomReport> CustomReports { get; set; } = null!;

        /// <summary>现金流量表行取数公式（按账套 + 行次保存，未保存的行回落默认公式）。</summary>
        public DbSet<CashFlowFormula> CashFlowFormulas { get; set; } = null!;

        /// <summary>税局登录态（加密后的 Cookie / localStorage），按账套 + 用户保存。</summary>
        public DbSet<TaxPortalSessionRecord> TaxPortalSessions { get; set; } = null!;

        /// <summary>任务中心：服务端每向税局办一次事留一行。</summary>
        public DbSet<TaxTaskRecord> TaxTasks { get; set; } = null!;

        public DbSet<TaxBrowserSnapshot> TaxBrowserSnapshots { get; set; } = null!;

        /// <summary>浏览器插件通道的任务：网页创建、插件领取、原始报文回填。</summary>
        public DbSet<TaxExtensionTask> TaxExtensionTasks { get; set; } = null!;

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // 测试用 SQLite 建内存库，jsonb 列类型与 ::jsonb 转换只有 PostgreSQL 认，按 provider 分流。
            var isNpgsql = string.Equals(Database.ProviderName, "Npgsql.EntityFrameworkCore.PostgreSQL", StringComparison.Ordinal);

            modelBuilder.Entity<User>(entity =>
            {
                entity.ToTable("users");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.Username).HasColumnName("username").IsRequired().HasMaxLength(50);
                entity.Property(e => e.PasswordHash).HasColumnName("password_hash");
                entity.Property(e => e.DisplayName).HasColumnName("display_name").HasMaxLength(100);
                entity.Property(e => e.Phone).HasColumnName("phone").HasMaxLength(20);
                entity.Property(e => e.IsActive).HasColumnName("is_active").IsRequired();
                entity.Property(e => e.IsSystemAdmin).HasColumnName("is_system_admin").IsRequired();
                entity.Property(e => e.TokenVersion).HasColumnName("token_version").IsRequired();
                entity.Property(e => e.LastLoginAt).HasColumnName("last_login_at");
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
                entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").IsRequired();

                entity.HasIndex(e => e.Username).IsUnique();
                // 手机号唯一；PostgreSQL 的唯一索引允许多个 NULL，历史账号不受影响。
                entity.HasIndex(e => e.Phone).IsUnique();
            });

            modelBuilder.Entity<LoginLog>(entity =>
            {
                entity.ToTable("login_logs");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.UserId).HasColumnName("user_id").IsRequired().HasMaxLength(100);
                entity.Property(e => e.Time).HasColumnName("time").IsRequired();

                // 报表两条主查询路径：按时间窗分桶、按用户算留存。
                entity.HasIndex(e => e.Time);
                entity.HasIndex(e => new { e.UserId, e.Time });
            });

            modelBuilder.Entity<ErrorLog>(entity =>
            {
                entity.ToTable("error_logs");
                entity.HasKey(e => e.Id);

                // 主键由 sink 生成（Guid.CreateVersion7，时间有序），须声明非存储生成。
                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.LoggedAt).HasColumnName("logged_at").IsRequired();
                entity.Property(e => e.Level).HasColumnName("level").IsRequired().HasMaxLength(16);
                entity.Property(e => e.Message).HasColumnName("message").IsRequired();
                entity.Property(e => e.Exception).HasColumnName("exception");
                entity.Property(e => e.SourceContext).HasColumnName("source_context").HasMaxLength(512);
                entity.Property(e => e.RequestMethod).HasColumnName("request_method").HasMaxLength(16);
                entity.Property(e => e.RequestPath).HasColumnName("request_path").HasMaxLength(2048);
                entity.Property(e => e.UserId).HasColumnName("user_id").HasMaxLength(100);
                entity.Property(e => e.TraceId).HasColumnName("trace_id").HasMaxLength(64);

                // 主查询是「时间倒序翻页」，直接建 DESC 索引避免反向扫描计划波动；
                // TraceId 用于按单次请求串日志。
                entity.HasIndex(e => e.LoggedAt).IsDescending();
                entity.HasIndex(e => e.TraceId);
            });

            modelBuilder.Entity<AccountSet>(entity =>
            {
                entity.ToTable("account_sets");
                entity.HasKey(e => e.Id);

                // 主键由领域层生成（Guid.NewGuid），须声明非存储生成，
                // 否则经导航集合新增的实体会被 EF 误判为已存在而生成 UPDATE。
                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.Name).HasColumnName("name").IsRequired().HasMaxLength(100);
                entity.Property(e => e.CompanyName).HasColumnName("company_name").IsRequired().HasMaxLength(200);
                entity.Property(e => e.Standard).HasColumnName("standard").HasConversion<int>().IsRequired();
                entity.Property(e => e.TaxpayerType).HasColumnName("taxpayer_type").HasConversion<int>().IsRequired();
                entity.Property(e => e.BaseCurrency).HasColumnName("base_currency").IsRequired().HasMaxLength(50);
                entity.Property(e => e.StartYear).HasColumnName("start_year").IsRequired();
                entity.Property(e => e.StartMonth).HasColumnName("start_month").IsRequired();
                entity.Property(e => e.IsCurrent).HasColumnName("is_current").IsRequired();
                entity.Property(e => e.AccountCodingScheme).HasColumnName("account_coding_scheme").IsRequired().HasMaxLength(50).HasDefaultValue(AccountSet.DefaultCodingScheme);
                entity.Property(e => e.TaxpayerNumber).HasColumnName("taxpayer_number").HasMaxLength(50);
                entity.Property(e => e.TaxCreditGrade).HasColumnName("tax_credit_grade").HasMaxLength(1);
                entity.Property(e => e.TaxRegion).HasColumnName("tax_region").HasMaxLength(50);
                entity.Property(e => e.TaxLoginType).HasColumnName("tax_login_type").HasMaxLength(50);
                entity.Property(e => e.TaxIdentityType).HasColumnName("tax_identity_type").HasMaxLength(50);
                entity.Property(e => e.TaxLoginAccount).HasColumnName("tax_login_account").HasMaxLength(100);
                entity.Property(e => e.TaxLoginPasswordCipher).HasColumnName("tax_login_password_cipher").HasMaxLength(500);
                entity.Property(e => e.IitChannel).HasColumnName("iit_channel").HasMaxLength(50);
                entity.Property(e => e.IitLoginType).HasColumnName("iit_login_type").HasMaxLength(50);
                entity.Property(e => e.IitLoginAccount).HasColumnName("iit_login_account").HasMaxLength(100);
                entity.Property(e => e.IitLoginPasswordCipher).HasColumnName("iit_login_password_cipher").HasMaxLength(500);
                // 这几列带库默认值（存量行 ALTER TABLE 补列要用）。EF 对带默认值的列，
                // 在「值等于哨兵」时按未设置处理、交给库默认，因此哨兵必须显式指向默认值本身，
                // 否则新建账套时把开关关掉会被静默写回默认。
                entity.Property(e => e.AssetsModuleEnabled).HasColumnName("assets_module_enabled").IsRequired().HasDefaultValue(true).HasSentinel(true);
                entity.Property(e => e.FundsModuleEnabled).HasColumnName("funds_module_enabled").IsRequired().HasDefaultValue(true).HasSentinel(true);
                entity.Property(e => e.VoucherAuditRequired).HasColumnName("voucher_audit_required").IsRequired().HasDefaultValue(true).HasSentinel(true);
                // 库默认值供存量行 ALTER TABLE 补列用；哨兵显式指向 0（非法枚举值），
                // 免得 EF 把「未设置」和「用户真的选了 1」混为一谈。
                entity.Property(e => e.BalanceAssistScope).HasColumnName("balance_assist_scope").HasConversion<int>().IsRequired().HasDefaultValue(BalanceAssistScope.All).HasSentinel((BalanceAssistScope)0);
                entity.Property(e => e.UnitDecimalPlaces).HasColumnName("unit_decimal_places").IsRequired().HasDefaultValue(AccountSet.DefaultUnitDecimalPlaces).HasSentinel(-1);
                entity.Property(e => e.IsExportEnterprise).HasColumnName("is_export_enterprise").IsRequired().HasDefaultValue(false);

                entity.Property(e => e.VatRate).HasColumnName("vat_rate").HasColumnType("numeric(5,2)").IsRequired().HasDefaultValue(13m);
                entity.Property(e => e.IncomeTaxRate).HasColumnName("income_tax_rate").HasColumnType("numeric(5,2)").IsRequired().HasDefaultValue(25m);
                // 附加税费率：库默认值给存量账套补法定 7 / 3 / 2，补列后即为可计提状态。
                entity.Property(e => e.CityBuildTaxRate).HasColumnName("city_build_tax_rate").HasColumnType("numeric(5,2)").IsRequired().HasDefaultValue(7m);
                entity.Property(e => e.EducationSurchargeRate).HasColumnName("education_surcharge_rate").HasColumnType("numeric(5,2)").IsRequired().HasDefaultValue(3m);
                entity.Property(e => e.LocalEducationSurchargeRate).HasColumnName("local_education_surcharge_rate").HasColumnType("numeric(5,2)").IsRequired().HasDefaultValue(2m);
                entity.Property(e => e.VoucherWords).HasColumnName("voucher_words").IsRequired().HasMaxLength(100).HasDefaultValue(AccountSet.DefaultVoucherWords);
                entity.Property(e => e.ClosedPeriod).HasColumnName("closed_period").IsRequired().HasDefaultValue(0);
                entity.Property(e => e.CarriedPeriod).HasColumnName("carried_period").IsRequired().HasDefaultValue(0);
                entity.Property(e => e.EnabledAssistTypes).HasColumnName("enabled_assist_types").IsRequired().HasMaxLength(50).HasDefaultValue(string.Empty);
                // 建账时间：新行由领域构造函数写入。库默认值 now() 只有 PostgreSQL 认，
                // 且仅供本迁移给存量行补列时使用；SQLite（单测 EnsureCreated）不建该默认，避免建表失败。
                var createdAt = entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
                if (isNpgsql)
                {
                    createdAt.HasDefaultValueSql("now()");
                }

                // 账套名不再全局唯一：多租户下不同用户可有同名账套，重名只在应用层按「用户参与的账套」范围校验。
                entity.HasIndex(e => e.Name);
                entity.HasIndex(e => e.IsCurrent);
            });

            modelBuilder.Entity<TaxPortalSessionRecord>(entity =>
            {
                entity.ToTable("tax_portal_sessions");
                entity.HasKey(e => new { e.AccountSetId, e.UserId, e.PortalKind });

                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id");
                entity.Property(e => e.UserId).HasColumnName("user_id").IsRequired().HasMaxLength(100);
                entity.Property(e => e.PortalKind).HasColumnName("portal_kind");
                entity.Property(e => e.PayloadCipher).HasColumnName("payload_cipher").IsRequired().HasColumnType("text");
                entity.Property(e => e.SavedAt).HasColumnName("saved_at").IsRequired();
                entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").IsRequired();

                // 登录态随账套删除一并清理，避免残留无法再使用的会话。
                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<TaxBrowserSnapshot>(entity =>
            {
                entity.ToTable("tax_browser_snapshots");
                entity.HasKey(e => new { e.AccountSetId, e.TaxpayerNumber, e.Dataset, e.Scope });
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id");
                entity.Property(e => e.TaxpayerNumber).HasColumnName("taxpayer_number").HasMaxLength(18);
                entity.Property(e => e.Dataset).HasColumnName("dataset").HasMaxLength(32);
                entity.Property(e => e.Scope).HasColumnName("scope").HasMaxLength(8);
                entity.Property(e => e.Payload).HasColumnName("payload");
                entity.Property(e => e.SavedAt).HasColumnName("saved_at");
                entity.HasOne<AccountSet>().WithMany().HasForeignKey(e => e.AccountSetId).OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<TaxTaskRecord>(entity =>
            {
                entity.ToTable("tax_tasks");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.UserId).HasColumnName("user_id").IsRequired().HasMaxLength(100);
                entity.Property(e => e.UserName).HasColumnName("user_name").IsRequired().HasMaxLength(100);
                entity.Property(e => e.Period).HasColumnName("period").IsRequired();
                entity.Property(e => e.Title).HasColumnName("title").IsRequired().HasMaxLength(100);
                entity.Property(e => e.Status).HasColumnName("status").HasConversion<int>().IsRequired();
                entity.Property(e => e.Suggestion).HasColumnName("suggestion").HasMaxLength(500);
                // 时间列按 UTC DateTime 存取：域模型保留 DateTimeOffset 的偏移语义，查询侧（按东八区自然日过滤、排序）在 PostgreSQL 与测试用的 SQLite 上都能翻译。
                entity.Property(e => e.SubmittedAt).HasColumnName("submitted_at").IsRequired()
                    .HasConversion(v => v.UtcDateTime, v => new DateTimeOffset(v, TimeSpan.Zero));
                entity.Property(e => e.FinishedAt).HasColumnName("finished_at").IsRequired()
                    .HasConversion(v => v.UtcDateTime, v => new DateTimeOffset(v, TimeSpan.Zero));

                // 任务中心只按「账套 + 提交时间区间」查，账套删除时台账一并清掉。
                entity.HasIndex(e => new { e.AccountSetId, e.SubmittedAt });
                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<Account>(entity =>
            {
                entity.ToTable("accounts");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.Code).HasColumnName("code").IsRequired().HasMaxLength(32);
                entity.Property(e => e.Name).HasColumnName("name").IsRequired().HasMaxLength(100);
                entity.Property(e => e.Category).HasColumnName("category").HasConversion<int>().IsRequired();
                entity.Property(e => e.Direction).HasColumnName("direction").HasConversion<int>().IsRequired();
                entity.Property(e => e.ParentId).HasColumnName("parent_id");
                entity.Property(e => e.Level).HasColumnName("level").IsRequired();
                entity.Property(e => e.IsLeaf).HasColumnName("is_leaf").IsRequired();
                entity.Property(e => e.IsEnabled).HasColumnName("is_enabled").IsRequired();
                entity.Property(e => e.IsPreset).HasColumnName("is_preset").IsRequired();
                entity.Property(e => e.SubCategory).HasColumnName("sub_category").HasConversion<int>();
                entity.Property(e => e.IsCashAccount).HasColumnName("is_cash_account").IsRequired().HasDefaultValue(false);
                entity.Property(e => e.IsQuantityAccounted).HasColumnName("is_quantity_accounted").IsRequired().HasDefaultValue(false);
                entity.Property(e => e.Unit).HasColumnName("unit").HasMaxLength(Account.MaxUnitLength);
                entity.Property(e => e.IsForeignCurrencyAccounted).HasColumnName("is_foreign_currency_accounted").IsRequired().HasDefaultValue(false);
                entity.Property(e => e.Mnemonic).HasColumnName("mnemonic").HasMaxLength(50);
                entity.Property(e => e.OpeningBalance).HasColumnName("opening_balance").HasColumnType("numeric(18,2)").IsRequired().HasDefaultValue(0m);
                entity.Property(e => e.OpeningQuantity).HasColumnName("opening_quantity").HasColumnType("numeric(20,8)").IsRequired().HasDefaultValue(0m);
                // 普通科目年初至启用月前的借/贷累计发生额；null＝未填写（按 0 参与年初反算）。辅助科目由明细行汇总。
                entity.Property(e => e.OpeningDebitAccum).HasColumnName("opening_debit_accum").HasColumnType("numeric(18,2)");
                entity.Property(e => e.OpeningCreditAccum).HasColumnName("opening_credit_accum").HasColumnType("numeric(18,2)");

                // 科目编码在同一账套内唯一。
                entity.HasIndex(e => new { e.AccountSetId, e.Code }).IsUnique();
                entity.HasIndex(e => e.ParentId);

                // 科目归属于账套；账套非空时不可删除（Restrict）。
                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Restrict);

                // 自引用：上级科目 -> 下级明细科目集合。删除时限制，避免误删带下级的科目。
                entity.HasOne(e => e.Parent)
                      .WithMany(e => e.Children)
                      .HasForeignKey(e => e.ParentId)
                      .OnDelete(DeleteBehavior.Restrict);

                // 科目包含若干辅助核算维度设置；科目删除时一并清除。
                entity.HasMany(e => e.AssistTypes)
                      .WithOne()
                      .HasForeignKey(e => e.AccountId)
                      .OnDelete(DeleteBehavior.Cascade);

                // 外币核算科目可选的币别；科目删除时一并清除。
                entity.HasMany(e => e.Currencies)
                      .WithOne()
                      .HasForeignKey(e => e.AccountId)
                      .OnDelete(DeleteBehavior.Cascade);

                // 辅助核算科目的期初明细行；科目删除时一并清除。
                entity.HasMany(e => e.OpeningAssistLines)
                      .WithOne()
                      .HasForeignKey(e => e.AccountId)
                      .OnDelete(DeleteBehavior.Cascade);

                // Children 通过背景字段 _children 访问，读写均走字段而非属性。
                entity.Metadata
                      .FindNavigation(nameof(Account.Children))!
                      .SetPropertyAccessMode(PropertyAccessMode.Field);

                // AssistTypes 同样通过背景字段访问。
                entity.Metadata
                      .FindNavigation(nameof(Account.AssistTypes))!
                      .SetPropertyAccessMode(PropertyAccessMode.Field);

                entity.Metadata
                      .FindNavigation(nameof(Account.Currencies))!
                      .SetPropertyAccessMode(PropertyAccessMode.Field);

                entity.Metadata
                      .FindNavigation(nameof(Account.OpeningAssistLines))!
                      .SetPropertyAccessMode(PropertyAccessMode.Field);
            });

            modelBuilder.Entity<AccountCurrency>(entity =>
            {
                entity.Property(e => e.ForeignAmount).HasColumnName("foreign_amount").HasColumnType("numeric(18,2)").HasDefaultValue(0m);
                entity.Property(e => e.ExchangeRate).HasColumnName("exchange_rate").HasColumnType("numeric(20,8)").HasDefaultValue(0m);
                entity.Property(e => e.ConvertType).HasColumnName("convert_type").HasDefaultValue(0);
                entity.ToTable("account_currencies");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountId).HasColumnName("account_id").IsRequired();
                entity.Property(e => e.CurrencyId).HasColumnName("currency_id").IsRequired();

                // 同一科目同一币别只保留一条。
                entity.HasIndex(e => new { e.AccountId, e.CurrencyId }).IsUnique();

                // 币别档案被删除时不级联清除科目上的取值，由写入校验保证可选性（见 AccountsController）。
                entity.HasIndex(e => e.CurrencyId);
            });

            modelBuilder.Entity<AccountOpeningAssistLine>(entity =>
            {
                entity.ToTable("account_opening_assist_lines");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.AccountId).HasColumnName("account_id").IsRequired();
                entity.Property(e => e.CurrencyId).HasColumnName("currency_id").IsRequired();
                // 归一后的档案组合键；空串为「未录入辅助核算」，长度给足多维组合。
                entity.Property(e => e.ComboKey).HasColumnName("combo_key").IsRequired().HasMaxLength(512).HasDefaultValue(string.Empty);
                entity.Property(e => e.OpeningBalance).HasColumnName("opening_balance").HasColumnType("numeric(18,2)").IsRequired().HasDefaultValue(0m);
                entity.Property(e => e.OpeningQuantity).HasColumnName("opening_quantity").HasColumnType("numeric(20,8)").IsRequired().HasDefaultValue(0m);
                entity.Property(e => e.DebitAccum).HasColumnName("debit_accum").HasColumnType("numeric(18,2)");
                entity.Property(e => e.CreditAccum).HasColumnName("credit_accum").HasColumnType("numeric(18,2)");
                entity.Property(e => e.ForeignAmount).HasColumnName("foreign_amount").HasColumnType("numeric(18,2)").IsRequired().HasDefaultValue(0m);
                entity.Property(e => e.ExchangeRate).HasColumnName("exchange_rate").HasColumnType("numeric(20,8)").IsRequired().HasDefaultValue(0m);
                entity.Property(e => e.ConvertType).HasColumnName("convert_type").IsRequired().HasDefaultValue(0);
                // 乐观并发令牌：每次保存自增，拒绝并发覆盖。
                entity.Property(e => e.Version).HasColumnName("version").IsRequired().HasDefaultValue(0);
                entity.Property(e => e.Version).IsConcurrencyToken();

                // 唯一键：科目 + 币别 + 组合键（账套由科目决定，组合键已归一）。
                entity.HasIndex(e => new { e.AccountId, e.CurrencyId, e.ComboKey }).IsUnique();
                entity.HasIndex(e => new { e.AccountSetId, e.AccountId });
            });

            modelBuilder.Entity<PresetAccount>(entity =>
            {
                entity.ToTable("preset_accounts");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.Standard).HasColumnName("standard").HasConversion<int>().IsRequired();
                entity.Property(e => e.Code).HasColumnName("code").IsRequired().HasMaxLength(32);
                entity.Property(e => e.Name).HasColumnName("name").IsRequired().HasMaxLength(100);
                entity.Property(e => e.Category).HasColumnName("category").HasConversion<int>().IsRequired();
                entity.Property(e => e.Direction).HasColumnName("direction").HasConversion<int>().IsRequired();
                entity.Property(e => e.ParentCode).HasColumnName("parent_code").HasMaxLength(32);
                entity.Property(e => e.OrderNo).HasColumnName("order_no").IsRequired();

                // 同一准则内科目编码唯一；建树按 (standard, order_no) 顺序读，保证父级先于子级。
                entity.HasIndex(e => new { e.Standard, e.Code }).IsUnique();
                entity.HasIndex(e => new { e.Standard, e.OrderNo });

                // 清单来源是 PresetChart（两套准则共 467 行），改清单要另生成一个迁移。
                entity.HasData(PresetChart.SeedRows());
            });

            modelBuilder.Entity<Voucher>(entity =>
            {
                entity.ToTable("vouchers");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.Word).HasColumnName("word").IsRequired().HasMaxLength(8);
                entity.Property(e => e.Number).HasColumnName("number").IsRequired();
                entity.Property(e => e.Date).HasColumnName("date").IsRequired();
                entity.Property(e => e.AttachmentCount).HasColumnName("attachment_count").IsRequired();
                entity.Property(e => e.Remark).HasColumnName("remark").HasMaxLength(255);
                entity.Property(e => e.DeletedAt).HasColumnName("deleted_at");
                entity.Property(e => e.ReversalOfVoucherId).HasColumnName("reversal_of_voucher_id");
                entity.Property(e => e.Status).HasColumnName("status").HasConversion<int>().IsRequired();
                entity.Property(e => e.Preparer).HasColumnName("preparer").IsRequired().HasMaxLength(50);
                entity.Property(e => e.Reviewer).HasColumnName("reviewer").HasMaxLength(50);

                // 凭证字/号在同一期间内唯一，但外部平台按月重排号，故不设全局唯一约束；
                // 仅按「账套+字+号+日期」建索引，供导入去重与列表检索使用。
                entity.HasIndex(e => new { e.AccountSetId, e.Word, e.Number, e.Date });
                // 运营看板每日凭证量按业务日期窗口聚合，且只看未删除凭证：局部索引只覆盖有效行，扫描更省。
                entity.HasIndex(e => e.Date).HasFilter("deleted_at IS NULL");

                // 整张红冲防重：同一账套内每张原单至多一张有效红字单（并发下由数据库唯一约束兜底）。
                entity.HasIndex(e => new { e.AccountSetId, e.ReversalOfVoucherId })
                      .IsUnique()
                      .HasFilter("reversal_of_voucher_id IS NOT NULL AND deleted_at IS NULL");

                // 凭证归属于账套；账套非空时不可删除（Restrict）。
                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Restrict);

                // 一张凭证包含多条分录；分录通过背景字段 _entries 访问。
                entity.HasMany(e => e.Entries)
                      .WithOne()
                      .HasForeignKey(e => e.VoucherId)
                      .OnDelete(DeleteBehavior.Cascade);

                entity.Metadata
                      .FindNavigation(nameof(Voucher.Entries))!
                      .SetPropertyAccessMode(PropertyAccessMode.Field);
            });

            modelBuilder.Entity<VoucherAttachment>(entity =>
            {
                entity.ToTable("voucher_attachments");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.VoucherId).HasColumnName("voucher_id").IsRequired();
                entity.Property(e => e.FileName).HasColumnName("file_name").IsRequired().HasMaxLength(200);
                entity.Property(e => e.ContentType).HasColumnName("content_type").IsRequired().HasMaxLength(100);
                entity.Property(e => e.SizeBytes).HasColumnName("size_bytes").IsRequired();
                entity.Property(e => e.UploadedAt).HasColumnName("uploaded_at").IsRequired();
                entity.Property(e => e.Content).HasColumnName("content").IsRequired();

                entity.HasIndex(e => e.VoucherId);

                entity.HasOne<Voucher>()
                      .WithMany()
                      .HasForeignKey(e => e.VoucherId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<VoucherEntry>(entity =>
            {
                entity.Property(e => e.ForeignAmount).HasColumnName("foreign_amount").HasColumnType("numeric(18,2)");
                entity.Property(e => e.ExchangeRate).HasColumnName("exchange_rate").HasColumnType("numeric(20,8)");
                entity.Property(e => e.ConvertType).HasColumnName("convert_type");
                entity.Property(e => e.CurrencyId).HasColumnName("currency_id");
                entity.ToTable("voucher_entries");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.VoucherId).HasColumnName("voucher_id").IsRequired();
                entity.Property(e => e.LineNumber).HasColumnName("line_number").IsRequired();
                entity.Property(e => e.Summary).HasColumnName("summary").IsRequired().HasMaxLength(200);
                entity.Property(e => e.AccountId).HasColumnName("account_id").IsRequired();
                entity.Property(e => e.Debit).HasColumnName("debit").HasColumnType("numeric(18,2)").IsRequired();
                entity.Property(e => e.Credit).HasColumnName("credit").HasColumnType("numeric(18,2)").IsRequired();
                entity.Property(e => e.Quantity).HasColumnName("quantity").HasColumnType("numeric(20,8)").IsRequired().HasDefaultValue(0m);
                entity.Property(e => e.UnitPrice).HasColumnName("unit_price").HasColumnType("numeric(20,8)").IsRequired().HasDefaultValue(0m);

                entity.HasIndex(e => e.VoucherId);
                entity.HasIndex(e => e.AccountId);

                // 一条分录可挂多个辅助核算取值；分录删除时一并清除。
                entity.HasMany(e => e.Assists)
                      .WithOne()
                      .HasForeignKey(e => e.VoucherEntryId)
                      .OnDelete(DeleteBehavior.Cascade);

                entity.Metadata
                      .FindNavigation(nameof(VoucherEntry.Assists))!
                      .SetPropertyAccessMode(PropertyAccessMode.Field);
            });

            modelBuilder.Entity<VoucherEntryAssist>(entity =>
            {
                entity.ToTable("voucher_entry_assists");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.VoucherEntryId).HasColumnName("voucher_entry_id").IsRequired();
                entity.Property(e => e.AccountId).HasColumnName("account_id").IsRequired();
                entity.Property(e => e.Type).HasColumnName("type").HasConversion<int>().IsRequired();
                entity.Property(e => e.AssistItemId).HasColumnName("assist_item_id").IsRequired();

                // 同一分录同一档案只登记一次（防御导入或并发产生的重复维度）。
                entity.HasIndex(e => new { e.VoucherEntryId, e.Type, e.AssistItemId }).IsUnique();
                entity.HasIndex(e => e.VoucherEntryId);
                // 账簿按「科目 × 档案」聚合的覆盖索引。
                entity.HasIndex(e => new { e.AccountId, e.AssistItemId });
                entity.HasIndex(e => e.AssistItemId);

                // 档案被分录引用时不允许级联删除档案，改由应用层做删除保护。
                entity.HasOne<AssistItem>()
                      .WithMany()
                      .HasForeignKey(e => e.AssistItemId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<AccountAssistType>(entity =>
            {
                entity.ToTable("account_assist_types");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountId).HasColumnName("account_id").IsRequired();
                entity.Property(e => e.Type).HasColumnName("type").HasConversion<int>().IsRequired();
                entity.Property(e => e.IsRequired).HasColumnName("is_required").IsRequired().HasDefaultValue(true);

                // 同一科目同一维度只保留一条。
                entity.HasIndex(e => new { e.AccountId, e.Type }).IsUnique();

                // 维度设置引用辅助核算类别为枚举，无需外键；删除科目时级联清除（见 Account 配置）。
            });

            modelBuilder.Entity<AssistCategory>(entity =>
            {
                entity.ToTable("assist_categories");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.Type).HasColumnName("type").IsRequired();
                entity.Property(e => e.Name).HasColumnName("name").IsRequired().HasMaxLength(AssistCategory.MaxNameLength);
                entity.Property(e => e.BuiltIn).HasColumnName("built_in").IsRequired();
                entity.Property(e => e.Hierarchical).HasColumnName("hierarchical").IsRequired();
                entity.Property(e => e.SortOrder).HasColumnName("sort_order").IsRequired();

                entity.HasIndex(e => new { e.AccountSetId, e.Type }).IsUnique();
                entity.HasIndex(e => new { e.AccountSetId, e.SortOrder });

                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Cascade);

                entity.Metadata
                      .FindNavigation(nameof(AssistCategory.Columns))!
                      .SetPropertyAccessMode(PropertyAccessMode.Field);
            });

            modelBuilder.Entity<AssistColumn>(entity =>
            {
                entity.ToTable("assist_columns");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.CategoryId).HasColumnName("category_id").IsRequired();
                entity.Property(e => e.Key).HasColumnName("key").IsRequired().HasMaxLength(AssistColumn.MaxKeyLength);
                entity.Property(e => e.Label).HasColumnName("label").IsRequired().HasMaxLength(AssistColumn.MaxLabelLength);
                entity.Property(e => e.IsPreset).HasColumnName("is_preset").IsRequired();
                entity.Property(e => e.IsEnabled).HasColumnName("is_enabled").IsRequired();
                entity.Property(e => e.SortOrder).HasColumnName("sort_order").IsRequired();

                entity.HasIndex(e => new { e.CategoryId, e.Key }).IsUnique();
                entity.HasIndex(e => new { e.CategoryId, e.SortOrder });

                entity.HasOne<AssistCategory>()
                      .WithMany(e => e.Columns)
                      .HasForeignKey(e => e.CategoryId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<AssistItem>(entity =>
            {
                entity.ToTable("assist_items");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.Type).HasColumnName("type").HasConversion<int>().IsRequired();
                entity.Property(e => e.Code).HasColumnName("code").IsRequired().HasMaxLength(AssistItem.MaxCodeLength);
                entity.Property(e => e.Name).HasColumnName("name").IsRequired().HasMaxLength(100);
                entity.Property(e => e.ParentId).HasColumnName("parent_id");
                entity.Property(e => e.Level).HasColumnName("level").IsRequired();
                entity.Property(e => e.IsLeaf).HasColumnName("is_leaf").IsRequired();
                entity.Property(e => e.IsEnabled).HasColumnName("is_enabled").IsRequired();
                entity.Property(e => e.Contact).HasColumnName("contact").HasMaxLength(200);
                entity.Property(e => e.Remark).HasColumnName("remark").HasMaxLength(500);
                var extra = entity.Property(e => e.ExtraAttributes)
                      .HasColumnName("extra_attributes")
                      .HasConversion(
                          v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                          v => JsonSerializer.Deserialize<Dictionary<string, string>>(v, (JsonSerializerOptions?)null)
                               ?? new Dictionary<string, string>());
                extra.Metadata.SetValueComparer(new ValueComparer<Dictionary<string, string>>(
                    (a, b) => a!.SequenceEqual(b!),
                    v => v.Aggregate(0, (hash, kv) => HashCode.Combine(hash, kv.Key, kv.Value)),
                    v => v.ToDictionary(kv => kv.Key, kv => kv.Value)));

                if (isNpgsql)
                {
                    extra.HasColumnType("jsonb").HasDefaultValueSql("'{}'::jsonb");
                }
                else
                {
                    extra.HasColumnType("TEXT").HasDefaultValueSql("'{}'");
                }

                // 档案编码在同一账套同一类别内唯一。
                entity.HasIndex(e => new { e.AccountSetId, e.Type, e.Code }).IsUnique();
                // 账簿与档案列表均按「账套 + 类别」取数。
                entity.HasIndex(e => new { e.AccountSetId, e.Type });
                entity.HasIndex(e => e.ParentId);

                // 档案归属于账套；账套非空时不可删除（Restrict）。
                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Restrict);

                // 自引用：上级档案 -> 下级档案集合。
                entity.HasOne(e => e.Parent)
                      .WithMany(e => e.Children)
                      .HasForeignKey(e => e.ParentId)
                      .OnDelete(DeleteBehavior.Restrict);

                entity.Metadata
                      .FindNavigation(nameof(AssistItem.Children))!
                      .SetPropertyAccessMode(PropertyAccessMode.Field);
            });

            modelBuilder.Entity<Journal>(entity =>
            {
                entity.ToTable("journals");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.Type).HasColumnName("type").HasConversion<int>().IsRequired();
                entity.Property(e => e.Name).HasColumnName("name").IsRequired().HasMaxLength(100);
                entity.Property(e => e.Code).HasColumnName("code").IsRequired().HasMaxLength(16);
                entity.Property(e => e.Currency).HasColumnName("currency").IsRequired().HasMaxLength(20).HasDefaultValue("人民币");
                entity.Property(e => e.AccountId).HasColumnName("account_id").IsRequired();
                entity.Property(e => e.OpeningBalance).HasColumnName("opening_balance").HasColumnType("numeric(18,2)").IsRequired();
                entity.Property(e => e.IsEnabled).HasColumnName("is_enabled").IsRequired().HasDefaultValue(true);
                entity.Property(e => e.BankName).HasColumnName("bank_name").HasMaxLength(50);
                entity.Property(e => e.BankAccountNo).HasColumnName("bank_account_no").HasMaxLength(50);
                entity.Property(e => e.BankCode).HasColumnName("bank_code").HasMaxLength(16);

                entity.HasIndex(e => new { e.AccountSetId, e.AccountId });

                // 日记账归属于账套；账套非空时不可删除（Restrict）。
                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Restrict);

                // 一本日记账包含多条分录；分录通过背景字段 _entries 访问。
                entity.HasMany(e => e.Entries)
                      .WithOne()
                      .HasForeignKey(e => e.JournalId)
                      .OnDelete(DeleteBehavior.Cascade);

                entity.Metadata
                      .FindNavigation(nameof(Journal.Entries))!
                      .SetPropertyAccessMode(PropertyAccessMode.Field);
            });

            modelBuilder.Entity<JournalEntry>(entity =>
            {
                entity.ToTable("journal_entries");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.JournalId).HasColumnName("journal_id").IsRequired();
                entity.Property(e => e.Sequence).HasColumnName("sequence").IsRequired();
                entity.Property(e => e.Date).HasColumnName("date").IsRequired();
                entity.Property(e => e.Summary).HasColumnName("summary").IsRequired().HasMaxLength(200);
                entity.Property(e => e.Category).HasColumnName("category").HasMaxLength(50);
                entity.Property(e => e.Counterparty).HasColumnName("counterparty").HasMaxLength(100);
                entity.Property(e => e.Project).HasColumnName("project").HasMaxLength(100);
                entity.Property(e => e.Department).HasColumnName("department").HasMaxLength(100);
                entity.Property(e => e.Income).HasColumnName("income").HasColumnType("numeric(18,2)").IsRequired();
                entity.Property(e => e.Expense).HasColumnName("expense").HasColumnType("numeric(18,2)").IsRequired();
                entity.Property(e => e.Balance).HasColumnName("balance").HasColumnType("numeric(18,2)").IsRequired();
                entity.Property(e => e.VoucherId).HasColumnName("voucher_id");
                entity.Property(e => e.SettlementMethod).HasColumnName("settlement_method").HasMaxLength(50);
                entity.Property(e => e.BillNo).HasColumnName("bill_no").HasMaxLength(50);
                entity.Property(e => e.TransactionNo).HasColumnName("transaction_no").HasMaxLength(JournalEntry.MaxTransactionNoLength);
                entity.Property(e => e.Remark).HasColumnName("remark").HasMaxLength(200);
                entity.Property(e => e.Source).HasColumnName("source").HasMaxLength(50);

                entity.HasIndex(e => e.JournalId);
                entity.HasIndex(e => e.VoucherId);
                entity.Property(e => e.BankImportKey).HasColumnName("bank_import_key").HasMaxLength(64);
                entity.HasIndex(e => new { e.JournalId, e.BankImportKey }).IsUnique();
                entity.HasIndex(e => e.TransactionNo);
            });

            modelBuilder.Entity<EntryCategory>(entity =>
            {
                entity.ToTable("entry_categories");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.Type).HasColumnName("type").HasConversion<int>().IsRequired();
                entity.Property(e => e.Code).HasColumnName("code").IsRequired().HasMaxLength(EntryCategory.MaxCodeLength);
                entity.Property(e => e.Name).HasColumnName("name").IsRequired().HasMaxLength(EntryCategory.MaxNameLength);
                entity.Property(e => e.ParentId).HasColumnName("parent_id");
                entity.Property(e => e.CashFlowItemId).HasColumnName("cash_flow_item_id");
                entity.Property(e => e.IsEnabled).HasColumnName("is_enabled").IsRequired();
                entity.Property(e => e.SmartKeywords).HasColumnName("smart_keywords").HasMaxLength(EntryCategory.MaxKeywordsLength);
                entity.Property(e => e.VoucherSubjectId).HasColumnName("voucher_subject_id");

                // 同一账套同一类型内类别名称唯一；编码在「账套 + 类型」内唯一（收入与支出各自从 1 编号）。
                entity.HasIndex(e => new { e.AccountSetId, e.Type, e.Name }).IsUnique();
                entity.HasIndex(e => new { e.AccountSetId, e.Type, e.Code }).IsUnique();

                // 收支类别归属于账套；账套非空时不可删除（Restrict）。
                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<ClosingTemplate>(entity =>
            {
                entity.ToTable("closing_templates");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.Name).HasColumnName("name").IsRequired().HasMaxLength(ClosingTemplate.MaxNameLength);
                entity.Property(e => e.IsEnabled).HasColumnName("is_enabled").IsRequired().HasDefaultValue(true);

                // 同一账套内模板名唯一。
                entity.HasIndex(e => new { e.AccountSetId, e.Name }).IsUnique();

                // 模板归属于账套；账套非空时不可删除（Restrict）。
                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Restrict);

                // 模板包含若干行；整体替换模板行时旧行级联清除。
                entity.HasMany(e => e.Lines)
                      .WithOne()
                      .HasForeignKey(l => l.TemplateId)
                      .OnDelete(DeleteBehavior.Cascade);

                entity.Metadata
                      .FindNavigation(nameof(ClosingTemplate.Lines))!
                      .SetPropertyAccessMode(PropertyAccessMode.Field);
            });

            modelBuilder.Entity<ClosingTemplateLine>(entity =>
            {
                entity.ToTable("closing_template_lines");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.TemplateId).HasColumnName("template_id").IsRequired();
                entity.Property(e => e.LineNumber).HasColumnName("line_number").IsRequired();
                entity.Property(e => e.Summary).HasColumnName("summary").IsRequired().HasMaxLength(ClosingTemplateLine.MaxSummaryLength);
                entity.Property(e => e.AccountId).HasColumnName("account_id").IsRequired();
                entity.Property(e => e.Direction).HasColumnName("direction").HasConversion<int>().IsRequired();
                entity.Property(e => e.SourceType).HasColumnName("source_type").HasConversion<int>().IsRequired();
                entity.Property(e => e.SourceAccountId).HasColumnName("source_account_id");
                entity.Property(e => e.Amount).HasColumnName("amount").HasColumnType("numeric(18,2)").IsRequired();
                entity.Property(e => e.Percent).HasColumnName("percent").HasColumnType("numeric(10,4)").IsRequired().HasDefaultValue(100m);

                entity.HasIndex(e => e.TemplateId);
            });

            modelBuilder.Entity<AmortizationPlan>(entity =>
            {
                entity.ToTable("amortization_plans");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.Name).HasColumnName("name").IsRequired().HasMaxLength(AmortizationPlan.MaxNameLength);
                entity.Property(e => e.Kind).HasColumnName("kind").HasConversion<int>().IsRequired();
                entity.Property(e => e.DebitAccountId).HasColumnName("debit_account_id").IsRequired();
                entity.Property(e => e.CreditAccountId).HasColumnName("credit_account_id").IsRequired();
                entity.Property(e => e.TotalAmount).HasColumnName("total_amount").HasColumnType("numeric(18,2)").IsRequired();
                entity.Property(e => e.PeriodCount).HasColumnName("period_count").IsRequired();
                entity.Property(e => e.StartPeriod).HasColumnName("start_period").IsRequired();
                entity.Property(e => e.Summary).HasColumnName("summary").IsRequired().HasMaxLength(AmortizationPlan.MaxSummaryLength);

                // 同一账套内计划名唯一。
                entity.HasIndex(e => new { e.AccountSetId, e.Name }).IsUnique();

                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Restrict);

                entity.HasMany(e => e.Runs)
                      .WithOne()
                      .HasForeignKey(r => r.PlanId)
                      .OnDelete(DeleteBehavior.Cascade);

                entity.Metadata
                      .FindNavigation(nameof(AmortizationPlan.Runs))!
                      .SetPropertyAccessMode(PropertyAccessMode.Field);
            });

            modelBuilder.Entity<AmortizationRun>(entity =>
            {
                entity.ToTable("amortization_runs");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.PlanId).HasColumnName("plan_id").IsRequired();
                entity.Property(e => e.Period).HasColumnName("period").IsRequired();
                entity.Property(e => e.Amount).HasColumnName("amount").HasColumnType("numeric(18,2)").IsRequired();
                entity.Property(e => e.VoucherId).HasColumnName("voucher_id").IsRequired();
                entity.Property(e => e.ExecutedAt).HasColumnName("executed_at").IsRequired();

                // 同一计划内每期只允许一条生成记录。
                entity.HasIndex(e => new { e.PlanId, e.Period }).IsUnique();
            });

            modelBuilder.Entity<YunCai.Modules.Settlement.Domain.SettlementRecord>(entity =>
            {
                entity.ToTable("settlements");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.AssistType).HasColumnName("assist_type").HasConversion<int>().IsRequired();
                entity.Property(e => e.AssistItemId).HasColumnName("assist_item_id").IsRequired();
                entity.Property(e => e.Date).HasColumnName("date").IsRequired();
                entity.Property(e => e.Memo).HasColumnName("memo").IsRequired().HasMaxLength(YunCai.Modules.Settlement.Domain.SettlementRecord.MaxMemoLength);

                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Restrict);

                entity.HasMany(e => e.Allocations)
                      .WithOne()
                      .HasForeignKey(a => a.SettlementId)
                      .OnDelete(DeleteBehavior.Cascade);

                entity.HasIndex(e => new { e.AccountSetId, e.AssistType, e.AssistItemId });

                entity.Metadata
                      .FindNavigation(nameof(YunCai.Modules.Settlement.Domain.SettlementRecord.Allocations))!
                      .SetPropertyAccessMode(PropertyAccessMode.Field);
            });

            modelBuilder.Entity<YunCai.Modules.Settlement.Domain.SettlementAllocation>(entity =>
            {
                entity.ToTable("settlement_allocations");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.SettlementId).HasColumnName("settlement_id").IsRequired();
                entity.Property(e => e.VoucherEntryId).HasColumnName("voucher_entry_id").IsRequired();
                entity.Property(e => e.Amount).HasColumnName("amount").HasColumnType("numeric(18,2)").IsRequired();

                entity.HasIndex(e => e.VoucherEntryId);
            });

            modelBuilder.Entity<Currency>(entity =>
            {
                entity.ToTable("currencies");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.Code).HasColumnName("code").IsRequired().HasMaxLength(Currency.MaxCodeLength);
                entity.Property(e => e.Name).HasColumnName("name").IsRequired().HasMaxLength(Currency.MaxNameLength);
                entity.Property(e => e.Rate).HasColumnName("rate").HasColumnType("numeric(18,6)").IsRequired();
                entity.Property(e => e.ConvertType).HasColumnName("convert_type").HasConversion<int>().IsRequired().HasDefaultValue(CurrencyConvertType.Multiply).HasSentinel((CurrencyConvertType)0);
                entity.Property(e => e.IsBase).HasColumnName("is_base").IsRequired();

                entity.HasIndex(e => new { e.AccountSetId, e.Code }).IsUnique();

                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<CurrencyRate>(entity =>
            {
                entity.ToTable("currency_rates");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.CurrencyId).HasColumnName("currency_id").IsRequired();
                entity.Property(e => e.Period).HasColumnName("period").IsRequired();
                entity.Property(e => e.Rate).HasColumnName("rate").HasColumnType("numeric(20,8)").IsRequired();
                entity.Property(e => e.ConvertType).HasColumnName("convert_type").HasConversion<int>().IsRequired().HasDefaultValue(CurrencyConvertType.Multiply).HasSentinel((CurrencyConvertType)0);
                entity.Property(e => e.Source).HasColumnName("source").HasMaxLength(CurrencyRate.MaxSourceLength).IsRequired().HasDefaultValue(CurrencyRate.SourceManual);
                entity.Property(e => e.FetchedAt).HasColumnName("fetched_at");

                // 同一账套同一币别同一期间只保留一条。
                entity.HasIndex(e => new { e.AccountSetId, e.CurrencyId, e.Period }).IsUnique();
                entity.HasIndex(e => e.CurrencyId);

                entity.HasOne<Currency>()
                      .WithMany()
                      .HasForeignKey(e => e.CurrencyId)
                      .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<VoucherWord>(entity =>
            {
                entity.ToTable("voucher_words");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.Word).HasColumnName("word").IsRequired().HasMaxLength(VoucherWord.MaxWordLength);
                entity.Property(e => e.PrintTitle).HasColumnName("print_title").IsRequired().HasMaxLength(VoucherWord.MaxPrintTitleLength);
                entity.Property(e => e.IsDefault).HasColumnName("is_default").IsRequired();

                entity.HasIndex(e => new { e.AccountSetId, e.Word }).IsUnique();
                entity.HasIndex(e => new { e.AccountSetId, e.IsDefault });

                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<VoucherTemplate>(entity =>
            {
                entity.ToTable("voucher_templates");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.Name).HasColumnName("name").IsRequired().HasMaxLength(VoucherTemplate.MaxNameLength);
                entity.Property(e => e.Type).HasColumnName("type").HasConversion<int>().IsRequired();
                entity.Property(e => e.Summary).HasColumnName("summary").HasMaxLength(VoucherTemplate.MaxTemplateSummaryLength);
                entity.Property(e => e.Direction).HasColumnName("direction").HasConversion<int>().IsRequired();
                entity.Property(e => e.SummaryKeywords).HasColumnName("summary_keywords").HasMaxLength(VoucherTemplate.MaxKeywordsLength);
                entity.Property(e => e.GoodsKeywords).HasColumnName("goods_keywords").HasMaxLength(VoucherTemplate.MaxKeywordsLength);
                entity.Property(e => e.PartnerKeywords).HasColumnName("partner_keywords").HasMaxLength(VoucherTemplate.MaxKeywordsLength);
                entity.Property(e => e.TypeKeywords).HasColumnName("type_keywords").HasMaxLength(VoucherTemplate.MaxKeywordsLength);
                entity.Property(e => e.Priority).HasColumnName("priority").IsRequired();
                entity.Property(e => e.IsEnabled).HasColumnName("is_enabled").IsRequired();

                entity.HasIndex(e => new { e.AccountSetId, e.Name }).IsUnique();
                entity.HasIndex(e => new { e.AccountSetId, e.Priority });

                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Restrict);

                entity.HasMany(e => e.Lines)
                      .WithOne()
                      .HasForeignKey(l => l.TemplateId)
                      .OnDelete(DeleteBehavior.Cascade);

                entity.Metadata
                      .FindNavigation(nameof(VoucherTemplate.Lines))!
                      .SetPropertyAccessMode(PropertyAccessMode.Field);
            });

            modelBuilder.Entity<VoucherTemplateLine>(entity =>
            {
                entity.ToTable("voucher_template_lines");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.TemplateId).HasColumnName("template_id").IsRequired();
                entity.Property(e => e.LineNumber).HasColumnName("line_number").IsRequired();
                entity.Property(e => e.Summary).HasColumnName("summary").IsRequired().HasMaxLength(VoucherTemplate.MaxSummaryLength);
                entity.Property(e => e.AccountId).HasColumnName("account_id").IsRequired();
                entity.Property(e => e.IsDebit).HasColumnName("is_debit").IsRequired();
                entity.Property(e => e.ValueSource).HasColumnName("value_source").HasConversion<int>().IsRequired();
                entity.Property(e => e.Ratio).HasColumnName("ratio").HasColumnType("numeric(9,4)").IsRequired();

                entity.HasIndex(e => e.TemplateId);
            });

            modelBuilder.Entity<Bill>(entity =>
            {
                entity.ToTable("bills");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.Category).HasColumnName("category").HasMaxLength(50);
                entity.Property(e => e.IssueDate).HasColumnName("issue_date").IsRequired();
                entity.Property(e => e.BillNo).HasColumnName("bill_no").IsRequired().HasMaxLength(Bill.MaxBillNoLength);
                entity.Property(e => e.Amount).HasColumnName("amount").HasColumnType("numeric(18,2)").IsRequired();
                entity.Property(e => e.Kind).HasColumnName("kind").HasConversion<int>().IsRequired();
                entity.Property(e => e.DueDate).HasColumnName("due_date");
                entity.Property(e => e.Drawer).HasColumnName("drawer").HasMaxLength(100);
                entity.Property(e => e.Payee).HasColumnName("payee").HasMaxLength(100);
                entity.Property(e => e.Acceptor).HasColumnName("acceptor").HasMaxLength(100);
                entity.Property(e => e.DrawerAccountNo).HasColumnName("drawer_account_no").HasMaxLength(50);
                entity.Property(e => e.PayeeAccountNo).HasColumnName("payee_account_no").HasMaxLength(50);
                entity.Property(e => e.AcceptorAccountNo).HasColumnName("acceptor_account_no").HasMaxLength(50);
                entity.Property(e => e.DrawerBank).HasColumnName("drawer_bank").HasMaxLength(100);
                entity.Property(e => e.PayeeBank).HasColumnName("payee_bank").HasMaxLength(100);
                entity.Property(e => e.AcceptorBank).HasColumnName("acceptor_bank").HasMaxLength(100);
                entity.Property(e => e.Transferable).HasColumnName("transferable").IsRequired();
                entity.Property(e => e.Status).HasColumnName("status").HasConversion<int>().IsRequired();
                entity.Property(e => e.DiscountDate).HasColumnName("discount_date");
                entity.Property(e => e.DiscountRate).HasColumnName("discount_rate").HasColumnType("numeric(10,6)");
                entity.Property(e => e.Remark).HasColumnName("remark").HasMaxLength(500);
                entity.Property(e => e.VoucherId).HasColumnName("voucher_id");

                entity.HasIndex(e => new { e.AccountSetId, e.BillNo }).IsUnique();
                entity.HasIndex(e => new { e.AccountSetId, e.IssueDate });

                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<BillAttachment>(entity =>
            {
                entity.ToTable("bill_attachments");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.BillId).HasColumnName("bill_id").IsRequired();
                entity.Property(e => e.FileName).HasColumnName("file_name").IsRequired().HasMaxLength(200);
                entity.Property(e => e.ContentType).HasColumnName("content_type").IsRequired().HasMaxLength(120);
                entity.Property(e => e.SizeBytes).HasColumnName("size_bytes").IsRequired();
                entity.Property(e => e.UploadedAt).HasColumnName("uploaded_at").IsRequired();
                entity.Property(e => e.Content).HasColumnName("content").IsRequired();

                entity.HasIndex(e => e.BillId);

                entity.HasOne<Bill>()
                      .WithMany()
                      .HasForeignKey(e => e.BillId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<FixedAssetCategory>(entity =>
            {
                entity.ToTable("fixed_asset_categories");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.Code).HasColumnName("code").IsRequired().HasMaxLength(FixedAssetCategory.MaxCodeLength);
                entity.Property(e => e.Name).HasColumnName("name").IsRequired().HasMaxLength(FixedAssetCategory.MaxNameLength);
                entity.Property(e => e.Method).HasColumnName("method").HasConversion<int>().IsRequired();
                entity.Property(e => e.Attr).HasColumnName("attr").HasConversion<int>().IsRequired();
                entity.Property(e => e.SubjectAccountId).HasColumnName("subject_account_id").IsRequired();
                entity.Property(e => e.Months).HasColumnName("months").IsRequired();
                entity.Property(e => e.ResidualRate).HasColumnName("residual_rate").HasColumnType("numeric(5,2)").IsRequired();

                entity.HasIndex(e => new { e.AccountSetId, e.Code }).IsUnique();

                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<FixedAsset>(entity =>
            {
                entity.ToTable("fixed_assets");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.Code).HasColumnName("code").IsRequired().HasMaxLength(FixedAsset.MaxCodeLength);
                entity.Property(e => e.CategoryId).HasColumnName("category_id").IsRequired();
                entity.Property(e => e.Name).HasColumnName("name").IsRequired().HasMaxLength(FixedAsset.MaxNameLength);
                entity.Property(e => e.Model).HasColumnName("model").HasMaxLength(FixedAsset.MaxTextLength);
                entity.Property(e => e.Dept).HasColumnName("dept").HasMaxLength(FixedAsset.MaxTextLength);
                entity.Property(e => e.Location).HasColumnName("location").HasMaxLength(FixedAsset.MaxTextLength);
                entity.Property(e => e.Manager).HasColumnName("manager").HasMaxLength(FixedAsset.MaxTextLength);
                entity.Property(e => e.Occupant).HasColumnName("occupant").HasMaxLength(FixedAsset.MaxTextLength);
                entity.Property(e => e.AcquisitionMethod).HasColumnName("acquisition_method");
                entity.Property(e => e.VendorAssistItemId).HasColumnName("vendor_assist_item_id");
                entity.Property(e => e.Remark).HasColumnName("remark").HasMaxLength(500);
                entity.Property(e => e.RecordedAt).HasColumnName("recorded_at");
                entity.Property(e => e.ChargeInCurrentPeriod).HasColumnName("charge_in_current_period");
                entity.Property(e => e.DeptAssistItemId).HasColumnName("dept_assist_item_id");
                entity.Property(e => e.ProjectAssistItemId).HasColumnName("project_assist_item_id");
                entity.Property(e => e.StartDate).HasColumnName("start_date").IsRequired();
                entity.Property(e => e.OriginValue).HasColumnName("origin_value").HasColumnType("numeric(18,2)").IsRequired();
                entity.Property(e => e.AccumulatedDepreciation).HasColumnName("accumulated_depreciation").HasColumnType("numeric(18,2)").IsRequired();
                entity.Property(e => e.Status).HasColumnName("status").HasConversion<int>().IsRequired();
                entity.Property(e => e.IsInitial).HasColumnName("is_initial").HasDefaultValue(false).IsRequired();
                entity.Property(e => e.LastDepreciatedPeriod).HasColumnName("last_depreciated_period").IsRequired();
                entity.Property(e => e.ClearedDate).HasColumnName("cleared_date");
                entity.Property(e => e.MethodOverride).HasColumnName("method_override").HasConversion<int?>();
                entity.Property(e => e.MonthsOverride).HasColumnName("months_override");
                entity.Property(e => e.ResidualRateOverride).HasColumnName("residual_rate_override").HasColumnType("numeric(5,2)");
                entity.Property(e => e.TotalWorkload).HasColumnName("total_workload").HasColumnType("numeric(18,4)");
                entity.Property(e => e.Workload).HasColumnName("workload").HasDefaultValue(0m).HasColumnType("numeric(18,4)").IsRequired();

                entity.HasIndex(e => new { e.AccountSetId, e.Code }).IsUnique();
                entity.HasIndex(e => e.CategoryId);

                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<AssetCardAttachment>(entity =>
            {
                entity.ToTable("asset_card_attachments");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id");
                entity.Property(e => e.AssetId).HasColumnName("asset_id");
                entity.Property(e => e.FileName).HasColumnName("file_name").HasMaxLength(255);
                entity.Property(e => e.ContentType).HasColumnName("content_type").HasMaxLength(120);
                entity.Property(e => e.Size).HasColumnName("size");
                entity.Property(e => e.ContentHash).HasColumnName("content_hash").HasMaxLength(64);
                entity.Property(e => e.Content).HasColumnName("content");
                entity.Property(e => e.UploadedAt).HasColumnName("uploaded_at");
                entity.Property(e => e.DeletedAt).HasColumnName("deleted_at");
                entity.HasIndex(e => new { e.AccountSetId, e.AssetId, e.DeletedAt });
                entity.HasOne<FixedAsset>().WithMany().HasForeignKey(e => e.AssetId).OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<FixedAssetExpenseAllocation>(entity =>
            {
                entity.ToTable("fixed_asset_expense_allocations");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.AssetId).HasColumnName("asset_id").IsRequired();
                entity.Property(e => e.LineNo).HasColumnName("line_no").IsRequired();
                entity.Property(e => e.DeptAssistItemId).HasColumnName("dept_assist_item_id");
                entity.Property(e => e.Percent).HasColumnName("percent").HasColumnType("numeric(7,2)").IsRequired();
                entity.Property(e => e.ExpenseAccountId).HasColumnName("expense_account_id").IsRequired();
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
                entity.HasIndex(e => new { e.AccountSetId, e.AssetId });
                entity.HasOne<FixedAsset>().WithMany().HasForeignKey(e => e.AssetId).OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<FixedAssetChange>(entity =>
            {
                entity.ToTable("fixed_asset_changes");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.AssetId).HasColumnName("asset_id").IsRequired();
                entity.Property(e => e.Kind).HasColumnName("kind").HasConversion<int>().IsRequired();
                entity.Property(e => e.Before).HasColumnName("before").IsRequired().HasMaxLength(FixedAssetChange.MaxTextLength);
                entity.Property(e => e.After).HasColumnName("after").IsRequired().HasMaxLength(FixedAssetChange.MaxTextLength);
                entity.Property(e => e.Period).HasColumnName("period").IsRequired();
                entity.Property(e => e.Amount).HasColumnName("amount").HasColumnType("numeric(18,2)").IsRequired();
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();

                // 并发标记：折旧 / 变更凭证「生成」先建凭证再回填关联，两名用户并发时
                // 后提交者按 WHERE voucher_id IS NULL（或原值）更新会 0 行命中并抛并发异常，
                // 整个事务回滚，保证一条变更只挂一张凭证。
                entity.Property(e => e.VoucherId).HasColumnName("voucher_id").IsConcurrencyToken();

                entity.HasIndex(e => new { e.AccountSetId, e.AssetId });
                entity.HasIndex(e => new { e.AccountSetId, e.Period });
            });

            modelBuilder.Entity<FixedAssetChangeOrder>(entity =>
            {
                entity.ToTable("fixed_asset_change_orders");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.AssetId).HasColumnName("asset_id").IsRequired();
                entity.Property(e => e.Kind).HasColumnName("kind").HasConversion<int>().IsRequired();
                entity.Property(e => e.EffectivePeriod).HasColumnName("effective_period").IsRequired();
                entity.Property(e => e.Snapshot).HasColumnName("snapshot").IsRequired().HasMaxLength(FixedAssetChangeOrder.MaxSnapshotLength);
                entity.Property(e => e.Initiator).HasColumnName("initiator").IsRequired().HasMaxLength(FixedAssetChangeOrder.MaxInitiatorLength);
                entity.Property(e => e.ChangeId).HasColumnName("change_id").IsRequired();
                entity.Property(e => e.Status).HasColumnName("status").HasConversion<int>().IsRequired();
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();

                entity.HasIndex(e => new { e.AccountSetId, e.AssetId });
                entity.HasIndex(e => new { e.AccountSetId, e.EffectivePeriod });
            });

            modelBuilder.Entity<AssetInventory>(entity =>
            {
                entity.ToTable("asset_inventories");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.Title).HasColumnName("title").IsRequired().HasMaxLength(AssetInventory.MaxTitleLength);
                entity.Property(e => e.Period).HasColumnName("period").IsRequired();
                entity.Property(e => e.DeptFilter).HasColumnName("dept_filter").HasMaxLength(AssetInventory.MaxTextLength);
                entity.Property(e => e.LocationFilter).HasColumnName("location_filter").HasMaxLength(AssetInventory.MaxTextLength);
                entity.Property(e => e.Initiator).HasColumnName("initiator").IsRequired().HasMaxLength(FixedAssetChangeOrder.MaxInitiatorLength);
                entity.Property(e => e.Remark).HasColumnName("remark").HasMaxLength(AssetInventory.MaxTextLength);
                entity.Property(e => e.Status).HasColumnName("status").HasConversion<int>().IsRequired();
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
                entity.Property(e => e.FinishedAt).HasColumnName("finished_at");

                entity.HasIndex(e => new { e.AccountSetId, e.CreatedAt });

                entity.HasMany(e => e.Lines)
                      .WithOne()
                      .HasForeignKey(e => e.InventoryId)
                      .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<AssetInventoryLine>(entity =>
            {
                entity.ToTable("asset_inventory_lines");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.InventoryId).HasColumnName("inventory_id").IsRequired();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.AssetId).HasColumnName("asset_id");
                entity.Property(e => e.Code).HasColumnName("code").HasMaxLength(FixedAsset.MaxCodeLength);
                entity.Property(e => e.Name).HasColumnName("name").IsRequired().HasMaxLength(FixedAsset.MaxNameLength);
                entity.Property(e => e.Model).HasColumnName("model").HasMaxLength(FixedAsset.MaxTextLength);
                entity.Property(e => e.Dept).HasColumnName("dept").HasMaxLength(FixedAsset.MaxTextLength);
                entity.Property(e => e.Location).HasColumnName("location").HasMaxLength(FixedAsset.MaxTextLength);
                entity.Property(e => e.BookStatusText).HasColumnName("book_status_text").IsRequired().HasMaxLength(20);
                entity.Property(e => e.Result).HasColumnName("result").HasConversion<int>().IsRequired();
                entity.Property(e => e.Note).HasColumnName("note").HasMaxLength(AssetInventory.MaxTextLength);
                entity.Property(e => e.Processed).HasColumnName("processed").HasDefaultValue(false).IsRequired();
                entity.Property(e => e.ChangeId).HasColumnName("change_id");

                entity.HasIndex(e => new { e.AccountSetId, e.InventoryId });
            });

            modelBuilder.Entity<FixedAssetVoucherSetting>(entity =>
            {
                entity.ToTable("fixed_asset_voucher_settings");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.DepreciationExpenseAccountId).HasColumnName("depreciation_expense_account_id");
                entity.Property(e => e.DepreciationAccountId).HasColumnName("depreciation_account_id");
                entity.Property(e => e.AmortizationExpenseAccountId).HasColumnName("amortization_expense_account_id");
                entity.Property(e => e.AmortizationAccountId).HasColumnName("amortization_account_id");
                entity.Property(e => e.DisposalAccountId).HasColumnName("disposal_account_id");
                entity.Property(e => e.DepreciationAssistDimension).HasColumnName("depreciation_assist_dimension").HasDefaultValue(0).IsRequired();

                entity.HasIndex(e => e.AccountSetId).IsUnique();

                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<ExpenseBill>(entity =>
            {
                entity.ToTable("expense_bills");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.BillNo).HasColumnName("bill_no").IsRequired().HasMaxLength(ExpenseBill.MaxBillNoLength);
                entity.Property(e => e.BillDate).HasColumnName("bill_date").IsRequired();
                entity.Property(e => e.Reason).HasColumnName("reason").IsRequired().HasMaxLength(ExpenseBill.MaxTextLength);
                entity.Property(e => e.ExpenseType).HasColumnName("expense_type").IsRequired().HasMaxLength(ExpenseBill.MaxTextLength);
                entity.Property(e => e.Payee).HasColumnName("payee").HasMaxLength(ExpenseBill.MaxTextLength);
                entity.Property(e => e.SettleMethod).HasColumnName("settle_method").HasMaxLength(50);
                entity.Property(e => e.Amount).HasColumnName("amount").HasColumnType("numeric(18,2)").IsRequired();
                entity.Property(e => e.DeductibleTax).HasColumnName("deductible_tax").HasColumnType("numeric(18,2)").IsRequired();
                entity.Property(e => e.Status).HasColumnName("status").HasConversion<int>().IsRequired();
                entity.Property(e => e.VoucherId).HasColumnName("voucher_id");
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();

                entity.HasIndex(e => new { e.AccountSetId, e.BillNo }).IsUnique();
                entity.HasIndex(e => new { e.AccountSetId, e.BillDate });

                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<AccountSetMember>(entity =>
            {
                entity.ToTable("account_set_members");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.UserId).HasColumnName("user_id").HasMaxLength(32);
                entity.Property(e => e.Name).HasColumnName("name").IsRequired().HasMaxLength(20);
                entity.Property(e => e.Phone).HasColumnName("phone").IsRequired().HasMaxLength(20);
                entity.Property(e => e.Email).HasColumnName("email").HasMaxLength(100);
                entity.Property(e => e.RoleId).HasColumnName("role_id").IsRequired();
                entity.Property(e => e.Enabled).HasColumnName("enabled").IsRequired();
                entity.Property(e => e.IsOwner).HasColumnName("is_owner").IsRequired();
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
                entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").IsRequired();

                entity.HasIndex(e => new { e.AccountSetId, e.Phone });
                // 访问校验按「登录用户 → 所在账套」查，成员表是唯一的权限来源。
                entity.HasIndex(e => e.UserId);

                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne<AccountSetRole>()
                      .WithMany()
                      .HasForeignKey(e => e.RoleId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<AccountSetRole>(entity =>
            {
                entity.ToTable("account_set_roles");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.Name).HasColumnName("name").IsRequired().HasMaxLength(AccountSetRole.MaxNameLength);
                entity.Property(e => e.IsSystem).HasColumnName("is_system").IsRequired();
                entity.Property(e => e.IsAdmin).HasColumnName("is_admin").IsRequired();
                entity.Property(e => e.Permissions).HasColumnName("permissions").IsRequired().HasMaxLength(2000);
                entity.Property(e => e.SortOrder).HasColumnName("sort_order").IsRequired();
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
                entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").IsRequired();

                entity.HasIndex(e => new { e.AccountSetId, e.Name }).IsUnique();

                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<AccountSetInvitation>(entity =>
            {
                entity.ToTable("account_set_invitations");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.Phone).HasColumnName("phone").IsRequired().HasMaxLength(20);
                entity.Property(e => e.Name).HasColumnName("name").IsRequired().HasMaxLength(20);
                entity.Property(e => e.Email).HasColumnName("email").HasMaxLength(100);
                entity.Property(e => e.RoleId).HasColumnName("role_id").IsRequired();
                entity.Property(e => e.Token).HasColumnName("token").IsRequired().HasMaxLength(64);
                entity.Property(e => e.Status).HasColumnName("status").HasConversion<int>().IsRequired();
                entity.Property(e => e.InvitedBy).HasColumnName("invited_by").HasMaxLength(32);
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
                entity.Property(e => e.ExpiresAt).HasColumnName("expires_at").IsRequired();
                entity.Property(e => e.AcceptedAt).HasColumnName("accepted_at");

                entity.HasIndex(e => e.Token).IsUnique();
                entity.HasIndex(e => new { e.AccountSetId, e.Phone });

                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<Invoice>(entity =>
            {
                entity.ToTable("invoices");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.Direction).HasColumnName("direction").HasConversion<int>().IsRequired();
                entity.Property(e => e.InvoiceType).HasColumnName("invoice_type").IsRequired().HasMaxLength(50);
                entity.Property(e => e.InputDate).HasColumnName("input_date").IsRequired();
                entity.Property(e => e.IssueDate).HasColumnName("issue_date").IsRequired();
                entity.Property(e => e.InvoiceNo).HasColumnName("invoice_no").IsRequired().HasMaxLength(Invoice.MaxInvoiceNoLength);
                entity.Property(e => e.InvoiceCode).HasColumnName("invoice_code").HasMaxLength(20);
                entity.Property(e => e.PartnerName).HasColumnName("partner_name").IsRequired().HasMaxLength(Invoice.MaxPartnerLength);
                entity.Property(e => e.PartnerTaxNo).HasColumnName("partner_tax_no").HasMaxLength(Invoice.MaxPartnerTaxNoLength);
                entity.Property(e => e.ProjectId).HasColumnName("project_id");
                entity.Property(e => e.DepartmentId).HasColumnName("department_id");
                entity.Property(e => e.EmployeeId).HasColumnName("employee_id");
                entity.Property(e => e.VoucherTemplateId).HasColumnName("voucher_template_id");
                entity.Property(e => e.BizType).HasColumnName("biz_type").HasMaxLength(50);
                entity.Property(e => e.Source).HasColumnName("source").HasMaxLength(50);
                entity.Property(e => e.Remark).HasColumnName("remark").HasMaxLength(500);
                entity.Property(e => e.Status).HasColumnName("status").HasConversion<int>().IsRequired();
                entity.Property(e => e.AuthDate).HasColumnName("auth_date");
                entity.Property(e => e.TaxPeriod).HasColumnName("tax_period");
                entity.Property(e => e.VoucherId).HasColumnName("voucher_id");
                entity.Property(e => e.OffsetByInvoiceId).HasColumnName("offset_by_invoice_id");
                // 入账乐观并发令牌：UPDATE 附带按原版本匹配，并发重复入账时后到者影响 0 行被 EF 拦截（PostgreSQL 另有行锁兜底）。
                entity.Property(e => e.BookingVersion).HasColumnName("booking_version").IsConcurrencyToken().IsRequired();

                entity.HasIndex(e => new { e.AccountSetId, e.Direction, e.InvoiceNo }).IsUnique();
                entity.HasIndex(e => new { e.AccountSetId, e.Direction, e.IssueDate });
                entity.HasIndex(e => new { e.AccountSetId, e.Status });

                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Restrict);

                entity.HasMany(e => e.Lines)
                      .WithOne()
                      .HasForeignKey(l => l.InvoiceId)
                      .OnDelete(DeleteBehavior.Cascade);

                entity.Metadata
                      .FindNavigation(nameof(Invoice.Lines))!
                      .SetPropertyAccessMode(PropertyAccessMode.Field);
            });

            modelBuilder.Entity<InvoiceLine>(entity =>
            {
                entity.ToTable("invoice_lines");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.InvoiceId).HasColumnName("invoice_id").IsRequired();
                entity.Property(e => e.LineNumber).HasColumnName("line_number").IsRequired();
                entity.Property(e => e.GoodsName).HasColumnName("goods_name").IsRequired().HasMaxLength(200);
                entity.Property(e => e.Amount).HasColumnName("amount").HasColumnType("numeric(18,2)").IsRequired();
                entity.Property(e => e.TaxRate).HasColumnName("tax_rate").HasColumnType("numeric(5,2)").IsRequired();
                entity.Property(e => e.TaxAmount).HasColumnName("tax_amount").HasColumnType("numeric(18,2)").IsRequired();
                entity.Property(e => e.TaxItem).HasColumnName("tax_item").HasMaxLength(50);
                entity.Property(e => e.TaxMethod).HasColumnName("tax_method");
                entity.Property(e => e.StampTaxItem).HasColumnName("stamp_tax_item").HasMaxLength(50);
                entity.Property(e => e.StampTaxSubitem).HasColumnName("stamp_tax_subitem").HasMaxLength(50);
                entity.Property(e => e.Spec).HasColumnName("spec").HasMaxLength(100);
                entity.Property(e => e.Unit).HasColumnName("unit").HasMaxLength(20);
                entity.Property(e => e.Quantity).HasColumnName("quantity").HasColumnType("numeric(18,8)");

                entity.HasIndex(e => e.InvoiceId);
            });

            modelBuilder.Entity<InvoiceAttachment>(entity =>
            {
                entity.ToTable("invoice_attachments");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.InvoiceId).HasColumnName("invoice_id").IsRequired();
                entity.Property(e => e.FileName).HasColumnName("file_name").IsRequired().HasMaxLength(200);
                entity.Property(e => e.ContentType).HasColumnName("content_type").IsRequired().HasMaxLength(120);
                entity.Property(e => e.SizeBytes).HasColumnName("size_bytes").IsRequired();
                entity.Property(e => e.UploadedAt).HasColumnName("uploaded_at").IsRequired();
                entity.Property(e => e.Content).HasColumnName("content").IsRequired();

                entity.HasIndex(e => e.InvoiceId);

                entity.HasOne<Invoice>()
                      .WithMany()
                      .HasForeignKey(e => e.InvoiceId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<Employee>(entity =>
            {
                entity.ToTable("employees");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.Code).HasColumnName("code").IsRequired().HasMaxLength(Employee.MaxCodeLength);
                entity.Property(e => e.Name).HasColumnName("name").IsRequired().HasMaxLength(Employee.MaxNameLength);
                entity.Property(e => e.Gender).HasColumnName("gender").HasConversion<int>().IsRequired();
                entity.Property(e => e.IdType).HasColumnName("id_type").HasConversion<int>().IsRequired();
                entity.Property(e => e.IdNo).HasColumnName("id_no").HasMaxLength(30);
                entity.Property(e => e.Dept).HasColumnName("dept").HasMaxLength(100);
                entity.Property(e => e.Phone).HasColumnName("phone").HasMaxLength(20);
                entity.Property(e => e.Email).HasColumnName("email").HasMaxLength(100);
                entity.Property(e => e.BirthDate).HasColumnName("birth_date");
                entity.Property(e => e.HireDate).HasColumnName("hire_date");
                entity.Property(e => e.LeaveDate).HasColumnName("leave_date");
                entity.Property(e => e.BankName).HasColumnName("bank_name").HasMaxLength(100);
                entity.Property(e => e.BankAccountNo).HasColumnName("bank_account_no").HasMaxLength(50);
                entity.Property(e => e.Post).HasColumnName("post").HasMaxLength(50);
                entity.Property(e => e.Title).HasColumnName("title").HasMaxLength(50);
                entity.Property(e => e.Education).HasColumnName("education").HasMaxLength(20);
                entity.Property(e => e.IsDisabled).HasColumnName("is_disabled").IsRequired();
                entity.Property(e => e.IsMartyrFamily).HasColumnName("is_martyr_family").IsRequired();
                entity.Property(e => e.IsSoloElder).HasColumnName("is_solo_elder").IsRequired();
                entity.Property(e => e.IsSeniorExpert).HasColumnName("is_senior_expert");
                entity.Property(e => e.EmploymentType).HasColumnName("employment_type").HasConversion<int>().IsRequired();
                entity.Property(e => e.DeductBasicExpense).HasColumnName("deduct_basic_expense").IsRequired();
                entity.Property(e => e.PayStartDate).HasColumnName("pay_start_date");
                entity.Property(e => e.SubjectAccountId).HasColumnName("subject_account_id");
                entity.Property(e => e.PaysSocialInsurance).HasColumnName("pays_social_insurance").IsRequired();
                entity.Property(e => e.Status).HasColumnName("status").HasConversion<int>().IsRequired();
                entity.Property(e => e.Remark).HasColumnName("remark").HasMaxLength(500);

                entity.HasIndex(e => new { e.AccountSetId, e.Code }).IsUnique();

                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<InsuranceItem>(entity =>
            {
                entity.ToTable("insurance_items");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.Name).HasColumnName("name").IsRequired().HasMaxLength(InsuranceItem.MaxNameLength);
                entity.Property(e => e.CompanyRate).HasColumnName("company_rate").HasColumnType("numeric(5,2)").IsRequired();
                entity.Property(e => e.PersonalRate).HasColumnName("personal_rate").HasColumnType("numeric(5,2)");
                entity.Property(e => e.SortOrder).HasColumnName("sort_order").IsRequired();
                entity.Property(e => e.BaseAmount).HasColumnName("base_amount").HasColumnType("numeric(18,2)").HasDefaultValue(0m).IsRequired();

                entity.HasIndex(e => new { e.AccountSetId, e.Name }).IsUnique();

                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<EmployeeInsurance>(entity =>
            {
                entity.ToTable("employee_insurances");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.EmployeeId).HasColumnName("employee_id").IsRequired();
                entity.Property(e => e.InsuranceItemId).HasColumnName("insurance_item_id").IsRequired();
                entity.Property(e => e.InsuranceBase).HasColumnName("insurance_base").HasColumnType("numeric(18,2)").IsRequired();
                entity.Property(e => e.CompanyRate).HasColumnName("company_rate").HasColumnType("numeric(5,2)");
                entity.Property(e => e.PersonalRate).HasColumnName("personal_rate").HasColumnType("numeric(5,2)");

                entity.HasIndex(e => new { e.EmployeeId, e.InsuranceItemId }).IsUnique();

                entity.HasOne<Employee>()
                      .WithMany()
                      .HasForeignKey(e => e.EmployeeId)
                      .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne<InsuranceItem>()
                      .WithMany()
                      .HasForeignKey(e => e.InsuranceItemId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<SalaryBill>(entity =>
            {
                entity.ToTable("salary_bills");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.Period).HasColumnName("period").IsRequired();
                entity.Property(e => e.EmployeeId).HasColumnName("employee_id").IsRequired();
                entity.Property(e => e.Gross).HasColumnName("gross").HasColumnType("numeric(18,2)").IsRequired();
                entity.Property(e => e.Deductible).HasColumnName("deductible").HasColumnType("numeric(18,2)").IsRequired();
                entity.Property(e => e.PersonalDeduction).HasColumnName("personal_deduction").HasColumnType("numeric(18,2)").IsRequired();
                entity.Property(e => e.TaxThreshold).HasColumnName("tax_threshold").HasColumnType("numeric(18,2)").IsRequired();
                entity.Property(e => e.Tax).HasColumnName("tax").HasColumnType("numeric(18,2)").IsRequired();
                entity.Property(e => e.Adjust).HasColumnName("adjust").HasColumnType("numeric(18,2)").IsRequired();
                entity.Property(e => e.CompanyPart).HasColumnName("company_part").HasColumnType("numeric(18,2)").IsRequired();
                entity.Property(e => e.AccruedVoucherId).HasColumnName("accrued_voucher_id");
                entity.Property(e => e.PaidVoucherId).HasColumnName("paid_voucher_id");

                entity.HasIndex(e => new { e.AccountSetId, e.Period, e.EmployeeId }).IsUnique();

                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<SalaryVoucherSetting>(entity =>
            {
                entity.ToTable("salary_voucher_settings");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.PayrollAccountId).HasColumnName("payroll_account_id");
                entity.Property(e => e.TaxAccountId).HasColumnName("tax_account_id");
                entity.Property(e => e.InsuranceAccountId).HasColumnName("insurance_account_id");
                entity.Property(e => e.BankAccountId).HasColumnName("bank_account_id");

                entity.HasIndex(e => e.AccountSetId).IsUnique();

                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<ArchiveItem>(entity =>
            {
                entity.ToTable("archive_items");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.FileName).HasColumnName("file_name").IsRequired().HasMaxLength(ArchiveItem.MaxFileNameLength);
                entity.Property(e => e.Category).HasColumnName("category").HasMaxLength(ArchiveItem.MaxCategoryPathLength);
                entity.Property(e => e.DocType).HasColumnName("doc_type").HasMaxLength(50);
                entity.Property(e => e.Content).HasColumnName("content");
                entity.Property(e => e.FileSize).HasColumnName("file_size").IsRequired();
                entity.Property(e => e.RelatedDoc).HasColumnName("related_doc").HasMaxLength(50);
                entity.Property(e => e.RelatedNo).HasColumnName("related_no").HasMaxLength(50);
                entity.Property(e => e.VoucherText).HasColumnName("voucher_text").HasMaxLength(50);
                entity.Property(e => e.Matter).HasColumnName("matter").HasMaxLength(200);
                entity.Property(e => e.CheckStatus).HasColumnName("check_status").HasMaxLength(100);
                entity.Property(e => e.Status).HasColumnName("status").HasConversion<int>().IsRequired();
                entity.Property(e => e.Uploader).HasColumnName("uploader").IsRequired().HasMaxLength(50);
                entity.Property(e => e.Source).HasColumnName("source").HasMaxLength(50);
                entity.Property(e => e.UploadedAt).HasColumnName("uploaded_at").IsRequired();
                entity.Property(e => e.IsArchived).HasColumnName("is_archived").IsRequired();
                entity.Property(e => e.IsPaper).HasColumnName("is_paper").IsRequired();
                entity.Property(e => e.ArchivedAt).HasColumnName("archived_at");
                entity.Property(e => e.ArchivedBy).HasColumnName("archived_by").HasMaxLength(50);

                entity.HasIndex(e => new { e.AccountSetId, e.IsArchived });

                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<ArchiveCategory>(entity =>
            {
                entity.ToTable("archive_categories");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.ParentId).HasColumnName("parent_id");
                entity.Property(e => e.Name).HasColumnName("name").IsRequired().HasMaxLength(ArchiveCategory.MaxNameLength);
                entity.Property(e => e.SortOrder).HasColumnName("sort_order").IsRequired();
                entity.Property(e => e.IsSystem).HasColumnName("is_system").IsRequired();
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();

                entity.HasIndex(e => new { e.AccountSetId, e.ParentId });

                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne<ArchiveCategory>()
                      .WithMany()
                      .HasForeignKey(e => e.ParentId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<OperationLog>(entity =>
            {
                entity.ToTable("operation_logs");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.UserId).HasColumnName("user_id").IsRequired().HasMaxLength(50);
                entity.Property(e => e.UserName).HasColumnName("user_name").IsRequired().HasMaxLength(50);
                entity.Property(e => e.Type).HasColumnName("type").IsRequired().HasMaxLength(20);
                entity.Property(e => e.Module).HasColumnName("module").IsRequired().HasMaxLength(50);
                entity.Property(e => e.Log).HasColumnName("log").IsRequired().HasMaxLength(OperationLog.MaxLogLength);
                entity.Property(e => e.Time).HasColumnName("time").IsRequired();
                entity.Property(e => e.EntityType).HasColumnName("entity_type").HasMaxLength(50);
                entity.Property(e => e.EntityId).HasColumnName("entity_id").HasMaxLength(64);
                entity.Property(e => e.BeforeJson).HasColumnName("before_json").HasMaxLength(OperationLog.MaxSnapshotLength);
                entity.Property(e => e.AfterJson).HasColumnName("after_json").HasMaxLength(OperationLog.MaxSnapshotLength);
                entity.Property(e => e.IpAddress).HasColumnName("ip_address").HasMaxLength(45);

                entity.HasIndex(e => new { e.AccountSetId, e.Time });
                // 运营看板按时间窗跨账套扫描操作日志（活跃度 / 功能热度 / 榜单），补一条单列时间索引避免全表扫。
                entity.HasIndex(e => e.Time);
            });

            modelBuilder.Entity<YunCai.Modules.Budgets.Domain.Budget>(entity =>
            {
                entity.ToTable("budgets");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.Year).HasColumnName("year").IsRequired();
                entity.Property(e => e.Name).HasColumnName("name").IsRequired()
                    .HasMaxLength(YunCai.Modules.Budgets.Domain.Budget.MaxNameLength);
                entity.Property(e => e.Note).HasColumnName("note")
                    .HasMaxLength(YunCai.Modules.Budgets.Domain.Budget.MaxNoteLength);
                entity.Property(e => e.CreatedBy).HasColumnName("created_by").IsRequired().HasMaxLength(50);
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
                entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").IsRequired();

                entity.HasMany(e => e.Lines)
                    .WithOne()
                    .HasForeignKey(l => l.BudgetId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasIndex(e => new { e.AccountSetId, e.Year, e.Name }).IsUnique();
            });

            modelBuilder.Entity<YunCai.Modules.Budgets.Domain.BudgetLine>(entity =>
            {
                entity.ToTable("budget_lines");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.BudgetId).HasColumnName("budget_id").IsRequired();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.AccountId).HasColumnName("account_id").IsRequired();
                for (var month = 1; month <= YunCai.Modules.Budgets.Domain.BudgetLine.MonthCount; month++)
                {
                    entity.Property<decimal>($"M{month:00}")
                        .HasColumnName($"m{month:00}")
                        .HasPrecision(18, 2)
                        .IsRequired();
                }

                entity.HasIndex(e => new { e.BudgetId, e.AccountId }).IsUnique();
                entity.HasIndex(e => e.AccountSetId);
            });

            modelBuilder.Entity<Transfer>(entity =>
            {
                entity.ToTable("transfers");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.Date).HasColumnName("date").IsRequired();
                entity.Property(e => e.Summary).HasColumnName("summary").IsRequired().HasMaxLength(Transfer.MaxSummaryLength);
                entity.Property(e => e.FromJournalId).HasColumnName("from_journal_id").IsRequired();
                entity.Property(e => e.ToJournalId).HasColumnName("to_journal_id").IsRequired();
                entity.Property(e => e.Amount).HasColumnName("amount").HasColumnType("numeric(18,2)").IsRequired();
                entity.Property(e => e.Remark).HasColumnName("remark").HasMaxLength(500);
                entity.Property(e => e.FromEntryId).HasColumnName("from_entry_id").IsRequired();
                entity.Property(e => e.ToEntryId).HasColumnName("to_entry_id").IsRequired();
                entity.Property(e => e.VoucherId).HasColumnName("voucher_id");

                // 列表按账套 + 日期取数。
                entity.HasIndex(e => new { e.AccountSetId, e.Date });

                // 转账归属于账套；账套非空时不可删除（Restrict）。
                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<CustomReport>(entity =>
            {
                entity.ToTable("custom_reports");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.Code).HasColumnName("code").IsRequired().HasMaxLength(CustomReport.MaxCodeLength);
                entity.Property(e => e.Name).HasColumnName("name").IsRequired().HasMaxLength(CustomReport.MaxNameLength);
                entity.Property(e => e.ValueType).HasColumnName("value_type").HasConversion<int>().IsRequired();
                entity.Property(e => e.CreatedBy).HasColumnName("created_by").IsRequired().HasMaxLength(50);
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
                entity.Property(e => e.ModifiedBy).HasColumnName("modified_by").HasMaxLength(50);
                entity.Property(e => e.ModifiedAt).HasColumnName("modified_at");

                // 报表编码在同一账套内唯一。
                entity.HasIndex(e => new { e.AccountSetId, e.Code }).IsUnique();

                // 报表定义归属于账套；账套非空时不可删除（Restrict）。
                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<CashFlowFormula>(entity =>
            {
                entity.ToTable("cash_flow_formulas");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.Line).HasColumnName("line_no").IsRequired();
                entity.Property(e => e.Expression).HasColumnName("expression").IsRequired().HasMaxLength(CashFlowFormula.MaxExpressionLength);
                entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").IsRequired();

                // 同一账套同一行次只保留一条公式。
                entity.HasIndex(e => new { e.AccountSetId, e.Line }).IsUnique();

                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<TaxExtensionTask>(entity =>
            {
                entity.ToTable("tax_extension_tasks");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AccountSetId).HasColumnName("account_set_id").IsRequired();
                entity.Property(e => e.UserId).HasColumnName("user_id").IsRequired().HasMaxLength(100);
                // 枚举按整数落库：契约里的取值稳定（见 TaxExtensionTaskKind 注释），新增只往后追加。
                entity.Property(e => e.Kind).HasColumnName("kind").HasConversion<int>().IsRequired();
                entity.Property(e => e.Status).HasColumnName("status").IsRequired().HasMaxLength(32);
                entity.Property(e => e.IdempotencyKey).HasColumnName("idempotency_key").IsRequired().HasMaxLength(64);
                entity.Property(e => e.Channel).HasColumnName("channel").IsRequired().HasMaxLength(20);
                entity.Property(e => e.Suggestion).HasColumnName("suggestion").HasMaxLength(500);
                entity.Property(e => e.Attempts).HasColumnName("attempts").IsRequired().HasDefaultValue(0);

                // payload / result 存 JSON 原文：PostgreSQL 用 jsonb，测试用 SQLite 用 TEXT。
                var payload = entity.Property(e => e.Payload).HasColumnName("payload").IsRequired();
                var result = entity.Property(e => e.ResultJson).HasColumnName("result_json");
                if (isNpgsql)
                {
                    payload.HasColumnType("jsonb").HasDefaultValueSql("'{}'::jsonb");
                    result.HasColumnType("jsonb");
                }
                else
                {
                    payload.HasColumnType("TEXT").HasDefaultValueSql("'{}'");
                    result.HasColumnType("TEXT");
                }

                // 时间列统一按 UTC 存，与 TaxTaskRecord 保持一致。
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired()
                    .HasConversion(v => v.UtcDateTime, v => new DateTimeOffset(v, TimeSpan.Zero));
                entity.Property(e => e.StartedAt).HasColumnName("started_at")
                    .HasConversion(v => v == null ? (DateTime?)null : v.Value.UtcDateTime,
                        v => v == null ? (DateTimeOffset?)null : new DateTimeOffset(v.Value, TimeSpan.Zero));
                entity.Property(e => e.FinishedAt).HasColumnName("finished_at")
                    .HasConversion(v => v == null ? (DateTime?)null : v.Value.UtcDateTime,
                        v => v == null ? (DateTimeOffset?)null : new DateTimeOffset(v.Value, TimeSpan.Zero));

                // 幂等键唯一：插件重复回传时据此去重。
                entity.HasIndex(e => e.IdempotencyKey).IsUnique();
                // 领取按「账套 + 状态 + 创建时间」扫描，网页查状态按「账套 + 用户 + 创建时间」。
                entity.HasIndex(e => new { e.AccountSetId, e.Status, e.CreatedAt });
                entity.HasIndex(e => new { e.AccountSetId, e.UserId, e.CreatedAt });

                entity.HasOne<AccountSet>()
                      .WithMany()
                      .HasForeignKey(e => e.AccountSetId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<Ticket>(entity =>
            {
                entity.ToTable("tickets");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.UserId).HasColumnName("user_id").IsRequired().HasMaxLength(64);
                entity.Property(e => e.Title).HasColumnName("title").IsRequired().HasMaxLength(Ticket.MaxTitleLength);
                entity.Property(e => e.Description).HasColumnName("description").IsRequired();
                entity.Property(e => e.Category).HasColumnName("category").HasConversion<int>().IsRequired();
                entity.Property(e => e.Status).HasColumnName("status").HasConversion<int>().IsRequired();
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
                entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").IsRequired();
                entity.Property(e => e.UserLastReadAt).HasColumnName("user_last_read_at").IsRequired();

                entity.HasIndex(e => new { e.UserId, e.CreatedAt });
                entity.HasIndex(e => e.Status);

                // 对话线程：只读集合导航由私有字段 _messages 承载，级联删除。
                entity.HasMany(t => t.Messages)
                      .WithOne()
                      .HasForeignKey(m => m.TicketId)
                      .OnDelete(DeleteBehavior.Cascade);

                entity.Metadata
                      .FindNavigation(nameof(Ticket.Messages))!
                      .SetPropertyAccessMode(PropertyAccessMode.Field);
            });

            modelBuilder.Entity<TicketMessage>(entity =>
            {
                entity.ToTable("ticket_messages");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.TicketId).HasColumnName("ticket_id").IsRequired();
                entity.Property(e => e.Sender).HasColumnName("sender").HasConversion<int>().IsRequired();
                entity.Property(e => e.Content).HasColumnName("content").IsRequired();
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();

                entity.HasIndex(e => new { e.TicketId, e.CreatedAt });

                // 消息图片附件：随消息级联删除。
                entity.HasMany(m => m.Attachments)
                      .WithOne()
                      .HasForeignKey(a => a.MessageId)
                      .OnDelete(DeleteBehavior.Cascade);

                entity.Metadata
                      .FindNavigation(nameof(TicketMessage.Attachments))!
                      .SetPropertyAccessMode(PropertyAccessMode.Field);
            });

            modelBuilder.Entity<TicketAttachment>(entity =>
            {
                entity.ToTable("ticket_attachments");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.TicketId).HasColumnName("ticket_id").IsRequired();
                entity.Property(e => e.MessageId).HasColumnName("message_id").IsRequired();
                entity.Property(e => e.FileName).HasColumnName("file_name").IsRequired().HasMaxLength(200);
                entity.Property(e => e.ContentType).HasColumnName("content_type").IsRequired().HasMaxLength(100);
                entity.Property(e => e.SizeBytes).HasColumnName("size_bytes").IsRequired();
                entity.Property(e => e.Content).HasColumnName("content").IsRequired();
                entity.Property(e => e.UploadedAt).HasColumnName("uploaded_at").IsRequired();

                entity.HasIndex(e => e.MessageId);
            });

            modelBuilder.Entity<Announcement>(entity =>
            {
                entity.ToTable("announcements");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.Title).HasColumnName("title").IsRequired().HasMaxLength(Announcement.MaxTitleLength);
                entity.Property(e => e.Content).HasColumnName("content").IsRequired();
                entity.Property(e => e.DisplayModes).HasColumnName("display_modes").HasConversion<int>().IsRequired();
                entity.Property(e => e.IsPublished).HasColumnName("is_published").IsRequired();
                entity.Property(e => e.StartAt).HasColumnName("start_at");
                entity.Property(e => e.EndAt).HasColumnName("end_at");
                entity.Property(e => e.Priority).HasColumnName("priority").IsRequired();
                entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
                entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").IsRequired();

                entity.HasIndex(e => e.IsPublished);
            });

            modelBuilder.Entity<AnnouncementRead>(entity =>
            {
                entity.ToTable("announcement_reads");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(e => e.AnnouncementId).HasColumnName("announcement_id").IsRequired();
                entity.Property(e => e.UserId).HasColumnName("user_id").IsRequired().HasMaxLength(64);
                entity.Property(e => e.ReadAt).HasColumnName("read_at").IsRequired();

                // 同一用户对同一公告只记一条已读。
                entity.HasIndex(e => new { e.AnnouncementId, e.UserId }).IsUnique();
                entity.HasIndex(e => e.UserId);
            });

            OnModelCreatingFaV2(modelBuilder);
        }
    }
}
