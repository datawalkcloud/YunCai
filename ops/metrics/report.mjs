#!/usr/bin/env node
// 云财运营日报渲染器：读取生产库取数结果（latest.b64 或 latest.json），按天窗口计算环比，输出自包含 HTML。
// 用法：node ops/metrics/report.mjs [输入文件] [输出目录]
import { readFileSync, writeFileSync, mkdirSync, existsSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import zlib from 'node:zlib';

const HERE = dirname(new URL(import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, '$1'));
const input = process.argv[2] || join(HERE, 'out', 'latest.b64');
const outDir = process.argv[3] || join(HERE, 'out');

function loadJson(path) {
    const raw = readFileSync(path, 'utf8').trim();
    if (/\.b64$/i.test(path) || !raw.startsWith('{')) {
        const bin = Buffer.from(raw.replace(/\s+/g, ''), 'base64');
        return JSON.parse(zlib.gunzipSync(bin).toString('utf8'));
    }
    return JSON.parse(raw);
}

const data = loadJson(input);
const day = data.daily ?? [];
const scalar = Object.fromEntries((data.scalar ?? []).map(r => [r.k, r.v]));
const meta = data.meta ?? {};
const tables = data.tables ?? {};

// ---------- 日期窗口（北京时间自然日） ----------
const D0 = parseDate(meta.report_date || todayStr());
function parseDate(s) {
    const [y, m, d] = s.split('-').map(Number);
    return Date.UTC(y, m - 1, d);
}
function toStr(ts) {
    return new Date(ts).toISOString().slice(0, 10);
}
function todayStr() {
    return toStr(Date.now() + 8 * 3600 * 1000);
}
const DAY = 86400000;
const yesterday = D0 - DAY;
const dayBefore = D0 - 2 * DAY;
const last7 = [D0 - 7 * DAY, D0 - 1 * DAY];
const prev7 = [D0 - 14 * DAY, D0 - 8 * DAY];
const trendFrom = D0 - 13 * DAY;

const series = new Map();
for (const row of day) {
    if (!series.has(row.k)) series.set(row.k, new Map());
    series.get(row.k).set(row.d, Number(row.v) || 0);
}
function sumOn(key, dateStr) {
    return series.get(key)?.get(dateStr) ?? 0;
}
function sumRange(key, [from, to]) {
    let total = 0;
    for (let t = from; t <= to; t += DAY) total += sumOn(key, toStr(t));
    return total;
}

// ---------- 格式化 ----------
function num(v, decimals) {
    if (v === null || v === undefined || Number.isNaN(v)) return '—';
    const fixed = decimals !== undefined ? Math.abs(v) >= 1 || decimals > 0
        : Number.isInteger(v);
    const digits = decimals !== undefined ? decimals : (fixed ? 0 : 2);
    return v.toLocaleString('zh-CN', { minimumFractionDigits: digits, maximumFractionDigits: digits });
}
const int = v => num(v, 0);
const money = v => (Math.abs(v) >= 100000 ? num(v / 10000, 1) + ' 万' : num(v, 2));
const pct = v => (v === null || v === undefined ? '—' : num(v, 1) + '%');

function delta(cur, base) {
    if (!base) return cur ? { text: '新增', cls: 'up' } : { text: '—', cls: 'flat' };
    const r = ((cur - base) / Math.abs(base)) * 100;
    const cls = r > 0.5 ? 'up' : r < -0.5 ? 'down' : 'flat';
    return { text: (r > 0 ? '+' : '') + num(r, 1) + '%', cls };
}

function sparkline(key, color) {
    const pts = [];
    for (let t = trendFrom; t <= D0; t += DAY) pts.push(sumOn(key, toStr(t)));
    const max = Math.max(...pts, 1);
    const w = 132, h = 30, pad = 2;
    const step = (w - pad * 2) / (pts.length - 1);
    const coords = pts.map((v, i) => [pad + i * step, h - pad - (v / max) * (h - pad * 2)]);
    const line = coords.map(([x, y]) => `${x.toFixed(1)},${y.toFixed(1)}`).join(' ');
    const area = `${pad},${h - pad} ${line} ${(w - pad).toFixed(1)},${h - pad}`;
    return `<svg class="spark" viewBox="0 0 ${w} ${h}" width="${w}" height="${h}" aria-hidden="true">
<polygon points="${area}" fill="${color}" opacity="0.12"/>
<polyline points="${line}" fill="none" stroke="${color}" stroke-width="1.5"/>
</svg>`;
}

const esc = s => String(s ?? '').replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));

