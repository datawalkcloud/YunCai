/**
 * 报税页顶部的安装提示栏。
 *
 * 仅在「未检测到 / 需要更新 / 浏览器不支持」时出现；安装成功（connected）自动收起。
 * 用户手动关闭后记住偏好，已装好的用户不会再反复收到提示。只做安装引导，不触发业务动作。
 */
import { useState } from "react";
import { Button } from "antd";
import { useTaxAssistant } from "@/hooks/useTaxAssistant";
import { EXTENSION_NAME } from "@/lib/tax-extension-download";
import { TaxAssistantInstallModal } from "./TaxAssistantInstallModal";

/** 关闭状态归本机：装好之前即便关掉也不再刷屏。 */
const DISMISS_KEY = "yuncai.tax.assistantBanner.dismissed";

export function TaxAssistantBanner() {
    const assistant = useTaxAssistant();
    const [open, setOpen] = useState(false);
    const [dismissed, setDismissed] = useState(() => localStorage.getItem(DISMISS_KEY) === "1");

    const { status, browser, recheck } = assistant;

    if (status === "connected" || status === "detecting") return null;
    if (dismissed) {
        // 已关闭提示栏时，仍允许从别处（菜单/下载页）进入安装；这里不再刷屏。
        return null;
    }

    const isOutdated = status === "outdated";
    const isUnsupported = status === "unsupported" || browser === "other";

    const title = isUnsupported
        ? `请使用 Edge 或 Chrome 浏览器使用${EXTENSION_NAME}`
        : isOutdated
            ? `${EXTENSION_NAME}需要更新`
            : `安装${EXTENSION_NAME}`;
    const desc = isUnsupported
        ? "报税助手仅支持 Edge 与 Chrome 浏览器，切换后回来即可一键取票、税费查询、申报待办。"
        : isOutdated
            ? "更新到最新版本后即可使用一键取票、税费查询、申报待办等功能。"
            : "安装后即可使用一键取票、税费查询、申报待办等功能。";

    const handleDismiss = () => {
        localStorage.setItem(DISMISS_KEY, "1");
        setDismissed(true);
    };

    const handleRecheck = async () => {
        const next = await recheck();
        // 检测成功后组件会因 status 变化自动收起，无需手动关。
        void next;
    };

    return (
        <div className="mb-4 rounded-lg border border-(--pk-border) bg-(--pk-brand-soft) px-4 py-3">
            <div className="flex items-start gap-3">
                <span aria-hidden className="mt-0.5 text-[16px]">🧩</span>
                <div className="min-w-0 flex-1">
                    <div className="text-[14px] font-medium text-(--pk-text)">{title}</div>
                    <div className="mt-0.5 text-[12.5px] leading-5 text-(--pk-text-2)">{desc}</div>
                    <div className="mt-2 flex flex-wrap items-center gap-2">
                        {!isUnsupported && (
                            <Button type="primary" size="small" onClick={() => setOpen(true)}>
                                {isOutdated ? "立即更新" : "立即安装"}
                            </Button>
                        )}
                        <Button size="small" onClick={() => setOpen(true)}>
                            安装教程
                        </Button>
                        <Button size="small" type="text" onClick={() => void handleRecheck()}>
                            已安装，重新检测
                        </Button>
                    </div>
                </div>
                <Button
                    type="text"
                    size="small"
                    onClick={handleDismiss}
                    aria-label="关闭提示"
                    className="text-(--pk-text-2) hover:!text-(--pk-text)"
                >
                    ×
                </Button>
            </div>
            <TaxAssistantInstallModal open={open} onClose={() => setOpen(false)} assistant={assistant} />
        </div>
    );
}
