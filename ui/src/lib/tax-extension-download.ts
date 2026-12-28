/**
 * 「云财报税助手」（浏览器扩展）的下载渠道与版本配置。
 *
 * 这里是全站唯一维护扩展下载地址的地方：安装提示栏、安装弹窗、下载页都从这里取渠道，
 * 不在各个页面各写各的链接。
 *
 * 【当前状态：商店尚未正式上架，链接未核实——务必如实处理，不要凭空拼 URL】
 * 扩展仓库 scripts/stores.mjs 里 Chrome 可见性为 Unlisted、Edge 为 Hidden，
 * 且 Edge 认证说明仍带「<<待填>>」占位，说明两个商店都还没走完发布流程；
 * 站点里也未托管离线安装包。因此下面所有渠道的 url 先留空、enabled 置 false，
 * 界面对未开放渠道一律隐藏（见 resolveChannels）。
 *
 * 上架后要做的：把真实商店链接 / 离线包地址填进对应渠道、把 enabled 改 true 即可，
 * 不需要改任何组件代码。填之前请确认链接是官方发布渠道、不含开发环境配置。
 */

/** 扩展展示名；与 manifest 的 extensionName、商店列表一致。 */
export const EXTENSION_NAME = "云财报税助手";

/**
 * 前端认可的最低扩展版本。低于此版本按「需要更新」处理。
 * 与商店 / manifest 保持同步：prod manifest 目前为 1.0.0。
 * 某类取数动作只有在更高版本才落地时，把这里抬到该版本即可。
 */
export const MIN_EXTENSION_VERSION = "1.0.0";

/** 支持的浏览器内核；只有 Chromium 系（Edge / Chrome）能装这个扩展。 */
export type BrowserKind = "edge" | "chrome" | "other";

/** 识别当前浏览器内核。Edge 的 UA 同时含 Chrome 与 Edg，必须先判 Edge。 */
export function detectBrowser(userAgent: string = typeof navigator !== "undefined" ? navigator.userAgent : ""): BrowserKind {
    if (!userAgent) return "other";
    if (/\bEdg(e|A|iOS)?\//.test(userAgent)) return "edge";
    if (/\bChrome\//.test(userAgent) && !/\b(OPR|Opera|Silk)\//.test(userAgent)) return "chrome";
    return "other";
}

/** 该浏览器能否安装报税助手（用于「浏览器不支持」态）。 */
export function isSupportedBrowser(browser: BrowserKind): boolean {
    return browser === "edge" || browser === "chrome";
}

/** 点分数字版本比较：a > b 返回 1，相等 0，a < b 返回 -1。任一段非数字按 0 处理。 */
export function compareVersion(a: string, b: string): number {
    const pa = a.split(".").map((n) => Number.parseInt(n, 10) || 0);
    const pb = b.split(".").map((n) => Number.parseInt(n, 10) || 0);
    const len = Math.max(pa.length, pb.length);
    for (let i = 0; i < len; i += 1) {
        const x = pa[i] ?? 0;
        const y = pb[i] ?? 0;
        if (x !== y) return x > y ? 1 : -1;
    }
    return 0;
}

/** 已连接的扩展版本是否低于前端认可的下限。缺版本号时不武断判旧，交给功能探测兜底。 */
export function isExtensionOutdated(version?: string): boolean {
    if (!version) return false;
    return compareVersion(version, MIN_EXTENSION_VERSION) < 0;
}

/** 一种安装渠道。 */
export interface TaxExtensionChannel {
    id: "edge-store" | "chrome-store" | "offline-zip" | "enterprise";
    /** 面向用户的渠道名。 */
    label: string;
    /** 一句话说明适用场景 / 优点。 */
    blurb: string;
    /**
     * 跳转地址：商店页或离线包下载 URL。
     * 为空时视为「尚未开放」，界面隐藏该渠道的按钮。
     */
    url: string;
    /** 是否已开放。上架 / 部署后改成 true；未开放时 resolveChannels 会过滤掉。 */
    enabled: boolean;
}

/**
 * 渠道总表。上架 / 部署后逐个把 url 与 enabled 填上即可，组件层无需改动。
 * 目前均未开放，界面上只保留始终可用的「离线安装教程」入口（见 TaxAssistantInstallGuide）。
 */
export const TAX_EXTENSION_CHANNELS: TaxExtensionChannel[] = [
    {
        id: "edge-store",
        label: "Edge 加载项商店",
        blurb: "推荐通过 Edge 加载项商店安装，支持自动更新。",
        url: "",
        enabled: false,
    },
    {
        id: "chrome-store",
        label: "Chrome 网上应用商店",
        blurb: "可访问 Chrome 应用商店时优先使用，支持自动更新。",
        url: "",
        enabled: false,
    },
    {
        id: "offline-zip",
        label: "官方离线安装包（ZIP）",
        blurb: "无法访问商店时的备用方案，需按教程手动加载。",
        url: "",
        enabled: false,
    },
    {
        id: "enterprise",
        label: "企业统一部署",
        blurb: "内网或受管理办公电脑，由管理员统一分发（后续支持）。",
        url: "",
        enabled: false,
    },
];

/** 浏览器扩展的官方加载项入口地址（这些是浏览器内置页，可直接给出）。 */
export const BROWSER_EXTENSIONS_PAGE: Record<Exclude<BrowserKind, "other">, string> = {
    edge: "edge://extensions/",
    chrome: "chrome://extensions/",
};

/** 取某浏览器下已开放的渠道；不含离线教程等始终可用的入口。 */
export function resolveChannels(browser: BrowserKind): TaxExtensionChannel[] {
    return TAX_EXTENSION_CHANNELS.filter((channel) => {
        if (!channel.enabled || !channel.url) return false;
        if (channel.id === "edge-store") return browser === "edge";
        if (channel.id === "chrome-store") return browser === "chrome";
        return true;
    });
}

/** 当前浏览器最推荐的已开放渠道；没有已开放渠道时返回 null。 */
export function primaryChannel(browser: BrowserKind): TaxExtensionChannel | null {
    return resolveChannels(browser)[0] ?? null;
}

/** 复制一段文本到剪贴板；不可用（非安全上下文）时返回 false，由调用方提示手动复制。 */
export async function copyText(text: string): Promise<boolean> {
    try {
        await navigator.clipboard.writeText(text);
        return true;
    } catch {
        return false;
    }
}
