using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YunCai.Migrations
{
    /// <inheritdoc />
    public partial class ScopeAssetIndexesByAccountSet : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_fa_runs_period",
                table: "fa_runs");

            migrationBuilder.DropIndex(
                name: "IX_fa_runs_period_run_no",
                table: "fa_runs");

            migrationBuilder.DropIndex(
                name: "IX_fa_rules_category_id_attr_scene_way_effective_from_rule_ver~",
                table: "fa_rules");

            migrationBuilder.DropIndex(
                name: "IX_fa_periods_period",
                table: "fa_periods");

            migrationBuilder.DropIndex(
                name: "IX_fa_opening_batches_batch_no",
                table: "fa_opening_batches");

            migrationBuilder.DropIndex(
                name: "IX_fa_documents_doc_no",
                table: "fa_documents");

            migrationBuilder.DropIndex(
                name: "IX_fa_commands_operation_request_key",
                table: "fa_commands");

            migrationBuilder.CreateIndex(
                name: "IX_fa_runs_account_set_id_period",
                table: "fa_runs",
                columns: new[] { "account_set_id", "period" },
                unique: true,
                filter: "\"status\" = 1");

            migrationBuilder.CreateIndex(
                name: "IX_fa_runs_account_set_id_period_run_no",
                table: "fa_runs",
                columns: new[] { "account_set_id", "period", "run_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_rules_account_set_id_category_id_attr_scene_way_effectiv~",
                table: "fa_rules",
                columns: new[] { "account_set_id", "category_id", "attr", "scene", "way", "effective_from", "rule_version", "line_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_periods_account_set_id_period",
                table: "fa_periods",
                columns: new[] { "account_set_id", "period" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_opening_batches_account_set_id_batch_no",
                table: "fa_opening_batches",
                columns: new[] { "account_set_id", "batch_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_documents_account_set_id_doc_no",
                table: "fa_documents",
                columns: new[] { "account_set_id", "doc_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_commands_account_set_id_operation_request_key",
                table: "fa_commands",
                columns: new[] { "account_set_id", "operation", "request_key" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_fa_runs_account_set_id_period",
                table: "fa_runs");

            migrationBuilder.DropIndex(
                name: "IX_fa_runs_account_set_id_period_run_no",
                table: "fa_runs");

            migrationBuilder.DropIndex(
                name: "IX_fa_rules_account_set_id_category_id_attr_scene_way_effectiv~",
                table: "fa_rules");

            migrationBuilder.DropIndex(
                name: "IX_fa_periods_account_set_id_period",
                table: "fa_periods");

            migrationBuilder.DropIndex(
                name: "IX_fa_opening_batches_account_set_id_batch_no",
                table: "fa_opening_batches");

            migrationBuilder.DropIndex(
                name: "IX_fa_documents_account_set_id_doc_no",
                table: "fa_documents");

            migrationBuilder.DropIndex(
                name: "IX_fa_commands_account_set_id_operation_request_key",
                table: "fa_commands");

            migrationBuilder.CreateIndex(
                name: "IX_fa_runs_period",
                table: "fa_runs",
                column: "period",
                unique: true,
                filter: "\"status\" = 1");

            migrationBuilder.CreateIndex(
                name: "IX_fa_runs_period_run_no",
                table: "fa_runs",
                columns: new[] { "period", "run_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_rules_category_id_attr_scene_way_effective_from_rule_ver~",
                table: "fa_rules",
                columns: new[] { "category_id", "attr", "scene", "way", "effective_from", "rule_version", "line_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_periods_period",
                table: "fa_periods",
                column: "period",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_opening_batches_batch_no",
                table: "fa_opening_batches",
                column: "batch_no",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_documents_doc_no",
                table: "fa_documents",
                column: "doc_no",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fa_commands_operation_request_key",
                table: "fa_commands",
                columns: new[] { "operation", "request_key" },
                unique: true);
        }
    }
}
