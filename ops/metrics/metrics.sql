-- 云财运营指标取数（生产库 yuncai_pro，只读）
-- 输出单行 JSON：meta / daily / scalar / tables / notes。
-- daily = 按北京自然日的明细（近 60 天），scalar = 存量快照与比率；
-- 「昨日 / 近 7 日 / 上一个 7 日 / 环比」由 ops/metrics/report.mjs 计算，指标口径见 notes。
-- 注意：vouchers / journal_entries / account_sets 无 created_at 列，「新增」有日期口径与录入口径两种。
with w as (
    select (timezone('Asia/Shanghai', now()))::date as d0,
           (timezone('Asia/Shanghai', now()))::date - 60 as from_d
),
-- 录入类指标：审计日志里「新增 X 记录」，批量导入会被合并（见 notes）
ent(k, d) as (
    select case entity_type
        when 'Voucher' then 'vch_created'
        when 'JournalEntry' then 'je_created'
        when 'Invoice' then 'inv_created'
        when 'AccountSet' then 'aset_created'
        when 'Employee' then 'emp_created'
        when 'FixedAsset' then 'asset_created'
        when 'Journal' then 'journal_created'
        when 'Transfer' then 'transfer_created'
        when 'CustomReport' then 'crep_created'
        else null end,
        (time at time zone 'Asia/Shanghai')::date
    from operation_logs, w
    where log like '新增%' and (time at time zone 'Asia/Shanghai')::date >= w.from_d
),
daily(k, d, v) as (
    select 'new_users', (created_at at time zone 'Asia/Shanghai')::date, count(*)::numeric from users, w group by 2
    union all
    select 'new_members', (created_at at time zone 'Asia/Shanghai')::date, count(*)::numeric from account_set_members, w group by 2
    union all
    select 'active_login', (last_login_at at time zone 'Asia/Shanghai')::date, count(*)::numeric from users, w where last_login_at is not null group by 2
    union all
    select 'active_ops', (time at time zone 'Asia/Shanghai')::date, count(distinct user_id)::numeric from operation_logs, w group by 2
    union all
    select 'ops_count', (time at time zone 'Asia/Shanghai')::date, count(*)::numeric from operation_logs, w group by 2
    union all
    select 'ops_bulk', (time at time zone 'Asia/Shanghai')::date, count(*)::numeric from operation_logs, w where module = '批量' group by 2
    union all
    select 'closing_ops', (time at time zone 'Asia/Shanghai')::date, count(*)::numeric from operation_logs, w where module = '期末结转' group by 2
    union all
    select 'vch_biz', date, count(*)::numeric from vouchers, w where deleted_at is null and date >= from_d group by 2
    union all
    select 'vch_posted', date, count(*)::numeric from vouchers, w where deleted_at is null and status = 3 and date >= from_d group by 2
    union all
    select 'vch_draft', date, count(*)::numeric from vouchers, w where deleted_at is null and status = 1 and date >= from_d group by 2
    union all
    select 'vch_entries', v.date, count(*)::numeric from voucher_entries e join vouchers v on v.id = e.voucher_id and v.deleted_at is null, w where v.date >= from_d group by 2
    union all
    select 'vch_debit', v.date, sum(e.debit) from voucher_entries e join vouchers v on v.id = e.voucher_id and v.deleted_at is null, w where v.date >= from_d group by 2
    union all
    select 'vch_credit', v.date, sum(e.credit) from voucher_entries e join vouchers v on v.id = e.voucher_id and v.deleted_at is null, w where v.date >= from_d group by 2
    union all
    select 'je_biz', j.date, count(*)::numeric from journal_entries j join journals o on o.id = j.journal_id, w where j.date >= from_d group by 2
    union all
    select 'je_income', j.date, sum(j.income) from journal_entries j join journals o on o.id = j.journal_id, w where j.date >= from_d group by 2
    union all
    select 'je_expense', j.date, sum(j.expense) from journal_entries j join journals o on o.id = j.journal_id, w where j.date >= from_d group by 2
    union all
    select 'transfer_biz', t.date, count(*)::numeric from transfers t, w where t.date >= from_d group by 2
    union all
    select 'inv_issue', issue_date, count(*)::numeric from invoices, w where issue_date >= from_d group by 2
    union all
    select 'inv_sales', issue_date, count(*)::numeric from invoices, w where direction = 1 and issue_date >= from_d group by 2
    union all
    select 'inv_purchase', issue_date, count(*)::numeric from invoices, w where direction = 2 and issue_date >= from_d group by 2
    union all
    select 'inv_amount', i.issue_date, sum(l.amount + l.tax_amount) from invoice_lines l join invoices i on i.id = l.invoice_id, w where i.issue_date >= from_d group by 2
    union all
    select 'expense_bill', (created_at at time zone 'Asia/Shanghai')::date, count(*)::numeric from expense_bills, w group by 2
    union all
    select 'expense_amount', (created_at at time zone 'Asia/Shanghai')::date, sum(amount) from expense_bills, w group by 2
    union all
    select 'archive_new', (uploaded_at at time zone 'Asia/Shanghai')::date, count(*)::numeric from archive_items, w group by 2
    union all
    select 'custom_report_new', (created_at at time zone 'Asia/Shanghai')::date, count(*)::numeric from custom_reports, w group by 2
    union all
    select 'budget_new', (created_at at time zone 'Asia/Shanghai')::date, count(*)::numeric from budgets, w group by 2
    union all
    select 'tax_task', (submitted_at at time zone 'Asia/Shanghai')::date, count(*)::numeric from tax_tasks, w group by 2
    union all
    select 'tax_fail', (submitted_at at time zone 'Asia/Shanghai')::date, count(*)::numeric from tax_tasks, w where status = 1 group by 2
    union all
    select k, d, count(*)::numeric from ent where k is not null group by k, d
),
ops_set(account_set_id, last_day) as (
    select account_set_id, max((time at time zone 'Asia/Shanghai')::date)
    from operation_logs where account_set_id is not null group by account_set_id
),
vch_bal(id, lines, debit, credit, d) as (
    select v.id, count(e.id), coalesce(sum(e.debit), 0), coalesce(sum(e.credit), 0), max(v.date)
    from vouchers v left join voucher_entries e on e.voucher_id = v.id
    where v.deleted_at is null group by v.id
),
scalar(k, v) as (
    select 'users_total', count(*)::numeric from users
    union all
    select 'phone_rate', round(100.0 * count(*) filter (where coalesce(phone, '') <> '') / nullif(count(*), 0), 1) from users
    union all
    select 'users_deactivated', count(*) filter (where not is_active)::numeric from users
    union all
    select 'users_with_sets', count(distinct user_id)::numeric from account_set_members where user_id is not null
    union all
    select 'sets_total', count(*)::numeric from account_sets
    union all
    select 'members_total', count(*)::numeric from account_set_members
    union all
    select 'closed_this_month', count(*) filter (where closed_period = to_char(current_date at time zone 'Asia/Shanghai', 'YYYYMM')::int)::numeric from account_sets
    union all
    select 'audit_on', count(*) filter (where voucher_audit_required)::numeric from account_sets
    union all
    select 'funds_on', count(*) filter (where funds_module_enabled)::numeric from account_sets
    union all
    select 'silent_sets_30d', count(*) filter (where s.last_day is null or s.last_day < (select d0 from w) - 30)::numeric from account_sets a left join ops_set s on s.account_set_id = a.id
    union all
    select 'never_used_sets', count(*) filter (where s.last_day is null)::numeric from account_sets a left join ops_set s on s.account_set_id = a.id
    union all
    select 'sets_with_voucher', count(*) filter (where exists (select 1 from vouchers v where v.account_set_id = a.id and v.deleted_at is null))::numeric from account_sets a
    union all
    select 'vouchers_total', count(*)::numeric from vouchers where deleted_at is null
    union all
    select 'vouchers_deleted', count(*)::numeric from vouchers where deleted_at is not null
    union all
    select 'vch_posted_rate', round(100.0 * count(*) filter (where status = 3) / nullif(count(*), 0), 1) from vouchers where deleted_at is null
    union all
    select 'vch_avg_lines', round(avg(lines) filter (where lines > 0), 1) from vch_bal
    union all
    select 'vch_unbalanced', count(*) filter (where lines > 0 and debit <> credit)::numeric from vch_bal
    union all
    select 'vch_empty', count(*) filter (where lines = 0)::numeric from vch_bal
    union all
    select 'vch_future_date', count(*) filter (where d > (select d0 from w))::numeric from vch_bal
    union all
    select 'voucher_entries_total', count(*)::numeric from voucher_entries
    union all
    select 'accounts_total', count(*)::numeric from accounts
    union all
    select 'journals_total', count(*)::numeric from journals
    union all
    select 'journal_entries_total', count(*)::numeric from journal_entries
    union all
    select 'je_voucher_rate', round(100.0 * count(*) filter (where voucher_id is not null) / nullif(count(*), 0), 1) from journal_entries
    union all
    select 'transfers_total', count(*)::numeric from transfers
    union all
    select 'invoices_total', count(*)::numeric from invoices
    union all
    select 'inv_voucher_rate', round(100.0 * count(*) filter (where voucher_id is not null) / nullif(count(*), 0), 1) from invoices
    union all
    select 'invoice_lines_total', count(*)::numeric from invoice_lines
    union all
    select 'inv_amount_total', coalesce(sum(amount + tax_amount), 0) from invoice_lines
    union all
    select 'employees_total', count(*)::numeric from employees
    union all
    select 'assets_total', count(*)::numeric from fixed_assets
    union all
    select 'assets_origin_value', coalesce(sum(origin_value), 0) from fixed_assets
    union all
    select 'salary_bills_total', count(*)::numeric from salary_bills
    union all
    select 'salary_this_month', count(*)::numeric from salary_bills where period = to_char(current_date at time zone 'Asia/Shanghai', 'YYYYMM')::int
    union all
    select 'expense_bills_total', count(*)::numeric from expense_bills
    union all
    select 'bills_total', count(*)::numeric from bills
    union all
    select 'archive_items_total', count(*)::numeric from archive_items
    union all
    select 'custom_reports_total', count(*)::numeric from custom_reports
    union all
    select 'budgets_total', count(*)::numeric from budgets
    union all
    select 'tax_tasks_total', count(*)::numeric from tax_tasks
    union all
    select 'tax_fail_total', count(*) filter (where status = 1)::numeric from tax_tasks
    union all
    select 'voucher_attachments', count(*)::numeric from voucher_attachments
    union all
    select 'attach_mb', round(coalesce(sum(size_bytes), 0) / 1048576.0, 1) from voucher_attachments
    union all
    select 'db_size_mb', round(pg_database_size(current_database()) / 1048576.0, 1)
),
sets_top(name, company, vch_total, c7, cg7, last_day, closed_period) as (
    select a.name, a.company_name,
        (select count(*) from vouchers v where v.account_set_id = a.id and v.deleted_at is null)::int,
        (select count(*) from operation_logs o where o.account_set_id = a.id and (o.time at time zone 'Asia/Shanghai')::date between (select d0 from w) - 7 and (select d0 from w) - 1)::int,
        (select count(*) from operation_logs o where o.account_set_id = a.id and (o.time at time zone 'Asia/Shanghai')::date between (select d0 from w) - 14 and (select d0 from w) - 8)::int,
        (select to_char(max((o.time at time zone 'Asia/Shanghai')::date), 'MM-DD') from operation_logs o where o.account_set_id = a.id),
        a.closed_period
    from account_sets a order by 4 desc, 3 desc, a.name limit 10
),
users_top(name, reg, login, c7, cg7, sets) as (
    select coalesce(nullif(u.display_name, ''), u.username),
        to_char((u.created_at at time zone 'Asia/Shanghai')::date, 'MM-DD'),
        coalesce(to_char((u.last_login_at at time zone 'Asia/Shanghai')::date, 'MM-DD'), '—'),
        (select count(*) from operation_logs o where o.user_id = u.id and (o.time at time zone 'Asia/Shanghai')::date between (select d0 from w) - 7 and (select d0 from w) - 1)::int,
        (select count(*) from operation_logs o where o.user_id = u.id and (o.time at time zone 'Asia/Shanghai')::date between (select d0 from w) - 14 and (select d0 from w) - 8)::int,
        (select count(distinct m.account_set_id) from account_set_members m where m.user_id = u.id)::int
    from users u order by 4 desc, u.last_login_at desc nulls last limit 10
),
sizes(name, rows, size) as (
    select relname, coalesce(n_live_tup, 0), pg_size_pretty(pg_total_relation_size(relid))
    from pg_stat_user_tables order by pg_total_relation_size(relid) desc limit 14
)
select json_build_object(
    'meta', json_build_object(
        'db', current_database(),
        'generated_at', to_char(now() at time zone 'Asia/Shanghai', 'YYYY-MM-DD HH24:MI:SS'),
        'report_date', (select d0 from w)::text,
        'first_op_log', (select min(time)::date from operation_logs)::text,
        'last_op_log', (select max(time)::date from operation_logs)::text,
        'db_version', split_part(version(), ' ', 2)
    ),
    'daily', (select json_agg(json_build_object('k', k, 'd', d::text, 'v', round(v::numeric, 2)) order by k, d) from daily),
    'scalar', (select json_agg(json_build_object('k', k, 'v', v) order by k) from scalar),
    'tables', json_build_object(
        'sets', (select coalesce(json_agg(row_to_json(t)), '[]'::json) from sets_top t),
        'users', (select coalesce(json_agg(row_to_json(t)), '[]'::json) from users_top t),
        'sizes', (select coalesce(json_agg(row_to_json(t)), '[]'::json) from sizes t)
    ),
    'notes', json_build_array(
        '日期口径按北京时间自然日：近 7 日 = 昨天往前 7 天，上一个 7 日 = 再往前 7 天。',
        'vouchers / journal_entries / account_sets 没有 created_at 列，所以凭证和流水各有两种「新增」口径：日期口径按票面/流水日期（可回溯历史），录入口径按写库时间（反映当天真实产出，补录会计入当天）。',
        '录入口径全部来自 operation_logs（审计拦截器写入），最早数据见 meta.first_op_log；那之前无法按天回溯。',
        '批量导入超过阈值时多条变更会被合并成一条「批量数据变更」日志，录入口径会偏低，配合「批量变更」次数量级看。',
        'active_login 取 users.last_login_at，该列每次登录被覆盖，只有「昨日」可信；按天回溯活跃请用 active_ops（当天写过数据的人）。',
        'silent_sets_30d / never_used_sets 以 operation_logs 为活动依据，同样受 first_op_log 起点的限制。'
    )
)::text;
