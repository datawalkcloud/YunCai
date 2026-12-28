/**
 * 报税助手「离线安装」分步图文教程。
 *
 * 面向不熟悉浏览器扩展的财务人员：每一步是「示意图 + 人话说明」，扩展管理页地址给「复制地址」与
 * 「打开扩展管理页」按钮（按当前浏览器给 edge://extensions/ 或 chrome://extensions/），
 * 强调不要删除解压目录、受企业策略限制时找管理员。商店渠道尚未开放时，这是唯一可用的安装路径。
 */
import { useState, type ReactNode } from "react";
import { App, Button } from "antd";
import {
    BROWSER_EXTENSIONS_PAGE,
    OFFLINE_PACKAGE_FILENAME,
    OFFLINE_PACKAGE_URL,
    copyText,
    type BrowserKind,
} from "@/lib/tax-extension-download";
import { GuideStep1, GuideStep2, GuideStep3, GuideStep4, GuideStep5 } from "./TaxAssistantGuideIllustration";

/** 单步：左侧示意图 + 右侧「编号 + 小标题 + 说明」。窄屏时上下堆叠。 */
function Step({ no, title, art, children }: { no: number; title: string; art: ReactNode; children: ReactNode }) {
    return (
        <li className="flex flex-col gap-2 sm:flex-row sm:items-center sm:gap-4">
            <div className="w-full max-w-[240px] sm:w-[180px] sm:shrink-0">{art}</div>
            <div className="min-w-0 flex-1">
                <div className="flex items-center gap-1.5 text-[13px] font-medium text-(--pk-text)">
                    <span className="inline-flex size-5 shrink-0 items-center justify-center rounded-full bg-(--pk-brand-soft) text-[12px] text-(--pk-brand-text)">
                        {no}
                    </span>
                    {title}
                </div>
                <div className="mt-1 text-[12.5px] leading-5 text-(--pk-text-2)">{children}</div>
            </div>
        </li>
    );
}

export function TaxAssistantInstallGuide({ browser }: { browser: BrowserKind }) {
    const { message } = App.useApp();
    const [copied, setCopied] = useState(false);
    const ext = browser === "chrome" ? "chrome" : "edge";
    const pageUrl = BROWSER_EXTENSIONS_PAGE[ext];

    const handleCopy = async () => {
        const ok = await copyText(pageUrl);
        if (ok) {
            setCopied(true);
            message.success("地址已复制，粘贴到浏览器地址栏回车打开。");
        } else {
            message.warning("无法自动复制，请手动选择地址复制。");
        }
    };

    /**
     * 尝试直接打开扩展管理页（Edge 为 edge://extensions/，Chrome 为 chrome://extensions/）。
     * 浏览器安全策略通常禁止普通网页跳转特权页，window.open 会被拦或只开空白页，
     * 所以无论结果如何都顺手复制地址兜底，被拦时用户直接粘贴到地址栏回车即可。
     */
    const handleOpenPage = async () => {
        let opened: Window | null = null;
        try {
            opened = window.open(pageUrl, "_blank");
        } catch {
            opened = null;
        }
        if (opened) {
            try {
                opened.opener = null;
            } catch {
                // 跨进程新标签页可能不允许改写 opener，忽略即可。
            }
        }
        const ok = await copyText(pageUrl);
        if (ok) setCopied(true);
        if (opened) {
            message.info("已尝试打开扩展管理页；若新标签页未跳转，请把已复制的地址粘贴到地址栏回车。");
        } else if (ok) {
            message.info("浏览器不允许网页直接跳转扩展管理页，地址已复制，请粘贴到地址栏回车打开。");
        } else {
            message.info(`浏览器不允许网页直接跳转扩展管理页，请手动在地址栏输入：${pageUrl}`);
        }
    };

    return (
        <div className="text-[13px] leading-6 text-(--pk-text)">
            <ol className="m-0 list-none space-y-4 p-0">
                <Step no={1} title="下载并解压安装包" art={<GuideStep1 />}>
                    下载离线安装包（ZIP），解压到一个<strong>固定的文件夹</strong>，不要放在桌面或临时目录。
                    <div className="mt-1.5 flex flex-wrap items-center gap-2">
                        <Button
                            type="primary"
                            size="small"
                            href={OFFLINE_PACKAGE_URL}
                            download={OFFLINE_PACKAGE_FILENAME}
                        >
                            下载离线安装包（ZIP）
                        </Button>
                        <span className="text-[12px] text-(--pk-text-2)">
                            已自动跟随当前版本更新，无需向客服索取
                        </span>
                    </div>
                </Step>
                <Step no={2} title="打开扩展管理页面" art={<GuideStep2 url={pageUrl} />}>
                    在浏览器地址栏输入下面的地址回车（或点「复制地址」后粘贴）：
                    <div className="mt-1 flex flex-wrap items-center gap-2">
                        <code className="rounded bg-(--pk-gray-bg) px-2 py-0.5 font-mono text-[12.5px]">{pageUrl}</code>
                        <Button size="small" onClick={() => void handleCopy()}>
                            {copied ? "已复制" : "复制地址"}
                        </Button>
                        <Button size="small" type="primary" ghost onClick={() => void handleOpenPage()}>
                            打开扩展管理页
                        </Button>
                    </div>
                </Step>
                <Step no={3} title="打开「开发人员模式」" art={<GuideStep3 />}>
                    在扩展管理页的右上角，打开「<strong>开发人员模式</strong>」开关。
                </Step>
                <Step no={4} title="加载已解压的扩展程序" art={<GuideStep4 />}>
                    点击「<strong>加载已解压的扩展程序</strong>」，选择解压出来的、<strong>包含 manifest.json</strong> 的那个文件夹。
                </Step>
                <Step no={5} title="回到云财刷新并检测" art={<GuideStep5 />}>
                    回到云财，刷新本页后点「重新检测」，看到「已连接」即安装成功。
                </Step>
            </ol>
            <div className="mt-3 rounded-md bg-(--pk-gray-bg) px-3 py-2 text-[12.5px] leading-5 text-(--pk-text-2)">
                <div>· 请不要删除或移动解压后的文件夹，删除后扩展会失效，需要重新安装。</div>
                <div>· 若公司电脑受管理策略限制、看不到「开发人员模式」或无法加载，请联系 IT 管理员协助。</div>
            </div>
        </div>
    );
}
