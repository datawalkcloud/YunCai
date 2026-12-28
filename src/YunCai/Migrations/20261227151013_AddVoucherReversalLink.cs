using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YunCai.Migrations
{
    /// <inheritdoc />
    public partial class AddVoucherReversalLink : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "reversal_of_voucher_id",
                table: "vouchers",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_vouchers_account_set_id_reversal_of_voucher_id",
                table: "vouchers",
                columns: new[] { "account_set_id", "reversal_of_voucher_id" },
                unique: true,
                filter: "reversal_of_voucher_id IS NOT NULL AND deleted_at IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_vouchers_account_set_id_reversal_of_voucher_id",
                table: "vouchers");

            migrationBuilder.DropColumn(
                name: "reversal_of_voucher_id",
                table: "vouchers");
        }
    }
}
