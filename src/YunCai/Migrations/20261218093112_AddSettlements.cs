using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YunCai.Migrations
{
    /// <inheritdoc />
    public partial class AddSettlements : Migration
    {
        /// <inheritdoc />
        // 幂等迁移：开发库可能已建好这些表/索引/外键，用 IF NOT EXISTS + 异常吞掉重复约束，只补缺失部分。
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
CREATE TABLE IF NOT EXISTS settlements (
    id uuid NOT NULL,
    account_set_id uuid NOT NULL,
    assist_type integer NOT NULL,
    assist_item_id uuid NOT NULL,
    date date NOT NULL,
    memo character varying(200) NOT NULL,
    CONSTRAINT PK_settlements PRIMARY KEY (id)
);
CREATE TABLE IF NOT EXISTS settlement_allocations (
    id uuid NOT NULL,
    settlement_id uuid NOT NULL,
    voucher_entry_id uuid NOT NULL,
    amount numeric(18,2) NOT NULL,
    CONSTRAINT PK_settlement_allocations PRIMARY KEY (id)
);
DO $$ BEGIN
    ALTER TABLE settlements ADD CONSTRAINT FK_settlements_account_sets_account_set_id
        FOREIGN KEY (account_set_id) REFERENCES account_sets (id) ON DELETE RESTRICT;
EXCEPTION WHEN duplicate_object THEN NULL; END $$;
DO $$ BEGIN
    ALTER TABLE settlement_allocations ADD CONSTRAINT FK_settlement_allocations_settlements_settlement_id
        FOREIGN KEY (settlement_id) REFERENCES settlements (id) ON DELETE CASCADE;
EXCEPTION WHEN duplicate_object THEN NULL; END $$;
CREATE INDEX IF NOT EXISTS IX_settlement_allocations_settlement_id ON settlement_allocations (settlement_id);
CREATE INDEX IF NOT EXISTS IX_settlement_allocations_voucher_entry_id ON settlement_allocations (voucher_entry_id);
CREATE INDEX IF NOT EXISTS IX_settlements_account_set_id_assist_type_assist_item_id ON settlements (account_set_id, assist_type, assist_item_id);
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DROP TABLE IF EXISTS settlement_allocations;
DROP TABLE IF EXISTS settlements;
");
        }
    }
}
