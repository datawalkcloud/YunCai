using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YunCai.Migrations
{
    /// <inheritdoc />
    public partial class AccountSetNameNotGlobalUnique : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_account_sets_name",
                table: "account_sets");

            migrationBuilder.CreateIndex(
                name: "IX_account_sets_name",
                table: "account_sets",
                column: "name");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_account_sets_name",
                table: "account_sets");

            migrationBuilder.CreateIndex(
                name: "IX_account_sets_name",
                table: "account_sets",
                column: "name",
                unique: true);
        }
    }
}
