/**
 * 浏览器插件「取数」的网页侧编排：换票据 → 建任务 → 唤醒插件执行 → 轮询取回结果。
 *
 * 与桌面助手通道（tax-assistant.ts）并列：助手走自定义协议唤起本机程序，插件走
 * chrome.runtime 外部消息唤醒已安装的扩展。
 *
 * 【决策 2026-12-16】浏览器插件是报税主通道，本编排即其落地入口；服务端 Playwright
 * 通道已降为「弃用兜底」，由 tax-extension.ts 的 RPA_FALLBACK_ENABLED 统一控制。
 * 现阶段本桥只跑通 probe（读 DOM / 明文报文）；其余 kind 的插件动作尚未实现，
 * 迁移一类就在下方补一条 createPluginTask 的 kind 分支，并从「兜底」里摘掉该类。
 */
import type { ExtensionPresence } from "./tax-extension";

/** 后端 API 根：同源 /api 前缀，nginx 会剥掉前缀转发到 api 服务。 */
const API = "/api";

/** 与插件 types.ts 的 MESSAGE.start 对齐的派发消息；值必须完全一致。 */
const START_TYPE = "YUNCAI_START";

/** 插件当前真正落地了的动作只有 P1 探针：kind=1=Probe。其余 kind 后端有枚举但插件未实现。 */
const KIND_PROBE = 1;

/** 等待插件回传终态的轮询节奏：每 0.5s 一次，最多 20 次（约 10s）。 */
const POLL_TIMES = 20;
const POLL_INTERVAL_MS = 500;

export interface BrowserFetchResult {
    taskId: string;
    status: string;
    success: boolean | null;
    resultJson: string | null;
    suggestion: string | null;
}

/** 扩展装到页面上的最小 chrome.runtime 形态；不引 @types/chrome，避免污染网页构建。 */
type WebExtRuntime = {
    runtime?: {
        sendMessage?: (extensionId: string, message: unknown, callback: (response: unknown) => void) => void;
        lastError?: string;
    };
};

async function postJson<T>(path: string, token: string | null, body?: unknown): Promise<T> {
    const response = await fetch(`${API}${path}`, {
        method: "POST",
        headers: {
            ...(token ? { Authorization: `Bearer ${token}` } : {}),
            ...(body ? { "Content-Type": "application/json" } : {}),
        },
        body: body ? JSON.stringify(body) : undefined,
    });
    let data: unknown = null;
    try {
        data = await response.json();
    } catch {
        // 非 JSON 响应按失败处理。
    }
    if (!response.ok) {
        const message = (data as { message?: unknown })?.message;
        throw new Error(typeof message === "string" && message ? message : "插件取数请求失败，请重试。");
    }
    return data as T;
}

/** 换一次性票据，绑定当前扩展 ID，插件拿去换短期 token。 */
export async function issuePluginTicket(accountSetId: string, token: string | null, extensionId: string): Promise<string> {
    const data = await postJson<{ ticket?: string }>(
        `/TaxExtension/${encodeURIComponent(accountSetId)}/session/ticket`,
        token,
        { extensionId },
    );
    if (typeof data.ticket !== "string" || !data.ticket) {
        throw new Error("获取插件会话票据失败，请重新发起。");
    }
    return data.ticket;
}

/** 建一条取数任务，落库等插件领取。 */
export async function createPluginTask(accountSetId: string, token: string | null, selector = "body"): Promise<string> {
    const data = await postJson<{ taskId?: string }>(
        `/TaxExtension/${encodeURIComponent(accountSetId)}/tasks`,
        token,
        { kind: KIND_PROBE, payload: JSON.stringify({ selector }) },
    );
    if (typeof data.taskId !== "string" || !data.taskId) {
        throw new Error("创建取数任务失败，请重试。");
    }
    return data.taskId;
}

/** 查询任务状态与原始报文。 */
export async function getPluginTaskStatus(
    accountSetId: string,
    token: string | null,
    taskId: string,
): Promise<BrowserFetchResult> {
    const response = await fetch(
        `${API}/TaxExtension/${encodeURIComponent(accountSetId)}/tasks/${encodeURIComponent(taskId)}/status`,
        { headers: token ? { Authorization: `Bearer ${token}` } : undefined },
    );
    const data = (await response.json().catch(() => ({}))) as Record<string, unknown>;
    return {
        taskId: String(data.taskId ?? taskId),
        status: String(data.status ?? ""),
        success: (data.success as boolean | null) ?? null,
        resultJson: (data.resultJson as string | null) ?? null,
        suggestion: (data.suggestion as string | null) ?? null,
    };
}

/** 用外部消息唤醒插件执行本轮取数；插件 background 已实现 YUNCAI_START 处理。 */
function wakePlugin(
    extensionId: string,
    ticket: string,
    selector: string,
): Promise<{ ok: boolean; processed?: number; error?: string }> {
    return new Promise((resolve, reject) => {
        const runtime = (globalThis as WebExtRuntime).runtime;
        if (!runtime?.sendMessage) {
            reject(new Error("当前浏览器环境无法与插件通信，请确认插件已安装并启用。"));
            return;
        }
        let settled = false;
        const done = (fn: () => void) => {
            if (settled) return;
            settled = true;
            fn();
        };
        // 兜底超时：service worker 冷启动或没收到时，不至于把界面吊死。
        const timer = setTimeout(
            () => done(() => reject(new Error("插件无响应，请确认已安装「云财报税助手」后重试。"))),
            15000,
        );
        try {
            runtime.sendMessage(
                extensionId,
                {
                    type: START_TYPE,
                    baseUrl: `${window.location.origin}${API}`,
                    ticket,
                    extensionId,
                    selector,
                },
                (response: unknown) => {
                    clearTimeout(timer);
                    const lastError = runtime.lastError;
                    if (lastError) {
                        done(() => reject(new Error(lastError)));
                        return;
                    }
                    done(() => resolve((response ?? { ok: false }) as { ok: boolean }));
                },
            );
        } catch (error) {
            clearTimeout(timer);
            done(() => reject(error instanceof Error ? error : new Error(String(error))));
        }
    });
}

/**
 * 完整一轮浏览器取数：票据 → 任务 → 唤醒 → 轮询终态。
 * 调用方拿到终态与原始报文；任一环节失败以 Error 抛出，交由界面提示与回落。
 */
export async function browserFetchViaPlugin(
    presence: ExtensionPresence,
    accountSetId: string,
    token: string | null,
    selector = "body",
): Promise<BrowserFetchResult> {
    if (!presence.ready || !presence.extensionId) {
        throw new Error("未检测到浏览器插件，无法用浏览器取数。");
    }
    const extensionId = presence.extensionId;
    const ticket = await issuePluginTicket(accountSetId, token, extensionId);
    const taskId = await createPluginTask(accountSetId, token, selector);
    const run = await wakePlugin(extensionId, ticket, selector);
    if (!run.ok) {
        throw new Error(run.error ?? "插件执行失败。");
    }
    // 插件回传 result 后置终态；processed=0 时也要能等到 waiting_environment / needs_human。
    const terminal = new Set(["succeeded", "failed", "needs_human", "waiting_environment"]);
    let status = await getPluginTaskStatus(accountSetId, token, taskId);
    for (let i = 0; i < POLL_TIMES && !terminal.has(status.status); i++) {
        await new Promise((resolve) => setTimeout(resolve, POLL_INTERVAL_MS));
        status = await getPluginTaskStatus(accountSetId, token, taskId);
    }
    return status;
}
