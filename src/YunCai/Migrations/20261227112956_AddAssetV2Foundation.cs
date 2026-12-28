using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YunCai.Migrations
{
    /// <inheritdoc />
    public partial class AddAssetV2Foundation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "acquired_date",
                table: "fixed_assets",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "book_date",
                table: "fixed_assets",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "impairment",
                table: "fixed_assets",
                type: "numeric(20,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "pending_disposal",
                table: "fixed_assets",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "physical_state",
                table: "fixed_assets",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<long>(
                name: "revision",
                table: "fixed_assets",
                type: "bigint",
                nullable: false,
                defaultValue: 1L);

            migrationBuilder.AddColumn<Guid>(
                name: "tag_id",
                table: "fixed_assets",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "default_policy",
                table: "fixed_asset_categories",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "enabled",
                table: "fixed_asset_categories",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<long>(
                name: "revision",
                table: "fixed_asset_categories",
                type: "bigint",
                nullable: false,
                defaultValue: 1L);

            migrationBuilder.AddColumn<string>(
                name: "actual_location",
                table: "asset_inventory_lines",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "actual_occupant",
                table: "asset_inventory_lines",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "decision",
                table: "asset_inventory_lines",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "evidence_ref",
                table: "asset_inventory_lines",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "frozen_version_id",
                table: "asset_inventory_lines",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "revision",
                table: "asset_inventory_lines",
                type: "bigint",
                nullable: false,
                defaultValue: 1L);

            migrationBuilder.AddColumn<DateTime>(
                name: "frozen_at",
                table: "asset_inventories",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "reviewed_at",
                table: "asset_inventories",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "reviewed_by",
                table: "asset_inventories",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "revision",
                table: "asset_inventories",
                type: "bigint",
                nullable: false,
                defaultValue: 1L);

            migrationBuilder.AddColumn<DateTime>(
                name: "opening_write_closed_at",
                table: "account_sets",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "fa_allocations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_no = table.Column<int>(type: "integer", nullable: false),
                    debit_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dept_id = table.Column<Guid>(type: "uuid", nullable: true),
                    project_id = table.Column<Guid>(type: "uuid", nullable: true),
                    weight = table.Column<decimal>(type: "numeric(22,6)", nullable: false),
                    source = table.Column<int>(type: "integer", nullable: false),
                    labels = table.Column<string>(type: "jsonb", nullable: false),
                    account_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fa_allocations", x => x.id);
                    table.ForeignKey(
                        name: "FK_fa_allocations_account_sets_account_set_id",
                        column: x => x.account_set_id,
                        principalTable: "account_sets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fa_books",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    start_period = table.Column<int>(type: "integer", nullable: false),
                    state = table.Column<int>(type: "integer", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    policy_schema = table.Column<int>(type: "integer", nullable: false),
                    activated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    activated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    baseline_ref = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    account_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fa_books", x => x.id);
                    table.ForeignKey(
                        name: "FK_fa_books_account_sets_account_set_id",
                        column: x => x.account_set_id,
                        principalTable: "account_sets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fa_commands",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    request_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payload_digest = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    resource_id = table.Column<Guid>(type: "uuid", nullable: false),
                    result = table.Column<string>(type: "jsonb", nullable: false),
                    account_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fa_commands", x => x.id);
                    table.ForeignKey(
                        name: "FK_fa_commands_account_sets_account_set_id",
                        column: x => x.account_set_id,
                        principalTable: "account_sets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fa_document_lines",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    document_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_no = table.Column<int>(type: "integer", nullable: false),
                    asset_id = table.Column<Guid>(type: "uuid", nullable: true),
                    expected_seq = table.Column<int>(type: "integer", nullable: true),
                    inventory_line_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cost_delta = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    accum_delta = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    proceeds_ex_tax = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    output_tax = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    fee = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    input_tax = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    counter_account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    target_category_id = table.Column<Guid>(type: "uuid", nullable: true),
                    target_dept_id = table.Column<Guid>(type: "uuid", nullable: true),
                    target_project_id = table.Column<Guid>(type: "uuid", nullable: true),
                    policy_period = table.Column<int>(type: "integer", nullable: false),
                    before_data = table.Column<string>(type: "jsonb", nullable: false),
                    after_data = table.Column<string>(type: "jsonb", nullable: false),
                    active_resolution = table.Column<bool>(type: "boolean", nullable: false),
                    account_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fa_document_lines", x => x.id);
                    table.ForeignKey(
                        name: "FK_fa_document_lines_account_sets_account_set_id",
                        column: x => x.account_set_id,
                        principalTable: "account_sets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fa_documents",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    doc_no = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    way = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    doc_date = table.Column<DateOnly>(type: "date", nullable: false),
                    period = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    external_ref = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    reverses_id = table.Column<Guid>(type: "uuid", nullable: true),
                    applied_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    applied_by = table.Column<Guid>(type: "uuid", nullable: true),
                    account_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fa_documents", x => x.id);
                    table.ForeignKey(
                        name: "FK_fa_documents_account_sets_account_set_id",
                        column: x => x.account_set_id,
                        principalTable: "account_sets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fa_expenses",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    month_id = table.Column<Guid>(type: "uuid", nullable: false),
                    allocation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    extra_cent = table.Column<bool>(type: "boolean", nullable: false),
                    account_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fa_expenses", x => x.id);
                    table.ForeignKey(
                        name: "FK_fa_expenses_account_sets_account_set_id",
                        column: x => x.account_set_id,
                        principalTable: "account_sets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fa_movements",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period = table.Column<int>(type: "integer", nullable: false),
                    seq = table.Column<int>(type: "integer", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    document_line_id = table.Column<Guid>(type: "uuid", nullable: true),
                    month_id = table.Column<Guid>(type: "uuid", nullable: true),
                    before_version_id = table.Column<Guid>(type: "uuid", nullable: true),
                    after_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cost_delta = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    accum_delta = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    impair_delta = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    requires_posting = table.Column<bool>(type: "boolean", nullable: false),
                    reversal_of = table.Column<Guid>(type: "uuid", nullable: true),
                    details = table.Column<string>(type: "jsonb", nullable: false),
                    account_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fa_movements", x => x.id);
                    table.ForeignKey(
                        name: "FK_fa_movements_account_sets_account_set_id",
                        column: x => x.account_set_id,
                        principalTable: "account_sets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fa_opening_balances",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    batch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role = table.Column<int>(type: "integer", nullable: false),
                    scope = table.Column<int>(type: "integer", nullable: false),
                    assist_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    assist_labels = table.Column<string>(type: "jsonb", nullable: false),
                    opening_net = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    posted_debit = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    posted_credit = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    gl_amount = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    card_amount = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    account_label = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    proposal_action = table.Column<int>(type: "integer", nullable: true),
                    target_amount = table.Column<decimal>(type: "numeric(20,2)", nullable: true),
                    account_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fa_opening_balances", x => x.id);
                    table.ForeignKey(
                        name: "FK_fa_opening_balances_account_sets_account_set_id",
                        column: x => x.account_set_id,
                        principalTable: "account_sets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fa_opening_batches",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    batch_no = table.Column<int>(type: "integer", nullable: false),
                    start_period = table.Column<int>(type: "integer", nullable: false),
                    as_of = table.Column<int>(type: "integer", nullable: false),
                    state = table.Column<int>(type: "integer", nullable: false),
                    origin = table.Column<int>(type: "integer", nullable: false),
                    mapping_revision = table.Column<long>(type: "bigint", nullable: false),
                    source_token = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    fetched_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    no_assets = table.Column<bool>(type: "boolean", nullable: false),
                    card_count = table.Column<int>(type: "integer", nullable: false),
                    draft_doc_id = table.Column<Guid>(type: "uuid", nullable: true),
                    previous_batch_id = table.Column<Guid>(type: "uuid", nullable: true),
                    confirmed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    confirmed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    reopened_by = table.Column<Guid>(type: "uuid", nullable: true),
                    reopened_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    account_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fa_opening_batches", x => x.id);
                    table.ForeignKey(
                        name: "FK_fa_opening_batches_account_sets_account_set_id",
                        column: x => x.account_set_id,
                        principalTable: "account_sets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fa_openings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    batch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_line_id = table.Column<Guid>(type: "uuid", nullable: true),
                    as_of = table.Column<int>(type: "integer", nullable: false),
                    cost = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    accum = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    impairment = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    ytd_charge = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    used_months = table.Column<int>(type: "integer", nullable: false),
                    used_qty = table.Column<decimal>(type: "numeric(22,6)", nullable: false),
                    remaining_months = table.Column<int>(type: "integer", nullable: true),
                    version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_ref = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    verified_by = table.Column<Guid>(type: "uuid", nullable: true),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    account_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fa_openings", x => x.id);
                    table.ForeignKey(
                        name: "FK_fa_openings_account_sets_account_set_id",
                        column: x => x.account_set_id,
                        principalTable: "account_sets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fa_periods",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    period = table.Column<int>(type: "integer", nullable: false),
                    state = table.Column<int>(type: "integer", nullable: false),
                    input_revision = table.Column<long>(type: "bigint", nullable: false),
                    sealed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    sealed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    check_totals = table.Column<string>(type: "jsonb", nullable: true),
                    account_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fa_periods", x => x.id);
                    table.UniqueConstraint("AK_fa_periods_account_set_id_id", x => new { x.account_set_id, x.id });
                    table.ForeignKey(
                        name: "FK_fa_periods_account_sets_account_set_id",
                        column: x => x.account_set_id,
                        principalTable: "account_sets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fa_posting_lines",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    posting_id = table.Column<Guid>(type: "uuid", nullable: false),
                    movement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    expense_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source_seq = table.Column<int>(type: "integer", nullable: false),
                    voucher_line_no = table.Column<int>(type: "integer", nullable: false),
                    rule_id = table.Column<Guid>(type: "uuid", nullable: true),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    side = table.Column<int>(type: "integer", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    dimensions = table.Column<string>(type: "jsonb", nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    account_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fa_posting_lines", x => x.id);
                    table.ForeignKey(
                        name: "FK_fa_posting_lines_account_sets_account_set_id",
                        column: x => x.account_set_id,
                        principalTable: "account_sets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fa_postings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    period = table.Column<int>(type: "integer", nullable: false),
                    voucher_id = table.Column<Guid>(type: "uuid", nullable: true),
                    voucher_ref = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    origin = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    voucher_snapshot = table.Column<string>(type: "jsonb", nullable: false),
                    detached_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    detach_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    account_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fa_postings", x => x.id);
                    table.ForeignKey(
                        name: "FK_fa_postings_account_sets_account_set_id",
                        column: x => x.account_set_id,
                        principalTable: "account_sets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fa_rules",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    category_id = table.Column<Guid>(type: "uuid", nullable: true),
                    attr = table.Column<int>(type: "integer", nullable: false),
                    scene = table.Column<int>(type: "integer", nullable: false),
                    way = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    effective_from = table.Column<int>(type: "integer", nullable: false),
                    rule_version = table.Column<int>(type: "integer", nullable: false),
                    line_no = table.Column<int>(type: "integer", nullable: false),
                    side = table.Column<int>(type: "integer", nullable: false),
                    amount_key = table.Column<int>(type: "integer", nullable: false),
                    account_source = table.Column<int>(type: "integer", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    assist_source = table.Column<int>(type: "integer", nullable: false),
                    summary = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    account_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fa_rules", x => x.id);
                    table.ForeignKey(
                        name: "FK_fa_rules_account_sets_account_set_id",
                        column: x => x.account_set_id,
                        principalTable: "account_sets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fa_versions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset_id = table.Column<Guid>(type: "uuid", nullable: false),
                    seq = table.Column<int>(type: "integer", nullable: false),
                    source_line_id = table.Column<Guid>(type: "uuid", nullable: true),
                    physical_date = table.Column<DateOnly>(type: "date", nullable: false),
                    policy_period = table.Column<int>(type: "integer", nullable: false),
                    category_id = table.Column<Guid>(type: "uuid", nullable: false),
                    attr = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    dept_id = table.Column<Guid>(type: "uuid", nullable: true),
                    project_id = table.Column<Guid>(type: "uuid", nullable: true),
                    location = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    manager = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    occupant = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    physical_state = table.Column<int>(type: "integer", nullable: false),
                    profile = table.Column<string>(type: "jsonb", nullable: false),
                    policy_segment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    method = table.Column<int>(type: "integer", nullable: false),
                    algorithm = table.Column<int>(type: "integer", nullable: false),
                    first_period = table.Column<int>(type: "integer", nullable: true),
                    months = table.Column<int>(type: "integer", nullable: true),
                    residual_rate = table.Column<decimal>(type: "numeric(9,6)", nullable: false),
                    residual = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    base_amount = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    total_qty = table.Column<decimal>(type: "numeric(22,6)", nullable: true),
                    paused = table.Column<bool>(type: "boolean", nullable: false),
                    cost_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    accum_account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    impair_account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    labels = table.Column<string>(type: "jsonb", nullable: false),
                    service_year_start = table.Column<DateOnly>(type: "date", nullable: true),
                    year_open_book_value = table.Column<decimal>(type: "numeric(20,2)", nullable: true),
                    segment_used_months = table.Column<int>(type: "integer", nullable: false),
                    segment_used_qty = table.Column<decimal>(type: "numeric(22,6)", nullable: false),
                    cost_assist_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    accum_assist_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    impair_assist_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    account_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fa_versions", x => x.id);
                    table.ForeignKey(
                        name: "FK_fa_versions_account_sets_account_set_id",
                        column: x => x.account_set_id,
                        principalTable: "account_sets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fa_workloads",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period = table.Column<int>(type: "integer", nullable: false),
                    seq = table.Column<int>(type: "integer", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    source_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    account_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fa_workloads", x => x.id);
                    table.ForeignKey(
                        name: "FK_fa_workloads_account_sets_account_set_id",
                        column: x => x.account_set_id,
                        principalTable: "account_sets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fa_runs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    period_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period = table.Column<int>(type: "integer", nullable: false),
                    run_no = table.Column<int>(type: "integer", nullable: false),
                    input_revision = table.Column<long>(type: "bigint", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    expected_count = table.Column<int>(type: "integer", nullable: false),
                    zero_count = table.Column<int>(type: "integer", nullable: false),
                    total = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    voided_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    voided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    void_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    account_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fa_runs", x => x.id);
                    table.UniqueConstraint("AK_fa_runs_account_set_id_id", x => new { x.account_set_id, x.id });
                    table.ForeignKey(
                        name: "FK_fa_runs_account_sets_account_set_id",
                        column: x => x.account_set_id,
                        principalTable: "account_sets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_fa_runs_fa_periods_account_set_id_period_id",
                        columns: x => new { x.account_set_id, x.period_id },
                        principalTable: "fa_periods",
                        principalColumns: new[] { "account_set_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fa_months",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period = table.Column<int>(type: "integer", nullable: false),
                    physical_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    policy_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    workload_id = table.Column<Guid>(type: "uuid", nullable: true),
                    opening_cost = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    opening_accum = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    opening_impair = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    cost_change = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    accum_change = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    impair_change = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    charge = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    out_cost = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    out_accum = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    out_impair = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    closing_cost = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    closing_accum = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    closing_impair = table.Column<decimal>(type: "numeric(20,2)", nullable: false),
                    used_months = table.Column<int>(type: "integer", nullable: false),
                    used_qty = table.Column<decimal>(type: "numeric(22,6)", nullable: false),
                    zero_reason = table.Column<int>(type: "integer", nullable: true),
                    calc = table.Column<string>(type: "jsonb", nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    account_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fa_months", x => x.id);
                    table.ForeignKey(
                        name: "FK_fa_months_account_sets_account_set_id",
                        column: x => x.account_set_id,
                        principalTable: "account_sets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_fa_months_fa_runs_account_set_id_run_id",
                        columns: x => new { x.account_set_id, x.run_id },
                        principalTable: "fa_runs",
                        principalColumns: new[] { "account_set_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_fixed_assets_account_set_id_category_id_status_code",
                table: "fixed_assets",
                columns: new[] { "account_set_id", "category_id", "status", "code" });

            migrationBuilder.CreateIndex(
                name: "IX_fixed_assets_account_set_id_tag_id",
                table: "fixed_assets",
                columns: new[] { "account_set_id", "tag_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_asset_inventory_lines_account_set_id_inventory_id_asset_id",
                table: "asset_inventory_lines",
                columns: new[] { "account_set_id", "inventory_id", "asset_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_asset_inventories_account_set_id_period_status",
                table: "asset_inventories",
                columns: new[] { "account_set_id", "period", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_fa_allocations_account_set_id_id",
                table: "fa_allocations",
                columns: new[] { "account_set_id", "id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_allocations_debit_account_id_version_id",
                table: "fa_allocations",
                columns: new[] { "debit_account_id", "version_id" });

            migrationBuilder.CreateIndex(
                name: "IX_fa_allocations_version_id_line_no",
                table: "fa_allocations",
                columns: new[] { "version_id", "line_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_books_account_set_id",
                table: "fa_books",
                column: "account_set_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_books_account_set_id_id",
                table: "fa_books",
                columns: new[] { "account_set_id", "id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_commands_account_set_id_id",
                table: "fa_commands",
                columns: new[] { "account_set_id", "id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_commands_operation_request_key",
                table: "fa_commands",
                columns: new[] { "operation", "request_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_document_lines_account_set_id_id",
                table: "fa_document_lines",
                columns: new[] { "account_set_id", "id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_document_lines_document_id_asset_id",
                table: "fa_document_lines",
                columns: new[] { "document_id", "asset_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_document_lines_document_id_line_no",
                table: "fa_document_lines",
                columns: new[] { "document_id", "line_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_document_lines_inventory_line_id",
                table: "fa_document_lines",
                column: "inventory_line_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_documents_account_set_id_id",
                table: "fa_documents",
                columns: new[] { "account_set_id", "id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_documents_doc_no",
                table: "fa_documents",
                column: "doc_no",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_documents_period_status_kind",
                table: "fa_documents",
                columns: new[] { "period", "status", "kind" });

            migrationBuilder.CreateIndex(
                name: "IX_fa_documents_reverses_id",
                table: "fa_documents",
                column: "reverses_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_expenses_account_set_id_id",
                table: "fa_expenses",
                columns: new[] { "account_set_id", "id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_expenses_allocation_id_month_id",
                table: "fa_expenses",
                columns: new[] { "allocation_id", "month_id" });

            migrationBuilder.CreateIndex(
                name: "IX_fa_expenses_month_id_allocation_id",
                table: "fa_expenses",
                columns: new[] { "month_id", "allocation_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_months_account_set_id_id",
                table: "fa_months",
                columns: new[] { "account_set_id", "id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_months_account_set_id_run_id",
                table: "fa_months",
                columns: new[] { "account_set_id", "run_id" });

            migrationBuilder.CreateIndex(
                name: "IX_fa_months_asset_id_period",
                table: "fa_months",
                columns: new[] { "asset_id", "period" },
                unique: true,
                filter: "\"active\" = true");

            migrationBuilder.CreateIndex(
                name: "IX_fa_months_period_active_asset_id",
                table: "fa_months",
                columns: new[] { "period", "active", "asset_id" });

            migrationBuilder.CreateIndex(
                name: "IX_fa_months_run_id_asset_id",
                table: "fa_months",
                columns: new[] { "run_id", "asset_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_months_run_id_id",
                table: "fa_months",
                columns: new[] { "run_id", "id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_movements_account_set_id_id",
                table: "fa_movements",
                columns: new[] { "account_set_id", "id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_movements_asset_id_period_seq",
                table: "fa_movements",
                columns: new[] { "asset_id", "period", "seq" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_movements_document_line_id",
                table: "fa_movements",
                column: "document_line_id");

            migrationBuilder.CreateIndex(
                name: "IX_fa_movements_month_id",
                table: "fa_movements",
                column: "month_id");

            migrationBuilder.CreateIndex(
                name: "IX_fa_movements_period_kind_asset_id",
                table: "fa_movements",
                columns: new[] { "period", "kind", "asset_id" });

            migrationBuilder.CreateIndex(
                name: "IX_fa_movements_reversal_of",
                table: "fa_movements",
                column: "reversal_of",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_opening_balances_account_set_id_id",
                table: "fa_opening_balances",
                columns: new[] { "account_set_id", "id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_opening_balances_batch_id_account_id_scope_assist_key",
                table: "fa_opening_balances",
                columns: new[] { "batch_id", "account_id", "scope", "assist_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_opening_batches_account_set_id_id",
                table: "fa_opening_batches",
                columns: new[] { "account_set_id", "id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_opening_batches_account_set_id_state",
                table: "fa_opening_batches",
                columns: new[] { "account_set_id", "state" },
                unique: true,
                filter: "\"state\" IN (1, 2)");

            migrationBuilder.CreateIndex(
                name: "IX_fa_opening_batches_batch_no",
                table: "fa_opening_batches",
                column: "batch_no",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_openings_account_set_id_id",
                table: "fa_openings",
                columns: new[] { "account_set_id", "id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_openings_asset_id",
                table: "fa_openings",
                column: "asset_id",
                unique: true,
                filter: "\"active\" = true");

            migrationBuilder.CreateIndex(
                name: "IX_fa_openings_batch_id_asset_id",
                table: "fa_openings",
                columns: new[] { "batch_id", "asset_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_periods_account_set_id_id",
                table: "fa_periods",
                columns: new[] { "account_set_id", "id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_periods_period",
                table: "fa_periods",
                column: "period",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_posting_lines_account_set_id_id",
                table: "fa_posting_lines",
                columns: new[] { "account_set_id", "id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_posting_lines_movement_id_source_seq",
                table: "fa_posting_lines",
                columns: new[] { "movement_id", "source_seq" },
                unique: true,
                filter: "\"active\" = true");

            migrationBuilder.CreateIndex(
                name: "IX_fa_posting_lines_posting_id_voucher_line_no",
                table: "fa_posting_lines",
                columns: new[] { "posting_id", "voucher_line_no" });

            migrationBuilder.CreateIndex(
                name: "IX_fa_postings_account_set_id_id",
                table: "fa_postings",
                columns: new[] { "account_set_id", "id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_postings_period_status",
                table: "fa_postings",
                columns: new[] { "period", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_fa_postings_voucher_id_status",
                table: "fa_postings",
                columns: new[] { "voucher_id", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_fa_rules_account_set_id_id",
                table: "fa_rules",
                columns: new[] { "account_set_id", "id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_rules_category_id_attr_scene_way_effective_from_rule_ver~",
                table: "fa_rules",
                columns: new[] { "category_id", "attr", "scene", "way", "effective_from", "rule_version", "line_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_runs_account_set_id_id",
                table: "fa_runs",
                columns: new[] { "account_set_id", "id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_runs_account_set_id_period_id",
                table: "fa_runs",
                columns: new[] { "account_set_id", "period_id" });

            migrationBuilder.CreateIndex(
                name: "IX_fa_runs_period",
                table: "fa_runs",
                column: "period",
                unique: true,
                filter: "\"status\" = 1");

            migrationBuilder.CreateIndex(
                name: "IX_fa_runs_period_run_no",
                table: "fa_runs",
                columns: new[] { "period", "run_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_versions_account_set_id_id",
                table: "fa_versions",
                columns: new[] { "account_set_id", "id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_versions_asset_id_id",
                table: "fa_versions",
                columns: new[] { "asset_id", "id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_versions_asset_id_physical_date_seq",
                table: "fa_versions",
                columns: new[] { "asset_id", "physical_date", "seq" });

            migrationBuilder.CreateIndex(
                name: "IX_fa_versions_asset_id_policy_period_seq",
                table: "fa_versions",
                columns: new[] { "asset_id", "policy_period", "seq" });

            migrationBuilder.CreateIndex(
                name: "IX_fa_versions_asset_id_seq",
                table: "fa_versions",
                columns: new[] { "asset_id", "seq" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_workloads_account_set_id_id",
                table: "fa_workloads",
                columns: new[] { "account_set_id", "id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_workloads_asset_id_period",
                table: "fa_workloads",
                columns: new[] { "asset_id", "period" },
                unique: true,
                filter: "\"active\" = true");

            migrationBuilder.CreateIndex(
                name: "IX_fa_workloads_asset_id_period_seq",
                table: "fa_workloads",
                columns: new[] { "asset_id", "period", "seq" },
                unique: true);

            // 数据库层兜底约束：期间格式、月结存三式、余额与分配守恒。
            // 命名遵循数据库设计第 1 节，枚举值由 Domain 维护，旧枚举不重排。
            migrationBuilder.Sql("""
                ALTER TABLE fa_books ADD CONSTRAINT ck_fa_books_start_period CHECK (start_period / 100 BETWEEN 1900 AND 9999 AND start_period % 100 BETWEEN 1 AND 12);
                ALTER TABLE fa_opening_batches ADD CONSTRAINT ck_fa_opening_batches_period CHECK (start_period / 100 BETWEEN 1900 AND 9999 AND start_period % 100 BETWEEN 1 AND 12 AND as_of / 100 BETWEEN 1900 AND 9999 AND as_of % 100 BETWEEN 1 AND 12);
                ALTER TABLE fa_openings ADD CONSTRAINT ck_fa_openings_cover CHECK (cost >= 0 AND accum >= 0 AND impairment >= 0 AND accum + impairment <= cost);
                ALTER TABLE fa_versions ADD CONSTRAINT ck_fa_versions_policy_period CHECK (policy_period / 100 BETWEEN 1900 AND 9999 AND policy_period % 100 BETWEEN 1 AND 12 AND residual_rate >= 0 AND residual_rate <= 100);
                ALTER TABLE fa_allocations ADD CONSTRAINT ck_fa_allocations_weight CHECK (weight > 0);
                ALTER TABLE fa_documents ADD CONSTRAINT ck_fa_documents_period CHECK (period / 100 BETWEEN 1900 AND 9999 AND period % 100 BETWEEN 1 AND 12);
                ALTER TABLE fa_document_lines ADD CONSTRAINT ck_fa_document_lines_policy_period CHECK (policy_period / 100 BETWEEN 1900 AND 9999 AND policy_period % 100 BETWEEN 1 AND 12 AND proceeds_ex_tax >= 0 AND output_tax >= 0 AND fee >= 0 AND input_tax >= 0);
                ALTER TABLE fa_workloads ADD CONSTRAINT ck_fa_workloads_quantity CHECK (quantity >= 0 AND period / 100 BETWEEN 1900 AND 9999 AND period % 100 BETWEEN 1 AND 12);
                ALTER TABLE fa_movements ADD CONSTRAINT ck_fa_movements_period CHECK (period / 100 BETWEEN 1900 AND 9999 AND period % 100 BETWEEN 1 AND 12);
                ALTER TABLE fa_periods ADD CONSTRAINT ck_fa_periods_period CHECK (period / 100 BETWEEN 1900 AND 9999 AND period % 100 BETWEEN 1 AND 12);
                ALTER TABLE fa_runs ADD CONSTRAINT ck_fa_runs_period CHECK (period / 100 BETWEEN 1900 AND 9999 AND period % 100 BETWEEN 1 AND 12 AND expected_count >= 0 AND zero_count >= 0 AND total >= 0);
                ALTER TABLE fa_months ADD CONSTRAINT ck_fa_months_rollforward CHECK (
                    closing_cost = opening_cost + cost_change - out_cost AND
                    closing_accum = opening_accum + accum_change + charge - out_accum AND
                    closing_impair = opening_impair + impair_change - out_impair AND
                    closing_cost >= closing_accum + closing_impair AND
                    charge >= 0 AND out_cost >= 0 AND out_accum >= 0 AND out_impair >= 0 AND period / 100 BETWEEN 1900 AND 9999 AND period % 100 BETWEEN 1 AND 12);
                ALTER TABLE fa_expenses ADD CONSTRAINT ck_fa_expenses_amount CHECK (amount >= 0);
                ALTER TABLE fa_postings ADD CONSTRAINT ck_fa_postings_period CHECK (period / 100 BETWEEN 1900 AND 9999 AND period % 100 BETWEEN 1 AND 12);
                ALTER TABLE fa_posting_lines ADD CONSTRAINT ck_fa_posting_lines_amount CHECK (amount > 0);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "fa_allocations");

            migrationBuilder.DropTable(
                name: "fa_books");

            migrationBuilder.DropTable(
                name: "fa_commands");

            migrationBuilder.DropTable(
                name: "fa_document_lines");

            migrationBuilder.DropTable(
                name: "fa_documents");

            migrationBuilder.DropTable(
                name: "fa_expenses");

            migrationBuilder.DropTable(
                name: "fa_months");

            migrationBuilder.DropTable(
                name: "fa_movements");

            migrationBuilder.DropTable(
                name: "fa_opening_balances");

            migrationBuilder.DropTable(
                name: "fa_opening_batches");

            migrationBuilder.DropTable(
                name: "fa_openings");

            migrationBuilder.DropTable(
                name: "fa_posting_lines");

            migrationBuilder.DropTable(
                name: "fa_postings");

            migrationBuilder.DropTable(
                name: "fa_rules");

            migrationBuilder.DropTable(
                name: "fa_versions");

            migrationBuilder.DropTable(
                name: "fa_workloads");

            migrationBuilder.DropTable(
                name: "fa_runs");

            migrationBuilder.DropTable(
                name: "fa_periods");

            migrationBuilder.DropIndex(
                name: "IX_fixed_assets_account_set_id_category_id_status_code",
                table: "fixed_assets");

            migrationBuilder.DropIndex(
                name: "IX_fixed_assets_account_set_id_tag_id",
                table: "fixed_assets");

            migrationBuilder.DropIndex(
                name: "IX_asset_inventory_lines_account_set_id_inventory_id_asset_id",
                table: "asset_inventory_lines");

            migrationBuilder.DropIndex(
                name: "IX_asset_inventories_account_set_id_period_status",
                table: "asset_inventories");

            migrationBuilder.DropColumn(
                name: "acquired_date",
                table: "fixed_assets");

            migrationBuilder.DropColumn(
                name: "book_date",
                table: "fixed_assets");

            migrationBuilder.DropColumn(
                name: "impairment",
                table: "fixed_assets");

            migrationBuilder.DropColumn(
                name: "pending_disposal",
                table: "fixed_assets");

            migrationBuilder.DropColumn(
                name: "physical_state",
                table: "fixed_assets");

            migrationBuilder.DropColumn(
                name: "revision",
                table: "fixed_assets");

            migrationBuilder.DropColumn(
                name: "tag_id",
                table: "fixed_assets");

            migrationBuilder.DropColumn(
                name: "default_policy",
                table: "fixed_asset_categories");

            migrationBuilder.DropColumn(
                name: "enabled",
                table: "fixed_asset_categories");

            migrationBuilder.DropColumn(
                name: "revision",
                table: "fixed_asset_categories");

            migrationBuilder.DropColumn(
                name: "actual_location",
                table: "asset_inventory_lines");

            migrationBuilder.DropColumn(
                name: "actual_occupant",
                table: "asset_inventory_lines");

            migrationBuilder.DropColumn(
                name: "decision",
                table: "asset_inventory_lines");

            migrationBuilder.DropColumn(
                name: "evidence_ref",
                table: "asset_inventory_lines");

            migrationBuilder.DropColumn(
                name: "frozen_version_id",
                table: "asset_inventory_lines");

            migrationBuilder.DropColumn(
                name: "revision",
                table: "asset_inventory_lines");

            migrationBuilder.DropColumn(
                name: "frozen_at",
                table: "asset_inventories");

            migrationBuilder.DropColumn(
                name: "reviewed_at",
                table: "asset_inventories");

            migrationBuilder.DropColumn(
                name: "reviewed_by",
                table: "asset_inventories");

            migrationBuilder.DropColumn(
                name: "revision",
                table: "asset_inventories");

            migrationBuilder.DropColumn(
                name: "opening_write_closed_at",
                table: "account_sets");
        }
    }
}
