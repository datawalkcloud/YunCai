using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using YunCai.Modules.AccountSets.Domain;
using YunCai.Modules.FixedAssets.Domain;

namespace YunCai.SharedKernel.Infrastructure.Data
{
    /// <summary>
    /// 资产管理重构 v2 的 EF 映射（18 张新表 + 7 张既有表的扩展列）。
    /// 映射集中在本文件，避免污染主 AppDbContext；表名与列名遵循数据库设计文档。
    /// </summary>
    public partial class AppDbContext
    {
        public DbSet<FaBook> FaBooks { get; set; } = null!;
        public DbSet<FaOpeningBatch> FaOpeningBatches { get; set; } = null!;
        public DbSet<FaOpeningBalance> FaOpeningBalances { get; set; } = null!;
        public DbSet<FaOpening> FaOpenings { get; set; } = null!;
        public DbSet<FaVersion> FaVersions { get; set; } = null!;
        public DbSet<FaAllocation> FaAllocations { get; set; } = null!;
        public DbSet<FaRule> FaRules { get; set; } = null!;
        public DbSet<FaDocument> FaDocuments { get; set; } = null!;
        public DbSet<FaDocumentLine> FaDocumentLines { get; set; } = null!;
        public DbSet<FaWorkload> FaWorkloads { get; set; } = null!;
        public DbSet<FaMovement> FaMovements { get; set; } = null!;
        public DbSet<FaPeriod> FaPeriods { get; set; } = null!;
        public DbSet<FaRun> FaRuns { get; set; } = null!;
        public DbSet<FaMonth> FaMonths { get; set; } = null!;
        public DbSet<FaExpense> FaExpenses { get; set; } = null!;
        public DbSet<FaPosting> FaPostings { get; set; } = null!;
        public DbSet<FaPostingLine> FaPostingLines { get; set; } = null!;
        public DbSet<FaCommand> FaCommands { get; set; } = null!;

        private static readonly HashSet<string> JsonColumns = new(StringComparer.Ordinal)
        {
            "Profile", "Labels", "BeforeData", "AfterData", "Details", "Calc",
            "VoucherSnapshot", "Dimensions", "Result", "CheckTotals", "AssistLabels",
        };

        private static readonly Dictionary<string, int> TextLengths = new(StringComparer.Ordinal)
        {
            ["Currency"] = 3,
            ["BaselineRef"] = 100,
            ["SourceToken"] = 128,
            ["SourceRef"] = 120,
            ["AccountLabel"] = 200,
            ["AssistLabels"] = 2000,
            ["AssistKey"] = 512,
            ["CostAssistKey"] = 512,
            ["AccumAssistKey"] = 512,
            ["ImpairAssistKey"] = 512,
            ["Name"] = 100,
            ["Location"] = 100,
            ["Manager"] = 100,
            ["Occupant"] = 100,
            ["DocNo"] = 50,
            ["Way"] = 32,
            ["Reason"] = 500,
            ["ExternalRef"] = 120,
            ["Unit"] = 20,
            ["VoucherRef"] = 100,
            ["DetachReason"] = 500,
            ["VoidReason"] = 500,
            ["Summary"] = 200,
            ["Operation"] = 64,
            ["RequestKey"] = 100,
            ["PayloadDigest"] = 128,
        };

        private static readonly HashSet<string> QuantityColumns = new(StringComparer.Ordinal)
        {
            "TotalQty", "UsedQty", "SegmentUsedQty", "Weight",
        };

        private static readonly HashSet<string> RateColumns = new(StringComparer.Ordinal)
        {
            "ResidualRate",
        };

        private static string ToSnakeCase(string name)
            => Regex.Replace(name, "(?<!^)([A-Z])", "_$1").ToLowerInvariant();

