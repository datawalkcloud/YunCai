/**
 * 报税助手（浏览器扩展）的连接状态机，供提示栏 / 状态徽标 / 安装弹窗 / 下载页共用。
 *
 * 检测复用 lib/tax-extension.ts 的 probeExtension()，这里只做「状态归类 + 自动重检」，
 * 不再各页面各自维护一套探测逻辑。
 *
 * 关于状态口径的诚实说明：probeExtension 是「ping 一次、超时就当没装」，
 * 无法区分「没装」与「装了但当前页连不上（被禁用 / 站点访问权限设成了点击时）」。
 * 所以这里把两者合并成 absent 态，界面对它同时给出「立即安装」和「排查 / 重新检测」两个出口，
 * 而不是假装能单独判出「连接异常」。
 */
import { useCallback, useEffect, useRef, useState } from "react";
import { probeExtension, type ExtensionCapability, type ExtensionPresence } from "@/lib/tax-extension";
import { detectBrowser, isExtensionOutdated, isSupportedBrowser, type BrowserKind } from "@/lib/tax-extension-download";

/** 探测状态。 */
export type TaxAssistantStatus =
    | "detecting" // 正在检测报税助手
    | "unsupported" // 当前浏览器不支持（非 Edge / Chrome）
    | "absent" // 未检测到 / 连不上
    | "outdated" // 已连接但版本或功能需要更新
    | "connected"; // 已连接，功能可用

export interface TaxAssistantState {
    status: TaxAssistantStatus;
    browser: BrowserKind;
    /** 最近一次探测到的存在感（含版本、扩展 ID、能力位）。 */
    presence: ExtensionPresence | null;
    /** 手动重新检测；用于「重新检测」按钮与操作失败后的补救。 */
    recheck: () => Promise<TaxAssistantStatus>;
}

/** 把存在感归类成界面状态。 */
function classify(browser: BrowserKind, presence: ExtensionPresence, requiredCapability?: keyof ExtensionPresence): TaxAssistantStatus {
    if (!isSupportedBrowser(browser)) return "unsupported";
    if (!presence.ready) return "absent";
    if (isExtensionOutdated(presence.version)) return "outdated";
    // 已连上但缺这次业务要求的能力（如取票需要 invoicePageFetch），视为需要更新。
    if (requiredCapability && presence[requiredCapability] !== true) return "outdated";
    return "connected";
}

/**
 * @param options.requiredCapability 某页面/操作额外要求的扩展能力；缺失时状态判为 outdated，提示更新。
 * @param options.autoDetect 是否在挂载时自动探测（默认 true）。
 */
export function useTaxAssistant(options?: {
    requiredCapability?: ExtensionCapability;
    autoDetect?: boolean;
}): TaxAssistantState {
    const requiredCapability = options?.requiredCapability;
    const autoDetect = options?.autoDetect !== false;
    const browser = useRef<BrowserKind>(detectBrowser()).current;
    const [presence, setPresence] = useState<ExtensionPresence | null>(null);
    const [status, setStatus] = useState<TaxAssistantStatus>(
        isSupportedBrowser(browser) ? "detecting" : "unsupported",
    );

    const runProbe = useCallback(async (): Promise<TaxAssistantStatus> => {
        if (!isSupportedBrowser(browser)) {
            setStatus("unsupported");
            return "unsupported";
        }
        setStatus("detecting");
        const next = await probeExtension(undefined, requiredCapability);
        setPresence(next);
        const nextStatus = classify(browser, next, requiredCapability);
        setStatus(nextStatus);
        return nextStatus;
    }, [browser, requiredCapability]);

    useEffect(() => {
        if (autoDetect && isSupportedBrowser(browser)) void runProbe();
    }, [autoDetect, browser, runProbe]);

    // 装完扩展切回云财时自动重检：窗口重新获得焦点、或标签页重新可见时各探一次。
    // 不做静默业务操作，只是重新探测连接状态。
    useEffect(() => {
        if (!autoDetect || !isSupportedBrowser(browser)) return;
        const onReturn = () => {
            if (document.visibilityState === "visible") void runProbe();
        };
        window.addEventListener("focus", onReturn);
        document.addEventListener("visibilitychange", onReturn);
        return () => {
            window.removeEventListener("focus", onReturn);
            document.removeEventListener("visibilitychange", onReturn);
        };
    }, [autoDetect, browser, runProbe]);

    return { status, browser, presence, recheck: runProbe };
}
