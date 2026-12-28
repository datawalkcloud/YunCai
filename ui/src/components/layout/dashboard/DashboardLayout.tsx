import { useEffect, useLayoutEffect, useMemo, useRef, useState } from "react";
import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext";
import { useLocation, useNavigate } from "react-router";
import { ChevronDownIcon, ChevronRightIcon, HomeIcon, MenuFoldIcon, MenuUnfoldIcon } from "tdesign-icons-react";
import { Drawer, Popover, Tooltip } from "antd";

import { WipTag } from "@/pages/business/components/ui";
import { useMediaQuery } from "@/hooks/use-media-query";
import { PermissionsProvider, usePermissions } from "@/accountSets/PermissionsContext";
import { StepUpProvider } from "@/lib/step-up";
import { TicketUnreadProvider } from "@/lib/ticket-unread";
import { AnnouncementsProvider } from "@/lib/announcements";
import { useTheme } from "@/components/theme/theme-provider";
import { PageHeaderOwnershipContext } from "@/components/page/page-header-ownership";
import { cn } from "@/lib/utils";
import "../parking/parking.css";
import { KeepAliveOutlet } from "./KeepAliveOutlet";
import {
    filterGroupsByPermission,
    findCategoryOf,
    menuCategories,
    resolveRouteTitle,
    type MenuCategory,
    type MenuLeaf,
} from "./menu-model";
import { isKeepAliveLocation, tabKeyOf } from "./route-tabs-context";
import { RouteTabsProvider } from "./RouteTabsProvider";
import { RouteTabs } from "./RouteTabs";
import { AccountSetSwitcher, WorkspaceTopBar } from "./WorkspaceHeader";
import { VersionFooter } from "./VersionFooter";
import { AnnouncementBanner } from "./AnnouncementBanner";
import { AnnouncementLoginModal } from "./AnnouncementLoginModal";
import { TaxAssistantBanner } from "@/components/tax/TaxAssistantBanner";
import { TaxAssistantStatus } from "@/components/tax/TaxAssistantStatus";
import { setPath } from "@/accountSets/url-id";

/* ------------------------------------------------------------------ */
/*  布局（停车平台风格）：顶栏 + 分组侧栏 + 页签条 + 内容区。              */
/* ------------------------------------------------------------------ */

export default function DashboardLayout() {
    const accountSetId = useCurrentAccountSetId();
    return (
        <StepUpProvider>
            <PermissionsProvider key={accountSetId}>
                <TicketUnreadProvider>
                    <AnnouncementsProvider>
                        <RouteTabsProvider>
                            <WorkspaceShell />
                        </RouteTabsProvider>
                    </AnnouncementsProvider>
                </TicketUnreadProvider>
            </PermissionsProvider>
        </StepUpProvider>
    );
}

