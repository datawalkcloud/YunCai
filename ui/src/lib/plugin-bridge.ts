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
import type { TaxInvoiceSyncResult } from "./tax-portal";

/** 后端 API 根：同源 /api 前缀，nginx 会剥掉前缀转发到 api 服务。 */
const API = "/api";

/** 与插件 types.ts 的 MESSAGE.start 对齐的派发消息；值必须完全一致。 */
const START_TYPE = "YUNCAI_START";

/** 新版「一键取票」完整流程消息：插件接管登录引导、日期询问、分批取票、导入与附件。 */
const INVOICE_FLOW_TYPE = "YUNCAI_INVOICE_FLOW";
/** 插件引导浮层到达终态时 postMessage 给网页的事件（source 与扩展侧 POST_SOURCE 一致）。 */
const BRIDGE_SOURCE = "yuncai-extension-bridge";
const INVOICE_FLOW_DONE_TYPE = "YUNCAI_INVOICE_FLOW_DONE";

/**
 * 与后端 TaxExtensionTaskKind 对齐的任务种类。插件里已落地的动作：
 *  - Probe = 1：读 DOM / 明文报文快照（自检）。
 *  - IitPersonnel = 7：读个税「人员信息采集」已解密的 queryRyxxcjList 明文，解析成人员行回传。
 * 其余 kind 后端有枚举但插件未实现，调用前应先用 tax-extension.ts 的 EXTENSION_SUPPORTED_KINDS 过滤。
 */
const KIND_PROBE = 1;
const KIND_INVOICES = 6;
const KIND_IIT_PERSONNEL = 7;

/** 等待插件回传终态的轮询节奏。插件一轮 runSession 是 fire-and-forget，ui 只能靠 poll 看任务态。 */
const POLL_INTERVAL_MS = 500;
/** probe 是即时动作（读 DOM / 缓冲），10s 够用。 */
const POLL_TIMES_PROBE = 20;
/** 个税人员同步：注入 inject.js → 页面回传 10s 超时 → 提交 result → 落库；给 40s 缓冲。 */
const POLL_TIMES_IIT = 80;
/** 一键取票：插件要开页/导航/点查询/翻页（最多 15 页，每页约 2s）再回传，给到约 120s。 */
const POLL_TIMES_INVOICE = 240;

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

/** 与插件 types.ts 的 TaxInvoiceRow 对齐的一张票头（方向整数 1 销项 / 2 进项，日期 yyyy-MM-dd）。 */
export interface InvoicePluginRow {
    direction: number;
    invoiceType: string;
    issueDate: string;
    invoiceNo: string;
    partnerName: string;
    amount: number;
    tax: number;
    goodsName: string | null;
    raw: string | null;
}

/** 插件取票一轮的结果：终态状态 + 解析出的票头行数 + 落库汇总（succeeded 时 result 有值）+ 提示。 */
export interface InvoicePluginResult {
    status: string;
    fetched: number;
    result: TaxInvoiceSyncResult | null;
    suggestion: string | null;
}

function parseInvoiceRows(resultJson: string | null): InvoicePluginRow[] {
    if (!resultJson) return [];
    try {
        const parsed = JSON.parse(resultJson) as { invoices?: unknown };
        return Array.isArray(parsed.invoices) ? (parsed.invoices as InvoicePluginRow[]) : [];
    } catch {
        return [];
    }
}

/**
 * 用浏览器插件「一键取票」：票据 → 建 Invoices 任务（带纳税人识别号与开票区间）→ 唤醒插件 →
 * 轮询取回插件解析好的票头行 → 提交主 API 落库（复用 Invoices 模块导入器），回传与 Playwright 同款结果。
 *
 * 插件读的是用户已登录的数电发票平台「全量发票查询」明文报文，不点界面、不直连加密接口。
 * 环境没就绪 / 需登录会回 waiting_environment / needs_human，由界面提示用户处理后重试（页面刷新会自动续跑）。
 */
export async function browserInvoicesViaPlugin(
    presence: ExtensionPresence,
    accountSetId: string,
    token: string | null,
    options: { start: string; end: string; taxpayerNumber?: string },
): Promise<InvoicePluginResult> {
    if (!presence.ready || !presence.extensionId) {
        throw new Error("未检测到浏览器插件，无法用浏览器取票。");
    }
    // 方向由票头 Gjbq（查询类型 取得/开具）直接决定，纳税人识别号只作可选兜底，不再强制。
    const extensionId = presence.extensionId;
    const ticket = await issuePluginTicket(accountSetId, token, extensionId);
    const payload = JSON.stringify({
        mode: "invoices",
        start: options.start,
        end: options.end,
        ownTaxpayerNumber: options.taxpayerNumber,
    });
    const taskId = await createPluginTask(accountSetId, token, KIND_INVOICES, payload);
    const run = await wakePlugin(extensionId, ticket, "");
    if (!run.ok) {
        throw new Error(run.error ?? "插件执行失败。");
    }

    const terminal = new Set(["succeeded", "failed", "needs_human", "waiting_environment"]);
    let status = await getPluginTaskStatus(accountSetId, token, taskId);
    for (let i = 0; i < POLL_TIMES_INVOICE && !terminal.has(status.status); i++) {
        await new Promise((resolve) => setTimeout(resolve, POLL_INTERVAL_MS));
        status = await getPluginTaskStatus(accountSetId, token, taskId);
    }
    if (status.status !== "succeeded") {
        return { status: status.status, fetched: 0, result: null, suggestion: status.suggestion };
    }

    const rows = parseInvoiceRows(status.resultJson);
    // 票头行交主 API 落库（方向/日期已是终态字段，无需插件再拼）。空列表也提交：让后端出「本期 0 张」汇总。
    const result = await postJson<TaxInvoiceSyncResult>(
        `/TaxPortal/${encodeURIComponent(accountSetId)}/invoices/import-from-extension`,
        token,
        { rows, start: options.start, end: options.end },
    );
    return { status: status.status, fetched: rows.length, result, suggestion: status.suggestion };
}

