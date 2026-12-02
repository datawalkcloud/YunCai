using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YunCai.Migrations
{
    /// <inheritdoc />
    public partial class AddAssistCategoryMetadata : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "extra_attributes",
                table: "assist_items",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'{}'::jsonb");

            migrationBuilder.CreateTable(
                name: "assist_categories",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    built_in = table.Column<bool>(type: "boolean", nullable: false),
                    hierarchical = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_assist_categories", x => x.id);
                    table.ForeignKey(
                        name: "FK_assist_categories_account_sets_account_set_id",
                        column: x => x.account_set_id,
                        principalTable: "account_sets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "assist_columns",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    category_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    label = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    is_preset = table.Column<bool>(type: "boolean", nullable: false),
                    is_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_assist_columns", x => x.id);
                    table.ForeignKey(
                        name: "FK_assist_columns_assist_categories_category_id",
                        column: x => x.category_id,
                        principalTable: "assist_categories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_assist_categories_account_set_id_sort_order",
                table: "assist_categories",
                columns: new[] { "account_set_id", "sort_order" });

            migrationBuilder.CreateIndex(
                name: "IX_assist_categories_account_set_id_type",
                table: "assist_categories",
                columns: new[] { "account_set_id", "type" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_assist_columns_category_id_key",
                table: "assist_columns",
                columns: new[] { "category_id", "key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_assist_columns_category_id_sort_order",
                table: "assist_columns",
                columns: new[] { "category_id", "sort_order" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "assist_columns");

            migrationBuilder.DropTable(
                name: "assist_categories");

            migrationBuilder.DropColumn(
                name: "extra_attributes",
                table: "assist_items");
        }
    }
}
