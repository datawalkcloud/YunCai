import { Badge, Dropdown } from "antd";
import { useEffect, useRef, useState } from "react";
import { Outlet, useLocation, useNavigate } from "react-router";
import { LogoutIcon, ArrowLeftIcon } from "tdesign-icons-react";

import { useAuth } from "@/auth/AuthContext";
import { adminTicketSummary } from "@/api/tickets";
import { BrandLockup } from "@/components/brand/BrandLogo";
import { ThemeMenu } from "@/components/theme/theme-menu";
import { cn } from "@/lib/utils";
import "../parking/parking.css";
import { ADMIN_TITLES, adminNavItems } from "./admin-nav";

/* ------------------------------------------------------------------ */
/*  管理后台外壳：独立于 C 端记账工作区的顶栏 + 侧栏 + 内容区。           */
/*  只有系统管理员能进入（由路由 RequireSystemAdmin 把关）。             */
/* ------------------------------------------------------------------ */

export default function AdminLayout() {
    const location = useLocation();
    const navigate = useNavigate();
    const { user, token, logout } = useAuth();

    // /admin/users → "users"，用于侧栏高亮与标题。
    const activeKey = location.pathname.replace(/^\/admin\/?/, "").split("/")[0];
    const title = ADMIN_TITLES[activeKey] ?? "平台管理";
    const name = user?.displayName || user?.username || "";

    // 待处理工单数：进入后台时拉一次并每 45s 轮询，切路由（如处理完工单返回列表）时刷新。
    const [pendingTickets, setPendingTickets] = useState(0);
    const tokenRef = useRef(token);
    tokenRef.current = token;
    useEffect(() => {
        let cancelled = false;
        const pull = async () => {
            if (!tokenRef.current) return;
            try {
                const s = await adminTicketSummary(tokenRef.current);
                if (!cancelled) setPendingTickets(s.pending);
            } catch {
                /* 角标非关键路径，失败静默 */
            }
        };
        void pull();
        const timer = setInterval(pull, 45_000);
        return () => {
            cancelled = true;
            clearInterval(timer);
        };
    }, [location.pathname]);

    const userItems = [
        {
            key: "back",
            icon: <ArrowLeftIcon />,
            label: "返回工作台",
            onClick: () => navigate("/app"),
        },
        { type: "divider" as const },
        {
            key: "logout",
            icon: <LogoutIcon />,
            label: "退出登录",
            onClick: () => {
                logout();
                // 与 C 端一致：主动退出登录整页跳回官网首页，而非 SPA 内导航到登录页。
                window.location.replace("/");
            },
        },
    ];

    return (
        <div className="parking-shell flex h-dvh w-full flex-col overflow-hidden bg-(--pk-bg)">
            {/* 顶栏：品牌 + 后台标识，右侧主题 / 用户。与 C 端顶栏区分——加了「管理后台」徽标。 */}
            <header className="flex h-[52px] shrink-0 items-center gap-3 border-b border-(--pk-border) bg-(--pk-surface) px-4">
                <button
                    type="button"
                    onClick={() => navigate(`/admin/${adminNavItems[0]?.to ?? ""}`)}
                    className="flex shrink-0 cursor-pointer items-center text-(--pk-text)"
                    aria-label="平台管理首页"
                >
                    <BrandLockup markSize={28} />
                </button>
                <span className="rounded-md bg-(--pk-brand-soft) px-2 py-0.5 text-[12px] font-medium text-(--pk-brand-text)">
                    平台管理
                </span>
                <div className="flex-1" />
                <ThemeMenu />
                <Dropdown trigger={["click"]} placement="bottomRight" menu={{ items: userItems }}>
                    <button type="button" className="flex shrink-0 cursor-pointer items-center gap-2">
                        <span className="flex size-7 items-center justify-center rounded-full bg-(--pk-brand) text-[12px] font-medium text-white">
                            {name.slice(0, 1)}
                        </span>
                        <span className="hidden text-[13px] text-(--pk-text) md:inline">{name}</span>
                    </button>
                </Dropdown>
            </header>

            <div className="flex min-h-0 flex-1">
                {/* 左侧导航：仅平台级管理项。白色侧栏靠与灰色内容区的背景色差分界；「经典线框」风格由 CSS 补回右边框。 */}
                <aside className="pk-shell-sidebar flex w-[200px] shrink-0 flex-col bg-(--pk-surface)">
                    <nav className="menu-slim-scrollbar min-h-0 flex-1 overflow-y-auto p-2">
                        <div className="flex flex-col gap-1">
                            {adminNavItems.map((item) => {
                                const active = item.to === activeKey;
                                return (
                                    <button
                                        key={item.to}
                                        type="button"
                                        onClick={() => navigate(`/admin/${item.to}`)}
                                        className={cn(
                                            "flex h-[36px] w-full cursor-pointer items-center gap-2.5 rounded-md px-3 text-[14px]",
                                            active
                                                ? "bg-(--pk-brand-soft) font-medium text-(--pk-brand-text)"
                                                : "text-(--pk-text) hover:bg-(--pk-gray-bg) hover:text-(--pk-brand-text)",
                                        )}
                                    >
                                        <span
                                            className={cn(
                                                "flex size-[18px] shrink-0 items-center justify-center",
                                                active ? "text-(--pk-brand-text)" : "text-(--pk-text-2)",
                                            )}
                                        >
                                            {item.icon}
                                        </span>
                                        <span className="flex-1 truncate text-left">
                                            {item.badge === "pendingTickets" && pendingTickets > 0 ? (
                                                <Badge count={pendingTickets} size="small" offset={[6, 0]}>
                                                    {item.label}
                                                </Badge>
                                            ) : (
                                                item.label
                                            )}
                                        </span>
                                    </button>
                                );
                            })}
                        </div>
                    </nav>
                </aside>

                {/* 内容区：标题带 + 路由出口。标题带与顶栏同为白色，合并成一条统一的应用头部白色带，
                    由顶栏的下边框与灰色内容区分界，不再重复画线。 */}
                <div className="flex min-w-0 flex-1 flex-col">
                    <div className="pk-shell-titleband flex h-12 shrink-0 items-center bg-(--pk-surface) px-5">
                        <h1 className="truncate text-[16px] font-semibold tracking-tight text-(--pk-text)">{title}</h1>
                    </div>
                    <main className="menu-slim-scrollbar min-h-0 flex-1 overflow-y-auto bg-(--pk-bg) p-4 md:p-5">
                        <Outlet />
                    </main>
                </div>
            </div>
        </div>
    );
}
