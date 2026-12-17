import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from "react";

import { useAuth } from "@/auth/AuthContext";
import {
    fetchBannerAnnouncements,
    fetchBellAnnouncements,
    fetchLoginModalAnnouncements,
    markAnnouncementRead,
    type ActiveAnnouncementDto,
} from "@/api/announcements";

interface AnnouncementsValue {
    /** 顶部横幅：当前生效且本次登录尚未被关闭的公告。 */
    banner: ActiveAnnouncementDto[];
    /** 关闭某条顶部横幅（仅本次登录内不再显示）。 */
    dismissBanner: (id: string) => void;
    /** 右上角公告栏列表（含已读状态）。 */
    bell: ActiveAnnouncementDto[];
    /** 公告栏未读数（红点）。 */
    bellUnread: number;
    /** 标记某条公告已读。 */
    markRead: (id: string) => void;
    /** 登录弹窗：本次登录尚未弹出过的公告。 */
    loginModal: ActiveAnnouncementDto[];
    /** 记录登录弹窗已展示（本次登录内不再弹）。 */
    markLoginModalShown: () => void;
    /** 重新拉取三类列表。 */
    refresh: () => void;
}

const AnnouncementsContext = createContext<AnnouncementsValue | null>(null);

/** 关闭 / 已弹标记按「本次登录」记忆：以令牌为会话标识存 sessionStorage，换登录即重置。 */
const BANNER_DISMISS_KEY = "yuncai.ann.bannerDismissed";
const MODAL_SHOWN_KEY = "yuncai.ann.modalShown";

function readSessionIds(key: string, token: string): Set<string> {
    try {
        const raw = sessionStorage.getItem(key);
        if (raw) {
            const parsed = JSON.parse(raw) as { token?: string; ids?: string[] };
            // 令牌变了说明是新登录，旧的关闭/已弹记录作废。
            if (parsed.token === token) return new Set(parsed.ids ?? []);
        }
    } catch {
        // 忽略损坏的本地存储。
    }
    return new Set<string>();
}

function writeSessionIds(key: string, token: string, ids: Set<string>) {
    try {
        sessionStorage.setItem(key, JSON.stringify({ token, ids: [...ids] }));
    } catch {
        // 存储不可用时静默降级为不记忆。
    }
}

/**
 * 全局公告上下文：登录后拉取三类展示位的生效公告，供顶栏横幅、公告栏、登录弹窗消费。
 * 只在已登录时拉取；失败静默（公告非关键路径）。
 */
export function AnnouncementsProvider({ children }: { children: ReactNode }) {
    const { token } = useAuth();
    const [bannerAll, setBannerAll] = useState<ActiveAnnouncementDto[]>([]);
    const [bell, setBell] = useState<ActiveAnnouncementDto[]>([]);
    const [modalAll, setModalAll] = useState<ActiveAnnouncementDto[]>([]);
    const [dismissed, setDismissed] = useState<Set<string>>(() => new Set());
    const [shown, setShown] = useState<Set<string>>(() => new Set());

    const load = useCallback(async () => {
        if (!token) return;
        setDismissed(readSessionIds(BANNER_DISMISS_KEY, token));
        setShown(readSessionIds(MODAL_SHOWN_KEY, token));
        try {
            const [b, bellList, m] = await Promise.all([
                fetchBannerAnnouncements(token),
                fetchBellAnnouncements(token),
                fetchLoginModalAnnouncements(token),
            ]);
            setBannerAll(b);
            setBell(bellList);
            setModalAll(m);
        } catch {
            // 公告拉取失败不影响其它功能。
        }
    }, [token]);

    useEffect(() => {
        load();
    }, [load]);

    const dismissBanner = useCallback(
        (id: string) => {
            setDismissed((prev) => {
                const next = new Set(prev);
                next.add(id);
                if (token) writeSessionIds(BANNER_DISMISS_KEY, token, next);
                return next;
            });
        },
        [token],
    );

    const markRead = useCallback(
        (id: string) => {
            setBell((prev) => prev.map((a) => (a.id === id ? { ...a, isRead: true } : a)));
            if (token) void markAnnouncementRead(token, id).catch(() => {});
        },
        [token],
    );

    const markLoginModalShown = useCallback(() => {
        setShown(() => {
            const next = new Set(modalAll.map((a) => a.id));
            if (token) writeSessionIds(MODAL_SHOWN_KEY, token, next);
            return next;
        });
    }, [token, modalAll]);

    const banner = useMemo(() => bannerAll.filter((a) => !dismissed.has(a.id)), [bannerAll, dismissed]);
    const loginModal = useMemo(() => modalAll.filter((a) => !shown.has(a.id)), [modalAll, shown]);
    const bellUnread = useMemo(() => bell.filter((a) => !a.isRead).length, [bell]);

    return (
        <AnnouncementsContext.Provider
            value={{ banner, dismissBanner, bell, bellUnread, markRead, loginModal, markLoginModalShown, refresh: load }}
        >
            {children}
        </AnnouncementsContext.Provider>
    );
}

export function useAnnouncements(): AnnouncementsValue {
    const ctx = useContext(AnnouncementsContext);
    // Provider 之外返回空值，消费组件据此降级为不显示，避免抛错。
    return (
        ctx ?? {
            banner: [],
            dismissBanner: () => {},
            bell: [],
            bellUnread: 0,
            markRead: () => {},
            loginModal: [],
            markLoginModalShown: () => {},
            refresh: () => {},
        }
    );
}
