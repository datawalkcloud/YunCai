/**
 * 网页侧的浏览器插件检测与通道选择。
 *
 * 检测方式：插件在云财站点上跑一个 content script，会主动向页面广播「我在」；
 * 页面也可以主动 ping 一次（插件装在页面打开之后的情况）。
 * 刻意不依赖扩展 ID：Chrome 商店、Edge 商店、开发者模式加载的扩展 ID 三者都不同，
 * 写死任何一个都会在别的渠道上误判成「没装插件」。
 *
 * 【决策 2026-12-16：报税能力全面转向自研浏览器插件，RPA（服务端 Playwright）转为弃用兜底】
 * 主通道 = 浏览器插件；Playwright 不再是对等通道，而是「已弃用的兜底」。
 * 兜底由下方 RPA_FALLBACK_ENABLED 开关控制：插件每补齐一类取数动作，就从
 * EXTENSION_SUPPORTED_KINDS 里加上该类；等全部动作补齐后把开关置 false，
 * Playwright 通道即彻底下线（本决策为「暂时」，故代码保留、休眠可回退）。
 *
 * 现实约束（务必如实反映，不要假装全部走通）：插件端目前只落地了 probe（读 DOM 与
 * 明文报文）这一类动作；税费种 / 申报记录 / 缴款 / 完税证明 / 发票 + 个税四项的
 * 插件侧真实取数动作尚未实现，因此这些 kind 目前仍会命中「弃用兜底」走 Playwright，
 * 一旦关掉兜底开关就会失败——这是预期中的「未迁移」，不是回归。
 */

/** 与扩展里 webBridge.ts 共用的消息标记。 */
const BRIDGE_SOURCE = "yuncai-extension-bridge";

/** 页面主动问插件在不在。 */
const PING_TYPE = "YUNCAI_EXTENSION_PING";

/** 插件的回应。 */
const READY_TYPE = "YUNCAI_EXTENSION_READY";

/** 探测超时：content script 通常几十毫秒内就会应答，超时只是兜底。 */
const PROBE_TIMEOUT_MS = 1200;

/** 插件在页面里的存在感。 */
export interface ExtensionPresence {
    /** 是否检测到插件。 */
    ready: boolean;
    /** 扩展 ID（Chrome/Edge 商店里各不相同，只用于展示与排查）。 */
    extensionId?: string;
    /** 插件版本。 */
    version?: string;
    sharedTaxPortal?: boolean;
    enterpriseQuery?: boolean;
    taxKindsQuery?: boolean;
    correctionMenu?: boolean;
    certificateIssue?: boolean;
    certificateDocuments?: boolean;
    financialReports?: boolean;
    invoicePageFetch?: boolean;
    bankStatements?: boolean;
}

/** 取数通道：extension = 浏览器插件，playwright = 服务器上的无头浏览器。 */
export type TaxChannel = "extension" | "playwright";

/**
 * 取数种类；与企业门户后端 TaxExtensionTaskKind 对应，
 * 另含个税四项（后端对应枚举待补齐，先在前端路由模型里登记，便于统一按主通道收敛）。
 */
export type TaxExtensionKind =
    | "probe"
    | "taxKinds"
    | "declarations"
    | "payments"
    | "certificates"
    | "invoices"
    // 个税四项（自然人电子税务局）
    | "iitPersonnel"
    | "iitDeductions"
    | "iitFilings"
    | "iitPayments";

/**
 * 插件通道「已经真正落地取数动作」的种类。
 *
 * 迁移进度看板：探测类动作（probe，读页面 DOM 与明文报文）与个税「人员信息采集」→ 员工档案同步
 * （iitPersonnel，读已解密人员明文、解析成行回传）已在插件里落地；
 * 其余企业五类 + 个税另三项的插件侧真实动作尚未实现，仍会落到弃用兜底（Playwright）。
 * 每在插件里补齐一类，就在这里追加该 kind；全部补齐后把 RPA_FALLBACK_ENABLED 置 false。
 */
export const EXTENSION_SUPPORTED_KINDS: readonly TaxExtensionKind[] = ["probe", "iitPersonnel", "invoices"];

/**
 * 弃用兜底开关：是否允许在插件不支持某类取数时，回落到已弃用的服务端 Playwright 通道。
 *
 * 目前必须为 true —— 插件端仅实现 probe，关掉会把税费种 / 申报 / 缴款 / 完税证明 /
 * 发票 / 个税四项全部打挂。待上述插件动作逐项补齐后，翻成 false 即彻底舍弃 RPA。
 */
export const RPA_FALLBACK_ENABLED = true;

/** 全部计划迁移到插件通道的取数种类（含尚未补齐动作的），用于策略自检与提示。 */
export const ALL_TAX_EXTENSION_KINDS: readonly TaxExtensionKind[] = [
    "probe",
    "taxKinds",
    "declarations",
    "payments",
    "certificates",
    "invoices",
    "iitPersonnel",
    "iitDeductions",
    "iitFilings",
    "iitPayments",
];

