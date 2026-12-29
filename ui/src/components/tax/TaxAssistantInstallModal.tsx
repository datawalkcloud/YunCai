/**
 * 报税助手安装引导弹窗。
 *
 * 优先展示「一键更新版」安装包（下载解压运行安装助手 → 加载 extension 目录），
 * 安装包清单缺失时退回旧版手动离线安装教程；商店渠道开放后优先展示商店入口。
 * 只做安装与连接检测，绝不触发申报、缴款等业务动作。
 */
import { useEffect, useState } from "react";
import { App, Button, Collapse, Modal, Steps } from "antd";
import type { TaxAssistantState } from "@/hooks/useTaxAssistant";
import {
    EXTENSION_NAME,
    primaryChannel,
    resolveChannels,
    type TaxExtensionChannel,
} from "@/lib/tax-extension-download";
import { detectInstallerOs, fetchManagedInstallers, type ManagedInstaller } from "@/lib/tax-updater-feed";
import { TaxAssistantInstallGuide } from "./TaxAssistantInstallGuide";

interface Props {
    open: boolean;
    onClose: () => void;
    /** 来自 useTaxAssistant 的当前状态与重检方法。 */
    assistant: TaxAssistantState;
}

const STEP_ITEMS = [
    { title: "下载安装" },
    { title: "启用插件" },
    { title: "检测连接" },
];

