import type { TaxCertificateRow, TaxPaymentRow } from "./tax-portal";

/** 数字账户还会返回未区分开具格式的票证流水，不能据此判定有可下载的证明文件。 */
export function hasCertificateFormat(row: Pick<TaxCertificateRow, "format" | "name">) {
    return /表格式|文书式/.test(row.format) || /表格式|文书式/.test(row.name);
}

type PaymentDetail = Pick<TaxPaymentRow, "project" | "item" | "voucherNo" | "periodStart" | "periodEnd" | "amount">;
export type DocumentDetail = PaymentDetail & { treasuryDate: string };

export function isDocumentDetail(row: unknown): row is DocumentDetail {
    if (!row || typeof row !== "object") return false;
    const data = row as Record<string, unknown>;
    return ["project", "item", "voucherNo", "periodStart", "periodEnd", "treasuryDate"]
        .every((key) => typeof data[key] === "string" && data[key].length > 0) &&
        typeof data.amount === "number" && Number.isFinite(data.amount);
}

export interface DocumentRow {
    key: string;
    name: string;
    periodStart: string;
    periodEnd: string;
    paidOn: string;
    treasuryDate?: string;
    amount: number;
    children?: DocumentRow[];
}

/** 先筛所属期，再按原票归集。同票跨期时只累计区间内的明细。 */
export function documentRows(payments: (PaymentDetail & Partial<Pick<TaxPaymentRow, "key" | "eTicketNo" | "paidOn" | "treasuryDate">>)[], from: string, to: string): DocumentRow[] {
    const groups = new Map<string, DocumentRow>();
    for (const row of payments) {
        const ticket = row.eTicketNo || row.voucherNo;
        if (!ticket || !row.periodStart || !row.periodEnd || row.periodStart < from || row.periodEnd > to) continue;
        const id = JSON.stringify([ticket, row.paidOn, row.treasuryDate]);
        const group: DocumentRow = groups.get(id) ?? {
            key: id, name: ticket, paidOn: row.paidOn ?? "", treasuryDate: row.treasuryDate, periodStart: row.periodStart, periodEnd: row.periodEnd,
            amount: 0, children: [],
        };
        if (row.periodStart < group.periodStart) group.periodStart = row.periodStart;
        if (row.periodEnd > group.periodEnd) group.periodEnd = row.periodEnd;
        group.amount = (Math.round(group.amount * 100) + Math.round(row.amount * 100)) / 100;
        group.children?.push({
            key: JSON.stringify([id, row.key, group.children.length]), name: [row.project, row.item].filter(Boolean).join("——"),
            periodStart: row.periodStart, periodEnd: row.periodEnd, paidOn: row.paidOn ?? "", treasuryDate: row.treasuryDate, amount: row.amount,
        });
        groups.set(id, group);
    }
    for (const group of groups.values()) {
        group.children?.sort((a, b) => b.periodStart.localeCompare(a.periodStart));
    }
    return Array.from(groups.values());
}
