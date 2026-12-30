using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YunCai.Migrations
{
    /// <inheritdoc />
    public partial class AddBankJournalConnection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "bank_code",
                table: "journals",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "bank_import_key",
                table: "journal_entries",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_journal_entries_journal_id_bank_import_key",
                table: "journal_entries",
                columns: new[] { "journal_id", "bank_import_key" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_journal_entries_journal_id_bank_import_key",
                table: "journal_entries");

            migrationBuilder.DropColumn(
                name: "bank_code",
                table: "journals");

            migrationBuilder.DropColumn(
                name: "bank_import_key",
                table: "journal_entries");
        }
    }
}
