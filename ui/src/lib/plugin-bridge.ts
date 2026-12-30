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
import { probeExtension, requireSharedTaxPortal, type ExtensionPresence } from "./tax-extension";
import type { BankConnectionInfo, BankStatementRow } from "@/apis-gen";
import type { TaxInvoiceExtensionRowDto } from "@/apis-gen";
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

export interface DeclarationTodoRow {
    name: string;
    dueDate: string;
    status: string;
    canCorrect?: true;
}

export interface DeclarationCorrectionRow {
    position: number;
    form: string;
    periodStart: string;
    periodEnd: string;
    declaredOn: string;
    amount: string;
    actions: ("更正" | "作废")[];
}

type CorrectionCommand = ({ action: "list" } | { action: "open"; row?: DeclarationCorrectionRow; todo?: DeclarationTodoRow }) & { from?: string; to?: string };

export async function requestDeclarationCorrection(taxpayerNumber: string, command: CorrectionCommand): Promise<DeclarationCorrectionRow[]> {
    const { extensionId, correctionMenu } = await requireSharedTaxPortal();
    if (!correctionMenu) throw new Error("请更新或重新加载支持申报更正与作废菜单的报税助手，再刷新页面。");
    const runtime = (globalThis as WebExtGlobal).chrome?.runtime;
    if (!extensionId || !runtime?.sendMessage) throw new Error("请安装并启用新版云财报税助手。");
    const sendMessage = runtime.sendMessage.bind(runtime);
    return new Promise((resolve, reject) => {
        const timer = window.setTimeout(() => reject(new Error("税局更正与作废页面响应超时，请重试。")), 65_000);
        try {
            sendMessage(extensionId, { type: "YUNCAI_DECLARATION_CORRECTION_V1", taxpayerNumber, ...command }, (response) => {
                window.clearTimeout(timer);
                if (runtime.lastError || !response || typeof response !== "object") {
                    reject(new Error("请重新加载新版云财报税助手，然后刷新云财页面。"));
                    return;
                }
                const reply = response as { ok?: unknown; error?: unknown; opened?: unknown; rows?: unknown };
                if (reply.ok === true && command.action === "open" && reply.opened === true) resolve([]);
                else if (reply.ok === true && command.action === "list" && Array.isArray(reply.rows) &&
                    reply.rows.every(isDeclarationCorrectionRow)) resolve(reply.rows);
                else reject(new Error(typeof reply.error === "string" ? reply.error : "税局更正与作废结果无法识别。"));
            });
        } catch {
            window.clearTimeout(timer);
            reject(new Error("无法连接云财报税助手，请确认插件已启用。"));
        }
    });
}

export function isDeclarationCorrectionRow(value: unknown): value is DeclarationCorrectionRow {
    if (!value || typeof value !== "object") return false;
    const row = value as Partial<Record<keyof DeclarationCorrectionRow, unknown>>;
    return typeof row.position === "number" && Number.isSafeInteger(row.position) && row.position > 0 &&
        [row.form, row.periodStart, row.periodEnd, row.declaredOn, row.amount].every((field) => typeof field === "string") &&
        Array.isArray(row.actions) && row.actions.every((action) => action === "更正" || action === "作废");
}

export interface DeclarationTodoReadResult {
    rows: DeclarationTodoRow[];
    /** 插件顺带从税局首页读取到的纳税信用等级（A/B/M/C/D），没有则为空。 */
    taxCreditGrade?: string;
}

/** 从当前浏览器已登录的税局首页读取本期申报待办，并顺带读取首页的纳税信用等级。 */
export async function readDeclarationTodosViaPlugin(taxpayerNumber: string): Promise<DeclarationTodoReadResult> {
    const { extensionId } = await requireSharedTaxPortal();
    const runtime = (globalThis as WebExtGlobal).chrome?.runtime;
    if (!runtime?.sendMessage) {
        throw new Error("请在当前 Chrome 中安装并启用云财报税助手，然后刷新云财页面。");
    }
    const sendMessage = runtime.sendMessage.bind(runtime);

    return new Promise((resolve, reject) => {
        const timeout = window.setTimeout(() => reject(new Error("浏览器插件未及时响应，请重试。")), 15_000);
        try {
            sendMessage(extensionId, { type: "YUNCAI_DECLARATION_TODOS", taxpayerNumber }, (response) => {
                window.clearTimeout(timeout);
                if (runtime.lastError || !response || typeof response !== "object") {
                    reject(new Error("当前插件无法读取申报待办，请更新插件后重试。"));
                    return;
                }
                const reply = response as { ok?: unknown; error?: unknown; rows?: unknown; taxCreditGrade?: unknown };
                if (reply.ok === false && typeof reply.error === "string") {
                    reject(new Error(reply.error));
                    return;
                }
                if (reply.ok !== true || !Array.isArray(reply.rows) || !reply.rows.every(isDeclarationTodoRow)) {
                    reject(new Error("浏览器插件返回的申报待办格式无法识别，请重试。"));
                    return;
                }
                const grade = typeof reply.taxCreditGrade === "string" && /^[ABCDM]$/.test(reply.taxCreditGrade)
                    ? reply.taxCreditGrade
                    : undefined;
                resolve({ rows: reply.rows, taxCreditGrade: grade });
            });
        } catch {
            window.clearTimeout(timeout);
            reject(new Error("无法连接浏览器插件，请确认插件已启用。"));
        }
    });
}

