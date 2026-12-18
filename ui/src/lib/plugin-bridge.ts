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

/**
 * 与后端 TaxExtensionTaskKind 对齐的任务种类。插件里已落地的动作：
 *  - Probe = 1：读 DOM / 明文报文快照（自检）。
 *  - IitPersonnel = 7：读个税「人员信息采集」已解密的 queryRyxxcjList 明文，解析成人员行回传。
 * 其余 kind 后端有枚举但插件未实现，调用前应先用 tax-extension.ts 的 EXTENSION_SUPPORTED_KINDS 过滤。
 */
const KIND_PROBE = 1;
const KIND_IIT_PERSONNEL = 7;

/** 等待插件回传终态的轮询节奏。插件一轮 runSession 是 fire-and-forget，ui 只能靠 poll 看任务态。 */
const POLL_INTERVAL_MS = 500;
/** probe 是即时动作（读 DOM / 缓冲），10s 够用。 */
const POLL_TIMES_PROBE = 20;
/** 个税人员同步：注入 inject.js → 页面回传 10s 超时 → 提交 result → 落库；给 40s 缓冲。 */
const POLL_TIMES_IIT = 80;

export interface BrowserFetchResult {
    taskId: string;
    status: string;
    success: boolean | null;
    resultJson: string | null;
    suggestion: string | null;
}

/**
 * 扩展装到页面上的最小 chrome.runtime 形态；不引 @types/chrome，避免污染网页构建。
 * Chrome/Edge 在页面里注的是顶层 `chrome` 对象（globalThis.chrome），不是顶层 `runtime`——
 * 老版本这里读错了名字，任何 web 端唤醒都会命中「当前浏览器环境无法与插件通信」的假报错。
 */
type WebExtGlobal = {
    chrome?: {
        runtime?: {
            sendMessage?: (extensionId: string, message: unknown, callback: (response: unknown) => void) => void;
            lastError?: string;
        };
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

/** 建一条取数任务，落库等插件领取。payload 是动作参数的 JSON 原文（原样透传给插件）。 */
export async function createPluginTask(
    accountSetId: string,
    token: string | null,
    kind = KIND_PROBE,
    payload = JSON.stringify({ selector: "body" }),
): Promise<string> {
    const data = await postJson<{ taskId?: string }>(
        `/TaxExtension/${encodeURIComponent(accountSetId)}/tasks`,
        token,
        { kind, payload },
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
        const runtime = (globalThis as WebExtGlobal).chrome?.runtime;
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
    const taskId = await createPluginTask(accountSetId, token, KIND_PROBE, JSON.stringify({ selector }));
    const run = await wakePlugin(extensionId, ticket, selector);
    if (!run.ok) {
        throw new Error(run.error ?? "插件执行失败。");
    }
    // 插件回传 result 后置终态；processed=0 时也要能等到 waiting_environment / needs_human。
    const terminal = new Set(["succeeded", "failed", "needs_human", "waiting_environment"]);
    let status = await getPluginTaskStatus(accountSetId, token, taskId);
    for (let i = 0; i < POLL_TIMES_PROBE && !terminal.has(status.status); i++) {
        await new Promise((resolve) => setTimeout(resolve, POLL_INTERVAL_MS));
        status = await getPluginTaskStatus(accountSetId, token, taskId);
    }
    return status;
}

/** 插件人员同步的一轮结果：行 + 终态状态 + 提示（succeeded 时 rows 有值）。 */
export interface IitPersonnelPluginResult {
    status: string;
    rows: IitPersonnelRow[];
    suggestion: string | null;
}

/** 与插件 types.ts 的 IitPersonnelRow 对齐的人员行（字段全小写驼峰）。 */
export interface IitPersonnelRow {
    key: string;
    code: string;
    name: string;
    idTypeText: string;
    idNo: string;
    phone: string;
    genderText: string;
    employTypeText: string;
    statusText: string;
    hireDate: string;
    leaveDate: string;
    dept: string;
    /** 出生日期（yyyy-MM-dd）：脱敏号为空。 */
    birthDate: string;
    isDisabled: boolean;
    isMartyrFamily: boolean;
    isSoloElder: boolean;
    reportStateText: string;
    verifyStateText: string;
    deductionText: string;
}

/** 解析 succeeded 任务 resultJson 里的人员行；结构不符时回空数组。 */
function parsePersonnelRows(resultJson: string | null): IitPersonnelRow[] {
    if (!resultJson) return [];
    try {
        const parsed = JSON.parse(resultJson) as { rows?: unknown };
        return Array.isArray(parsed.rows) ? (parsed.rows as IitPersonnelRow[]) : [];
    } catch {
        return [];
    }
}

/**
 * 用浏览器插件同步个税「人员信息采集」名单：票据 → 建 IitPersonnel 任务 → 唤醒插件 → 轮询取回人员行。
 *
 * 插件读的是用户浏览器里已登录、已加载名单的个税页面明文报文（不点界面、不直连加密接口），
 * 所以要求用户已停在「单位办税 → 人员信息采集」页且名单已出。任一环节失败以 Error 抛出；
 * 页面没就绪 / 需登录会回 waiting_environment / needs_human，由界面提示用户处理后重试。
 * 取到的行交给调用方写 `/salary/employees/sync-from-iit`（写档案仍走网页 JWT，不经插件）。
 */
export async function browserIitPersonnelViaPlugin(
    presence: ExtensionPresence,
    accountSetId: string,
    token: string | null,
): Promise<IitPersonnelPluginResult> {
    if (!presence.ready || !presence.extensionId) {
        throw new Error("未检测到浏览器插件，无法用浏览器同步个税人员。");
    }
    const extensionId = presence.extensionId;
    const ticket = await issuePluginTicket(accountSetId, token, extensionId);
    const taskId = await createPluginTask(accountSetId, token, KIND_IIT_PERSONNEL, JSON.stringify({ mode: "iitPersonnel" }));
    // 人员同步不需要 DOM 选择器，wakePlugin 的 selector 仅作 P0 兜底参数，这里留空体。
    const run = await wakePlugin(extensionId, ticket, "");
    if (!run.ok) {
        throw new Error(run.error ?? "插件执行失败。");
    }

    const terminal = new Set(["succeeded", "failed", "needs_human", "waiting_environment"]);
    let status = await getPluginTaskStatus(accountSetId, token, taskId);
    for (let i = 0; i < POLL_TIMES_IIT && !terminal.has(status.status); i++) {
        await new Promise((resolve) => setTimeout(resolve, POLL_INTERVAL_MS));
        status = await getPluginTaskStatus(accountSetId, token, taskId);
    }
    return {
        status: status.status,
        rows: status.status === "succeeded" ? parsePersonnelRows(status.resultJson) : [],
        suggestion: status.suggestion,
    };
}