// ---------- 新版「一键取票」：插件接管登录引导、日期询问、分批取票、导入与附件 ----------

export interface InvoiceFlowSummaryRow {
    direction: string;
    periodStart?: string;
    periodEnd?: string;
    count: number;
    amount?: number;
    tax?: number;
    total?: number;
}

export interface InvoiceFlowResult {
    fetched: number;
    imported: number;
    skipped: number;
    attached?: number;
    attachFailed?: number;
    warnings?: string[];
    summary?: InvoiceFlowSummaryRow[];
}

export interface InvoiceFlowDonePayload {
    type: typeof INVOICE_FLOW_DONE_TYPE;
    flowId: string;
    phase: string;
    ok: boolean;
    result?: InvoiceFlowResult;
    error?: string;
}

export interface InvoiceFlowStartReply {
    started: boolean;
    flowId?: string;
    /** 已有流程在跑：重复点击不会新开流程，插件侧会聚焦已有引导浮层。 */
    resumed?: boolean;
    error?: string;
    /** 旧版插件不认识该消息（未响应/连接不存在），调用方可回退旧链路。 */
    unsupported?: boolean;
}

/**
 * 通知插件启动「一键取票」完整流程：插件在云财页面上渲染引导浮层（登录 → 日期区间 → 进度 → 结果），
 * 并直接调用主 API 导入发票与上传附件，不依赖网页轮询任务或自行导入。
 * 旧版插件不识别该消息时返回 `unsupported: true`，由调用方回退到旧链路。
 */
export function startInvoiceFlowViaExtension(
    presence: ExtensionPresence,
    accountSetId: string,
    token: string | null,
    options?: { taxpayerNumber?: string; province?: string },
): Promise<InvoiceFlowStartReply> {
    return new Promise((resolve) => {
        if (!presence.ready || !presence.extensionId) {
            resolve({ started: false, error: "未检测到浏览器插件，无法用浏览器取票。" });
            return;
        }
        if (!token) {
            resolve({ started: false, error: "登录状态已失效，请重新登录后再试。" });
            return;
        }
        const runtime = (globalThis as WebExtGlobal).chrome?.runtime;
        if (!runtime?.sendMessage) {
            resolve({ started: false, error: "当前浏览器环境无法与插件通信，请确认插件已安装并启用。" });
            return;
        }
        let settled = false;
        let timer = 0;
        const finish = (reply: InvoiceFlowStartReply): void => {
            if (settled) return;
            settled = true;
            clearTimeout(timer);
            resolve(reply);
        };
        timer = setTimeout(
            () => finish({ started: false, error: "插件无响应，请确认已安装并启用「云财报税助手」后重试。" }),
            15_000,
        );
        try {
            runtime.sendMessage(
                presence.extensionId,
                {
                    type: INVOICE_FLOW_TYPE,
                    baseUrl: `${window.location.origin}${API}`,
                    jwt: token,
                    accountSetId,
                    ownTaxpayerNumber: options?.taxpayerNumber?.trim() || undefined,
                    province: options?.province?.trim() || undefined,
                },
                (response: unknown) => {
                    const lastError = runtime.lastError ? String(runtime.lastError) : "";
                    if (lastError) {
                        const unsupported = /receiving end does not exist|message port closed|could not establish connection/i.test(lastError);
                        finish({ started: false, error: lastError, unsupported });
                        return;
                    }
                    const reply = response as
                        | { ok?: boolean; started?: boolean; flowId?: string; resumed?: boolean; error?: string }
                        | undefined;
                    if (reply?.ok && reply.flowId) {
                        finish({
                            started: true,
                            flowId: reply.flowId,
                            resumed: reply.resumed === true,
                        });
                        return;
                    }
                    if (reply && typeof reply === "object" && (reply.ok === false || reply.error)) {
                        finish({ started: false, error: reply.error ?? "插件未能启动一键取票流程。" });
                        return;
                    }
                    // 没有任何应答体：按旧版插件处理（没有处理该消息类型）。
                    finish({ started: false, error: "插件未响应一键取票请求。", unsupported: true });
                },
            );
        } catch (error) {
            finish({
                started: false,
                error: error instanceof Error ? error.message : String(error),
                unsupported: true,
            });
        }
    });
}

/** 等待插件引导浮层发来的流程终态事件（done / error / cancelled）。 */
export function waitInvoiceFlowDone(flowId: string, timeoutMs = 30 * 60_000): Promise<InvoiceFlowDonePayload> {
    return new Promise((resolve, reject) => {
        let settled = false;
        let timer = 0;
        const cleanup = (): void => {
            window.removeEventListener("message", onMessage);
            clearTimeout(timer);
        };
        const onMessage = (event: MessageEvent): void => {
            if (event.source !== window) return;
            const data = event.data as { source?: string; payload?: InvoiceFlowDonePayload } | null;
            if (!data || data.source !== BRIDGE_SOURCE) return;
            const payload = data.payload;
            if (!payload || payload.type !== INVOICE_FLOW_DONE_TYPE) return;
            if (payload.flowId !== flowId) return;
            settled = true;
            cleanup();
            resolve(payload);
        };
        timer = setTimeout(() => {
            if (settled) return;
            settled = true;
            cleanup();
            reject(new Error("等待插件一键取票流程结果超时，请查看插件浮层或稍后刷新页面。"));
        }, timeoutMs);
        window.addEventListener("message", onMessage);
    });
}
