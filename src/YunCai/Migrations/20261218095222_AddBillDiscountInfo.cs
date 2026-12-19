using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YunCai.Migrations
{
    /// <inheritdoc />
    public partial class AddBillDiscountInfo : Migration
    {
        /// <inheritdoc />
        // 幂等迁移：开发库可能已建好这些列，用 IF NOT EXISTS 只补缺失部分。
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
ALTER TABLE bills ADD COLUMN IF NOT EXISTS discount_date date;
ALTER TABLE bills ADD COLUMN IF NOT EXISTS discount_rate numeric(10,6);
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
ALTER TABLE bills DROP COLUMN IF EXISTS discount_date;
ALTER TABLE bills DROP COLUMN IF EXISTS discount_rate;
");
        }
    }
}
