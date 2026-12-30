import { ChartBarIcon, ErrorCircleIcon, NotificationFilledIcon, ServiceIcon, UsergroupIcon } from "tdesign-icons-react";

/**
 * 管理后台导航模型。与 C 端记账工作区（menu-model）彻底分开：
 * 这里只放「平台级管理」功能，路径都是 /admin 下的相对子路径，不依赖账套上下文。
 */
export type AdminNavItem = {
    /** 侧栏显示名。 */
    label: string;
    /** /admin 下的相对子路径。 */
    to: string;
    icon: React.ReactNode;
    /** 红点来源标识：AdminLayout 据此挂载对应计数徽标（如待处理工单）。 */
    badge?: "pendingTickets";
};

/** 后台左侧导航项。新增平台级管理功能时在此登记即可。 */
export const adminNavItems: AdminNavItem[] = [
    { label: "运营看板", to: "insights", icon: <ChartBarIcon className="size-[16px]" /> },
    { label: "用户管理", to: "users", icon: <UsergroupIcon className="size-[16px]" /> },
    { label: "公告管理", to: "announcements", icon: <NotificationFilledIcon className="size-[16px]" /> },
    { label: "工单管理", to: "tickets", icon: <ServiceIcon className="size-[16px]" />, badge: "pendingTickets" },
    { label: "错误日志", to: "error-logs", icon: <ErrorCircleIcon className="size-[16px]" /> },
];

/** 后台默认落地页（相对 /admin）。 */
export const adminHomePath = adminNavItems[0]?.to ?? "";

/** 子路径 → 标题，供后台顶栏显示当前板块名。 */
export const ADMIN_TITLES: Record<string, string> = Object.fromEntries(
    adminNavItems.map((item) => [item.to, item.label]),
);
