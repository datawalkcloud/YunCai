using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YunCai.Migrations
{
    /// <inheritdoc />
    public partial class UnifyVoucherTemplates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 注意：AddColumn 的 defaultValue 只作用于「迁移时已存在的行」的 ALTER 回填，
            // 不对应领域模型默认（快照未记录 HasDefaultValue）。这些值必须等于领域默认，
            // 否则历史手工凭证模板会被静默停用、手工模板行的取值来源落到非法枚举 0、比例归零。
            migrationBuilder.AddColumn<int>(
                name: "direction",
                table: "voucher_templates",
                type: "integer",
                nullable: false,
                defaultValue: 0); // TemplateDirection.Any，合法

            migrationBuilder.AddColumn<string>(
                name: "goods_keywords",
                table: "voucher_templates",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_enabled",
                table: "voucher_templates",
                type: "boolean",
                nullable: false,
                defaultValue: true); // 领域默认：新建即启用，历史手工模板不得因迁移被停用

            migrationBuilder.AddColumn<string>(
                name: "partner_keywords",
                table: "voucher_templates",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "priority",
                table: "voucher_templates",
                type: "integer",
                nullable: false,
                defaultValue: 100); // 领域默认：VoucherTemplate 构造即 100

            migrationBuilder.AddColumn<string>(
                name: "summary",
                table: "voucher_templates",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "summary_keywords",
                table: "voucher_templates",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "type_keywords",
                table: "voucher_templates",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ratio",
                table: "voucher_template_lines",
                type: "numeric(9,4)",
                nullable: false,
                defaultValue: 100m); // 领域默认：100＝全额

            migrationBuilder.AddColumn<int>(
                name: "value_source",
                table: "voucher_template_lines",
                type: "integer",
                nullable: false,
                defaultValue: 1); // 领域默认：TemplateValueSource.EntryAmount（0 非合法枚举）

            migrationBuilder.CreateIndex(
                name: "IX_voucher_templates_account_set_id_priority",
                table: "voucher_templates",
                columns: new[] { "account_set_id", "priority" });

            // 把旧的「发票凭证模板」迁移进统一模板表：一张旧模板＝一条 voucher_templates + 至多三条 voucher_template_lines
            // （对方＝价税合计、收入或商品＝发票金额、税额＝税额）。
            //
            // 重名处理：源名称可能同时与「既有手工模板」和「本次迁移先前生成的名称」相撞（例如库中已存在
            // 「销售收入」与「销售收入（发票）」，再迁移名为「销售收入」的发票模板时，简单加一个「（发票）」后缀会撞唯一索引）。
            // 故按「原名 → 原名（发票） → 原名（发票）2 → 原名（发票）3 …」连续编号取首个未被占用者；
            // 占用集合同时包含既有 voucher_templates 与本次迁移逐行登记的新名，确保组内也不互相撞名。
            //
            // 关键：voucher_templates 直接复用旧发票模板的主键 id（两表 id 均为随机 v4，不会与手工模板相撞），
            // 这样 invoices.voucher_template_id（无外键、仅普通 Guid 列）迁移后仍天然指向同一条模板，历史关联不丢。
            // 同时把「哪些 id 来自旧发票模板 + 原始名称」落到真实映射表，供 Down 精确还原（含被改名加后缀的）。
            migrationBuilder.Sql("""
                CREATE TABLE invoice_voucher_template_unify_map (
                    id uuid NOT NULL PRIMARY KEY,
                    original_name text NOT NULL
                );

                -- 已占用名称集合：既有统一模板 + 本次迁移逐行新登记的名字，供连续编号去重同时覆盖两类冲突。
                CREATE TEMP TABLE _ivt_taken ON COMMIT DROP AS
                SELECT account_set_id, name FROM voucher_templates;

                DO $$
                DECLARE
                    r RECORD;
                    cand text;
                    idx int;
                BEGIN
                    FOR r IN
                        SELECT id,
                               account_set_id,
                               name,
                               CASE direction WHEN 1 THEN 3 WHEN 2 THEN 2 ELSE 4 END AS type,
                               direction,
                               goods_keywords,
                               partner_keywords,
                               type_keywords,
                               priority,
                               is_enabled,
                               counter_account_id,
                               subject_account_id,
                               tax_account_id
                        FROM invoice_voucher_templates
                        ORDER BY account_set_id, name, id
                    LOOP
                        -- 从原名起，逐个后缀试探，取首个未占用名。
                        cand := r.name;
                        idx := 0;
                        WHILE EXISTS (SELECT 1 FROM _ivt_taken tk
                                      WHERE tk.account_set_id = r.account_set_id AND tk.name = cand)
                        LOOP
                            idx := idx + 1;
                            IF idx = 1 THEN
                                cand := r.name || '（发票）';
                            ELSE
                                cand := r.name || '（发票）' || idx;
                            END IF;
                        END LOOP;

                        INSERT INTO _ivt_taken (account_set_id, name) VALUES (r.account_set_id, cand);
                        INSERT INTO invoice_voucher_template_unify_map (id, original_name) VALUES (r.id, r.name);

                        INSERT INTO voucher_templates
                            (id, account_set_id, name, type, direction, summary, summary_keywords,
                             goods_keywords, partner_keywords, type_keywords, priority, is_enabled)
                        VALUES
                            (r.id, r.account_set_id, cand, r.type, r.direction, NULL, NULL,
                             r.goods_keywords, r.partner_keywords, r.type_keywords, r.priority, r.is_enabled);

                        -- 对方科目行：销项记借方（应收），进项记贷方（应付）；取值来源＝价税合计。
                        IF r.counter_account_id IS NOT NULL THEN
                            INSERT INTO voucher_template_lines
                                (id, template_id, line_number, summary, account_id, is_debit, value_source, ratio)
                            VALUES (gen_random_uuid(), r.id, 1, cand, r.counter_account_id, (r.direction = 1), 4, 100);
                        END IF;

                        -- 收入 / 商品科目行：销项记贷方，进项记借方；取值来源＝发票金额。
                        IF r.subject_account_id IS NOT NULL THEN
                            INSERT INTO voucher_template_lines
                                (id, template_id, line_number, summary, account_id, is_debit, value_source, ratio)
                            VALUES (gen_random_uuid(), r.id, 2, cand, r.subject_account_id, (r.direction = 2), 2, 100);
                        END IF;

                        -- 税额科目行：销项记贷方（销项税额），进项记借方（进项税额）；取值来源＝税额。
                        IF r.tax_account_id IS NOT NULL THEN
                            INSERT INTO voucher_template_lines
                                (id, template_id, line_number, summary, account_id, is_debit, value_source, ratio)
                            VALUES (gen_random_uuid(), r.id, 3, cand, r.tax_account_id, (r.direction = 2), 3, 100);
                        END IF;
                    END LOOP;
                END $$;
                """);

            migrationBuilder.DropTable(
                name: "invoice_voucher_templates");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // 回滚需真正还原：先用仍存在的迁移列把统一模板重建为旧发票模板，再删掉迁移期间写入的统一模板行，
            // 最后移除新增列与映射表。顺序不可颠倒——重建 + 回填必须在 DropColumn 之前完成。
            migrationBuilder.CreateTable(
                name: "invoice_voucher_templates",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    counter_account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    direction = table.Column<int>(type: "integer", nullable: false),
                    goods_keywords = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    is_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    partner_keywords = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    priority = table.Column<int>(type: "integer", nullable: false),
                    subject_account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    tax_account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    type_keywords = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_invoice_voucher_templates", x => x.id);
                    table.ForeignKey(
                        name: "FK_invoice_voucher_templates_account_sets_account_set_id",
                        column: x => x.account_set_id,
                        principalTable: "account_sets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.Sql("""
                -- 按映射表定位迁移进来的模板，三档科目按取值来源回填，名称用原始名（去掉「（发票）」后缀的影响）。
                INSERT INTO invoice_voucher_templates
                    (id, account_set_id, name, direction, goods_keywords, is_enabled, partner_keywords,
                     priority, subject_account_id, tax_account_id, type_keywords, counter_account_id)
                SELECT v.id, v.account_set_id, m.original_name, v.direction, v.goods_keywords, v.is_enabled,
                       v.partner_keywords, v.priority,
                       (SELECT l.account_id FROM voucher_template_lines l WHERE l.template_id = v.id AND l.value_source = 2 LIMIT 1),
                       (SELECT l.account_id FROM voucher_template_lines l WHERE l.template_id = v.id AND l.value_source = 3 LIMIT 1),
                       v.type_keywords,
                       (SELECT l.account_id FROM voucher_template_lines l WHERE l.template_id = v.id AND l.value_source = 4 LIMIT 1)
                FROM voucher_templates v
                JOIN invoice_voucher_template_unify_map m ON m.id = v.id;

                -- 删除迁移期间写入的统一模板及其模板行（先删行再删主，避免外键约束）。
                DELETE FROM voucher_template_lines
                WHERE template_id IN (SELECT id FROM invoice_voucher_template_unify_map);

                DELETE FROM voucher_templates
                WHERE id IN (SELECT id FROM invoice_voucher_template_unify_map);
                """);

            migrationBuilder.DropIndex(
                name: "IX_voucher_templates_account_set_id_priority",
                table: "voucher_templates");

            migrationBuilder.DropColumn(
                name: "direction",
                table: "voucher_templates");

            migrationBuilder.DropColumn(
                name: "goods_keywords",
                table: "voucher_templates");

            migrationBuilder.DropColumn(
                name: "is_enabled",
                table: "voucher_templates");

            migrationBuilder.DropColumn(
                name: "partner_keywords",
                table: "voucher_templates");

            migrationBuilder.DropColumn(
                name: "priority",
                table: "voucher_templates");

            migrationBuilder.DropColumn(
                name: "summary",
                table: "voucher_templates");

            migrationBuilder.DropColumn(
                name: "summary_keywords",
                table: "voucher_templates");

            migrationBuilder.DropColumn(
                name: "type_keywords",
                table: "voucher_templates");

            migrationBuilder.DropColumn(
                name: "ratio",
                table: "voucher_template_lines");

            migrationBuilder.DropColumn(
                name: "value_source",
                table: "voucher_template_lines");

            migrationBuilder.Sql("DROP TABLE IF EXISTS invoice_voucher_template_unify_map;");

            migrationBuilder.CreateIndex(
                name: "IX_invoice_voucher_templates_account_set_id_name",
                table: "invoice_voucher_templates",
                columns: new[] { "account_set_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_invoice_voucher_templates_account_set_id_priority",
                table: "invoice_voucher_templates",
                columns: new[] { "account_set_id", "priority" });
        }
    }
}