function WorkspaceShell() {
    const location = useLocation();
    const mainRef = useRef<HTMLElement>(null);
    const scrollPositions = useRef(new Map<string, number>());
    const path = location.pathname;
    const isDesktopNav = useMediaQuery("(min-width: 1024px)");
    const [navOpen, setNavOpen] = useState(false);
    // 页面自带「白头条带」时把壳层标题让出来，避免同屏两遍标题。
    // 占用与归还都由 PageHeader 自己按「当前是否激活」维护（见 page-header.tsx），壳层不主动重置。
    const [pageHeaderOwned, setPageHeaderOwned] = useState(false);
    // 收起状态归外壳管：侧栏按它换宽度，页签条左端的按钮按它换图标。
    const { collapsed, toggle } = useSidebarCollapsed();
    // 导航布局：side 侧栏列全部分类，top 无侧栏（菜单都在顶栏），mixed 侧栏只列当前分类。
    const { navLayout, showTabs } = useTheme();
    const hasSidebar = navLayout !== "top";

    // 手机上导航是覆盖层，点完菜单必须收起；换页也一并关掉。
    useEffect(() => {
        setNavOpen(false);
    }, [path]);

    // 标签切换还原各自滚动位置；菜单等「重新进页」的跳转回到顶部。
    useLayoutEffect(() => {
        const el = mainRef.current;
        if (!el) return;
        if (isKeepAliveLocation(location.state)) {
            el.scrollTop = scrollPositions.current.get(path) ?? 0;
        } else {
            scrollPositions.current.delete(path);
            el.scrollTop = 0;
        }
    }, [path, location.key, location.state]);

    return (
        <div className="parking-shell admin-shell flex h-dvh w-full flex-col overflow-hidden">
            <AnnouncementBanner />
            <WorkspaceTopBar onOpenNav={() => setNavOpen(true)} />
            <div className="flex min-h-0 flex-1">
                {hasSidebar && (
                    <Sidebar
                        className="hidden lg:flex"
                        collapsed={collapsed}
                        onToggle={toggle}
                        mode={navLayout === "side" ? "all" : "category"}
                    />
                )}
                {!isDesktopNav && (
                    <Drawer
                        open={navOpen}
                        onClose={() => setNavOpen(false)}
                        placement="left"
                        size={280}
                        closable={false}
                        rootClassName="parking-shell"
                        styles={{ body: { padding: 0 } }}
                    >
                        <MobileSidebar onNavigate={() => setNavOpen(false)} />
                    </Drawer>
                )}
                <div className="flex min-w-0 flex-1 flex-col">
                    {/* 收起/展开改到侧栏底部（见 SidebarCollapseRow），页签条不再挂收起按钮。 */}
                    {showTabs && <RouteTabs />}
                    <main
                        ref={mainRef}
                        className="min-h-0 flex-1 overflow-y-auto bg-(--pk-bg) p-4 md:p-5"
                        onScroll={(event) => scrollPositions.current.set(path, event.currentTarget.scrollTop)}
                    >
                        <PageHeaderOwnershipContext value={{ setOwned: setPageHeaderOwned }}>
                            {!pageHeaderOwned && <PageHeading />}
                            {path.includes("/tax/") && !path.includes("/tax/assistant") && <TaxAssistantBanner />}
                            <KeepAliveOutlet />
                        </PageHeaderOwnershipContext>
                    </main>
                </div>
            </div>
            <AnnouncementLoginModal />
        </div>
    );
}

/* ------------------------------------------------------------------ */
/*  页面主标题：控制台的层级由一条 20px 标题立起来，                   */
/*  左侧导航与页签只负责定位，不再兼任标题。首页自带工作台，不重复出标题。 */
/* ------------------------------------------------------------------ */

function PageHeading() {
    const location = useLocation();
    const accountSetId = useCurrentAccountSetId() ?? "";
    const tabKey = tabKeyOf(location.pathname, accountSetId);
    if (!tabKey) return null;
    const title = resolveRouteTitle(tabKey);
    // 智能报税各页：标题带右侧保留报税助手的常驻状态入口（已连接也一直可见）。
    // 下载页本身已有完整状态区，不重复放。
    const showTaxAssistant = tabKey.startsWith("tax/") && tabKey !== "tax/assistant";
    return (
        // 与控制台口径一致：标题落在一条通栏白带上（页内页签的页面用 PageHeader 出带页签的版本）。
        // 尺寸与带页签版本共用 page-title-band：标题行 32px、上 10px、下 12px。
        // 不再画下边框：白带落在灰色内容底上，颜色差本身就是分界，避免与顶栏/页签条叠成重复横线。
        <div className="page-title-band -mx-4 -mt-4 mb-4 bg-(--pk-surface) pt-2.5 pb-3 md:-mx-5 md:-mt-5">
            <div className="flex h-8 items-center gap-3 px-5">
                <h1 className="truncate text-[16px] leading-6 font-semibold tracking-tight text-(--pk-text)">
                    {title}
                </h1>
                {showTaxAssistant && (
                    <div className="ml-auto shrink-0">
                        <TaxAssistantStatus />
                    </div>
                )}
            </div>
        </div>
    );
}

/* ------------------------------------------------------------------ */
/*  侧边栏：垂直菜单（分组子项悬停/点击从右侧浮层弹出）+ 收起为图标栏。    */
/* ------------------------------------------------------------------ */

/** 收起状态是本机偏好，跨账套共用一个开关。 */
const SIDEBAR_COLLAPSED_KEY = "yuncai.layout.sidebarCollapsed";

function useSidebarCollapsed() {
    const [collapsed, setCollapsed] = useState(() => localStorage.getItem(SIDEBAR_COLLAPSED_KEY) === "1");

    useLayoutEffect(() => {
        localStorage.setItem(SIDEBAR_COLLAPSED_KEY, collapsed ? "1" : "0");
    }, [collapsed]);

    return { collapsed, toggle: () => setCollapsed((next) => !next) };
}

