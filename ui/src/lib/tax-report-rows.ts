import type { TaxIitFilingRow } from "./tax-iit";
import type { TaxDeclarationRow, TaxPaymentRow } from "./tax-portal";
import type { DeclarationCorrectionRow } from "./plugin-bridge";

export type ReportRow = TaxDeclarationRow & { paidOn?: string; paidAmount?: number };

export const isFinancial = (name: string) => /财务报表|财务会计报告/.test(name);

export function declarationProject(name: string) {
    if (isFinancial(name)) return "财务报表";
    return ["城市维护建设税", "地方教育附加", "教育费附加", "增值税", "企业所得税", "个人所得税", "印花税", "残疾人就业保障金"].find((project) => name.includes(project));
}

// 税局同时返回更正前后的申报表。保留原始快照，只在有效申报查询中排除被替代的旧表。
export function isCurrentDeclaration(row: TaxDeclarationRow) {
    return row.status !== "已作废" && row.status !== "被更正" &&
        !/^被更正的申报表(?:$|[（(])/.test(row.feedback?.trim() ?? "");
}

export function filingMonth(row: TaxDeclarationRow, start: string, end: string) {
    return row.periodEnd >= start && row.periodEnd <= end && isCurrentDeclaration(row);
}

// 更正清单只用于补充独立报送的财务报表，不给其他税种补金额或办理权限。
export function includeFinancialReports(rows: TaxDeclarationRow[], corrections: DeclarationCorrectionRow[], reports: TaxDeclarationRow[] = []) {
    const result = [...rows];
    const containsReport = (start: string, end: string, date: string) => result.some((r) =>
        isFinancial(r.declareKind) && r.periodStart === start && r.periodEnd === end && r.declareDate === date);
    for (const report of reports) {
        if (!isFinancial(report.declareKind) || report.status !== "已申报" || report.payable !== 0) continue;
        if (!containsReport(report.periodStart, report.periodEnd, report.declareDate)) result.push(report);
    }
    for (const item of corrections) {
        if (!isFinancial(item.form) || containsReport(item.periodStart, item.periodEnd, item.declaredOn)) continue;
        result.push({
            key: ["financial", item.periodStart, item.periodEnd, item.declaredOn].join("|"),
            declareKind: item.form.replace(/^《|》$/g, ""), periodStart: item.periodStart, periodEnd: item.periodEnd,
            status: "已申报", declareDate: item.declaredOn, payable: 0, feedback: "来自税局更正与作废清单",
        });
    }
    const priority = (row: TaxDeclarationRow) => {
        const order = ["财务报表", "企业所得税", "增值税", "印花税"];
        const index = order.indexOf(declarationProject(row.declareKind) ?? "");
        return index < 0 ? order.length : index;
    };
    return result.sort((a, b) => b.declareDate.localeCompare(a.declareDate) || priority(a) - priority(b) ||
        a.periodStart.localeCompare(b.periodStart));
}

// 历史记录仅用于核对。只有税局办理清单返回的原行才能保留更正、作废入口。
export function correctionHistory(actions: DeclarationCorrectionRow[], reports: TaxDeclarationRow[]): DeclarationCorrectionRow[] {
    const result = [...actions];
    for (const [index, row] of reports.entries()) {
        const form = row.declareKind.replace(/^《|》$/g, "");
        const project = declarationProject(form);
        if (!isCurrentDeclaration(row) || actions.some((action) =>
            action.periodStart === row.periodStart && action.periodEnd === row.periodEnd &&
            action.declaredOn === row.declareDate && (action.form.replace(/^《|》$/g, "") === form ||
                (project && declarationProject(action.form) === project)))) continue;
        result.push({ position: -index - 1, form, periodStart: row.periodStart, periodEnd: row.periodEnd,
            declaredOn: row.declareDate, amount: isFinancial(form) ? "0.00" : row.payable.toFixed(2), actions: [] });
    }
    return result;
}

// 税种和所属期两端都必须唯一。印花税同日实缴有一分差异时只关联日期，不冲减申报额。
export function attachPaymentDates(rows: TaxDeclarationRow[], payments: TaxPaymentRow[]): ReportRow[] {
    const key = (project: string, start: string, end: string) => JSON.stringify([project, start, end]);
    const matches = new Map<string, TaxPaymentRow | null>();
    for (const payment of payments) {
        if (!payment.project || !payment.periodStart || !payment.periodEnd || payment.taxKind !== "正税" || !payment.paidOn || payment.amount === 0) continue;
        const id = key(payment.project, payment.periodStart, payment.periodEnd);
        matches.set(id, matches.has(id) ? null : payment);
    }
    const ids = rows.map((row) => key(declarationProject(row.declareKind) ?? "", row.periodStart, row.periodEnd));
    const seen = new Set<string>();
    for (const id of ids) {
        if (seen.has(id)) matches.delete(id);
        seen.add(id);
    }
    return rows.map((row, index) => {
        const payment = matches.get(ids[index]);
        if (!payment || !row.declareDate || payment.paidOn < row.declareDate || !isCurrentDeclaration(row)) return row;
        const difference = Math.abs(Math.round(payment.amount * 100) - Math.round(row.payable * 100));
        const sameDayStamp = payment.project === "印花税" && payment.paidOn === row.declareDate &&
            payment.amount > 0 && row.payable > 0 && difference === 1;
        if (payment.amount !== row.payable && !sameDayStamp) return row;
        return { ...row, paidOn: payment.paidOn, paidAmount: payment.amount };
    });
}

export function declarationLabel(row: TaxDeclarationRow, standard?: number) {
    const project = declarationProject(row.declareKind);
    const term = row.periodStart.slice(0, 7) === row.periodEnd.slice(0, 7) ? "月"
        : row.periodStart.endsWith("-01-01") && row.periodEnd.endsWith("-12-31") ? "年" : "季";
    if (project === "增值税" && /一般纳税人|小规模纳税人/.test(row.declareKind)) {
        return `增值税及附加税费申报（${row.declareKind.includes("小规模") ? "小规模" : "一般"}纳税人）`;
    }
    if (project === "企业所得税" && /A类|A200000|A100000/.test(row.declareKind)) {
        return `居民企业（查账征收）企业所得税${term === "年" ? "年度" : "月（季）度"}申报表`;
    }
    if (project === "印花税") return `印花税纳税申报表（${term}）`;
    if (project === "财务报表" && (row.declareKind.includes("小企业会计准则") ||
        (standard === 2 && row.declareKind === "财务报表报送与信息采集"))) {
        return `财务报表（小企业会计准则）_${term}报`;
    }
    return row.declareKind;
}

/** 个税单位申报按月归属。缺金额、缺申报日或未申报时不生成成功记录。 */
export function comprehensiveFilings(rows: TaxIitFilingRow[], period: string): TaxDeclarationRow[] {
    const year = period.slice(0, 4);
    const month = period.slice(4);
    const end = new Date(Date.UTC(Number(year), Number(month), 0)).toISOString().slice(0, 10);
    return rows.flatMap((item) => {
        const match = /^(\d{4})[-年/]?(\d{1,2})月?$/.exec(item.period.trim());
        if (!match || match[1] !== year || match[2].padStart(2, "0") !== month ||
            !item.formName.includes("综合所得") || /未申报|作废|失败|撤销/.test(item.declareType)) return [];
        const amount = item.taxDue.trim();
        const declareDate = item.declareTime.slice(0, 10);
        if (!/^-?(?:\d+|\d{1,3}(?:,\d{3})+)(?:\.\d{1,2})?$/.test(amount) ||
            !/^\d{4}-\d{2}-\d{2}$/.test(declareDate) || !Number.isFinite(Date.parse(declareDate)) ||
            new Date(declareDate).toISOString().slice(0, 10) !== declareDate) return [];
        const payable = Number(amount.replaceAll(",", ""));
        if (!Number.isFinite(payable)) return [];
        return [{
            key: `iit:${item.key}`, declareKind: "个人所得税（综合所得）", periodStart: `${year}-${month}-01`,
            periodEnd: end, declareDate, payable, status: item.declareType.includes("更正") ? "已更正" : "已申报",
            feedback: [item.formName, item.declareType, item.channel].filter(Boolean).join(" · "),
        }];
    });
}
