import { SoundFilledIcon, CloseIcon } from "tdesign-icons-react";

import { useAnnouncements } from "@/lib/announcements";

/**
 * 顶部公告横幅：落在应用最顶端（顶栏之上），逐条展示当前生效的横幅公告，右侧可关闭。
 * 关闭仅在本次登录内生效（换登录会重新提示）。多条时轮播显示第一条。
 */
export function AnnouncementBanner() {
    const { banner, dismissBanner } = useAnnouncements();
    if (banner.length === 0) return null;

    // 多条横幅只展示优先级最高的一条，关闭后自然轮到下一条。
    const current = banner[0];

    return (
        <div className="flex h-9 shrink-0 items-center gap-3 bg-(--pk-brand) px-4 text-[13px] text-white">
            <SoundFilledIcon className="size-4 shrink-0" />
            <span className="min-w-0 flex-1 truncate">
                <span className="font-medium">{current.title}</span>
                <span className="mx-2 opacity-70">·</span>
                <span className="opacity-95">{current.content}</span>
            </span>
            <button
                type="button"
                aria-label="关闭公告"
                onClick={() => dismissBanner(current.id)}
                className="flex size-6 shrink-0 cursor-pointer items-center justify-center rounded text-white/80 hover:bg-white/15 hover:text-white"
            >
                <CloseIcon className="size-4" />
            </button>
        </div>
    );
}
