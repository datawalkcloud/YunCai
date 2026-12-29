import { TaxPortalApi } from "@/apis-gen";
import { apiConfig } from "./api-client";

type BrowserTaxOperation = "todos" | "declarations" | "financialReports" | "payments" | "certificates" | "taxKinds" | "invoices" | "corrections" | "certificateVouchers" | "certificateDocuments";

/**
 * 任务中心仅记录操作类型与结果，实际税局明细留在对应的查询页面。
 * 只登记成功的查询：失败的浏览器查询几乎都卡在「税局没登录 / 环境没就绪」，等于没真正向税局办过事，
 * 不该在任务中心留一行失败（与后端「没进税局就不留记录」同口径）。
 */
export async function trackBrowserTaxQuery<T>(
    accountSetId: string,
    token: string | null,
    operation: BrowserTaxOperation,
    run: () => Promise<T>,
): Promise<T> {
    if (!accountSetId || !token) return run();

    const requestId = crypto.randomUUID();
    const startedAt = performance.now();
    let succeeded = false;
    try {
        const result = await run();
        succeeded = true;
        return result;
    } finally {
        if (succeeded) {
            const elapsedMs = Math.min(300_000, Math.round(performance.now() - startedAt));
            void new TaxPortalApi(apiConfig(token)).taxPortalAccountSetIdTasksBrowserQueryPost({
                accountSetId,
                taxBrowserQueryRecordRequest: { requestId, operation, succeeded, elapsedMs },
            }, { keepalive: true }).catch(() => {
                // 任务台账暂时不可用时，保留原查询结果。
            });
        }
    }
}
