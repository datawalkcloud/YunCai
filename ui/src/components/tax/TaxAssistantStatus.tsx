/**
 * 报税助手常驻状态徽标（右上角）。
 *
 * 已连接后即使收起提示栏，这里仍保留入口：可查看版本、重新检测、检查更新、安装帮助、打开下载页。
 * 独立于提示栏，各自管理自己的探测与弹窗，便于放进不同页面顶栏。
 */
import { useState } from "react";
import { App, Button, Dropdown, Tooltip } from "antd";
import { useNavigate } from "react-router";
import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext";
import { setPath } from "@/accountSets/url-id";
import { useTaxAssistant } from "@/hooks/useTaxAssistant";
import { EXTENSION_NAME } from "@/lib/tax-extension-download";
import { TaxAssistantInstallModal } from "./TaxAssistantInstallModal";

export function TaxAssistantStatus() {
    const assistant = useTaxAssistant();
    const { message } = App.useApp();
    const [open, setOpen] = useState(false);
    const navigate = useNavigate();
    const accountSetId = useCurrentAccountSetId() ?? "";
    const { status, presence, recheck } = assistant;

    const versionLabel = presence?.version ? ` v${presence.version}` : "";
    const text =
        status === "connected"
            ? `报税助手已连接${versionLabel}`
            : status === "outdated"
                ? "当前插件需要更新"
                : status === "detecting"
                    ? "正在检测报税助手"
                    : status === "unsupported"
                        ? "请使用 Edge 或 Chrome"
                        : "未检测到报税助手";
    const dot =
        status === "connected"
            ? "🟢"
            : status === "outdated"
                ? "🟠"
                : status === "detecting"
                    ? "⚪"
                    : "🔴";

    return (
        <>
            <Dropdown
                trigger={["click"]}
                menu={{
                    items: [
                        {
                            key: "version",
                            disabled: true,
                            label: presence?.version
                                ? `版本 v${presence.version}${presence.extensionId ? ` · ${presence.extensionId}` : ""}`
                                : "未检测到插件",
                        },
                        { type: "divider" },
                        { key: "recheck", label: "重新检测" },
                        { key: "update", label: status === "connected" ? "检查更新" : "前往安装" },
                        { key: "help", label: "安装帮助" },
                        { key: "download", label: "打开拓税助手下载页" },
                    ],
                    onClick: ({ key }) => {
                        if (key === "recheck") {
                            void recheck().then((next) => {
                                if (next === "connected") message.success(`${EXTENSION_NAME}已连接。`);
                                else if (next === "absent") message.info("仍未检测到报税助手。");
                                else if (next === "outdated") message.warning("检测到扩展，但需要更新。");
                            });
                        } else if (key === "update" || key === "help") {
                            setOpen(true);
                        } else if (key === "download") {
                            navigate(setPath(accountSetId, "/tax/assistant"));
                        }
                    },
                }}
            >
                <Tooltip title={status === "connected" ? `${EXTENSION_NAME}运行正常` : `点击${status === "outdated" ? "更新" : "安装"}${EXTENSION_NAME}`}>
                    <Button size="small" className="gap-1.5">
                        <span aria-hidden>{dot}</span>
                        <span>{text}</span>
                        <span aria-hidden className="opacity-60">▾</span>
                    </Button>
                </Tooltip>
            </Dropdown>
            <TaxAssistantInstallModal open={open} onClose={() => setOpen(false)} assistant={assistant} />
        </>
    );
}
