import { queryEnterpriseViaPlugin, queryTaxKindsViaPlugin } from "./plugin-bridge";
import { fetchMyPermissions } from "@/api/security";
import { trackBrowserTaxQuery } from "./browser-tax-task";
import { probeExtension, RPA_FALLBACK_ENABLED } from "./tax-extension";
import {
    cacheTaxKinds,
    fetchTaxCertificates,
    fetchTaxDeclarations,
    fetchTaxKinds,
    fetchTaxPayables,
    fetchTaxPayments,
    fetchTaxReports,
    type TaxCertificateRow,
    type TaxDeclarationRow,
    type TaxKindRow,
    type TaxKindsResult,
    type TaxPayableRow,
    type TaxPaymentRow,
} from "./tax-portal";

export interface BrowserTaxAccount {
    taxRegion?: string | null;
    taxpayerNumber?: string | null;
}

type QueryKind = Parameters<typeof queryEnterpriseViaPlugin>[2];
type DateWindow = readonly [from: string, to: string];
type QueryResult<Row> = { rows: Row[]; message?: string | null; fetchedAt?: string; needLogin?: boolean };
type BrowserQueryContext = { accountId: string; token: string | null; account?: BrowserTaxAccount };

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
    { accountId, token, account }: BrowserQueryContext,
    kind: QueryKind,
    windows: DateWindow[],
    validate: (row: unknown) => row is Row,
    fallback: () => Promise<QueryResult<Row>>,
    filter: (row: Row) => boolean,
    orderBy: (row: Row) => string,
): Promise<QueryResult<Row>> {
    if (!account) return { rows: [], message: "正在确认当前账套的报税资料，请稍后刷新。" };
    if (account?.taxRegion !== "浙江省") {
        return RPA_FALLBACK_ENABLED ? fallback() : { rows: [], message: "当前报税地区尚未接入浏览器取数。" };
    }
    const plugin = await probeExtension();
    if (!plugin.extensionId || !plugin.enterpriseQuery) {
        return { rows: [], message: "请在当前浏览器安装或更新云财报税助手，刷新页面后重试。" };
    }
    if (!windows.length || windows.length > 3) {
        return { rows: [], message: "查询区间过长或无效，请缩短日期区间后重试。" };
    }
    const taxpayerNumber = account.taxpayerNumber?.trim().toUpperCase() ?? "";
    if (!/^[0-9A-Z]{18}$/.test(taxpayerNumber)) {
        return { rows: [], message: "请在云财当前账套维护 18 位纳税人识别号。" };
    }
    try {
        await authorizeBrowserTaxQuery(accountId, token);
        const extensionId = plugin.extensionId;
        const rows = await trackBrowserTaxQuery(accountId, token, kind,
            () => collectQueryRows(extensionId, taxpayerNumber, kind, windows, validate, filter, orderBy));
        return {
            rows,
            fetchedAt: new Date().toISOString(),
        };
    } catch (error) {
        return { rows: [], message: error instanceof Error ? error.message : "浏览器取数失败，请稍后重试。" };
    }
}

