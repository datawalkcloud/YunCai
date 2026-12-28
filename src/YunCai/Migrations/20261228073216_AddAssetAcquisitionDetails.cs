using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YunCai.Migrations
{
    /// <inheritdoc />
    public partial class AddAssetAcquisitionDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "acquisition_method",
                table: "fixed_assets",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "recorded_at",
                table: "fixed_assets",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "remark",
                table: "fixed_assets",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "vendor_assist_item_id",
                table: "fixed_assets",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "asset_card_attachments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset_id = table.Column<Guid>(type: "uuid", nullable: false),
                    file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    content_type = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    size = table.Column<long>(type: "bigint", nullable: false),
                    content_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    content = table.Column<byte[]>(type: "bytea", nullable: false),
                    uploaded_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_asset_card_attachments", x => x.id);
                    table.ForeignKey(
                        name: "FK_asset_card_attachments_fixed_assets_asset_id",
                        column: x => x.asset_id,
                        principalTable: "fixed_assets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_asset_card_attachments_account_set_id_asset_id_deleted_at",
                table: "asset_card_attachments",
                columns: new[] { "account_set_id", "asset_id", "deleted_at" });

            migrationBuilder.CreateIndex(
                name: "IX_asset_card_attachments_asset_id",
                table: "asset_card_attachments",
                column: "asset_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "asset_card_attachments");

            migrationBuilder.DropColumn(
                name: "acquisition_method",
                table: "fixed_assets");

            migrationBuilder.DropColumn(
                name: "recorded_at",
                table: "fixed_assets");

            migrationBuilder.DropColumn(
                name: "remark",
                table: "fixed_assets");

            migrationBuilder.DropColumn(
                name: "vendor_assist_item_id",
                table: "fixed_assets");
        }
    }
}
