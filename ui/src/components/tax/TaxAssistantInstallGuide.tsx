/**
 * 报税助手「离线安装」分步图文教程。
 *
 * 面向不熟悉浏览器扩展的财务人员：每一步是「示意图 + 人话说明」，
 * 扩展管理页地址同时列出 Edge 与 Chrome 两个（各配「复制地址」按钮），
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
    const [copiedUrl, setCopiedUrl] = useState<string | null>(null);

    const handleCopy = async (url: string) => {
        const ok = await copyText(url);
        if (ok) {
            setCopiedUrl(url);
            message.success("地址已复制，粘贴到浏览器地址栏回车打开。");
        } else {
            message.warning("无法自动复制，请手动选择地址复制。");
        }
    };

    /** Edge / Chrome 两个扩展管理页地址都列出，按当前浏览器标注一个「当前浏览器」。 */
    const extensionPages: { kind: "edge" | "chrome"; label: string; url: string }[] = [
        { kind: "edge", label: "Edge 浏览器", url: BROWSER_EXTENSIONS_PAGE.edge },
        { kind: "chrome", label: "Chrome 浏览器", url: BROWSER_EXTENSIONS_PAGE.chrome },
    ];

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
                <Step no={2} title="打开扩展管理页面" art={<GuideStep2 />}>
                    在浏览器地址栏输入对应的地址回车（或点「复制地址」后粘贴）：
                    <div className="mt-1 flex flex-col gap-1.5">
                        {extensionPages.map((item) => (
                            <div key={item.kind} className="flex flex-wrap items-center gap-2">
                                <span className="inline-flex items-center gap-1 text-[12px] text-(--pk-text-2)">
                                    {item.label}
                                    {browser === item.kind && (
                                        <span className="rounded bg-(--pk-brand-soft) px-1 text-[11px] text-(--pk-brand-text)">
                                            当前浏览器
                                        </span>
                                    )}
                                </span>
                                <code className="rounded bg-(--pk-gray-bg) px-2 py-0.5 font-mono text-[12.5px]">
                                    {item.url}
                                </code>
                                <Button size="small" onClick={() => void handleCopy(item.url)}>
                                    {copiedUrl === item.url ? "已复制" : "复制地址"}
                                </Button>
                            </div>
                        ))}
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