async function collectQueryRows<Row extends { key: string }>(
    extensionId: string,
    taxpayerNumber: string,
    kind: QueryKind,
    windows: DateWindow[],
    validate: (row: unknown) => row is Row,
    filter: (row: Row) => boolean,
    orderBy: (row: Row) => string,
): Promise<Row[]> {
    if (!windows.length || windows.length > 3) throw new Error("查询区间过长或无效，请缩短日期区间后重试。");
    const kept = new Map<string, Row>();
    for (const [from, to] of windows) {
        const rows = await queryEnterpriseViaPlugin(extensionId, taxpayerNumber, kind, from, to);
        if (!rows.every(validate)) throw new Error("浏览器插件返回的记录格式已变化，请更新插件后重试。");
        for (const row of rows) if (filter(row)) kept.set(row.key, row);
    }
    return [...kept.values()].sort((left, right) => orderBy(right).localeCompare(orderBy(left)));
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

export async function queryTaxKinds(accountId: string, token: string | null, account?: BrowserTaxAccount): Promise<TaxKindsResult> {
    if (!account) return { rows: [], message: "正在确认当前账套的报税资料，请稍后刷新。" };
    if (account.taxRegion !== "浙江省") return fetchTaxKinds(accountId, token);

    const plugin = await probeExtension();
    if (!plugin.extensionId || !plugin.taxKindsQuery) {
        return { rows: [], message: "请更新当前浏览器的云财报税助手，刷新页面后重试。" };
    }
    const taxpayerNumber = account.taxpayerNumber?.trim().toUpperCase() ?? "";
    if (!/^[0-9A-Z]{18}$/.test(taxpayerNumber)) {
        return { rows: [], message: "请在当前云财账套维护 18 位纳税人识别号。" };
    }
    await authorizeBrowserTaxQuery(accountId, token);
    const extensionId = plugin.extensionId;
    const result = await trackBrowserTaxQuery(accountId, token, "taxKinds",
        () => readTaxKindsViaPlugin(extensionId, taxpayerNumber));
    cacheTaxKinds(accountId, result.rows);
    return result;
}

export function queryTaxDeclarations(accountId: string, token: string | null, period: string, account?: BrowserTaxAccount) {
    return queryDeclarationPeriod(period, { accountId, token, account }, () => fetchTaxDeclarations(accountId, token, period));
}

function queryDeclarationPeriod(period: string, context: BrowserQueryContext, fallback: () => Promise<QueryResult<TaxDeclarationRow>>): Promise<QueryResult<TaxDeclarationRow>> {
    if (!/^\d{4}(0[1-9]|1[0-2])$/.test(period)) {
        return Promise.resolve({ rows: [], message: "税款所属期无效，请重新选择。" });
    }
    const year = Number(period.slice(0, 4));
    const month = Number(period.slice(4, 6));
    const start = `${period.slice(0, 4)}-${period.slice(4, 6)}-01`;
    const end = new Date(Date.UTC(year, month, 0)).toISOString().slice(0, 10);
    return query(context, "declarations", [[`${year}-01-01`, `${year}-12-31`]], isDeclaration,
        fallback,
        (row) => row.periodStart <= end && row.periodEnd >= start, (row) => row.declareDate);
}

function splitTaxDateWindows(from: string, to: string, includePriorYear = false): DateWindow[] {
    const firstYear = Number(from.slice(0, 4));
    const startYear = firstYear - Number(includePriorYear);
    const endYear = Number(to.slice(0, 4));
    const windows: DateWindow[] = [];
    if (from > to || endYear < startYear || endYear - startYear >= 3) return windows;

    for (let year = startYear; year <= endYear; year++) {
        const start = !includePriorYear && year === firstYear ? from : `${year}-01-01`;
        windows.push([start, year === endYear ? to : `${year}-12-31`]);
    }
    return windows;
}

function taxReportSelection(from: string, to: string) {
    return {
        windows: splitTaxDateWindows(from, to, true),
        filter: (row: TaxDeclarationRow) => row.declareDate >= from && row.declareDate <= to,
        orderBy: (row: TaxDeclarationRow) => row.declareDate,
    };
}

export function readTaxReportsViaPlugin(extensionId: string, taxpayerNumber: string, from: string, to: string) {
    const { windows, filter, orderBy } = taxReportSelection(from, to);
    return collectQueryRows(extensionId, taxpayerNumber, "declarations", windows, isDeclaration, filter, orderBy);
}

export function queryTaxReports(accountId: string, token: string | null, from: string, to: string, account?: BrowserTaxAccount) {
    const { windows, filter, orderBy } = taxReportSelection(from, to);
    return query({ accountId, token, account }, "declarations", windows, isDeclaration,
        () => fetchTaxReports(accountId, token, from, to), filter, orderBy);
}

export function queryTaxPayments(accountId: string, token: string | null, from: string, to: string, account?: BrowserTaxAccount) {
    return query({ accountId, token, account }, "payments", splitTaxDateWindows(from, to), isPayment,
        () => fetchTaxPayments(accountId, token, from, to),
        (row) => row.paidOn >= from && row.paidOn <= to, (row) => row.paidOn);
}

export function queryTaxCertificates(accountId: string, token: string | null, from: string, to: string, account?: BrowserTaxAccount) {
    return query({ accountId, token, account }, "certificates", splitTaxDateWindows(from, to), isCertificate,
        () => fetchTaxCertificates(accountId, token, from, to),
        (row) => row.issuedOn >= from && row.issuedOn <= to, (row) => row.issuedOn);
}

export async function queryTaxPayables(accountId: string, token: string | null, period: string, account?: BrowserTaxAccount): Promise<QueryResult<TaxPayableRow>> {
    const result = await queryDeclarationPeriod(period, { accountId, token, account }, async () => ({ rows: [] }));
    if (!result.fetchedAt) {
        return result.message
            ? { ...result, rows: [] }
            : fetchTaxPayables(accountId, token, period);
    }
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
