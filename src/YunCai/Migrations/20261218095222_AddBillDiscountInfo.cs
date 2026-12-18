using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YunCai.Migrations
{
    /// <inheritdoc />
    public partial class AddBillDiscountInfo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "discount_date",
                table: "bills",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "discount_rate",
                table: "bills",
                type: "numeric(10,6)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "discount_date",
                table: "bills");

            migrationBuilder.DropColumn(
                name: "discount_rate",
                table: "bills");
        }
    }
}