/** 探测浏览器插件是否在当前浏览器里可用；requiredCapability 缺失时按「未就绪」返回（用于判「需更新」）。 */
export type ExtensionCapability =
    | "sharedTaxPortal"
    | "enterpriseQuery"
    | "taxKindsQuery"
    | "correctionMenu"
    | "certificateIssue"
    | "certificateDocuments"
    | "financialReports"
    | "invoicePageFetch"
    | "bankStatements";

export async function probeExtension(
    timeoutMs = PROBE_TIMEOUT_MS,
    requiredCapability?: ExtensionCapability,
): Promise<ExtensionPresence> {
    if (typeof window === "undefined") return { ready: false };

    return new Promise<ExtensionPresence>((resolve) => {
        let settled = false;
        let fallback: ExtensionPresence = { ready: false };

        const finish = (result: ExtensionPresence) => {
            if (settled) return;
            settled = true;
            window.removeEventListener("message", onMessage);
            window.clearTimeout(timer);
            resolve(result);
        };

        const onMessage = (event: MessageEvent) => {
            if (event.source !== window) return;
            const data = event.data as { source?: string; payload?: { type?: string } & ExtensionPresence } | null;
            if (data?.source !== BRIDGE_SOURCE) return;
            const payload = data.payload;
            if (payload?.type !== READY_TYPE || typeof payload.extensionId !== "string" || !payload.extensionId) return;
            const presence = {
                ready: true, extensionId: payload.extensionId, version: payload.version,
                sharedTaxPortal: payload.sharedTaxPortal === true,
                enterpriseQuery: payload.enterpriseQuery === true, taxKindsQuery: payload.taxKindsQuery === true,
                correctionMenu: payload.correctionMenu === true,
                certificateIssue: payload.certificateIssue === true,
                certificateDocuments: payload.certificateDocuments === true,
                financialReports: payload.financialReports === true,
                invoicePageFetch: payload.invoicePageFetch === true,
                bankStatements: payload.bankStatements === true,
            };
            if (requiredCapability && !presence[requiredCapability]) {
                fallback = presence;
                return;
            }
            finish(presence);
        };

        window.addEventListener("message", onMessage);
        const timer = window.setTimeout(() => finish(fallback), timeoutMs);
        // 插件可能是在页面打开之后才装的，主动问一声能立刻拿到回应。
        window.postMessage({ source: BRIDGE_SOURCE, payload: { type: PING_TYPE } }, "*");
    });
}

/** 新版插件会按当前登录的官方税局站点执行企业报税流程。 */
export async function requireSharedTaxPortal() {
    const plugin = await probeExtension(undefined, "sharedTaxPortal");
    if (!plugin.extensionId || !plugin.sharedTaxPortal) {
        throw new Error("请安装或更新云财报税助手，重新加载扩展并刷新云财页面后重试。");
    }
    return { ...plugin, extensionId: plugin.extensionId };
}

/**
 * 决定这次取数走哪条通道。
 *
 * 主通道是浏览器插件：插件在线且该类取数已在插件里落地 → 插件通道。
 * 否则按本决策回落「已弃用」的 Playwright 兜底，仅在 RPA_FALLBACK_ENABLED 为 true 时可用；
 * 关掉兜底后未迁移的 kind 直接失败，界面应据此提示「请先在浏览器插件中办理 / 升级插件」。
 */
export function resolveTaxChannel(presence: ExtensionPresence | null, kind: TaxExtensionKind): TaxChannel {
    if (presence?.ready && EXTENSION_SUPPORTED_KINDS.includes(kind)) return "extension";
    if (RPA_FALLBACK_ENABLED) return "playwright";
    // 兜底已弃用且被关闭：没有可用通道。仍返回 playwright 让调用方在请求处得到明确的失败提示，
    // 具体文案由 describeChannel 给出（说明该通道已停用）。
    return "playwright";
}

/** 给用户看的通道说明：页面上要如实告诉用户这次走哪条路，并标明 Playwright 已是弃用兜底。 */
export function describeChannel(channel: TaxChannel, presence: ExtensionPresence | null, kind?: TaxExtensionKind): string {
    if (channel === "extension") {
        return `浏览器插件已连接${presence?.version ? `（v${presence.version}）` : ""}，本次取数走浏览器通道`;
    }
    // 以下均为弃用的 Playwright 兜底路径。
    if (!RPA_FALLBACK_ENABLED) {
        return kind
            ? `服务端 RPA 通道已停用，「${kind}」尚未迁移到浏览器插件，请升级或在插件中办理`
            : "服务端 RPA 通道已停用，请改用浏览器插件";
    }
    if (presence?.ready) {
        return "浏览器插件已连接，但这类取数尚未迁移到插件，暂由已弃用的服务器 RPA 兜底";
    }
    return "未检测到浏览器插件，本次暂走已弃用的服务器 RPA 兜底；安装插件可获得更稳定的办理体验";
}