// ---------- 指标定义 ----------
const GROUPS = [
    {
        title: '用户与增长', color: '#2563eb', keys: [
            ['new_users', '新注册用户', '人', int],
            ['new_members', '新增账套成员', '人', int],
            ['active_ops', '活跃用户（当天有写入）', '人', int],
            ['active_login', '登录活跃（按最近登录日）', '人', int],
            ['aset_created', '新建账套', '个', int],
        ]
    },
    {
        title: '凭证', color: '#0d9488', keys: [
            ['vch_created', '新增凭证（录入口径）', '张', int],
            ['vch_biz', '新增凭证（票面日期）', '张', int],
            ['vch_posted', '已过账凭证（票面日期）', '张', int],
            ['vch_draft', '草稿凭证（票面日期）', '张', int],
            ['vch_entries', '分录行数', '行', int],
            ['vch_debit', '借方发生额', '元', money],
            ['vch_credit', '贷方发生额', '元', money],
        ]
    },
    {
        title: '资金出纳', color: '#7c3aed', keys: [
            ['je_created', '新增流水（录入口径）', '笔', int],
            ['je_biz', '新增流水（业务日期）', '笔', int],
            ['je_income', '流水收入额', '元', money],
            ['je_expense', '流水支出额', '元', money],
            ['journal_created', '新建资金账户', '个', int],
            ['transfer_biz', '内部转账', '笔', int],
        ]
    },
    {
        title: '发票与费用', color: '#d97706', keys: [
            ['inv_created', '新增发票（录入口径）', '张', int],
            ['inv_issue', '发票（开票日期）', '张', int],
            ['inv_sales', '销项发票', '张', int],
            ['inv_purchase', '进项发票', '张', int],
            ['inv_amount', '发票价税合计', '元', money],
            ['expense_bill', '新增费用单', '单', int],
            ['expense_amount', '费用金额', '元', money],
        ]
    },
    {
        title: '其他业务与系统活动', color: '#64748b', keys: [
            ['closing_ops', '期末结转', '次', int],
            ['emp_created', '新增员工', '人', int],
            ['asset_created', '新增固定资产', '项', int],
            ['archive_new', '新增电子档案', '件', int],
            ['custom_report_new', '新建自定义报表', '张', int],
            ['budget_new', '新建预算', '个', int],
            ['tax_task', '报税任务', '次', int],
            ['tax_fail', '报税失败', '次', int],
            ['ops_count', '数据变更条数（审计日志）', '条', int],
            ['ops_bulk', '批量变更（导入合并）', '次', int],
        ]
    },
];

