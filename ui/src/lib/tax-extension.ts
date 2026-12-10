/**
 * 网页侧的浏览器插件检测与通道选择。
 *
 * 检测方式：插件在云财站点上跑一个 content script，会主动向页面广播「我在」；
 * 页面也可以主动 ping 一次（插件装在页面打开之后的情况）。
 * 刻意不依赖扩展 ID：Chrome 商店、Edge 商店、开发者模式加载的扩展 ID 三者都不同，
 * 写死任何一个都会在别的渠道上误判成「没装插件」。
 *
 * 通道选择的底线（设计文档 7.4）：插件不能成为唯一入口。
 * 插件没装、被企业策略禁掉、浏览器刚重启，都必须能回落到服务器上的 Playwright 通道，
 * 用户照样能把数取回来，只是多花一点服务器资源。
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
}

/** 取数通道：extension = 浏览器插件，playwright = 服务器上的无头浏览器。 */
export type TaxChannel = "extension" | "playwright";

/** 取数种类；与后端 TaxExtensionTaskKind 对应。 */
export type TaxExtensionKind = "probe" | "taxKinds" | "declarations" | "payments" | "certificates" | "invoices";

/**
 * 插件通道当前已支持的取数种类。
 *
 * 只有探测类动作（读页面 DOM 与明文报文）已经在插件里跑通；
 * 税费种 / 申报记录 / 缴款 / 完税证明 / 发票这几类还要等「登录后真实业务报文」的
 * 接口识别与后端解析器补齐，因此仍走服务器通道。
 */
export const EXTENSION_SUPPORTED_KINDS: readonly TaxExtensionKind[] = ["probe"];

/** 探测浏览器插件是否在当前浏览器里可用。 */
export async function probeExtension(timeoutMs = PROBE_TIMEOUT_MS): Promise<ExtensionPresence> {
    if (typeof window === "undefined") return { ready: false };

    return new Promise<ExtensionPresence>((resolve) => {
        let settled = false;

        const finish = (result: ExtensionPresence) => {
            if (settled) return;
            settled = true;
            window.removeEventListener("message", onMessage);
            window.clearTimeout(timer);
            resolve(result);
        };

        const onMessage = (event: MessageEvent) => {
            if (event.source !== window) return;
            const data = event.data as { source?: string; payload?: { type?: string; extensionId?: string; version?: string } } | null;
            if (data?.source !== BRIDGE_SOURCE) return;
            const payload = data.payload;
            if (payload?.type !== READY_TYPE) return;
            finish({ ready: true, extensionId: payload.extensionId, version: payload.version });
        };

        window.addEventListener("message", onMessage);
        const timer = window.setTimeout(() => finish({ ready: false }), timeoutMs);
        // 插件可能是在页面打开之后才装的，主动问一声能立刻拿到回应。
        window.postMessage({ source: BRIDGE_SOURCE, payload: { type: PING_TYPE } }, "*");
    });
}

/**
 * 决定这次取数走哪条通道。
 *
 * 插件在线、且这一类取数插件已经能接 → 插件通道；
 * 其余情况一律走服务器通道，插件只是「有就更好」而不是「非有不可」。
 */
export function resolveTaxChannel(presence: ExtensionPresence | null, kind: TaxExtensionKind): TaxChannel {
    if (!presence?.ready) return "playwright";
    return EXTENSION_SUPPORTED_KINDS.includes(kind) ? "extension" : "playwright";
}

/** 给用户看的通道说明：页面上要如实告诉用户这次走哪条路。 */
export function describeChannel(channel: TaxChannel, presence: ExtensionPresence | null): string {
    if (channel === "extension") {
        return `浏览器插件已连接${presence?.version ? `（v${presence.version}）` : ""}，本次取数走浏览器通道`;
    }
    if (presence?.ready) {
        return "浏览器插件已连接，但这类取数仍由服务器通道处理";
    }
    return "未检测到浏览器插件，本次取数走服务器通道；安装插件可获得更稳定的办理体验";
}
