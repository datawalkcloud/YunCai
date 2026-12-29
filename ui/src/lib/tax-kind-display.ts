import type { TaxKindRow } from "./tax-portal";

// 展示顺序为增值税、城建税、教育费附加、地方教育附加、企业所得税、个税、印花税、财务报表、残保金
const ALIAS_GROUPS: string[][] = [
    ["增值税"], ["城市维护建设税", "城建税"], ["教育费附加"], ["地方教育附加"], ["企业所得税"],
    ["个人所得税"], ["印花税"],
    ["财务报表", "会计报表", "财务报告", "企业会计准则", "小企业会计准则", "民间非营利组织会计制度"],
    ["残疾人就业保障金"],
];
const SURCHARGE_ORDERS = [0, 1, 2, 3];
const FINANCIAL_REPORT_ORDER = 7;
const OTHER_ORDER = Number.MAX_SAFE_INTEGER;
type Account = { taxpayerType?: number; standard?: number };
const normalize = (v: string | undefined) => (v ?? "").replace(/\s+/g, "");
const periodSuffix = (period: string) => {
    const p = normalize(period);
    return ["月", "季", "年", "次"].includes(p) ? p : undefined;
};
const periodRank = (period: string) => {
    const p = normalize(period);
    return p.includes("月") ? 0 : p.includes("季") ? 1 : p.includes("年") ? 2 : 3;
};
/** 制度：企业 1/4/5，小企业 2，非营利 3/6；其余不猜 */
const accountingRegime = (standard: number | undefined) =>
    standard === 2 ? "小企业会计准则"
        : standard === 3 || standard === 6 ? "民间非营利组织会计制度"
          : standard === 1 || standard === 4 || standard === 5 ? "企业会计准则" : undefined;

function matchOrder(row: TaxKindRow): number {
    const project = normalize(row.project);
    const order = ALIAS_GROUPS.findIndex((aliases) => aliases.includes(project));
    return order < 0 ? OTHER_ORDER : order;
}

function defaultDeclareKind(order: number, row: TaxKindRow, acct: Account | undefined): string | undefined {
    const s = periodSuffix(row.period);
    if (SURCHARGE_ORDERS.includes(order)) {
        if (acct?.taxpayerType === 1) return "增值税及附加税费申报（一般纳税人）";
        if (acct?.taxpayerType === 2) return "增值税及附加税费申报（小规模纳税人）";
    } else if (order === 4 && s) {
        return `居民企业（查账征收）企业所得税${s === "年" ? "年度" : "月（季）度"}申报表`;
    } else if (order === 5) return "个人所得税（综合所得）";
    else if (order === 6 && s) return `印花税纳税申报表（${s}）`;
    else if (order === FINANCIAL_REPORT_ORDER) {
        const regime = ALIAS_GROUPS[7].slice(3).includes(row.project) ? row.project : accountingRegime(acct?.standard);
        if (regime && s) return `财务报表（${regime}）_${s}报`;
    } else if (order === 8) return "残疾人就业保障金申报表";
    return undefined;
}

function enrich(row: TaxKindRow, acct: Account | undefined): TaxKindRow {
    const order = matchOrder(row);
    const next = { ...row };
    if (order === OTHER_ORDER) return next;
    const regime = accountingRegime(acct?.standard);
    // 项目名已是已知制度时保留真实名称
    if (order === FINANCIAL_REPORT_ORDER && regime && !ALIAS_GROUPS[7].slice(3).some((n) => normalize(n) === normalize(next.project))) next.project = regime;
    if (!normalize(next.declareKind)) next.declareKind = defaultDeclareKind(order, row, acct) ?? next.declareKind;
    if (!normalize(next.option)) next.option = "申报";
    return next;
}

export function describeTaxKinds(rows: TaxKindRow[], acct?: Account): TaxKindRow[] {
    // 仅补充展示，不能作为税局认定、申报成功或可办理的依据。
    const forms = [...rows];
    const income = rows.find((row) => row.project === "企业所得税" && ["季", "月"].includes(row.period));
    function supplement(project: string, period: string) {
        if (forms.some((row) => row.period === period && row.project === project)) return;
        forms.push({
            key: `derived:${project}:${period}`, project, period, option: "申报", declareKind: "",
            validFrom: "—", validTo: "—", source: "账套推算",
        });
    }
    if (income && !/核定征收|B类/.test(income.declareKind)) {
        supplement("企业所得税", "年");
        if (accountingRegime(acct?.standard) && !rows.some((row) => matchOrder(row) === FINANCIAL_REPORT_ORDER)) {
            supplement("财务报表", income.period);
            supplement("财务报表", "年");
        }
    }
    const entries = forms.map((row, index) => ({ row: enrich(row, acct), index, order: matchOrder(row) }));
    entries.sort((a, b) => {
        if (a.order !== b.order) return a.order - b.order;
        const pa = periodRank(a.row.period);
        const pb = periodRank(b.row.period);
        return pa !== pb ? pa - pb : a.index - b.index;
    });
    return entries.map((e) => e.row);
}