const STOCK = [
    {
        title: '用户与账套', items: [
            ['users_total', '注册用户', int], ['users_with_sets', '已建账用户', int],
            ['users_deactivated', '停用账号', int], ['phone_rate', '手机号覆盖率', pct],
            ['sets_total', '账套总数', int], ['sets_with_voucher', '有凭证的账套', int],
            ['members_total', '账套成员', int], ['closed_this_month', '本月已结账账套', int],
            ['audit_on', '开启凭证审核', int], ['funds_on', '启用资金模块', int],
        ]
    },
    {
        title: '账务体量', items: [
            ['vouchers_total', '凭证总数', int], ['voucher_entries_total', '分录总行数', int],
            ['vch_posted_rate', '凭证过账率', pct], ['vch_avg_lines', '平均分录行/张', v => num(v, 1)],
            ['accounts_total', '科目总数', int], ['journals_total', '资金账户', int],
            ['journal_entries_total', '日记账流水', int], ['je_voucher_rate', '流水出凭证率', pct],
            ['transfers_total', '内部转账', int], ['bills_total', '票据', int],
        ]
    },
    {
        title: '票据资产人力', items: [
            ['invoices_total', '发票总数', int], ['invoice_lines_total', '发票明细行', int],
            ['inv_voucher_rate', '发票出凭证率', pct], ['inv_amount_total', '发票价税总额', v => num(v, 2)],
            ['employees_total', '员工档案', int], ['salary_bills_total', '工资表', int],
            ['salary_this_month', '本月工资表', int], ['assets_total', '固定资产', int],
            ['assets_origin_value', '资产原值合计', v => num(v, 2)], ['expense_bills_total', '费用单总数', int],
        ]
    },
    {
        title: '档案 / 报税 / 容量', items: [
            ['archive_items_total', '档案条目', int], ['voucher_attachments', '凭证附件', int],
            ['attach_mb', '附件体积 MB', v => num(v, 1)], ['db_size_mb', '数据库体积 MB', v => num(v, 1)],
            ['custom_reports_total', '自定义报表', int], ['budgets_total', '预算方案', int],
            ['tax_tasks_total', '报税任务', int], ['tax_fail_total', '报税失败', int],
            ['silent_sets_30d', '30 天沉默账套', int], ['never_used_sets', '从未写入的账套', int],
        ]
    },
];

// ---------- 渲染 ----------
function cardBlock(group) {
    const cards = group.keys.map(([key, label, unit, fmt]) => {
        const y = sumOn(key, toStr(yesterday));
        const b = sumOn(key, toStr(dayBefore));
        const l7 = sumRange(key, last7);
        const p7 = sumRange(key, prev7);
        const d = delta(l7, p7);
        return `<div class="card">
<div class="card-h"><span class="dot" style="background:${group.color}"></span>${esc(label)}<span class="unit">${unit}</span></div>
<div class="big">${fmt(y)}<span class="bigl">昨日</span></div>
<div class="mini"><span>前日 <b>${fmt(b)}</b></span><span>近7日 <b>${fmt(l7)}</b></span><span>上7日 <b>${fmt(p7)}</b></span></div>
<div class="foot"><span class="chip ${d.cls}">环比 ${d.text}</span>${sparkline(key, group.color)}</div>
</div>`;
    }).join('');
    return `<section class="group"><h2>${esc(group.title)}</h2><div class="grid">${cards}</div></section>`;
}

function stockBlock(group) {
    const cells = group.items.map(([key, label, fmt]) =>
        `<div class="cell"><span class="cl">${esc(label)}</span><span class="cv">${fmt(scalar[key] ?? null)}</span></div>`).join('');
    return `<div class="stock"><h3>${esc(group.title)}</h3><div class="cells">${cells}</div></div>`;
}

function buildAlerts() {
    const items = [];
    const push = (cond, text) => { if (cond) items.push(text); };
    push((scalar.vch_unbalanced ?? 0) > 0, `有 ${int(scalar.vch_unbalanced)} 张已过账范围的凭证借贷不平，需要核对。`);
    push((scalar.vch_empty ?? 0) > 0, `有 ${int(scalar.vch_empty)} 张凭证没有任何分录行。`);
    push((scalar.tax_fail_total ?? 0) > 0, `报税任务累计失败 ${int(scalar.tax_fail_total)} 次。`);
    push((scalar.silent_sets_30d ?? 0) > 0, `${int(scalar.silent_sets_30d)} 个账套近 30 天没有任何写入（其中 ${int(scalar.never_used_sets)} 个从未写入过）。`);
    push((scalar.vch_future_date ?? 0) > 0, `${int(scalar.vch_future_date)} 张凭证的票面日期晚于今天。`);
    push((scalar.users_deactivated ?? 0) > 0, `${int(scalar.users_deactivated)} 个账号已停用。`);
    if (!items.length) items.push('未发现问题项：借贷平衡、无空凭证、报税任务未失败。');
    return items.map(t => `<li>${esc(t)}</li>`).join('');
}

