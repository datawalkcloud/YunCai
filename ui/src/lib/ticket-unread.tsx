import { createContext, useCallback, useContext, useEffect, useRef, useState, type ReactNode } from "react";

import { useAuth } from "@/auth/AuthContext";
import { getTicketSummary } from "@/api/tickets";

interface TicketUnreadValue {
    /** 提交人名下未读回复工单数。 */
    userUnread: number;
    /** 待处理工单数；仅系统管理员有值，否则 null。 */
    adminPending: number | null;
    /** 手动刷新（提交/回复后可立即调用）。 */
    refresh: () => void;
}

const TicketUnreadContext = createContext<TicketUnreadValue | null>(null);

/** 红点轮询间隔：45s，够及时又不至于狂打接口。 */
const POLL_MS = 45_000;

/**
 * 全局工单未读/待办计数：登录后定时轮询 /tickets/summary，供顶栏与侧栏红点消费。
 * 只在已登录时拉取；失败静默（红点非关键路径）。
 */
export function TicketUnreadProvider({ children }: { children: ReactNode }) {
    const { token } = useAuth();
    const [userUnread, setUserUnread] = useState(0);
    const [adminPending, setAdminPending] = useState<number | null>(null);
    const timer = useRef<ReturnType<typeof setInterval> | null>(null);

    const load = useCallback(async () => {
        if (!token) return;
        try {
            const s = await getTicketSummary(token);
            setUserUnread(s.userUnread ?? 0);
            setAdminPending(s.adminPending ?? null);
        } catch {
            // 红点拉取失败不影响其它功能，下个周期再试。
        }
    }, [token]);

    useEffect(() => {
        if (!token) return;
        load();
        timer.current = setInterval(load, POLL_MS);
        return () => {
            if (timer.current) clearInterval(timer.current);
        };
    }, [token, load]);

    return (
        <TicketUnreadContext.Provider value={{ userUnread, adminPending, refresh: load }}>
            {children}
        </TicketUnreadContext.Provider>
    );
}

export function useTicketUnread(): TicketUnreadValue {
    const ctx = useContext(TicketUnreadContext);
    // Provider 之外返回 0，红点组件据此降级为不显示，避免抛错。
    return ctx ?? { userUnread: 0, adminPending: null, refresh: () => {} };
}