export interface TaxCreditGradeReadResult {
    taxCreditGrade: string | null;
    taxpayerNumber?: string;
}

/**
 * 从当前浏览器已登录的税局首页读取纳税信用等级。
 * silent=true 时插件只读已经打开且已登录的税局首页，不新开标签页。
 */
export async function readTaxCreditGradeViaPlugin(
    taxpayerNumber: string,
    options?: { silent?: boolean },
): Promise<TaxCreditGradeReadResult> {
    const { extensionId } = await requireSharedTaxPortal();
    const runtime = (globalThis as WebExtGlobal).chrome?.runtime;
    if (!runtime?.sendMessage) {
        throw new Error("请在当前 Chrome 中安装并启用云财报税助手，然后刷新云财页面。");
    }
    const sendMessage = runtime.sendMessage.bind(runtime);

    return new Promise((resolve, reject) => {
        const timeout = window.setTimeout(() => reject(new Error("浏览器插件未及时响应，请重试。")), 15_000);
        try {
            const message = {
                type: "YUNCAI_TAX_CREDIT_GRADE",
                taxpayerNumber,
                ...(options?.silent ? { silent: true } : {}),
            };
            sendMessage(extensionId, message, (response) => {
                window.clearTimeout(timeout);
                if (runtime.lastError || !response || typeof response !== "object") {
                    reject(new Error("当前插件不支持自动获取纳税信用等级，请更新报税助手后重试。"));
                    return;
                }
                const reply = response as {
                    ok?: unknown; error?: unknown; taxCreditGrade?: unknown; taxpayerNumber?: unknown;
                };
                if (reply.ok === false && typeof reply.error === "string") {
                    reject(new Error(reply.error));
                    return;
                }
                if (reply.ok !== true) {
                    reject(new Error("浏览器插件返回的纳税信用等级格式无法识别，请重试。"));
                    return;
                }
                const grade = reply.taxCreditGrade;
                if (grade !== null && (typeof grade !== "string" || !/^[ABCDM]$/.test(grade))) {
                    reject(new Error("浏览器插件返回的纳税信用等级格式无法识别，请重试。"));
                    return;
                }
                const taxpayer = reply.taxpayerNumber;
                if (taxpayer !== undefined && (typeof taxpayer !== "string" || !/^[0-9A-Z]{18}$/.test(taxpayer))) {
                    reject(new Error("浏览器插件返回的纳税人识别号格式无法识别，请重试。"));
                    return;
                }
                resolve({ taxCreditGrade: grade ?? null, taxpayerNumber: taxpayer });
            });
        } catch {
            window.clearTimeout(timeout);
            reject(new Error("无法连接浏览器插件，请确认插件已启用。"));
        }
    });
}

export function isDeclarationTodoRow(value: unknown): value is DeclarationTodoRow {
    if (!value || typeof value !== "object") return false;
    const row = value as Partial<Record<keyof DeclarationTodoRow, unknown>>;
    return typeof row.name === "string" && typeof row.dueDate === "string" && typeof row.status === "string" &&
        (row.canCorrect === undefined || row.canCorrect === true);
}

interface EnterprisePluginResult {
    rows: unknown[];
    levyType?: string;
    sourceRowCount?: number;
}

function requestEnterpriseQuery(
    extensionId: string,
    request: { taxpayerNumber: string; kind: "declarations" | "financialReports" | "payments" | "certificates" | "taxKinds"; from?: string; to?: string },
): Promise<EnterprisePluginResult> {
    const runtime = (globalThis as WebExtGlobal).chrome?.runtime;
    if (!runtime?.sendMessage) return Promise.reject(new Error("请确认云财报税助手已在当前浏览器启用。"));
    const sendMessage = runtime.sendMessage.bind(runtime);
    return new Promise((resolve, reject) => {
        const timer = window.setTimeout(() => reject(new Error("税局查询超时，请缩短日期区间后重试。")), 65_000);
        try {
            sendMessage(extensionId, { type: "YUNCAI_ENTERPRISE_QUERY_V1", ...request }, (response) => {
                window.clearTimeout(timer);
                if (runtime.lastError || !response || typeof response !== "object") {
                    reject(new Error("当前浏览器插件连接已断开，请刷新云财页面后重试。"));
                    return;
                }
                const reply = response as { ok?: unknown; error?: unknown; rows?: unknown; levyType?: unknown; sourceRowCount?: unknown };
                if (reply.ok === true && Array.isArray(reply.rows)) {
                    resolve({
                        rows: reply.rows,
                        levyType: typeof reply.levyType === "string" ? reply.levyType : undefined,
                        sourceRowCount: typeof reply.sourceRowCount === "number" ? reply.sourceRowCount : undefined,
                    });
                    return;
                }
                reject(new Error(typeof reply.error === "string" ? reply.error : "浏览器插件未返回可识别的税局记录。"));
            });
        } catch {
            window.clearTimeout(timer);
            reject(new Error("浏览器插件连接失败，请刷新云财页面后重试。"));
        }
    });
}

