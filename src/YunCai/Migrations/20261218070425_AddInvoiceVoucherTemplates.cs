using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YunCai.Migrations
{
    /// <inheritdoc />
    public partial class AddInvoiceVoucherTemplates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "invoice_voucher_templates",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    direction = table.Column<int>(type: "integer", nullable: false),
                    goods_keywords = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    partner_keywords = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    type_keywords = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    counter_account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    subject_account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    tax_account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    priority = table.Column<int>(type: "integer", nullable: false),
                    is_enabled = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_invoice_voucher_templates", x => x.id);
                    table.ForeignKey(
                        name: "FK_invoice_voucher_templates_account_sets_account_set_id",
                        column: x => x.account_set_id,
                        principalTable: "account_sets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_invoice_voucher_templates_account_set_id_name",
                table: "invoice_voucher_templates",
                columns: new[] { "account_set_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_invoice_voucher_templates_account_set_id_priority",
                table: "invoice_voucher_templates",
                columns: new[] { "account_set_id", "priority" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "invoice_voucher_templates");
        }
    }
}
