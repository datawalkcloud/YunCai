import { TaxPortalApi } from "@/apis-gen";
import { apiConfigWithHeaders } from "./api-client";
import { requireSharedTaxPortal } from "./tax-extension";

export interface CertificateVoucher {
    voucherNo: string;
    paidOn: string;
    periodStart: string;
    periodEnd: string;
    amountText: string;
}

export interface CertificateIssueReceipt {
    total: string;
    files: number;
    issuedAt: string;
}

type Command =
    | { action: "list" | "documents"; taxpayerNumber: string; from: string; to: string }
    | { action: "preview"; taxpayerNumber: string; from: string; to: string; voucher: CertificateVoucher }
    | { action: "issue"; previewId: string; grant: string }
    | { action: "cancel" | "download"; previewId: string };

interface BrowserReply {
    ok?: boolean;
    rows?: CertificateVoucher[];
    documents?: unknown[];
    previewId?: string;
    voucher?: CertificateVoucher;
    receipt?: CertificateIssueReceipt;
    downloaded?: boolean;
    error?: string;
    unknown?: boolean;
}

interface Runtime {
    sendMessage(id: string, message: unknown, callback: (result: BrowserReply | undefined) => void): void;
    lastError?: unknown;
}

export class CertificateIssueUnknown extends Error {}

export async function certificateIssuePlugin(): Promise<string> {
    const plugin = await requireSharedTaxPortal();
    if (!plugin.extensionId || !plugin.certificateIssue) throw new Error("请重新加载新版云财报税助手，刷新页面后重试。");
    return plugin.extensionId;
}

export function requestCertificateIssue(extensionId: string, command: Command): Promise<BrowserReply> {
    const runtime = (globalThis as { chrome?: { runtime?: Runtime } }).chrome?.runtime;
    if (!runtime?.sendMessage) return Promise.reject(new Error("当前浏览器无法连接云财报税助手。"));

    const interrupted = () => command.action === "issue"
        ? new CertificateIssueUnknown("未能确认税局开具结果，请先核对税局开具记录。")
        : new Error("浏览器插件没有返回结果，请确认税局已登录后重试。");
    return new Promise((resolve, reject) => {
        const timer = window.setTimeout(() => reject(interrupted()), 55_000);
        try {
            runtime.sendMessage(extensionId, { type: "YUNCAI_CERTIFICATE_ISSUE_V1", ...command }, (result) => {
                window.clearTimeout(timer);
                if (runtime.lastError || !result) {
                    reject(interrupted());
                } else if (result.ok !== true) {
                    const message = result.error ?? "完税证明操作失败，请稍后重试。";
                    reject(result.unknown ? new CertificateIssueUnknown(message) : new Error(message));
                } else {
                    resolve(result);
                }
            });
        } catch {
            window.clearTimeout(timer);
            reject(interrupted());
        }
    });
}

export async function authorizeCertificateIssue(
    accountSetId: string,
    token: string | null,
    previewId: string,
    voucherNo: string,
    headers: Record<string, string>,
): Promise<string> {
    const ticket = await new TaxPortalApi(apiConfigWithHeaders(token, headers)).taxPortalAccountSetIdCertificatesIssueGrantPost({
        accountSetId,
        taxCertificateIssueGrantRequest: { previewId, voucherNo },
    });
    if (!ticket.grant) throw new Error("开具授权未返回，请重新确认。");
    return ticket.grant;
}
