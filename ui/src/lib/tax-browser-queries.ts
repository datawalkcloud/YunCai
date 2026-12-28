import { queryEnterpriseViaPlugin, queryTaxKindsViaPlugin } from "./plugin-bridge";
import { fetchMyPermissions } from "@/api/security";
import { requireSharedTaxPortal } from "./tax-extension";
import {
    readTaxSnapshots, syncTaxSnapshots, taxSnapshotSummary, taxSnapshotWindow, taxSnapshotYears,
    type BrowserTaxAccount, type TaxRowValidator,
} from "./tax-browser-snapshots";
export type { BrowserTaxAccount } from "./tax-browser-snapshots";
import {
    cacheTaxKinds,
    type TaxCertificateRow,
    type TaxDeclarationRow,
    type TaxKindRow,
    type TaxKindsResult,
    type TaxPayableRow,
    type TaxPaymentRow,
} from "./tax-portal";

type QueryKind = Parameters<typeof queryEnterpriseViaPlugin>[2];
type QueryResult<Row> = { rows: Row[]; message?: string | null; fetchedAt?: string };
type BrowserQueryContext = { accountId: string; token: string | null; account?: BrowserTaxAccount; sync?: boolean };

export async function authorizeBrowserTaxQuery(accountId: string, token: string | null): Promise<void> {
    if (!accountId || !token) throw new Error("请先登录云财并进入需要查询的账套。");
    const access = await fetchMyPermissions(accountId, token);
    if (!access.isAdmin && !access.permissions.includes("tax.view")) {
        throw new Error("当前用户没有此账套的税务查看权限。");
    }
}

export async function authorizeBrowserTaxDeclaration(accountId: string, token: string | null): Promise<void> {
    if (!accountId || !token) throw new Error("请先登录云财并进入需要办理申报的账套。");
    const access = await fetchMyPermissions(accountId, token);
    if (!access.isAdmin && !access.permissions.includes("tax.declare")) {
        throw new Error("当前用户没有此账套的申报办理权限。");
    }
}

async function query<Row extends { key: string }>(
    { accountId, token, account, sync }: BrowserQueryContext,
    kind: QueryKind,
    scopes: string[],
    validate: TaxRowValidator<Row>,
    filter: (row: Row) => boolean,
    orderBy: (row: Row) => string,
): Promise<QueryResult<Row>> {
    if (!scopes.length) return { rows: [], message: "查询区间过长或无效，请缩短日期区间后重试。" };
    if (!account && !sync) return { rows: [], message: "正在确认当前账套的报税资料。" };

    const snapshots = sync
        ? await syncTaxSnapshots(accountId, token, account, kind, scopes, validate, async (taxpayerNumber) => {
            const plugin = await requireSharedTaxPortal();
            if (!plugin.extensionId || !plugin.enterpriseQuery) {
                throw new Error("请在当前浏览器安装或更新云财报税助手，刷新页面后重试。");
            }
            const results: { rows: Row[] }[] = [];
            for (const scope of scopes) {
                const { from, to } = taxSnapshotWindow(scope, kind === "declarations");
                if (from > to) throw new Error("同步日期不能晚于今天。");
                const rows = await queryEnterpriseViaPlugin(plugin.extensionId, taxpayerNumber, kind, from, to);
                if (!rows.every(validate)) throw new Error("浏览器插件返回的记录格式无法识别。");
                results.push({ rows });
            }
            return results;
        })
        : await readTaxSnapshots(accountId, token, kind, scopes, validate);
    const kept = new Map<string, Row>();
    for (const snapshot of snapshots) {
        for (const row of snapshot.rows) if (filter(row)) kept.set(row.key, row);
    }
    return {
        rows: [...kept.values()].sort((left, right) => orderBy(right).localeCompare(orderBy(left))),
        ...taxSnapshotSummary(scopes, snapshots),
    };
}

function hasFields(row: unknown, strings: readonly string[], amount: string): boolean {
    if (!row || typeof row !== "object") return false;
    const value = row as Record<string, unknown>;
    return typeof value.key === "string" && value.key.length > 0 &&
        strings.every((field) => typeof value[field] === "string") &&
        typeof value[amount] === "number" && Number.isFinite(value[amount]);
}

function isDeclaration(row: unknown): row is TaxDeclarationRow {
    return hasFields(row, ["declareKind", "periodStart", "periodEnd", "status", "declareDate", "feedback"], "payable");
}

function isPayment(row: unknown): row is TaxPaymentRow {
    return hasFields(row, ["project", "item", "periodStart", "periodEnd", "taxKind", "paidOn", "method", "voucherKind", "voucherNo", "eTicketNo"], "amount");
}

function isCertificate(row: unknown): row is TaxCertificateRow {
    return hasFields(row, ["name", "voucherNo", "authority", "periodStart", "periodEnd", "paidOn", "issuedOn", "format"], "amount");
}

