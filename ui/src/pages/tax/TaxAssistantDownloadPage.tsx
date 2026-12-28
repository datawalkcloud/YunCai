/**
 * 智能报税 · 报税助手下载页。
 *
 * 集中展示连接状态、可用安装渠道、离线安装图文教程、权限与隐私说明、故障排查。
 * 商店渠道尚未开放时，页面自动以离线安装为主，保证有完整可走的安装路径。
 * 只做安装与检测，不触发任何申报 / 缴款业务动作。
 */
import { useState } from "react";
import { App, Button, Card } from "antd";
import { useTaxAssistant } from "@/hooks/useTaxAssistant";
import {
    EXTENSION_NAME,
    primaryChannel,
    resolveChannels,
    type TaxExtensionChannel,
} from "@/lib/tax-extension-download";
import { TaxAssistantInstallGuide } from "@/components/tax/TaxAssistantInstallGuide";
import { TaxAssistantInstallModal } from "@/components/tax/TaxAssistantInstallModal";

export function TaxAssistantDownloadPage() {
    const assistant = useTaxAssistant();
    const { message } = App.useApp();
    const [open, setOpen] = useState(false);
    const { status, browser, presence, recheck } = assistant;

    const channels = resolveChannels(browser);
    const recommended = primaryChannel(browser);
    const alternatives = channels.filter((c: TaxExtensionChannel) => c.id !== recommended?.id);

    const statusText =
        status === "connected"
            ? `已连接${presence?.version ? `，版本 v${presence.version}` : ""}`
            : status === "outdated"
                ? "已检测到扩展，但版本过旧，需要更新"
                : status === "detecting"
                    ? "正在检测报税助手…"
                    : status === "unsupported"
                        ? "当前浏览器不支持，请使用 Edge 或 Chrome"
                        : "未检测到报税助手";
    const statusColor =
        status === "connected"
            ? "#16a34a"
            : status === "outdated" || status === "detecting"
                ? "#d97706"
                : "#dc2626";

    const handleRecheck = async () => {
        const next = await recheck();
        if (next === "connected") message.success(`${EXTENSION_NAME}已连接。`);
        else if (next === "outdated") message.warning("检测到扩展，但需要更新。");
        else if (next === "absent") message.info("仍未检测到报税助手，请按下方教程安装后重试。");
        else message.warning("请使用 Edge 或 Chrome 浏览器。");
    };

    return (
        <div className="flex flex-col gap-4">
            <Card>
                <div className="flex flex-wrap items-center justify-between gap-3">
                    <div>
                        <div className="text-[15px] font-medium">{EXTENSION_NAME}</div>
                        <div className="mt-1 text-[13px]" style={{ color: statusColor }}>
                            {statusText}
                        </div>
                    </div>
                    <div className="flex items-center gap-2">
                        <Button onClick={() => void handleRecheck()} loading={status === "detecting"}>
                            重新检测
                        </Button>
                        {status !== "connected" && status !== "unsupported" && (
                            <Button type="primary" onClick={() => setOpen(true)}>
                                {status === "outdated" ? "立即更新" : "立即安装"}
                            </Button>
                        )}
                    </div>
                </div>
                <p className="mt-3 mb-0 text-[12.5px] leading-5 text-(--pk-text-2)">
                    让{EXTENSION_NAME}与当前浏览器中的电子税务局安全连接，即可使用一键取票、税费查询、申报待办等功能。
                    未安装插件时，历史数据与任务记录仍可正常查看。
                </p>
            </Card>

            {/* 已开放的商店渠道；未上架时这里给一句如实说明。 */}
            <Card title="安装渠道">
                {channels.length > 0 ? (
                    <div className="flex flex-col gap-3">
                        {[recommended, ...alternatives].filter(Boolean).map((channel) => (
                            <div key={(channel as TaxExtensionChannel).id} className="flex items-center justify-between rounded-md border border-(--pk-border) px-3 py-2">
                                <div>
                                    <div className="text-[13.5px] font-medium">
                                        {(channel as TaxExtensionChannel).label}
                                        {(channel as TaxExtensionChannel).id === recommended?.id && (
                                            <span className="ml-2 text-[12px] text-(--pk-brand-text)">推荐</span>
                                        )}
                                    </div>
                                    <div className="text-[12.5px] text-(--pk-text-2)">{(channel as TaxExtensionChannel).blurb}</div>
                                </div>
                                <Button type="primary" href={(channel as TaxExtensionChannel).url} target="_blank" rel="noopener noreferrer">
                                    前往安装
                                </Button>
                            </div>
                        ))}
                    </div>
                ) : (
                    <p className="mb-0 text-[13px] text-(--pk-text-2)">
                        商店渠道与离线安装包尚未正式发布，暂不提供下载按钮。发布后将在此处自动出现。
                        在此之前请使用下方<strong>离线安装教程</strong>（需向客服索取安装包）。
                    </p>
                )}
            </Card>

            <Card title="离线安装教程">
                <TaxAssistantInstallGuide browser={browser} />
            </Card>

            <Card title="权限与隐私说明">
                <ul className="m-0 list-disc space-y-1 pl-5 text-[13px] leading-6 text-(--pk-text)">
                    <li>只在你已打开并登录的电子税务局页面内读取申报数据，不做后台抓取。</li>
                    <li>登录凭证仅用于换取一次性票据，用完即弃，不写入浏览器存储。</li>
                    <li>读取结果只回传给你自己的云财账套，按账套与用户权限隔离。</li>
                    <li>申请的主要权限：scripting、tabs、storage；仅作用于电子税务局与云财站点。</li>
                </ul>
            </Card>

            <Card title="已安装但检测不到？">
                <ul className="m-0 list-disc space-y-1 pl-5 text-[13px] leading-6 text-(--pk-text)">
                    <li>确认扩展管理页里「{EXTENSION_NAME}」的开关已打开。</li>
                    <li>把扩展的站点访问权限设为「在所有网站上」，或至少允许当前云财站点。</li>
                    <li>回到云财刷新本页，再点「重新检测」。</li>
                    <li>若受公司策略限制无法加载未签名扩展，请联系 IT 管理员。</li>
                </ul>
            </Card>

            <TaxAssistantInstallModal open={open} onClose={() => setOpen(false)} assistant={assistant} />
        </div>
    );
}
