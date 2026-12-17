using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YunCai.Migrations
{
    /// <inheritdoc />
    public partial class AddUninvoicedBooking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "uninvoiced_docs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    direction = table.Column<int>(type: "integer", nullable: false),
                    tax_treatment = table.Column<int>(type: "integer", nullable: false),
                    input_date = table.Column<DateOnly>(type: "date", nullable: false),
                    biz_date = table.Column<DateOnly>(type: "date", nullable: false),
                    tax_period = table.Column<int>(type: "integer", nullable: false),
                    counterparty = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    evidence_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    evidence_no = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    biz_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    source = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    remark = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    status = table.Column<int>(type: "integer", nullable: false),
                    voucher_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_uninvoiced_docs", x => x.id);
                    table.ForeignKey(
                        name: "FK_uninvoiced_docs_account_sets_account_set_id",
                        column: x => x.account_set_id,
                        principalTable: "account_sets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "uninvoiced_doc_lines",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    doc_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_number = table.Column<int>(type: "integer", nullable: false),
                    goods_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    tax_rate = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    tax_amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_uninvoiced_doc_lines", x => x.id);
                    table.ForeignKey(
                        name: "FK_uninvoiced_doc_lines_uninvoiced_docs_doc_id",
                        column: x => x.doc_id,
                        principalTable: "uninvoiced_docs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_uninvoiced_doc_lines_doc_id",
                table: "uninvoiced_doc_lines",
                column: "doc_id");

            migrationBuilder.CreateIndex(
                name: "IX_uninvoiced_docs_account_set_id_biz_date",
                table: "uninvoiced_docs",
                columns: new[] { "account_set_id", "biz_date" });

            migrationBuilder.CreateIndex(
                name: "IX_uninvoiced_docs_account_set_id_direction_tax_period",
                table: "uninvoiced_docs",
                columns: new[] { "account_set_id", "direction", "tax_period" });

            migrationBuilder.CreateIndex(
                name: "IX_uninvoiced_docs_account_set_id_status",
                table: "uninvoiced_docs",
                columns: new[] { "account_set_id", "status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "uninvoiced_doc_lines");

            migrationBuilder.DropTable(
                name: "uninvoiced_docs");
        }
    }
}
