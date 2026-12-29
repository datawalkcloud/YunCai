/**
 * 「请先登录电子税务局」引导弹窗。
 *
 * 同步报税数据时插件没检测到当前浏览器已登录所在地区电子税务局，就弹出本窗口：
 * 给出账套所在省份的电子税务局入口，用户在税局完成登录后弹窗自动关闭，
 * 回调方继续执行刚才中断的同步操作。
 */
import { useEffect, useRef, type ReactNode } from "react";
import { Button, Modal } from "antd";
import { DesktopIcon, SecuredIcon } from "tdesign-icons-react";
import { readTaxCreditGradeViaPlugin } from "@/lib/plugin-bridge";
import { taxPortalLoginLink } from "@/lib/tax-portal-login";

/** 轮询登录状态的间隔：税局登录完成后最多 2 秒内自动关闭弹窗。 */
const POLL_INTERVAL_MS = 2_000;

interface Props {
    open: boolean;
    /** 当前账套的纳税人识别号：只认登录了这家企业的税局首页。 */
    taxpayerNumber: string;
    /** 账套维护的报税地区（省级税务局名称），决定跳转哪个省电子税务局。 */
    region?: string | null;
    onClose: () => void;
    /** 检测到已登录当前账套对应的税局首页时调用（弹窗已自动关闭）。 */
    onLoggedIn: () => void;
}

function Step({ index, children }: { index: number; children: ReactNode }) {
    return (
        <div className="flex items-start gap-3 text-[13px] leading-5 text-(--foreground)">
            <span className="mt-px flex size-5 shrink-0 items-center justify-center rounded-full bg-(--brand-soft) text-[11px] font-semibold text-(--brand)">
                {index}
            </span>
            <span className="min-w-0">{children}</span>
        </div>
    );
}

export function TaxPortalLoginModal({ open, taxpayerNumber, region, onClose, onLoggedIn }: Props) {
    const link = taxPortalLoginLink(region, taxpayerNumber);
    const loggedInRef = useRef(onLoggedIn);
    loggedInRef.current = onLoggedIn;
    const validTaxpayer = /^[0-9A-Z]{18}$/.test(taxpayerNumber);

    // 静默轮询：插件只读已打开且已登录的税局首页，不新开标签页、不请求税局接口。
    useEffect(() => {
        if (!open || !validTaxpayer) return;
        let cancelled = false;
        let timer: number | undefined;
        let checking = false;
        const check = async () => {
            if (cancelled || checking) return;
            checking = true;
            try {
                await readTaxCreditGradeViaPlugin(taxpayerNumber, { silent: true });
                if (!cancelled) {
                    cancelled = true;
                    loggedInRef.current();
                    return;
                }
            } catch {
                // 尚未登录或税局页面还在跳转，继续等待下一次轮询。
            } finally {
                checking = false;
            }
            if (!cancelled) timer = window.setTimeout(() => void check(), POLL_INTERVAL_MS);
        };
        void check();
        return () => {
            cancelled = true;
            if (timer !== undefined) window.clearTimeout(timer);
        };
    }, [open, taxpayerNumber, validTaxpayer]);

    return (
        <Modal
            open={open}
            onCancel={onClose}
            width={560}
            centered
            maskClosable={false}
            title={null}
            footer={null}
        >
            <div className="pt-2">
                <div className="flex items-start gap-3.5 pr-8">
                    <div className="flex size-11 shrink-0 items-center justify-center rounded-2xl bg-(--brand-soft) text-(--brand)">
                        <SecuredIcon className="text-[24px]" />
                    </div>
                    <div className="min-w-0">
                        <div className="text-[17px] font-semibold leading-6 text-(--foreground)">
                            请先登录{link.label}
                        </div>
                        <p className="mt-1.5 mb-0 text-[13px] leading-6 text-(--muted-foreground)">
                            同步需要读取税局已登录页面的数据。打开下方税局入口完成企业登录后，本窗口会自动关闭并继续同步。
                        </p>
                    </div>
                </div>

                <div className="mt-5 space-y-3.5 rounded-2xl border border-(--border) bg-(--card) p-4">
                    <Step index={1}>点击下方「前往税局登录」，在新标签页打开{link.label}登录页</Step>
                    <Step index={2}>
                        {validTaxpayer ? (
                            <>
                                使用当前账套对应企业登录（纳税人识别号：
                                <span className="mx-0.5 rounded bg-(--brand-soft) px-1.5 py-0.5 font-mono text-[12px] font-medium text-(--brand)">
                                    {taxpayerNumber}
                                </span>
                                ）
                            </>
                        ) : (
                            "使用当前账套对应企业登录"
                        )}
                    </Step>
                    <Step index={3}>完成登录后保持税局首页标签页打开，本窗口会自动关闭并继续同步</Step>
                </div>

                <div className="mt-4 rounded-2xl border border-(--brand-border) bg-(--brand-soft) p-4">
                    <div className="flex flex-wrap items-center justify-between gap-3">
                        <div className="min-w-0">
                            <div className="text-[13px] font-medium text-(--foreground)">{link.label}</div>
                            <a
                                href={link.url}
                                target="_blank"
                                rel="noopener noreferrer"
                                className="mt-0.5 block truncate text-[12px] text-(--muted-foreground) underline-offset-2 hover:text-(--brand) hover:underline"
                                title={link.url}
                            >
                                {link.url}
                            </a>
                        </div>
                        <Button
                            type="primary"
                            size="large"
                            icon={<DesktopIcon />}
                            href={link.url}
                            target="_blank"
                            rel="noopener noreferrer"
                        >
                            前往税局登录
                        </Button>
                    </div>
                    {link.source === "taxpayer" && (
                        <div className="mt-3 text-[12px] leading-5 text-(--muted-foreground)">
                            当前账套未维护报税地区，已按纳税人识别号所属行政区划匹配到{link.region}。
                        </div>
                    )}
                    {link.source === "none" && (
                        <div className="mt-3 text-[12px] leading-5 text-(--muted-foreground)">
                            当前账套尚未维护报税地区，暂时打开全国电子税务局入口；如不是所在省份，请先在账套资料中维护报税地区。
                        </div>
                    )}
                </div>

                <div className="mt-5 flex items-center justify-between gap-3">
                    <div className="flex items-center gap-2 text-[12.5px] text-(--muted-foreground)" role="status">
                        <span className="relative flex size-2">
                            <span className="absolute inline-flex size-full animate-ping rounded-full bg-(--brand) opacity-60" />
                            <span className="relative inline-flex size-2 rounded-full bg-(--brand)" />
                        </span>
                        正在等待登录完成，检测到后自动关闭并继续同步…
                    </div>
                    <Button onClick={onClose}>取消</Button>
                </div>
            </div>
        </Modal>
    );
}
