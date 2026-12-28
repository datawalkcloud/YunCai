import { useEffect, useRef } from "react";
import { Button } from "antd";
import { ChevronLeftIcon, ChevronRightIcon, CloseIcon } from "tdesign-icons-react";

/**
 * 工单图片灯箱：在当前窗口以覆盖层展示图片。
 * 支持鼠标滚轮快速翻阅、左右方向键切换、Esc 关闭、点击遮罩关闭。
 * 纯展示组件，不持有翻页状态（由父级通过 index/onNavigate 控制）。
 * 用户端与管理端对话组件共用。
 */
export function Lightbox({
    images,
    index,
    onNavigate,
    onClose,
}: {
    images: { src: string; alt: string }[];
    index: number;
    onNavigate: (next: number) => void;
    onClose: () => void;
}) {
    const total = images.length;

    // 翻阅并夹紧到有效范围
    const nav = (delta: number) => onNavigate(Math.min(Math.max(index + delta, 0), total - 1));

    // 键盘：Esc 关闭，左右方向键翻阅
    useEffect(() => {
        const onKey = (e: KeyboardEvent) => {
            if (e.key === "Escape") onClose();
            else if (e.key === "ArrowRight") onNavigate(Math.min(index + 1, total - 1));
            else if (e.key === "ArrowLeft") onNavigate(Math.max(index - 1, 0));
        };
        window.addEventListener("keydown", onKey);
        return () => window.removeEventListener("keydown", onKey);
    }, [index, total, onNavigate, onClose]);

    // 展示期间锁定背景滚动，卸载时还原
    useEffect(() => {
        const prev = document.body.style.overflow;
        document.body.style.overflow = "hidden";
        return () => {
            document.body.style.overflow = prev;
        };
    }, []);

    // 滚轮翻阅节流：一次惯性滚动只前进/后退一张
    const lastWheel = useRef(0);
    const onWheel = (e: React.WheelEvent) => {
        const now = Date.now();
        if (now - lastWheel.current < 160) return;
        lastWheel.current = now;
        if (e.deltaY > 0) nav(1);
        else if (e.deltaY < 0) nav(-1);
    };

    const cur = images[index];
    if (!cur) return null;

    return (
        <div
            className="fixed inset-0 z-[2000] flex items-center justify-center bg-black/80 select-none"
            onClick={onClose}
            onWheel={onWheel}
            role="dialog"
            aria-modal="true"
            aria-label={cur.alt}
        >
            {/* 关闭按钮 */}
            <Button
                type="text"
                shape="circle"
                aria-label="关闭"
                icon={<CloseIcon className="text-[22px]" />}
                onClick={(e) => {
                    e.stopPropagation();
                    onClose();
                }}
                className="absolute top-4 right-4 !h-10 !w-10 !bg-white/10 !text-white/90 hover:!bg-white/25"
            />

            {/* 计数 */}
            <div className="absolute top-5 left-1/2 -translate-x-1/2 rounded-full bg-white/10 px-3 py-1 text-sm text-white/85">
                {index + 1} / {total}
            </div>

            {/* 上一张 */}
            <Button
                type="text"
                shape="circle"
                aria-label="上一张"
                disabled={index <= 0}
                icon={<ChevronLeftIcon className="text-[26px]" />}
                onClick={(e) => {
                    e.stopPropagation();
                    nav(-1);
                }}
                className="absolute left-4 !h-11 !w-11 !bg-white/10 !text-white/90 hover:!bg-white/25 disabled:!opacity-30"
            />

            {/* 图片本体：点击不关闭 */}
            <img
                src={cur.src}
                alt={cur.alt}
                onClick={(e) => e.stopPropagation()}
                className="max-h-[86vh] max-w-[90vw] rounded object-contain shadow-2xl"
            />

            {/* 下一张 */}
            <Button
                type="text"
                shape="circle"
                aria-label="下一张"
                disabled={index >= total - 1}
                icon={<ChevronRightIcon className="text-[26px]" />}
                onClick={(e) => {
                    e.stopPropagation();
                    nav(1);
                }}
                className="absolute right-4 !h-11 !w-11 !bg-white/10 !text-white/90 hover:!bg-white/25 disabled:!opacity-30"
            />

            {/* 文件名 */}
            <div className="absolute bottom-5 left-1/2 max-w-[80vw] -translate-x-1/2 truncate rounded-full bg-white/10 px-3 py-1 text-sm text-white/80">
                {cur.alt}
            </div>
        </div>
    );
}
