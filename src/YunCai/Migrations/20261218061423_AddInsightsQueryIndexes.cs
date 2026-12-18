using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YunCai.Migrations
{
    /// <inheritdoc />
    public partial class AddInsightsQueryIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_vouchers_date",
                table: "vouchers",
                column: "date",
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_operation_logs_time",
                table: "operation_logs",
                column: "time");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_vouchers_date",
                table: "vouchers");

            migrationBuilder.DropIndex(
                name: "IX_operation_logs_time",
                table: "operation_logs");
        }
    }
}
