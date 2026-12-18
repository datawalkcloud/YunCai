using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YunCai.Migrations
{
    /// <inheritdoc />
    public partial class AddAmortizationPlans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "percent",
                table: "closing_template_lines",
                type: "numeric(10,4)",
                nullable: false,
                defaultValue: 100m);

            migrationBuilder.CreateTable(
                name: "amortization_plans",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    debit_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    credit_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    total_amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    period_count = table.Column<int>(type: "integer", nullable: false),
                    start_period = table.Column<int>(type: "integer", nullable: false),
                    summary = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_amortization_plans", x => x.id);
                    table.ForeignKey(
                        name: "FK_amortization_plans_account_sets_account_set_id",
                        column: x => x.account_set_id,
                        principalTable: "account_sets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "amortization_runs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    plan_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period = table.Column<int>(type: "integer", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    voucher_id = table.Column<Guid>(type: "uuid", nullable: false),
                    executed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_amortization_runs", x => x.id);
                    table.ForeignKey(
                        name: "FK_amortization_runs_amortization_plans_plan_id",
                        column: x => x.plan_id,
                        principalTable: "amortization_plans",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_amortization_plans_account_set_id_name",
                table: "amortization_plans",
                columns: new[] { "account_set_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_amortization_runs_plan_id_period",
                table: "amortization_runs",
                columns: new[] { "plan_id", "period" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "amortization_runs");

            migrationBuilder.DropTable(
                name: "amortization_plans");

            migrationBuilder.DropColumn(
                name: "percent",
                table: "closing_template_lines");
        }
    }
}