function Sidebar({
    className,
    collapsed,
    onToggle,
    mode = "category",
}: {
    className?: string;
    collapsed: boolean;
    /** 底部「收起/展开」行的点击回调。 */
    onToggle: () => void;
    /** category：只列当前分类的分组（混合布局）；all：列出全部分类及其分组（侧边布局）。 */
    mode?: "category" | "all";
}) {
    const location = useLocation();
    const navigate = useNavigate();
    const accountSetId = useCurrentAccountSetId() ?? "";
    const base = setPath(accountSetId);
    const tabKey = tabKeyOf(location.pathname, accountSetId);
    const { has } = usePermissions();

    const categories = useMemo(() => {
        if (mode === "category") return [findCategoryOf(tabKey)];
        // 侧边布局：没有可见菜单的分类（如未开通报税权限）整类隐藏。
        return menuCategories.filter(
            (category) => category.home === true || filterGroupsByPermission(category.groups, has).length > 0,
        );
    }, [mode, tabKey, has]);

    return (
        <aside
            className={cn(
                // 白色侧栏落在灰色内容底旁，靠背景色差即可与主内容区分界；切到「经典线框」风格时由 CSS 补回右边框。
                "pk-shell-sidebar flex shrink-0 flex-col overflow-hidden bg-(--pk-surface) transition-[width] duration-200",
                collapsed ? "w-[56px]" : "w-[200px]",
                className,
            )}
        >
            {/* 顶部留 8px：菜单行不要贴死顶栏下沿（侧边布局首个元素是分类标题，已自带 pt-3，不再叠加）。 */}
            <div
                className={cn(
                    "menu-slim-scrollbar min-h-0 flex-1 overflow-y-auto px-1",
                    mode === "category" && "pt-2",
                )}
            >
                {categories.map((category) => (
                    <div key={category.label}>
                        {mode === "all" &&
                            (collapsed ? (
                                <div className="my-1.5 mx-2 border-t border-(--pk-border)" />
                            ) : (
                                <div className="px-3 pt-3 pb-1 text-[12px] font-medium text-(--pk-text-2)">
                                    {category.label}
                                </div>
                            ))}
                        <CategoryMenu
                            category={category}
                            collapsed={collapsed}
                            tabKey={tabKey}
                            base={base}
                            navigate={navigate}
                            has={has}
                        />
                    </div>
                ))}
            </div>
            <VersionFooter collapsed={collapsed} />
            <SidebarCollapseRow collapsed={collapsed} onClick={onToggle} />
        </aside>
    );
}

/** 单个分类在侧栏里的内容：首页直达项（若有）+ 按权限过滤后的分组列表。 */
function CategoryMenu({
    category,
    collapsed,
    tabKey,
    base,
    navigate,
    has,
}: {
    category: MenuCategory;
    collapsed: boolean;
    tabKey: string;
    base: string;
    navigate: ReturnType<typeof useNavigate>;
    has: (key: string) => boolean;
}) {
    // 角色没有某模块的查看权限时不显示对应菜单；子项全隐藏的分组整组收起。
    const groups = useMemo(() => filterGroupsByPermission(category.groups, has), [category.groups, has]);

    return (
        // 菜单行之间留 4px：选中底色块互不粘连，行高仍是 36px。
        <div className="flex flex-col gap-1">
            {category.home !== false && (
                <SidebarLink
                    icon={<HomeIcon className="size-[18px]" />}
                    label="首页"
                    collapsed={collapsed}
                    active={tabKey === ""}
                    onClick={() => navigate(base)}
                />
            )}
            {groups.map((group) => {
                if (!group.children) {
                    return (
                        <SidebarLink
                            key={group.label}
                            icon={group.icon}
                            label={group.label}
                            wip={group.wip}
                            collapsed={collapsed}
                            active={tabKey === group.to}
                            onClick={() => navigate(`${base}/${group.to}`)}
                        />
                    );
                }
                return (
                    <SidebarGroup
                        key={group.label}
                        icon={group.icon}
                        label={group.label}
                        items={group.children}
                        collapsed={collapsed}
                        containsActive={group.children.some((leaf) => leaf.to === tabKey)}
                        activeKey={tabKey}
                        onLeafClick={(to) => navigate(`${base}/${to}`)}
                    />
                );
            })}
        </div>
    );
}