export function TaxAssistantInstallModal({ open, onClose, assistant }: Props) {
    const { message } = App.useApp();
    const { status, browser, recheck } = assistant;
    const [checking, setChecking] = useState(false);
    const [installers, setInstallers] = useState<ManagedInstaller[]>([]);
    const [legacyOpen, setLegacyOpen] = useState(false);

    const channels = resolveChannels(browser);
    const recommended = primaryChannel(browser);
    const alternatives = channels.filter((c: TaxExtensionChannel) => c.id !== recommended?.id);
    const currentOs = detectInstallerOs();

    // 弹窗打开时拉一次一键更新安装包清单；清单不存在时列表为空，退回旧版手动安装教程。
    useEffect(() => {
        if (!open) return;
        let cancelled = false;
        fetchManagedInstallers()
            .then((list) => {
                if (!cancelled) setInstallers(list);
            })
            .catch(() => {});
        return () => {
            cancelled = true;
        };
    }, [open]);

    // 弹窗里若已检测到连接，自动收起并提示成功。
    useEffect(() => {
        if (open && status === "connected") onClose();
    }, [open, status, onClose]);

    const handleRecheck = async () => {
        setChecking(true);
        const next = await recheck();
        setChecking(false);
        if (next === "connected") {
            message.success(`${EXTENSION_NAME}已连接。`);
        } else if (next === "outdated") {
            message.warning("已检测到扩展，但版本较旧，请按教程更新后重试。");
        } else {
            message.info("仍未检测到报税助手，请确认已在当前浏览器启用后重试。");
        }
    };

    return (
        <Modal
            open={open}
            onCancel={onClose}
            title={`安装${EXTENSION_NAME}`}
            width={620}
            footer={
                <div className="flex items-center justify-end gap-2">
                    <Button onClick={onClose}>稍后安装</Button>
                    <Button type="primary" loading={checking} onClick={() => void handleRecheck()}>
                        重新检测连接
                    </Button>
                </div>
            }
        >
            <p className="mt-0 mb-3 text-[13px] text-(--pk-text-2)">让{EXTENSION_NAME}与当前浏览器中的电子税务局安全连接。</p>

            <Steps size="small" current={recommended ? 0 : 0} items={STEP_ITEMS} className="mb-4" />

            {/* 已开放的商店渠道：优先展示当前浏览器对应的那个。 */}
            {recommended ? (
                <div className="mb-3 rounded-lg border border-(--pk-border) p-3">
                    <div className="flex items-center justify-between">
                        <span className="font-medium">{recommended.label}</span>
                        <span className="text-[12px] text-(--pk-brand-text)">当前浏览器</span>
                    </div>
                    <div className="mt-1 text-[12.5px] leading-5 text-(--pk-text-2)">{recommended.blurb}</div>
                    <div className="mt-2 text-right">
                        <Button type="primary" href={recommended.url} target="_blank" rel="noopener noreferrer">
                            前往商店安装
                        </Button>
                    </div>
                </div>
            ) : (
                installers.length === 0 && (
                    <div className="mb-3 rounded-md bg-(--pk-gray-bg) px-3 py-2 text-[12.5px] leading-5 text-(--pk-text-2)">
                        商店渠道尚未开放，请使用下方<strong>离线安装</strong>方式。商店上架后此处会自动出现。
                    </div>
                )
            )}

            {alternatives.length > 0 && (
                <div className="mb-3 flex flex-wrap gap-2">
                    {alternatives.map((channel) => (
                        <Button
                            key={channel.id}
                            href={channel.url}
                            target="_blank"
                            rel="noopener noreferrer"
                        >
                            {channel.label}
                        </Button>
                    ))}
                </div>
            )}

            {installers.length > 0 && (
                <div className="mb-3 rounded-lg border border-(--pk-border) p-3">
                    <div className="flex flex-wrap items-center justify-between gap-2">
                        <span className="font-medium">一键更新版（推荐）</span>
                        <span className="text-[12px] text-(--pk-brand-text)">安装后可在云财页面「立即更新」</span>
                    </div>
                    <div className="mt-1 text-[12.5px] leading-5 text-(--pk-text-2)">
                        1. 下载并解压对应系统的安装包，运行安装助手（YunCai-Setup）：自动安装插件并配置浏览器；如弹出系统管理员授权窗口，请点「是」。
                        <br />
                        2. Windows：完全退出并重新打开 Chrome / Edge，插件会自动安装（无需开发者模式，也无需选择文件夹），回到云财点「重新检测连接」。
                        <br />
                        3. macOS / Linux 或公司电脑受策略限制时，在浏览器扩展管理页开启「开发人员模式」，点「加载已解压的扩展程序」，选择插件目录下的
                        <strong> extension </strong>文件夹。
                    </div>
                    <div className="mt-2 flex flex-wrap gap-2">
                        {installers.map((item) => {
                            const current = item.os === currentOs;
                            return (
                                <Button
                                    key={item.file}
                                    type={current ? "primary" : "default"}
                                    href={item.url}
                                    target="_blank"
                                    rel="noreferrer"
                                >
                                    {item.label}
                                    {current ? "（当前系统）" : ""}
                                </Button>
                            );
                        })}
                    </div>
                    <div className="mt-2">
                        <Button type="link" size="small" className="px-0" onClick={() => setLegacyOpen((v) => !v)}>
                            {legacyOpen ? "收起手动安装步骤" : "无法自动安装？查看手动加载步骤（开发者模式 → 加载已解压）"}
                        </Button>
                        {legacyOpen && <TaxAssistantInstallGuide browser={browser} />}
                    </div>
                </div>
            )}

            <Collapse
                ghost
                defaultActiveKey={recommended || installers.length > 0 ? [] : ["offline"]}
                items={[
                    ...(installers.length === 0
                        ? [
                              {
                                  key: "offline",
                                  label: "离线安装教程",
                                  children: <TaxAssistantInstallGuide browser={browser} />,
                              },
                          ]
                        : []),
                    {
                        key: "trouble",
                        label: "已安装但检测不到？",
                        children: (
                            <div className="text-[13px] leading-6 text-(--pk-text)">
                                <ul className="m-0 list-disc space-y-1 pl-5">
                                    <li>确认扩展管理页里「{EXTENSION_NAME}」开关已打开。</li>
                                    <li>把扩展的站点访问权限设为「在所有网站上」，或至少允许当前云财站点。</li>
                                    <li>回到云财刷新本页，再点「重新检测连接」。</li>
                                    <li>若仍不行，可能是公司策略限制加载未签名扩展，请联系管理员。</li>
                                </ul>
                            </div>
                        ),
                    },
                    {
                        key: "privacy",
                        label: "插件权限与隐私说明",
                        children: (
                            <div className="text-[13px] leading-6 text-(--pk-text)">
                                <div className="mb-2 rounded-md bg-(--pk-gray-bg) px-3 py-2">
                                    <div className="text-[13px] font-medium text-(--pk-text)">为什么不用云端 RPA？</div>
                                    <div className="mt-0.5 text-[12.5px] leading-5 text-(--pk-text-2)">
                                        云端 RPA 需要在服务器上代你登录电子税务局，等于把你的税局账号和密码交给云端代管，一旦服务器被攻击或管理不当，登录信息就有泄露风险。
                                        {EXTENSION_NAME}在你的浏览器里运行，登录始终由你本人完成：插件不接触、不收集、不保存你的账号和密码，因此从源头上杜绝了登录信息泄露的风险。
                                    </div>
                                </div>
                                <ul className="m-0 list-disc space-y-1 pl-5">
                                    <li>只在你已打开并登录的电子税务局页面内读取申报数据，不做后台抓取。</li>
                                    <li>登录凭证仅用于换取一次性票据，用完即弃，不写入浏览器存储。</li>
                                    <li>读取结果只回传给你自己的云财账套，按账套与用户权限隔离。</li>
                                </ul>
                            </div>
                        ),
                    },
                ]}
            />
        </Modal>
    );
}