export async function queryEnterpriseViaPlugin(
    extensionId: string,
    taxpayerNumber: string,
    kind: "declarations" | "financialReports" | "payments" | "certificates",
    from: string,
    to: string,
): Promise<unknown[]> {
    const result = await requestEnterpriseQuery(extensionId, { taxpayerNumber, kind, from, to });
    return result.rows;
}

export function queryTaxKindsViaPlugin(extensionId: string, taxpayerNumber: string): Promise<EnterprisePluginResult> {
    return requestEnterpriseQuery(extensionId, { taxpayerNumber, kind: "taxKinds" });
}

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

/** 超过一年的查询按自然日期拆分，起止日期均含在本段内。 */
export function splitTaxPortalInvoiceDates(start: string, end: string): { start: string; end: string }[] {
    const iso = (date: Date) => date.toISOString().slice(0, 10);
    const first = new Date(start);
    const last = new Date(end);
    if (!/^\d{4}-\d{2}-\d{2}$/.test(start) || !/^\d{4}-\d{2}-\d{2}$/.test(end) ||
        !Number.isFinite(+first) || !Number.isFinite(+last) || iso(first) !== start || iso(last) !== end || start > end) {
        throw new Error("请选择有效的开票起止日期。");
    }
    const addMonths = (date: Date, months: number) => {
        const next = new Date(date);
        next.setUTCDate(1);
        next.setUTCMonth(next.getUTCMonth() + months + 1, 0);
        next.setUTCDate(Math.min(date.getUTCDate(), next.getUTCDate()));
        return next;
    };
    const anniversary = new Date(first);
    anniversary.setUTCFullYear(first.getUTCFullYear() + 1);
    if (last < anniversary) return [{ start, end }];

    const batches: { start: string; end: string }[] = [];
    for (let cursor = first; cursor <= last;) {
        const next = addMonths(cursor, 6);
        const inclusiveEnd = new Date(next);
        inclusiveEnd.setUTCDate(inclusiveEnd.getUTCDate() - 1);
        batches.push({ start: iso(cursor), end: inclusiveEnd < last ? iso(inclusiveEnd) : end });
        cursor = next;
    }
    return batches;
}

/** 复用当前浏览器已登录的电子税务局会话。所有分段成功后才交给调用方导入。 */
export async function fetchInvoicesFromTaxPortal(
    request: TaxPortalInvoiceRequest,
    signal: AbortSignal,
    onProgress?: (current: number, total: number) => void,
): Promise<TaxInvoiceExtensionRowDto[]> {
    const batches = splitTaxPortalInvoiceDates(request.start, request.end);
    const rows: TaxInvoiceExtensionRowDto[] = [];
    for (const [index, batch] of batches.entries()) {
        signal.throwIfAborted();
        onProgress?.(index + 1, batches.length);
        try {
            rows.push(...await fetchTaxPortalInvoiceBatch({ ...request, ...batch }, signal));
        } catch (error) {
            signal.throwIfAborted();
            if (batches.length === 1) throw error;
            const reason = error instanceof Error ? error.message : "税局取票失败。";
            throw new Error("第 " + (index + 1) + " 段取票失败（" + batch.start + " 至 " + batch.end + "）。" + reason);
        }
    }
    return rows;
}

interface TaxPortalInvoiceRequest {
    taxpayerNumber: string;
    start: string;
    end: string;
    direction: 1 | 2;
}