        private static void ConfigureFa<T>(ModelBuilder modelBuilder, string tableName) where T : FaEntity
        {
            var entity = modelBuilder.Entity<T>();
            entity.ToTable(tableName);
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();

            foreach (var property in typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!property.CanRead || property.GetMethod is null || !property.GetMethod.IsPublic)
                {
                    continue;
                }

                var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
                if (type == typeof(object) || property.PropertyType.IsClass && property.PropertyType != typeof(string))
                {
                    continue;
                }

                var column = entity.Property(property.Name);
                column.HasColumnName(ToSnakeCase(property.Name));
                if (property.Name == nameof(FaEntity.Id))
                {
                    continue;
                }

                if (type == typeof(string))
                {
                    if (JsonColumns.Contains(property.Name))
                    {
                        column.HasColumnType("jsonb");
                    }
                    else if (TextLengths.TryGetValue(property.Name, out var length))
                    {
                        column.HasMaxLength(length);
                    }
                }
                else if (type == typeof(decimal))
                {
                    column.HasColumnType(RateColumns.Contains(property.Name)
                        ? "numeric(9,6)"
                        : QuantityColumns.Contains(property.Name)
                            ? "numeric(22,6)"
                            : "numeric(20,2)");
                }
                else if (type.IsEnum)
                {
                    column.HasConversion<int>();
                }
            }

            // 每表隐含账套内唯一键，供组合外键与账套隔离查询使用。
            entity.HasIndex(e => new { e.AccountSetId, e.Id }).IsUnique();
            entity.HasOne<AccountSet>()
                  .WithMany()
                  .HasForeignKey(e => e.AccountSetId)
                  .OnDelete(DeleteBehavior.Restrict);
        }

