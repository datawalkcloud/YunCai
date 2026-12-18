using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YunCai.Migrations
{
    /// <inheritdoc />
    public partial class AddInvoiceEntryEnhancements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "department_id",
                table: "invoices",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "employee_id",
                table: "invoices",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "partner_tax_no",
                table: "invoices",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "project_id",
                table: "invoices",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "voucher_template_id",
                table: "invoices",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "stamp_tax_item",
                table: "invoice_lines",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "stamp_tax_subitem",
                table: "invoice_lines",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "tax_item",
                table: "invoice_lines",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "tax_method",
                table: "invoice_lines",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "department_id",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "employee_id",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "partner_tax_no",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "project_id",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "voucher_template_id",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "stamp_tax_item",
                table: "invoice_lines");

            migrationBuilder.DropColumn(
                name: "stamp_tax_subitem",
                table: "invoice_lines");

            migrationBuilder.DropColumn(
                name: "tax_item",
                table: "invoice_lines");

            migrationBuilder.DropColumn(
                name: "tax_method",
                table: "invoice_lines");
        }
    }
}
