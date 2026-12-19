using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YunCai.Migrations
{
    /// <inheritdoc />
    public partial class AddInvoiceCodeAndLineFields : Migration
    {
        /// <inheritdoc />
        // 幂等迁移：开发库可能已由手工/半途中建好这些列，用 IF NOT EXISTS 只补真正缺失的部分，避免 42701 重复列冲突。
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
ALTER TABLE invoices ADD COLUMN IF NOT EXISTS invoice_code character varying(20);
ALTER TABLE invoice_lines ADD COLUMN IF NOT EXISTS quantity numeric(18,8);
ALTER TABLE invoice_lines ADD COLUMN IF NOT EXISTS spec character varying(100);
ALTER TABLE invoice_lines ADD COLUMN IF NOT EXISTS unit character varying(20);
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
ALTER TABLE invoices DROP COLUMN IF EXISTS invoice_code;
ALTER TABLE invoice_lines DROP COLUMN IF EXISTS quantity;
ALTER TABLE invoice_lines DROP COLUMN IF EXISTS spec;
ALTER TABLE invoice_lines DROP COLUMN IF EXISTS unit;
");
        }
    }
}
