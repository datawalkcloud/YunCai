import { TaxBrowserSnapshotsApi, type TaxBrowserSnapshotResult } from "@/apis-gen";
import { fetchMyPermissions } from "@/api/security";
import { apiConfig, apiErrorMessage, apiErrorStatus } from "./api-client";
import { trackBrowserTaxQuery } from "./browser-tax-task";

export interface BrowserTaxAccount {
    standard?: number;
    taxpayerNumber?: string | null;
    /** 报税地区（省级税务局名称，如「浙江省」）；页面据此拼出省份电子税务局后台入口。 */
    taxRegion?: string | null;
}

export type BrowserTaxDataset =
    | "declarations" | "financialReports" | "payments" | "certificates" | "taxKinds"
    | "todos" | "corrections" | "certificateVouchers";

interface SnapshotData<Row> {
    rows: Row[];
    levyType?: string | null;
    sourceRowCount?: number;
}

export interface BrowserTaxSnapshot<Row> extends SnapshotData<Row> {
    scope: string;
    savedAt: string;
}

export type TaxRowValidator<Row> = (value: unknown) => value is Row;

function parseSnapshots<Row>(snapshots: TaxBrowserSnapshotResult[], validate: TaxRowValidator<Row>): BrowserTaxSnapshot<Row>[] {
    return snapshots.map(({ scope, savedAt, rows, levyType, sourceRowCount }) => {
        if (!rows.every(validate)) throw new Error("已保存的税务数据格式无法识别，请重新同步。");
        return { scope, savedAt: savedAt.toISOString(), rows, levyType, sourceRowCount: sourceRowCount ?? undefined };
    });
}

export async function readTaxSnapshots<Row>(
    accountSetId: string, token: string | null, dataset: BrowserTaxDataset, scopes: string[], validate: TaxRowValidator<Row>,
) {
    if (!accountSetId || !token) return [];
    try {
        const response = await new TaxBrowserSnapshotsApi(apiConfig(token)).accountsetsAccountSetIdTaxBrowserSnapshotsDatasetGet(
            { accountSetId, dataset, scopes: scopes.join(",") },
        );
        return parseSnapshots(response, validate);
    } catch (error) {
        // 服务端版本较旧时尚未提供快照接口（404）：按「暂无已保存数据」处理，
        // 避免进入报税各页就在首屏弹出与页面无关的接口不存在提示；升级服务端后自动恢复。
        if (apiErrorStatus(error) === 404) return [];
        throw new Error(await apiErrorMessage(error, "读取已保存的税务数据失败。"));
    }
}

export async function syncTaxSnapshots<Row extends object>(
    accountSetId: string, token: string | null, account: BrowserTaxAccount | undefined, dataset: BrowserTaxDataset,
    scopes: string[], validate: TaxRowValidator<Row>, pull: (taxpayerNumber: string) => Promise<SnapshotData<Row>[]>,
) {
    if (!accountSetId || !token) throw new Error("请先登录云财并进入需要同步的账套。");
    const taxpayerNumber = account?.taxpayerNumber?.trim().toUpperCase() ?? "";
    if (!/^[0-9A-Z]{18}$/.test(taxpayerNumber)) throw new Error("请先在当前账套维护 18 位纳税人识别号。");

    try {
        const access = await fetchMyPermissions(accountSetId, token);
        if (!access.isAdmin && !access.permissions.includes("tax.edit")) throw new Error("同步数据需要此账套的税务编辑权限。");
        return await trackBrowserTaxQuery(accountSetId, token, dataset, async () => {
            const pulled = await pull(taxpayerNumber);
            if (pulled.length !== scopes.length || pulled.some(({ rows }) => !rows.every(validate))) {
                throw new Error("浏览器插件返回的记录格式无法识别，请更新插件后重试。");
            }
            const response = await new TaxBrowserSnapshotsApi(apiConfig(token)).accountsetsAccountSetIdTaxBrowserSnapshotsDatasetPut({
                accountSetId, dataset,
                taxBrowserSnapshotSaveRequest: {
                    taxpayerNumber,
                    snapshots: pulled.map(({ rows, levyType, sourceRowCount }, index) => ({
                        scope: scopes[index], rows, levyType: levyType ?? null, sourceRowCount: sourceRowCount ?? null,
                    })),
                },
            });
            return parseSnapshots(response, validate);
        });
    } catch (error) {
        // 快照保存接口同样依赖新版服务端；旧版返回 404 时给明确原因，而不是泛化的「接口不存在」。
        if (apiErrorStatus(error) === 404) {
            throw new Error("当前服务端版本暂不支持保存税务同步数据，请管理员升级服务端后重试。");
        }
        throw new Error(await apiErrorMessage(error, "税务数据同步失败，已保存的结果仍可查看。"));
    }
}

export function taxSnapshotSummary<Row>(scopes: string[], snapshots: BrowserTaxSnapshot<Row>[]) {
    const unavailable = scopes.filter((scope) => !snapshots.some((snapshot) => snapshot.scope === scope));
    const fetchedAt = snapshots.map((snapshot) => snapshot.savedAt).sort()[0];
    const message = snapshots.length === 0
        ? "尚未保存此范围的数据，请点击同步税局数据。"
        : unavailable.length ? `尚未同步 ${unavailable.join("、")} 年的数据，当前显示已保存的记录。` : undefined;
    return { fetchedAt, message };
}

export function taxSnapshotYears(from: string, to: string, includePriorYear = false) {
    const start = Number(from.slice(0, 4)) - Number(includePriorYear);
    const end = Number(to.slice(0, 4));
    if (from > to || !Number.isInteger(start) || !Number.isInteger(end) || start < 1900 || end > 9998 ||
        end < start || end - start >= 3) return [];
    return Array.from({ length: end - start + 1 }, (_, index) => String(start + index));
}

export function taxSnapshotWindow(year: string, includeFutureDates = false) {
    const today = new Intl.DateTimeFormat("sv-SE", { timeZone: "Asia/Shanghai" }).format(new Date());
    const from = `${year}-01-01`;
    const yearEnd = `${year}-12-31`;
    return { from, to: includeFutureDates || yearEnd < today ? yearEnd : today };
}
