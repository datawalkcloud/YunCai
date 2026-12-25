import { useRef, useState } from "react";
import { Modal, Tag, Tooltip } from "antd";

import { cn } from "@/lib/utils";
import { APP_VERSION, CHANGELOG } from "@/lib/changelog";

/**
 * 侧栏底部的系统版本号入口：展示当前版本，点击弹出「版本更新记录」查看历史版本发布的功能。
 * - 展开态：一行脚注式文字「版本 v1.4.0」，靠颜色差与上方菜单分界，hover 变品牌色。
 * - 收起态（56px 图标栏）：只留一个信息图标，Tooltip 补版本号。
 * 弹层挂在 .parking-shell 内，才能取到 --pk-* 主题变量（明暗主题自适应）。
 */
export function VersionFooter({ collapsed }: { collapsed: boolean }) {
    const [open, setOpen] = useState(false);
    const anchorRef = useRef<HTMLDivElement>(null);

    const trigger = (
        <button
            type="button"
            onClick={() => setOpen(true)}
            aria-label={`查看版本更新记录（当前 v${APP_VERSION}）`}
            className={cn(
                // 幽灵按钮：无边框、透明底，hover 才浮出浅灰底（与侧栏菜单项同款观感）。
                "flex h-6 w-full shrink-0 cursor-pointer items-center rounded-md text-[11px] text-(--pk-text-2) hover:bg-(--pk-gray-bg) hover:text-(--pk-brand-text)",
                collapsed ? "justify-center" : "px-2",
            )}
        >
            {collapsed ? (
                <span className="font-medium">v</span>
            ) : (
                <span className="min-w-0 flex-1 truncate text-left font-medium">v{APP_VERSION}</span>
            )}
        </button>
    );

    return (
        <div ref={anchorRef} className="shrink-0 px-1 pb-1">
            {collapsed ? <Tooltip title={`版本 v${APP_VERSION} · 查看更新记录`} placement="right">{trigger}</Tooltip> : trigger}
            <Modal
                title="版本更新记录"
                open={open}
                onCancel={() => setOpen(false)}
                footer={null}
                width="min(640px, 92vw)"
                // 挂回壳层内以继承 --pk-* 主题变量；找不到时退回 body。
                getContainer={() => (anchorRef.current?.closest(".parking-shell") as HTMLElement) ?? document.body}
            >
                <div className="flex flex-col gap-5 pt-1">
                    {CHANGELOG.map((entry) => {
                        const isCurrent = entry.version === APP_VERSION;
                        return (
                            <div key={entry.version}>
                                <div className="flex items-center gap-2">
                                    <span className="text-[15px] font-semibold text-(--pk-text)">v{entry.version}</span>
                                    <span className="text-[12px] text-(--pk-text-2)">{entry.date}</span>
                                    {isCurrent && (
                                        <Tag color="blue" className="!me-0">
                                            当前版本
                                        </Tag>
                                    )}
                                </div>
                                <ul className="mt-1.5 flex flex-col gap-1 ps-4">
                                    {entry.highlights.map((text, i) => (
                                        <li
                                            key={i}
                                            className="list-disc text-[13px] leading-relaxed text-(--pk-text-2) marker:text-(--pk-border)"
                                        >
                                            {text}
                                        </li>
                                    ))}
                                </ul>
                            </div>
                        );
                    })}
                </div>
            </Modal>
        </div>
    );
}
