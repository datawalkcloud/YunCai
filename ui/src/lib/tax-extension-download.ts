/**
 * 「云财报税助手」（浏览器扩展）的下载渠道与版本配置。
 *
 * 这里是全站唯一维护扩展下载地址的地方：安装提示栏、安装弹窗、下载页都从这里取渠道，
 * 不在各个页面各写各的链接。
 *
 * 【当前状态：商店尚未正式上架——务必如实处理，不要凭空拼 URL】
 * 扩展仓库 scripts/stores.mjs 里 Chrome 可见性为 Unlisted、Edge 为 Hidden，
 * 且 Edge 认证说明仍带「<<待填>>」占位，说明两个商店都还没走完发布流程。
 * 因此下面的商店渠道 url 仍留空、enabled 置 false，界面对未开放渠道一律隐藏（见 resolveChannels）。
 *
 * 离线安装包（ZIP）不依赖商店，已由 SPA 静态资源托管在 ui/public/downloads/，
 * 构建时随 public 原样拷进 dist/downloads/；打包脚本 package.mjs 出 Edge 包时会自动同步这份文件。
 * 界面上它不走渠道表，而是由离线教程第 1 步的下载按钮直接引用 OFFLINE_PACKAGE_URL。
 *
 * 商店上架后要做的：把真实商店链接填进对应渠道、把 enabled 改 true 即可，
 * 不需要改任何组件代码。填之前请确认链接是官方发布渠道、不含开发环境配置。
 */

/** 扩展展示名；与 manifest 的 extensionName、商店列表一致。 */
export const EXTENSION_NAME = "云财报税助手";

/**
 * 前端认可的最低扩展版本。
 * 口径：允许使用旧版本——版本号不再作为拦截门槛（本地调试的开发包版本常低于商店包），
 * 某类取数是否可用改由探测到的能力位（requiredCapability）判定，缺失才提示更新。
 * 只有确认某版本存在必须淘汰的问题时，才把这里抬到该版本。
 */
export const MIN_EXTENSION_VERSION = "0.1.0";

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
    id: "edge-store" | "chrome-store" | "enterprise";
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
 * 渠道总表（只列需要跳转商店 / 统一分发的渠道；离线安装包见下方 OFFLINE_PACKAGE_URL）。
 * 上架 / 部署后逐个把 url 与 enabled 填上即可，组件层无需改动。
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
        id: "enterprise",
        label: "企业统一部署",
        blurb: "内网或受管理办公电脑，由管理员统一分发（后续支持）。",
        url: "",
        enabled: false,
    },
];

/**
 * 离线安装包对应的报税助手版本，与插件打包产物同名（`yuncai-tax-extension-<版本>.zip`）。
 * 发新版插件时改这一处，再把这个版本的 zip 放进 ui/public/downloads。
 */
export const OFFLINE_PACKAGE_VERSION = "1.1.0";

/**
 * 离线安装包（ZIP）下载地址：由 SPA 静态资源托管，构建时从 ui/public/downloads 原样拷贝。
 * 文件是 Edge 生产包（与 Chrome 包功能一致，仅商店文案字段不同，解压加载对两个浏览器都通用）。
 * 压缩包文件名带版本号，发新版插件后同步改 OFFLINE_PACKAGE_VERSION 并放入同名的 zip。
 */
export const OFFLINE_PACKAGE_URL = `/downloads/yuncai-tax-extension-${OFFLINE_PACKAGE_VERSION}.zip`;

/** 下载保存到本机时使用的文件名，同样带版本号；服务器上仍用 ASCII 名以免 URL 编码问题。 */
export const OFFLINE_PACKAGE_FILENAME = `${EXTENSION_NAME}-${OFFLINE_PACKAGE_VERSION}.zip`;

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
