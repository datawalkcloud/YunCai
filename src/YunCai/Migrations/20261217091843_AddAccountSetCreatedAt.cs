using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YunCai.Migrations
{
    /// <inheritdoc />
    public partial class AddAccountSetCreatedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "created_at",
                table: "account_sets",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            // 补列默认落到迁移时刻，会让存量账套的增长曲线全部堆在今天。
            // 用「该账套最早创建的成员」（创建者与建账同事务写入）回填真实建账时间；无成员的极端情况保留 now()。
            migrationBuilder.Sql(
                """
                UPDATE account_sets a
                SET created_at = m.min_created
                FROM (
                    SELECT account_set_id, MIN(created_at) AS min_created
                    FROM account_set_members
                    GROUP BY account_set_id
                ) m
                WHERE a.id = m.account_set_id;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "created_at",
                table: "account_sets");
        }
    }
}
