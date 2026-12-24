using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YunCai.Migrations
{
    /// <inheritdoc />
    public partial class AddAccountOpeningAssistLines : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "opening_credit_accum",
                table: "accounts",
                type: "numeric(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "opening_debit_accum",
                table: "accounts",
                type: "numeric(18,2)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "account_opening_assist_lines",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    currency_id = table.Column<Guid>(type: "uuid", nullable: false),
                    combo_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false, defaultValue: ""),
                    opening_balance = table.Column<decimal>(type: "numeric(18,2)", nullable: false, defaultValue: 0m),
                    opening_quantity = table.Column<decimal>(type: "numeric(20,8)", nullable: false, defaultValue: 0m),
                    debit_accum = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    credit_accum = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    foreign_amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false, defaultValue: 0m),
                    exchange_rate = table.Column<decimal>(type: "numeric(20,8)", nullable: false, defaultValue: 0m),
                    convert_type = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    version = table.Column<int>(type: "integer", nullable: false, defaultValue: 0)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_account_opening_assist_lines", x => x.id);
                    table.ForeignKey(
                        name: "FK_account_opening_assist_lines_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_account_opening_assist_lines_account_id_currency_id_combo_k~",
                table: "account_opening_assist_lines",
                columns: new[] { "account_id", "currency_id", "combo_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_account_opening_assist_lines_account_set_id_account_id",
                table: "account_opening_assist_lines",
                columns: new[] { "account_set_id", "account_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "account_opening_assist_lines");

            migrationBuilder.DropColumn(
                name: "opening_credit_accum",
                table: "accounts");

            migrationBuilder.DropColumn(
                name: "opening_debit_accum",
                table: "accounts");
        }
    }
}