/* ------------------------------------------------------------------ */
/*  手机侧栏：分类切换 + 可折叠分组，行高按触屏点击留够 44px。             */
/* ------------------------------------------------------------------ */

function MobileSidebar({ onNavigate }: { onNavigate: () => void }) {
    const location = useLocation();
    const navigate = useNavigate();
    const accountSetId = useCurrentAccountSetId() ?? "";
    const base = setPath(accountSetId);
    const tabKey = tabKeyOf(location.pathname, accountSetId);
    const category = findCategoryOf(tabKey);
    const { has } = usePermissions();
    const groups = useMemo(() => filterGroupsByPermission(category.groups, has), [category.groups, has]);
    const categories = useMemo(
        () => menuCategories.filter((item) => item.home === true || filterGroupsByPermission(item.groups, has).length > 0),
        [has],
    );
    const [openGroups, setOpenGroups] = useState<string[]>([]);

    // 当前页所属分组默认展开，其余保持收起，避免一屏塞几十条。
    useEffect(() => {
        const active = groups.find((group) => group.children?.some((leaf) => leaf.to === tabKey));
        if (!active) return;
        setOpenGroups((prev) => (prev.includes(active.label) ? prev : [...prev, active.label]));
    }, [groups, tabKey]);

    const go = (to: string) => {
        navigate(to ? `${base}/${to}` : base);
        onNavigate();
    };

    return (
        <div className="flex h-full min-h-0 flex-col bg-(--pk-surface)">
            <div className="flex shrink-0 gap-1 border-b border-(--pk-border) p-2">
                {categories.map((item) => {
                    const active = item.label === category.label;
                    return (
                        <button
                            key={item.label}
                            type="button"
                            onClick={() => go(item.to)}
                            className={cn(
                                "h-9 flex-1 cursor-pointer rounded-lg text-[14px] font-medium",
                                active
                                    ? "bg-(--pk-brand-soft) text-(--pk-brand-text)"
                                    : "text-(--pk-text-2) hover:bg-(--pk-gray-bg)",
                            )}
                        >
                            {item.label}
                        </button>
                    );
                })}
            </div>
            <div className="menu-slim-scrollbar min-h-0 flex-1 overflow-y-auto overscroll-contain px-1 py-1">
                {category.home !== false && (
                    <MobileNavLink
                        icon={<HomeIcon className="size-[17px]" />}
                        label="首页"
                        active={tabKey === ""}
                        onClick={() => go("")}
                    />
                )}
                {groups.map((group) => {
                    if (!group.children) {
                        return (
                            <MobileNavLink
                                key={group.label}
                                icon={group.icon}
                                label={group.label}
                                wip={group.wip}
                                active={tabKey === group.to}
                                onClick={() => go(group.to ?? "")}
                            />
                        );
                    }
                    const open = openGroups.includes(group.label);
                    const containsActive = group.children.some((leaf) => leaf.to === tabKey);
                    return (
                        <div key={group.label}>
                            <button
                                type="button"
                                onClick={() =>
                                    setOpenGroups((prev) =>
                                        prev.includes(group.label)
                                            ? prev.filter((label) => label !== group.label)
                                            : [...prev, group.label],
                                    )
                                }
                                aria-expanded={open}
                                className={cn(
                                    "flex h-11 w-full cursor-pointer items-center gap-2.5 px-3 text-[14px] font-medium",
                                    containsActive ? "text-(--pk-brand-text)" : "text-(--pk-text)",
                                )}
                            >
                                <span className="flex size-[17px] shrink-0 items-center justify-center">
                                    {group.icon}
                                </span>
                                <span className="flex-1 text-left">{group.label}</span>
                                <ChevronDownIcon
                                    className={cn("size-3.5 opacity-60 transition-transform", open && "rotate-180")}
                                />
                            </button>
                            {open && (
                                <div className="pb-1">
                                    {group.children.map((leaf) => {
                                        const active = leaf.to === tabKey;
                                        return (
                                            <button
                                                key={leaf.to}
                                                type="button"
                                                onClick={() => go(leaf.to)}
                                                className={cn(
                                                    "flex h-11 w-full cursor-pointer items-center gap-2.5 rounded-lg pr-3 pl-10 text-[13px]",
                                                    active
                                                        ? "bg-(--pk-brand-soft) font-medium text-(--pk-brand-text)"
                                                        : "text-(--pk-text) hover:bg-(--pk-gray-bg) hover:text-(--pk-brand-text)",
                                                )}
                                            >
                                                <span className="flex size-[15px] shrink-0 items-center justify-center">
                                                    {leaf.icon}
                                                </span>
                                                <span className="flex-1 truncate text-left">{leaf.label}</span>
                                                {leaf.wip && <WipTag className="shrink-0" />}
                                            </button>
                                        );
                                    })}
                                </div>
                            )}
                        </div>
                    );
                })}
            </div>
            <AccountSetSwitcher />
        </div>
    );
}