async function fetchTaxPortalInvoiceBatch(
    request: TaxPortalInvoiceRequest,
    signal: AbortSignal,
): Promise<TaxInvoiceExtensionRowDto[]> {
    const presence = await requireSharedTaxPortal();
    signal.throwIfAborted();
    const extensionId = presence.extensionId;
    const runtime = (globalThis as WebExtGlobal).chrome?.runtime;
    if (!extensionId) throw new Error("云财页面尚未连接到报税助手，请检查扩展是否已启用且允许访问当前站点。");
    if (!presence.invoicePageFetch) {
        const version = presence.version ? `（${presence.version}）` : "";
        throw new Error(`已检测到云财报税助手${version}，但此连接不支持电子税务局页面取票。`);
    }
    if (!runtime?.sendMessage) throw new Error("Chrome 尚未向当前云财页面开放与扩展的通信，请重新打开这个云财标签页。");
    const sendMessage = runtime.sendMessage.bind(runtime);
    return new Promise((resolve, reject) => {
        const cancel = () => {
            cleanup();
            reject(signal.reason);
        };
        const timer = window.setTimeout(() => {
            cleanup();
            reject(new Error("税局取票超时，请缩短开票日期区间后重试。"));
        }, 180_000);
        const cleanup = () => {
            window.clearTimeout(timer);
            signal.removeEventListener("abort", cancel);
        };
        signal.addEventListener("abort", cancel, { once: true });
        try {
            sendMessage(extensionId, { type: "YUNCAI_INVOICE_DIRECT_FETCH_V3", ...request }, (response) => {
                cleanup();
                if (runtime.lastError || !response || typeof response !== "object") {
                    reject(new Error("浏览器取票连接未响应。请确认已加载最新版云财报税助手，再刷新页面重试。"));
                    return;
                }
                const reply = response as { ok?: unknown; error?: unknown; rows?: unknown };
                if (reply.ok === true && Array.isArray(reply.rows) &&
                    reply.rows.every(row => isInvoiceFetchRow(row) && row.direction === request.direction)) {
                    resolve(reply.rows);
                } else {
                    reject(new Error(typeof reply.error === "string" ? reply.error : "浏览器插件没有返回完整发票数据。"));
                }
            });
        } catch {
            cleanup();
            reject(new Error("无法连接云财报税助手，请确认插件已启用。"));
        }
    });
}

function isInvoiceFetchRow(value: unknown): value is TaxInvoiceExtensionRowDto {
    if (!value || typeof value !== "object") return false;
    const row = value as Partial<Record<keyof TaxInvoiceExtensionRowDto, unknown>>;
    return (row.direction === 1 || row.direction === 2) &&
        [row.issueDate, row.invoiceNo, row.invoiceType, row.partnerName].every((field) => typeof field === "string" && field.length > 0) &&
        typeof row.amount === "number" && Number.isFinite(row.amount) &&
        typeof row.tax === "number" && Number.isFinite(row.tax) &&
        (row.goodsName === undefined || typeof row.goodsName === "string") && row.raw === undefined;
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
    options?: { taxpayerNumber?: string; province?: string; directions?: (1 | 2)[] },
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
                    directions: options?.directions,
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

/** 银企互联：只在显式触发后，从已登录的网银读取流水，绝不向后端直接写入。 */
export async function readBankStatementsViaPlugin(info: BankConnectionInfo): Promise<BankStatementRow[]> {
    const plugin = await probeExtension(undefined, "bankStatements");
    if (!plugin.extensionId || !plugin.bankStatements) throw new Error("请安装或更新云财报税助手后重试。");
    const runtime = (globalThis as WebExtGlobal).chrome?.runtime;
    if (!runtime?.sendMessage) throw new Error("当前浏览器无法连接插件，请重新安装或启用报税助手。");
    const send = runtime.sendMessage.bind(runtime);
    const date = (d: Date) => d.toISOString().slice(0, 10);
    return new Promise((resolve, reject) => {
        const timeout = window.setTimeout(() => reject(new Error("银行流水查询超时，请检查网银登录状态后重试。")), 250_000);
        try {
            send(plugin.extensionId!, { type: "YUNCAI_BANK_STATEMENTS_V1", bankCode: info.bankCode,
                accountNo: info.accountNo, from: date(info.from), to: date(info.to) }, (value) => {
                window.clearTimeout(timeout);
                if (runtime.lastError || !value || typeof value !== "object") {
                    reject(new Error("插件连接中断，请确认已登录杭州银行并重试。")); return;
                }
                const response = value as { ok?: boolean; error?: string; rows?: unknown[] };
                if (response.ok !== true || !Array.isArray(response.rows)) {
                    reject(new Error(response.error || "无法读取银行流水。")); return;
                }
                try {
                    const rows = response.rows.map(raw => {
                        const row = raw as Omit<BankStatementRow, "date"> & { date: string };
                        if (!row || typeof row.date !== "string" || !/^\d{4}-\d{2}-\d{2}$/.test(row.date))
                            throw new Error("插件返回的银行流水日期不正确。");
                        return { ...row, date: new Date(row.date) };
                    });
                    resolve(rows);
                } catch { reject(new Error("插件返回的银行流水格式不正确，请重试。")); }
            });
        } catch {
            window.clearTimeout(timeout); reject(new Error("无法连接浏览器插件，请重新安装或启用报税助手。"));
        }
    });
}
