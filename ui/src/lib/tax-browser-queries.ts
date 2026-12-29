import { attachPaymentDates, declarationLabel, declarationProject, filingMonth, includeFinancialReports, isCurrentDeclaration, type ReportRow } from "./tax-report-rows";
import { isDeclarationCorrectionRow, requestDeclarationCorrection, queryEnterpriseViaPlugin, queryTaxKindsViaPlugin } from "./plugin-bridge";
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
type QueryResult<Row> = { rows: Row[]; message?: string | null; fetchedAt?: string; savedScopes?: string[] };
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
            if (!plugin.extensionId || !plugin.enterpriseQuery || (kind === "financialReports" && !plugin.financialReports)) {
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
        snapshot.rows.forEach((row, index) => {
            if (!filter(row)) return;
            // 缴款与证明快照均按年切分，同一张票可有多条相同金额和品目的明细。
            if (kind === "payments" || kind === "certificates") {
                const key = JSON.stringify([snapshot.scope, index, row.key]);
                kept.set(key, { ...row, key });
            } else {
                kept.set(row.key, row);
            }
        });
    }
    return {
        savedScopes: snapshots.map((item) => item.scope),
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

export function isDeclaration(row: unknown): row is TaxDeclarationRow {
    return hasFields(row, ["declareKind", "periodStart", "periodEnd", "status", "declareDate", "feedback"], "payable");
}

function validTreasuryDate(row: unknown) {
    if (row && typeof row === "object" && "treasuryDate" in row &&
        (typeof row.treasuryDate !== "string" || !/^\d{4}-\d{2}-\d{2}$/.test(row.treasuryDate))) return false;
    return true;
}

function isPayment(row: unknown): row is TaxPaymentRow {
    return validTreasuryDate(row) && hasFields(row, ["project", "item", "periodStart", "periodEnd", "taxKind", "paidOn", "method", "voucherKind", "voucherNo", "eTicketNo"], "amount");
}

function isCertificate(row: unknown): row is TaxCertificateRow {
    return validTreasuryDate(row) && hasFields(row, ["name", "voucherNo", "authority", "periodStart", "periodEnd", "paidOn", "issuedOn", "format"], "amount");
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

async function withFinancialReports(
    result: QueryResult<TaxDeclarationRow>, context: BrowserQueryContext, scopes: string[], accept: (row: TaxDeclarationRow) => boolean,
) {
    const { accountId, token, account, sync } = context;
    if (!result.fetchedAt) return result;
    let failure = "财务报表尚未完整同步。";
    let missing = scopes;
    // 同步失败时先读已保存的财报，已确认的空年份也不能从更正清单重新补回。
    for (const attempt of sync ? [true, false] : [false]) {
        try {
            const financial = await query({ ...context, sync: attempt }, "financialReports", scopes,
                isDeclaration, accept, (row) => row.declareDate);
            missing = scopes.filter((year) => !financial.savedScopes?.includes(year));
            result = { ...result, rows: includeFinancialReports(result.rows, [], financial.rows),
                fetchedAt: [result.fetchedAt, financial.fetchedAt].sort()[0] };
            if (!missing.length) {
                if (sync && !attempt) result.message = (result.message ?? "") + failure + "当前显示已保存的财务报表。";
                return result;
            }
            break;
        } catch (error) {
            if (attempt && error instanceof Error) failure = "财务报表同步失败。" + error.message;
        }
    }
    try {
        const [snapshot] = sync
            ? await syncTaxSnapshots(accountId, token, account, "corrections", ["current"], isDeclarationCorrectionRow,
                async (taxpayer) => [{ rows: await requestDeclarationCorrection(taxpayer, { action: "list" }) }])
            : await readTaxSnapshots(accountId, token, "corrections", ["current"], isDeclarationCorrectionRow);
        if (snapshot) return {
            ...result, rows: includeFinancialReports(result.rows, snapshot.rows.filter((r) => missing.includes(r.declaredOn.slice(0, 4)))).filter(accept),
            message: (result.message ?? "") + failure + "已尝试从更正清单补充，财务报表可能不完整。",
        };
    } catch {
        // 辅助清单失败时仍保留主查询结果，并明确提示缺少的数据。
    }
    return { ...result, message: (result.message ?? "") + failure };
}

export async function queryTaxDeclarations(accountId: string, token: string | null, period: string, account?: BrowserTaxAccount, sync = false) {
    const context = { accountId, token, account, sync };
    const base = await queryDeclarationPeriod(period, context);
    const year = period.slice(0, 4);
    const next = taxSnapshotWindow(String(Number(year) + 1));
    const scopes = next.from <= next.to ? [year, next.from.slice(0, 4)] : [year];
    const result = await withFinancialReports(base, context, scopes, (row) => row.periodEnd.slice(0, 7).replace("-", "") === period);
    const order = ["增值税", "企业所得税", "个人所得税", "印花税", "财务报表", "残疾人就业保障金"];
    const rank = (row: TaxDeclarationRow) => {
        const index = order.indexOf(declarationProject(row.declareKind) ?? "");
        return index < 0 ? order.length : index;
    };
    return { ...result, rows: result.rows.map((row) => ({ ...row, declareKind: declarationLabel(row, account?.standard) }))
        .sort((a, b) => rank(a) - rank(b)) };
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
        (row) => filingMonth(row, start, end), (row) => row.declareDate);
}

export async function queryDeclarationHistory(accountId: string, token: string | null, from: string, to: string, account?: BrowserTaxAccount, sync = false) {
    const context = { accountId, token, account, sync };
    const accept = (row: TaxDeclarationRow) => row.declareDate >= from && row.declareDate <= to && isCurrentDeclaration(row);
    const base = await query(context, "declarations", taxSnapshotYears(from, to, true), isDeclaration, accept, (row) => row.declareDate);
    return withFinancialReports(base, context, taxSnapshotYears(from, to), accept);
}

export async function queryTaxReports(accountId: string, token: string | null, from: string, to: string, account?: BrowserTaxAccount, sync = false): Promise<QueryResult<ReportRow>> {
    const result = await queryDeclarationHistory(accountId, token, from, to, account, sync);
    if (!result.rows.some((row) => row.payable !== 0)) return result;
    try {
        const payments = await queryTaxPayments(accountId, token, from, to, account, sync);
        if (!payments.message) return { ...result, rows: attachPaymentDates(result.rows, payments.rows) };
    } catch {
        // 不用不完整的缴款信息判断唯一匹配。
    }
    return { ...result, message: (result.message ?? "") + "缴款信息不完整，未匹配缴款日期。" };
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
        rows: result.rows.filter((row) => isCurrentDeclaration(row) && row.payable !== 0).map((row) => ({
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