function MobileNavLink({
    icon,
    label,
    wip,
    active,
    onClick,
}: {
    icon: React.ReactNode;
    label: string;
    wip?: boolean;
    active: boolean;
    onClick: () => void;
}) {
    return (
        <button
            type="button"
            onClick={onClick}
            className={cn(
                "flex h-11 w-full cursor-pointer items-center gap-2.5 rounded-lg px-3 text-[14px]",
                active
                    ? "bg-(--pk-brand-soft) font-medium text-(--pk-brand-text)"
                    : "text-(--pk-text) hover:bg-(--pk-gray-bg) hover:text-(--pk-brand-text)",
            )}
        >
            <span className="flex size-[17px] shrink-0 items-center justify-center">{icon}</span>
            <span className="flex-1 truncate text-left">{label}</span>
            {wip && <WipTag className="shrink-0" />}
        </button>
    );
}

/**
 * 侧栏底部「收起/展开」行（参考腾讯云控制台）：通栏、上描边、图标 + 文字左对齐。
 * 折叠成 56px 图标栏时只留居中图标，靠右侧 tooltip 补名称。手机端侧栏是覆盖层，不用这一行。
 */
function SidebarCollapseRow({ collapsed, onClick }: { collapsed: boolean; onClick: () => void }) {
    const btn = (
        <button
            type="button"
            onClick={onClick}
            aria-label={collapsed ? "展开菜单" : "收起菜单"}
            className={cn(
                "flex h-10 w-full shrink-0 cursor-pointer items-center border-t border-(--pk-border) text-[13px] text-(--pk-text-2) hover:bg-(--pk-gray-bg) hover:text-(--pk-brand-text)",
                collapsed ? "justify-center" : "gap-2.5 px-3",
            )}
        >
            {collapsed ? (
                <MenuUnfoldIcon className="size-[18px]" />
            ) : (
                <>
                    <MenuFoldIcon className="size-[18px]" />
                    <span>收起</span>
                </>
            )}
        </button>
    );
    return collapsed ? (
        <Tooltip title="展开菜单" placement="right">
            {btn}
        </Tooltip>
    ) : (
        btn
    );
}

