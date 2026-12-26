using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YunCai.Migrations
{
    /// <inheritdoc />
    public partial class AddAssetDomainP0 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "dept_assist_item_id",
                table: "fixed_assets",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "location",
                table: "fixed_assets",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "manager",
                table: "fixed_assets",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "method_override",
                table: "fixed_assets",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "months_override",
                table: "fixed_assets",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "project_assist_item_id",
                table: "fixed_assets",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "residual_rate_override",
                table: "fixed_assets",
                type: "numeric(5,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "total_workload",
                table: "fixed_assets",
                type: "numeric(18,4)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "workload",
                table: "fixed_assets",
                type: "numeric(18,4)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "depreciation_assist_dimension",
                table: "fixed_asset_voucher_settings",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "asset_inventories",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    period = table.Column<int>(type: "integer", nullable: false),
                    dept_filter = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    location_filter = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    initiator = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    remark = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    status = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    finished_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_asset_inventories", x => x.id);
                    table.ForeignKey(
                        name: "FK_asset_inventories_account_sets_account_set_id",
                        column: x => x.account_set_id,
                        principalTable: "account_sets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fixed_asset_change_orders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    effective_period = table.Column<int>(type: "integer", nullable: false),
                    snapshot = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    initiator = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    change_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fixed_asset_change_orders", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "asset_inventory_lines",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    inventory_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset_id = table.Column<Guid>(type: "uuid", nullable: true),
                    code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    model = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    dept = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    location = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    book_status_text = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    result = table.Column<int>(type: "integer", nullable: false),
                    note = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    processed = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    change_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_asset_inventory_lines", x => x.id);
                    table.ForeignKey(
                        name: "FK_asset_inventory_lines_asset_inventories_inventory_id",
                        column: x => x.inventory_id,
                        principalTable: "asset_inventories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_asset_inventories_account_set_id_created_at",
                table: "asset_inventories",
                columns: new[] { "account_set_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_asset_inventory_lines_account_set_id_inventory_id",
                table: "asset_inventory_lines",
                columns: new[] { "account_set_id", "inventory_id" });

            migrationBuilder.CreateIndex(
                name: "IX_asset_inventory_lines_inventory_id",
                table: "asset_inventory_lines",
                column: "inventory_id");

            migrationBuilder.CreateIndex(
                name: "IX_fixed_asset_change_orders_account_set_id_asset_id",
                table: "fixed_asset_change_orders",
                columns: new[] { "account_set_id", "asset_id" });

            migrationBuilder.CreateIndex(
                name: "IX_fixed_asset_change_orders_account_set_id_effective_period",
                table: "fixed_asset_change_orders",
                columns: new[] { "account_set_id", "effective_period" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "asset_inventory_lines");

            migrationBuilder.DropTable(
                name: "fixed_asset_change_orders");

            migrationBuilder.DropTable(
                name: "asset_inventories");

            migrationBuilder.DropColumn(
                name: "dept_assist_item_id",
                table: "fixed_assets");

            migrationBuilder.DropColumn(
                name: "location",
                table: "fixed_assets");

            migrationBuilder.DropColumn(
                name: "manager",
                table: "fixed_assets");

            migrationBuilder.DropColumn(
                name: "method_override",
                table: "fixed_assets");

            migrationBuilder.DropColumn(
                name: "months_override",
                table: "fixed_assets");

            migrationBuilder.DropColumn(
                name: "project_assist_item_id",
                table: "fixed_assets");

            migrationBuilder.DropColumn(
                name: "residual_rate_override",
                table: "fixed_assets");

            migrationBuilder.DropColumn(
                name: "total_workload",
                table: "fixed_assets");

            migrationBuilder.DropColumn(
                name: "workload",
                table: "fixed_assets");

            migrationBuilder.DropColumn(
                name: "depreciation_assist_dimension",
                table: "fixed_asset_voucher_settings");
        }
    }
}