        private void OnModelCreatingFaV2(ModelBuilder modelBuilder)
        {
            ConfigureFa<FaBook>(modelBuilder, "fa_books");
            modelBuilder.Entity<FaBook>().HasIndex(e => e.AccountSetId).IsUnique();

            ConfigureFa<FaOpeningBatch>(modelBuilder, "fa_opening_batches");
            modelBuilder.Entity<FaOpeningBatch>()
                        .HasIndex(e => new { e.AccountSetId, e.BatchNo }).IsUnique();
            modelBuilder.Entity<FaOpeningBatch>()
                        .HasIndex(e => new { e.AccountSetId, e.State })
                        .IsUnique().HasFilter("\"state\" IN (1, 2)");

            ConfigureFa<FaOpeningBalance>(modelBuilder, "fa_opening_balances");
            modelBuilder.Entity<FaOpeningBalance>()
                        .HasIndex(e => new { e.BatchId, e.AccountId, e.Scope, e.AssistKey }).IsUnique();

            ConfigureFa<FaOpening>(modelBuilder, "fa_openings");
            modelBuilder.Entity<FaOpening>()
                        .HasIndex(e => new { e.BatchId, e.AssetId }).IsUnique();
            modelBuilder.Entity<FaOpening>()
                        .HasIndex(e => e.AssetId).IsUnique().HasFilter("\"active\" = true");

            ConfigureFa<FaVersion>(modelBuilder, "fa_versions");
            modelBuilder.Entity<FaVersion>()
                        .HasIndex(e => new { e.AssetId, e.Seq }).IsUnique();
            modelBuilder.Entity<FaVersion>()
                        .HasIndex(e => new { e.AssetId, e.Id }).IsUnique();
            modelBuilder.Entity<FaVersion>()
                        .HasIndex(e => new { e.AssetId, e.PolicyPeriod, e.Seq });
            modelBuilder.Entity<FaVersion>()
                        .HasIndex(e => new { e.AssetId, e.PhysicalDate, e.Seq });

            ConfigureFa<FaAllocation>(modelBuilder, "fa_allocations");
            modelBuilder.Entity<FaAllocation>()
                        .HasIndex(e => new { e.VersionId, e.LineNo }).IsUnique();
            modelBuilder.Entity<FaAllocation>()
                        .HasIndex(e => new { e.DebitAccountId, e.VersionId });

            ConfigureFa<FaRule>(modelBuilder, "fa_rules");
            modelBuilder.Entity<FaRule>()
                        .HasIndex(e => new { e.AccountSetId, e.CategoryId, e.Attr, e.Scene, e.Way, e.EffectiveFrom, e.RuleVersion, e.LineNo })
                        .IsUnique();

            ConfigureFa<FaDocument>(modelBuilder, "fa_documents");
            modelBuilder.Entity<FaDocument>().HasIndex(e => new { e.AccountSetId, e.DocNo }).IsUnique();
            modelBuilder.Entity<FaDocument>().HasIndex(e => new { e.Period, e.Status, e.Kind });
            modelBuilder.Entity<FaDocument>().HasIndex(e => e.ReversesId).IsUnique();

            ConfigureFa<FaDocumentLine>(modelBuilder, "fa_document_lines");
            modelBuilder.Entity<FaDocumentLine>()
                        .HasIndex(e => new { e.DocumentId, e.LineNo }).IsUnique();
            modelBuilder.Entity<FaDocumentLine>()
                        .HasIndex(e => new { e.DocumentId, e.AssetId }).IsUnique();
            modelBuilder.Entity<FaDocumentLine>()
                        .HasIndex(e => e.InventoryLineId).IsUnique();

            ConfigureFa<FaWorkload>(modelBuilder, "fa_workloads");
            modelBuilder.Entity<FaWorkload>()
                        .HasIndex(e => new { e.AssetId, e.Period, e.Seq }).IsUnique();
            modelBuilder.Entity<FaWorkload>()
                        .HasIndex(e => new { e.AssetId, e.Period }).IsUnique().HasFilter("\"active\" = true");

            ConfigureFa<FaMovement>(modelBuilder, "fa_movements");
            modelBuilder.Entity<FaMovement>()
                        .HasIndex(e => new { e.AssetId, e.Period, e.Seq }).IsUnique();
            modelBuilder.Entity<FaMovement>()
                        .HasIndex(e => new { e.Period, e.Kind, e.AssetId });
            modelBuilder.Entity<FaMovement>().HasIndex(e => e.DocumentLineId);
            modelBuilder.Entity<FaMovement>().HasIndex(e => e.MonthId);
            modelBuilder.Entity<FaMovement>().HasIndex(e => e.ReversalOf).IsUnique();

            ConfigureFa<FaPeriod>(modelBuilder, "fa_periods");
            modelBuilder.Entity<FaPeriod>().HasIndex(e => new { e.AccountSetId, e.Period }).IsUnique();

            ConfigureFa<FaRun>(modelBuilder, "fa_runs");
            modelBuilder.Entity<FaRun>().HasIndex(e => new { e.AccountSetId, e.Period, e.RunNo }).IsUnique();
            modelBuilder.Entity<FaRun>().HasIndex(e => new { e.AccountSetId, e.Period }).IsUnique().HasFilter("\"status\" = 1");
            modelBuilder.Entity<FaRun>()
                        .HasOne<FaPeriod>()
                        .WithMany()
                        .HasForeignKey(e => new { e.AccountSetId, e.PeriodId })
                        .HasPrincipalKey(e => new { e.AccountSetId, e.Id })
                        .OnDelete(DeleteBehavior.Restrict);

            ConfigureFa<FaMonth>(modelBuilder, "fa_months");
            modelBuilder.Entity<FaMonth>().HasIndex(e => new { e.RunId, e.AssetId }).IsUnique();
            modelBuilder.Entity<FaMonth>().HasIndex(e => new { e.AssetId, e.Period }).IsUnique().HasFilter("\"active\" = true");
            modelBuilder.Entity<FaMonth>().HasIndex(e => new { e.Period, e.Active, e.AssetId });
            modelBuilder.Entity<FaMonth>().HasIndex(e => new { e.RunId, e.Id }).IsUnique();
            modelBuilder.Entity<FaMonth>()
                        .HasOne<FaRun>()
                        .WithMany()
                        .HasForeignKey(e => new { e.AccountSetId, e.RunId })
                        .HasPrincipalKey(e => new { e.AccountSetId, e.Id })
                        .OnDelete(DeleteBehavior.Restrict);

            ConfigureFa<FaExpense>(modelBuilder, "fa_expenses");
            modelBuilder.Entity<FaExpense>().HasIndex(e => new { e.MonthId, e.AllocationId }).IsUnique();
            modelBuilder.Entity<FaExpense>().HasIndex(e => new { e.AllocationId, e.MonthId });

            ConfigureFa<FaPosting>(modelBuilder, "fa_postings");
            modelBuilder.Entity<FaPosting>().HasIndex(e => new { e.VoucherId, e.Status });
            modelBuilder.Entity<FaPosting>().HasIndex(e => new { e.Period, e.Status });

            ConfigureFa<FaPostingLine>(modelBuilder, "fa_posting_lines");
            modelBuilder.Entity<FaPostingLine>()
                        .HasIndex(e => new { e.MovementId, e.SourceSeq }).IsUnique().HasFilter("\"active\" = true");
            modelBuilder.Entity<FaPostingLine>()
                        .HasIndex(e => new { e.PostingId, e.VoucherLineNo });

            ConfigureFa<FaCommand>(modelBuilder, "fa_commands");
            modelBuilder.Entity<FaCommand>()
                        .HasIndex(e => new { e.AccountSetId, e.Operation, e.RequestKey }).IsUnique();

            // —— 既有 7 张表的扩展列 ——
            modelBuilder.Entity<FixedAssetCategory>(entity =>
            {
                entity.Property(e => e.Enabled).HasColumnName("enabled").HasDefaultValue(true).IsRequired();
                entity.Property(e => e.Revision).HasColumnName("revision").HasDefaultValue(1L).IsRequired();
                entity.Property(e => e.DefaultPolicy).HasColumnName("default_policy").HasColumnType("jsonb");
            });

            modelBuilder.Entity<FixedAsset>(entity =>
            {
                entity.Property(e => e.AcquiredDate).HasColumnName("acquired_date");
                entity.Property(e => e.BookDate).HasColumnName("book_date");
                entity.Property(e => e.Impairment).HasColumnName("impairment").HasColumnType("numeric(20,2)").HasDefaultValue(0m).IsRequired();
                entity.Property(e => e.PhysicalState).HasColumnName("physical_state").HasConversion<int>().HasDefaultValue(FaPhysicalState.InUse).IsRequired();
                entity.Property(e => e.PendingDisposal).HasColumnName("pending_disposal").HasDefaultValue(false).IsRequired();
                entity.Property(e => e.Revision).HasColumnName("revision").HasDefaultValue(1L).IsRequired();
                entity.Property(e => e.TagId).HasColumnName("tag_id");
                entity.HasIndex(e => new { e.AccountSetId, e.TagId }).IsUnique();
                entity.HasIndex(e => new { e.AccountSetId, e.CategoryId, e.Status, e.Code });
            });

            modelBuilder.Entity<AssetInventory>(entity =>
            {
                entity.Property(e => e.FrozenAt).HasColumnName("frozen_at");
                entity.Property(e => e.Revision).HasColumnName("revision").HasDefaultValue(1L).IsRequired();
                entity.Property(e => e.ReviewedBy).HasColumnName("reviewed_by");
                entity.Property(e => e.ReviewedAt).HasColumnName("reviewed_at");
                entity.HasIndex(e => new { e.AccountSetId, e.Period, e.Status });
            });

            modelBuilder.Entity<AssetInventoryLine>(entity =>
            {
                entity.Property(e => e.FrozenVersionId).HasColumnName("frozen_version_id");
                entity.Property(e => e.ActualLocation).HasColumnName("actual_location").HasMaxLength(100);
                entity.Property(e => e.ActualOccupant).HasColumnName("actual_occupant").HasMaxLength(100);
                entity.Property(e => e.Decision).HasColumnName("decision").HasConversion<int?>();
                entity.Property(e => e.EvidenceRef).HasColumnName("evidence_ref").HasMaxLength(200);
                entity.Property(e => e.Revision).HasColumnName("revision").HasDefaultValue(1L).IsRequired();
                entity.HasIndex(e => new { e.AccountSetId, e.InventoryId, e.AssetId }).IsUnique();
            });

            modelBuilder.Entity<AccountSet>(entity =>
            {
                entity.Property(e => e.OpeningWriteClosedAt).HasColumnName("opening_write_closed_at");
            });
        }
    }
}