/** 分组行：点击/悬停从右侧弹出子菜单，选中项留在浮层里高亮。 */
function SidebarGroup({
    icon,
    label,
    items,
    collapsed,
    containsActive,
    activeKey,
    onLeafClick,
}: {
    icon: React.ReactNode;
    label: string;
    items: MenuLeaf[];
    collapsed: boolean;
    containsActive: boolean;
    activeKey: string;
    onLeafClick: (to: string) => void;
}) {
    const triggerRef = useRef<HTMLButtonElement>(null);
    const [open, setOpen] = useState(false);
    // 浮层挂在 overflow-hidden 的外壳里，超出视口的部分会被直接裁掉，
    // 所以限高要在打开时按触发项的实际剩余空间算（vh 在窗口缩放后不可靠）。
    const [maxHeight, setMaxHeight] = useState(320);

    const measure = () => {
        const rect = triggerRef.current?.getBoundingClientRect();
        if (!rect) return;
        // 弹层会自动选剩余空间更大的一侧展开，这里取同侧的可用水位。
        const room = Math.max(window.innerHeight - rect.top, rect.bottom) - 24;
        setMaxHeight(Math.max(room, 160));
    };

    return (
        <Popover
            open={open}
            onOpenChange={(next) => {
                if (next) measure();
                setOpen(next);
            }}
            trigger={["hover", "click"]}
            placement="rightTop"
            arrow={false}
            mouseEnterDelay={0.1}
            mouseLeaveDelay={0.15}
            styles={{ container: { padding: "4px" }, content: { padding: 0 } }}
            // --pk-* 变量定义在 .parking-shell 上，弹层必须挂回壳内才能取到品牌色。
            getPopupContainer={(node) => (node.closest(".parking-shell") as HTMLElement) ?? document.body}
            content={
                <div
                    className="menu-slim-scrollbar flex min-w-[160px] flex-col overflow-y-auto overscroll-contain"
                    style={{ maxHeight }}
                >
                    {items.map((leaf) => {
                        const active = leaf.to === activeKey;
                        return (
                            <button
                                key={leaf.to}
                                type="button"
                                onClick={() => {
                                    onLeafClick(leaf.to);
                                    setOpen(false);
                                }}
                                className={cn(
                                    "group flex h-[32px] w-full cursor-pointer items-center gap-2.5 rounded-md px-2 text-[13.5px]",
                                    active
                                        ? "bg-(--pk-brand-soft) font-medium text-(--pk-brand-text)"
                                        : "text-(--pk-text) hover:bg-(--pk-gray-bg) hover:text-(--pk-brand-text)",
                                )}
                            >
                                <span
                                    className={cn(
                                        "flex size-[15px] shrink-0 items-center justify-center group-hover:text-(--pk-brand-text)",
                                        active ? "text-(--pk-brand-text)" : "text-(--pk-text-2)",
                                    )}
                                >
                                    {leaf.icon}
                                </span>
                                <span className="flex-1 truncate text-left">{leaf.label}</span>
                                {leaf.wip && <WipTag className="shrink-0" />}
                            </button>
                        );
                    })}
                </div>
            }
        >
            <button
                ref={triggerRef}
                type="button"
                aria-label={label}
                className={cn(
                    "group flex h-[36px] w-full cursor-pointer items-center rounded-md text-[14px] font-medium hover:text-(--pk-brand-text)",
                    collapsed ? "justify-center" : "gap-2.5 px-3",
                    containsActive
                        ? "bg-(--pk-brand-soft) text-(--pk-brand-text) hover:bg-(--pk-brand-soft)"
                        : "text-(--pk-text) hover:bg-(--pk-gray-bg)",
                )}
            >
                <span
                    className={cn(
                        "flex size-[18px] shrink-0 items-center justify-center group-hover:text-(--pk-brand-text)",
                        containsActive ? "text-(--pk-brand-text)" : "text-(--pk-text-2)",
                    )}
                >
                    {icon}
                </span>
                {!collapsed && <span className="flex-1 text-left">{label}</span>}
                {!collapsed && <ChevronRightIcon className="size-3 shrink-0 opacity-60" />}
            </button>
        </Popover>
    );
}

function SidebarLink({
    icon,
    label,
    wip,
    collapsed,
    active,
    onClick,
}: {
    icon: React.ReactNode;
    label: string;
    wip?: boolean;
    collapsed: boolean;
    active: boolean;
    onClick: () => void;
}) {
    const row = (
        <button
            type="button"
            onClick={onClick}
            aria-label={label}
            className={cn(
                "group relative flex h-[36px] w-full cursor-pointer items-center rounded-md text-[14px]",
                collapsed ? "justify-center" : "gap-2.5 px-3",
                active
                    ? "bg-(--pk-brand-soft) font-medium text-(--pk-brand-text)"
                    : "hover:bg-(--pk-gray-bg) hover:text-(--pk-brand-text)",
            )}
        >
            <span
                className={cn(
                    "flex size-[18px] shrink-0 items-center justify-center group-hover:text-(--pk-brand-text)",
                    active ? "text-(--pk-brand-text)" : "text-(--pk-text-2)",
                )}
            >
                {icon}
            </span>
            {!collapsed && <span className="flex-1 truncate text-left">{label}</span>}
            {!collapsed && wip && <WipTag className="shrink-0" />}
        </button>
    );
    // 图标栏下文字没了，靠 tooltip 补齐名称（含建设中口径）。
    return collapsed ? (
        <Tooltip title={wip ? `${label}（建设中）` : label} placement="right">
            {row}
        </Tooltip>
    ) : (
        row
    );
}