function table(headers, rows) {
    return `<table><thead><tr>${headers.map(h => `<th>${esc(h)}</th>`).join('')}</tr></thead>
<tbody>${rows.map(r => `<tr>${r.map(c => `<td>${c}</td>`).join('')}</tr>`).join('')}</tbody></table>`;
}

const setsRows = (tables.sets ?? []).map(s => [
    esc(s.name), esc(s.company || '—'), int(s.vch_total), int(s.c7), int(s.cg7),
    delta(Number(s.c7) || 0, Number(s.cg7) || 0).text, esc(s.last_day || '—'),
    s.closed_period ? esc(String(s.closed_period)) : '—',
]);
const usersRows = (tables.users ?? []).map(u => [
    esc(u.name), esc(u.reg), esc(u.login ?? '—'), int(u.c7), int(u.cg7),
    delta(Number(u.c7) || 0, Number(u.cg7) || 0).text, int(u.sets),
]);
const sizeRows = (tables.sizes ?? []).map(s => [esc(s.name), int(s.rows), esc(s.size)]);

const trendDays = [];
for (let t = trendFrom; t <= D0; t += DAY) trendDays.push(toStr(t));
function trendTable() {
    const rows = GROUPS.flatMap(g => g.keys.map(([key, label]) => ({ key, label, color: g.color })));
    const head = ['指标', ...trendDays.map(d => d.slice(5))];
    const body = rows.map(r => [
        `<span class="dot" style="background:${r.color}"></span>${esc(r.label)}`,
        ...trendDays.map(d => {
            const v = sumOn(r.key, d);
            return `<span class="${v ? 'has' : 'zero'}">${v ? int(v) : '·'}</span>`;
        }),
    ]);
    return table(head, body);
}

