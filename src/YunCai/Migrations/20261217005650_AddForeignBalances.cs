using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YunCai.Migrations
{
    /// <inheritdoc />
    public partial class AddForeignBalances : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "convert_type",
                table: "voucher_entries",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "currency_id",
                table: "voucher_entries",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "exchange_rate",
                table: "voucher_entries",
                type: "numeric(20,8)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "foreign_amount",
                table: "voucher_entries",
                type: "numeric(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "convert_type",
                table: "account_currencies",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "exchange_rate",
                table: "account_currencies",
                type: "numeric(20,8)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "foreign_amount",
                table: "account_currencies",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "convert_type",
                table: "voucher_entries");

            migrationBuilder.DropColumn(
                name: "currency_id",
                table: "voucher_entries");

            migrationBuilder.DropColumn(
                name: "exchange_rate",
                table: "voucher_entries");

            migrationBuilder.DropColumn(
                name: "foreign_amount",
                table: "voucher_entries");

            migrationBuilder.DropColumn(
                name: "convert_type",
                table: "account_currencies");

            migrationBuilder.DropColumn(
                name: "exchange_rate",
                table: "account_currencies");

            migrationBuilder.DropColumn(
                name: "foreign_amount",
                table: "account_currencies");
        }
    }
}