function isTaxKind(row: unknown): row is TaxKindRow {
    if (typeof row !== "object" || !row) return false;
    const value = row as Record<string, unknown>;
    return ["key", "project", "declareKind", "period", "option", "validFrom", "validTo", "source"]
        .every((field) => typeof value[field] === "string") && Array.isArray(value.items) && value.items.every((item: unknown) => {
        if (typeof item !== "object" || !item) return false;
        const details = item as Record<string, unknown>;
        return ["name", "rate", "validFrom", "validTo", "source"].every((field) => typeof details[field] === "string");
    });
}

export async function readTaxKindsViaPlugin(extensionId: string, taxpayerNumber: string): Promise<TaxKindsResult> {
    const result = await queryTaxKindsViaPlugin(extensionId, taxpayerNumber);
    if (!result.rows.every(isTaxKind)) throw new Error("浏览器插件返回的税费种认定格式无法识别。");
    return { ...result, rows: result.rows };
}

export async function queryTaxKinds(accountId: string, token: string | null, account?: BrowserTaxAccount, sync = false): Promise<TaxKindsResult> {
    if (!account && !sync) return { rows: [], message: "正在确认当前账套的报税资料。" };
    const scopes = ["current"];
    const snapshots = sync
        ? await syncTaxSnapshots(accountId, token, account, "taxKinds", scopes, isTaxKind, async (taxpayerNumber) => {
            const plugin = await requireSharedTaxPortal();
            if (!plugin.extensionId || !plugin.taxKindsQuery) {
                throw new Error("请更新当前浏览器的云财报税助手，刷新页面后重试。");
            }
            return [await readTaxKindsViaPlugin(plugin.extensionId, taxpayerNumber)];
        })
        : await readTaxSnapshots(accountId, token, "taxKinds", scopes, isTaxKind);
    const snapshot = snapshots[0];
    const rows = snapshot?.rows ?? [];
    cacheTaxKinds(accountId, rows);
    return { rows, levyType: snapshot?.levyType, sourceRowCount: snapshot?.sourceRowCount, ...taxSnapshotSummary(scopes, snapshots) };
}

export function queryTaxDeclarations(accountId: string, token: string | null, period: string, account?: BrowserTaxAccount, sync = false) {
    return queryDeclarationPeriod(period, { accountId, token, account, sync });
}

function queryDeclarationPeriod(period: string, context: BrowserQueryContext): Promise<QueryResult<TaxDeclarationRow>> {
    if (!/^\d{4}(0[1-9]|1[0-2])$/.test(period)) {
        return Promise.resolve({ rows: [], message: "税款所属期无效，请重新选择。" });
    }
    const year = Number(period.slice(0, 4));
    const month = Number(period.slice(4, 6));
    const start = `${period.slice(0, 4)}-${period.slice(4, 6)}-01`;
    const end = new Date(Date.UTC(year, month, 0)).toISOString().slice(0, 10);
    return query(context, "declarations", [String(year)], isDeclaration,
        (row) => row.periodStart <= end && row.periodEnd >= start, (row) => row.declareDate);
}

export function queryTaxReports(accountId: string, token: string | null, from: string, to: string, account?: BrowserTaxAccount, sync = false) {
    return query({ accountId, token, account, sync }, "declarations", taxSnapshotYears(from, to, true), isDeclaration,
        (row) => row.declareDate >= from && row.declareDate <= to, (row) => row.declareDate);
}

export function queryTaxPayments(accountId: string, token: string | null, from: string, to: string, account?: BrowserTaxAccount, sync = false) {
    return query({ accountId, token, account, sync }, "payments", taxSnapshotYears(from, to), isPayment,
        (row) => row.paidOn >= from && row.paidOn <= to, (row) => row.paidOn);
}

export function queryTaxCertificates(accountId: string, token: string | null, from: string, to: string, account?: BrowserTaxAccount, sync = false) {
    return query({ accountId, token, account, sync }, "certificates", taxSnapshotYears(from, to), isCertificate,
        (row) => row.issuedOn >= from && row.issuedOn <= to, (row) => row.issuedOn);
}

export async function queryTaxPayables(accountId: string, token: string | null, period: string, account?: BrowserTaxAccount, sync = false): Promise<QueryResult<TaxPayableRow>> {
    const result = await queryDeclarationPeriod(period, { accountId, token, account, sync });
    if (!result.fetchedAt) return { ...result, rows: [] };
    return {
        ...result,
        message: "以下金额来自申报记录。实际应缴金额、缴款状态和滞纳金以电子税务局为准。",
        rows: result.rows.filter((row) => row.status !== "已作废" && row.payable !== 0).map((row) => ({
            key: row.key,
            kind: row.declareKind,
            periodStart: row.periodStart,
            periodEnd: row.periodEnd,
            deadline: "",
            refund: row.payable,
            payable: null,
            surcharge: null,
            status: "",
        })),
    };
}