const html = `<!DOCTYPE html>
<html lang="zh-CN"><head><meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>云财运营日报 ${esc(meta.report_date || todayStr())}</title>
<style>
:root{--bg:#f6f7f9;--fg:#111827;--mu:#6b7280;--bd:#e5e7eb;--cd:#fff}
*{box-sizing:border-box}
body{margin:0;padding:24px;background:var(--bg);color:var(--fg);
font:14px/1.5 -apple-system,BlinkMacSystemFont,"Segoe UI","PingFang SC","Microsoft YaHei",sans-serif}
h1{font-size:20px;margin:0 0 6px}h2{font-size:15px;margin:26px 0 10px}h3{font-size:13px;margin:0 0 8px;color:var(--mu)}
.wrap{max-width:1180px;margin:0 auto}
.sub{color:var(--mu);font-size:12px}
.grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(238px,1fr));gap:12px}
.card{background:var(--cd);border:1px solid var(--bd);border-radius:10px;padding:12px 14px}
.card-h{font-size:12.5px;color:var(--mu);display:flex;align-items:center;gap:6px}
.unit{margin-left:auto;font-size:11px;color:#9ca3af}
.big{font-size:26px;font-weight:650;letter-spacing:-.5px;margin:6px 0 2px;font-variant-numeric:tabular-nums}
.bigl{font-size:11px;font-weight:400;color:#9ca3af;margin-left:7px;letter-spacing:0}
.mini{display:flex;flex-wrap:wrap;gap:10px;font-size:11.5px;color:var(--mu)}
.mini b{color:#374151;font-weight:500;font-variant-numeric:tabular-nums}
.foot{display:flex;align-items:center;justify-content:space-between;margin-top:8px}
.dot{width:7px;height:7px;border-radius:50%;display:inline-block;flex:none}
.chip{font-size:11.5px;padding:2px 7px;border-radius:999px;background:#f3f4f6;color:var(--mu);font-variant-numeric:tabular-nums}
.chip.up{background:#eef6ff;color:#1d4ed8}.chip.down{background:#fdf0ee;color:#b91c1c}
.spark{opacity:.9}
.stocks{display:grid;grid-template-columns:repeat(auto-fit,minmax(260px,1fr));gap:12px}
.stock,.panel{background:var(--cd);border:1px solid var(--bd);border-radius:10px;padding:12px 14px}
.cells{display:grid;grid-template-columns:1fr;gap:4px}
.cell{display:flex;justify-content:space-between;gap:10px;font-size:12.5px;border-bottom:1px dashed #f1f2f4;padding:3px 0}
.cl{color:var(--mu)}.cv{font-variant-numeric:tabular-nums;font-weight:550}
table{width:100%;border-collapse:collapse;background:var(--cd);font-size:12.5px;font-variant-numeric:tabular-nums}
th,td{padding:6px 8px;border-bottom:1px solid var(--bd);text-align:right;white-space:nowrap}
th:first-child,td:first-child{text-align:left}th{color:var(--mu);font-weight:550;background:#fafbfc;position:sticky;top:0}
.scroll{overflow:auto;border:1px solid var(--bd);border-radius:10px}
.scroll table{border:none}.scroll td:last-child,.scroll th:last-child{border-right:none}
.zero{color:#cbd5e1}
.alerts{background:var(--cd);border:1px solid var(--bd);border-left:3px solid #d97706;border-radius:10px;padding:10px 14px}
.alerts ul{margin:0;padding-left:18px}.alerts li{margin:2px 0;font-size:12.5px}
.notes{background:var(--cd);border:1px solid var(--bd);border-radius:10px;padding:10px 14px;margin-top:14px}
.notes ol{margin:0;padding-left:18px}.notes li{font-size:12.5px;color:#4b5563;margin:3px 0}
footer{margin-top:18px;color:#9ca3af;font-size:11.5px}
</style></head><body><div class="wrap">
<h1>云财运营日报 · ${esc(meta.report_date || todayStr())}</h1>
<div class="sub">库 ${esc(meta.db || '—')} · PostgreSQL ${esc(meta.db_version || '—')} · 生成于 ${esc(meta.generated_at || '—')}（北京时间）
· 审计日志覆盖 ${esc(meta.first_op_log || '—')} ~ ${esc(meta.last_op_log || '—')}</div>

<h2>今日提醒</h2>
<div class="alerts"><ul>${buildAlerts()}</ul></div>

${GROUPS.map(cardBlock).join('\n')}

<h2>近 14 日逐日明细</h2>
<div class="scroll">${trendTable()}</div>

<h2>存量快照</h2>
<div class="stocks">${STOCK.map(stockBlock).join('')}</div>

<h2>活跃账套 Top 10（按近 7 日写入次数）</h2>
<div class="scroll">${table(['账套', '主体', '凭证总数', '近7日', '上7日', '环比', '最后活动', '已结账至'], setsRows)}</div>

<h2>活跃用户 Top 10（按近 7 日写入次数）</h2>
<div class="scroll">${table(['用户', '注册', '最近登录', '近7日', '上7日', '环比', '账套数'], usersRows)}</div>

<h2>数据表体积 Top 14</h2>
<div class="scroll">${table(['表名', '估算行数', '占用'], sizeRows)}</div>

<div class="notes"><h3>口径说明</h3><ol>${(data.notes ?? []).map(n => `<li>${esc(String(n).replace('meta.first_op_log', '页头的「审计日志覆盖」起点'))}</li>`).join('')}</ol></div>
<footer>数据来源：生产库 yuncai_pro 只读查询（ops/metrics/metrics.sql）· 本页由 ops/metrics/report.mjs 离线生成，不依赖外部资源。</footer>
</div></body></html>`;

mkdirSync(outDir, { recursive: true });
const tag = (meta.report_date || todayStr()).replace(/-/g, '');
const dated = join(outDir, `report-${tag}.html`);
writeFileSync(dated, html);
writeFileSync(join(outDir, 'latest.html'), html);
console.log(`输入 ${input}`);
console.log(`日报 ${dated}`);
console.log(`最新 ${join(outDir, 'latest.html')}`);
console.log(`体积 ${(Buffer.byteLength(html) / 1024).toFixed(1)} KB · 指标日明细 ${day.length} 行 · 快照 ${Object.keys(scalar).length} 项`);
