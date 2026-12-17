using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace YunCai.Migrations
{
    /// <inheritdoc />
    public partial class AddBiologicalAssetAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 603,
                column: "name",
                value: "受托代销商品款");

            migrationBuilder.InsertData(
                table: "preset_accounts",
                columns: new[] { "id", "category", "code", "direction", "name", "order_no", "parent_code", "standard" },
                values: new object[,]
                {
                    { 1134, 1, "1421", 1, "消耗性生物资产", 274, null, 4 },
                    { 1135, 1, "1623", 1, "公益性生物资产", 275, null, 4 },
                    { 1136, 1, "1421", 1, "消耗性生物资产", 310, null, 5 },
                    { 1137, 1, "1623", 1, "公益性生物资产", 311, null, 5 }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1134);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1135);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1136);

            migrationBuilder.DeleteData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 1137);

            migrationBuilder.UpdateData(
                table: "preset_accounts",
                keyColumn: "id",
                keyValue: 603,
                column: "name",
                value: "受托代湮商品款");
        }
    }
}
