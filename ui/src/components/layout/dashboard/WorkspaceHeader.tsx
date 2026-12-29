import { useEffect, useLayoutEffect, useMemo, useRef, useState } from "react";
import { useLocation, useNavigate, useNavigation } from "react-router";
import {
    AddIcon,
    Building1Icon,
    CalendarIcon,
    CheckIcon,
    ChevronDownIcon,
    HelpCircleIcon,
    KeyIcon,
    LayersIcon,
    LogoutIcon,
    MenuIcon,
    UserIcon,
    UsergroupIcon,
} from "tdesign-icons-react";
import { App, Badge, DatePicker, Dropdown, Tooltip, type MenuProps } from "antd";
import dayjs from "dayjs";

import { useAuth } from "@/auth/AuthContext";
import { useAccountSets, useCurrentAccountSetId } from "@/accountSets/AccountSetsContext";
import { usePermissions } from "@/accountSets/PermissionsContext";
import { makePeriod, useCurrentAccountSet, useDefaultAccountingPeriod } from "@/accountSets/useCurrentAccountSet";
import { AccountSetsApi } from "@/apis-gen";
import { apiConfig } from "@/lib/api-client";
import { cn } from "@/lib/utils";
import { BrandLockup } from "@/components/brand/BrandLogo";
import { ChangePasswordModal } from "@/components/auth/ChangePasswordModal";
import { ThemeMenu } from "@/components/theme/theme-menu";
import { useTheme } from "@/components/theme/theme-provider";
import { CompanyInfoModal } from "@/pages/tax/CompanyInfoModal";
import { syncTaxCreditGradeFromPlugin } from "@/lib/tax-credit-grade";
import { adminTicketSummary } from "@/api/tickets";
import { setTaxPeriod, useTaxPeriod } from "@/pages/tax/tax-period";
import { filterGroupsByPermission, menuCategories, findCategoryOf, type MenuGroup } from "./menu-model";
import { tabKeyOf } from "./route-tabs-context";
import { setPath } from "@/accountSets/url-id";
import { FeedbackMenu } from "./FeedbackMenu";
import { AnnouncementBell } from "./AnnouncementBell";

/* ------------------------------------------------------------------ */
/*  工作区顶栏（停车平台风格）：品牌 + 记账/报税分类 + 期间 + 主题 + 用户。 */
/* ------------------------------------------------------------------ */

export function WorkspaceTopBar({ onOpenNav }: { onOpenNav: () => void }) {
    // 路由模块还在加载时导航不会提交，旧页面继续留在屏上；这一条细光带就是加载反馈。
    const loading = useNavigation().state === "loading";
    const accountSetId = useCurrentAccountSetId() ?? "";
    const navigate = useNavigate();
    const location = useLocation();
    const tabKey = tabKeyOf(location.pathname, accountSetId);
    const category = findCategoryOf(tabKey);
    const { has, loading: permissionsLoading } = usePermissions();
    const { navLayout } = useTheme();
    const { token } = useAuth();
    const currentAccountSet = useCurrentAccountSet();
    const { refresh: refreshAccountSets } = useAccountSets();
    // 刷新或进入报税分类时，静默让插件读一次已登录的税局首页并同步纳税信用等级；不弹窗、不新开税局页。
    useEffect(() => {
        if (!category.to?.startsWith("tax")) return;
        const taxpayerNumber = currentAccountSet?.taxpayerNumber;
        if (!accountSetId || !token || !taxpayerNumber) return;
        let active = true;
        void syncTaxCreditGradeFromPlugin(accountSetId, token, taxpayerNumber, { silent: true })
            .then((grade) => {
                if (active && grade) refreshAccountSets();
            })
            .catch(() => undefined);
        return () => { active = false; };
    }, [category.to, accountSetId, token, currentAccountSet?.taxpayerNumber, refreshAccountSets]);
    // 纳税信用等级由插件在税局登录后静默写回账套；回到云财报税页时重新拉一次账套资料，顶栏等级无需手动刷新。
    useEffect(() => {
        if (!category.to?.startsWith("tax")) return;
        const refreshWhenBack = () => {
            if (document.visibilityState === "visible") refreshAccountSets();
        };
        window.addEventListener("focus", refreshWhenBack);
        document.addEventListener("visibilitychange", refreshWhenBack);
        return () => {
            window.removeEventListener("focus", refreshWhenBack);
            document.removeEventListener("visibilitychange", refreshWhenBack);
        };
    }, [category.to, refreshAccountSets]);
    // 没有可用菜单的分类（如未开通税务权限的「报税」）不显示；加载中先按全集渲染，避免闪一下。
    const categories = useMemo(
        () =>
            permissionsLoading
                ? menuCategories
                : menuCategories.filter(
                      (item) => item.home === true || filterGroupsByPermission(item.groups, has).length > 0,
                  ),
        [permissionsLoading, has],
    );

    // 选中指示条是菜单容器里的一个共享元素，随选中项左右滑动（方案 B）。
    const itemRefs = useRef(new Map<string, HTMLButtonElement | null>());
    const [indicator, setIndicator] = useState<{ left: number; width: number } | null>(null);
    useLayoutEffect(() => {
        const el = itemRefs.current.get(category.label);
        if (el?.offsetWidth) setIndicator({ left: el.offsetLeft + 16, width: el.offsetWidth - 32 });
    }, [category.label]);

    return (
        // 顶栏下沿的分界：经典线框（.panel-framed）用 1px 描边，极简无框用柔和投影（见 index.css .pk-shell-header），
        // 这里不再写死 border-b，交由风格开关在 CSS 里切换，避免无框模式下「描边 + 阴影」叠加。
        <header className="pk-shell-header relative shrink-0 bg-(--pk-surface)">
            <div className="flex h-[48px] items-center gap-2 px-2 md:gap-3 md:px-4">
                <button
                    type="button"
                    onClick={onOpenNav}
                    aria-label="打开菜单"
                    className="flex size-9 shrink-0 cursor-pointer items-center justify-center text-[17px] text-(--pk-text-2) hover:text-(--pk-brand-text) lg:hidden"
                >
                    <MenuIcon />
                </button>
                <button
                    type="button"
                    onClick={() => navigate(setPath(accountSetId))}
                    className="flex shrink-0 cursor-pointer items-center text-(--pk-text)"
                    aria-label="云财首页"
                >
                    <BrandLockup markSize={28} />
                </button>
                <AccountSetSwitcher variant="top" />
                {/* 分类菜单项（方案 B）：满高文字项、无底色，选中=品牌色加粗 + 底边指示条；
                    指示条 2px、贴住顶栏下沿（与控制台的 tab 下划线同位置），随选中项滑动（left/width 过渡 300ms），线框图标。
                    左缘=侧栏分割线右 10px（200/56 随折叠联动，过渡与侧栏同 200ms）；
                    收起时分割线跑到品牌结尾左侧，用 max() 兜到品牌结尾后 12px（左右各 16 留白 + 28 记号 + 10 间距 + 47 字标 + 12≈114）避免压logo。 */}
                {navLayout !== "side" && (
                    <div className="relative hidden h-full items-stretch gap-1 lg:flex">
                        {categories.map((item) => {
                            const active = item.label === category.label;
                            return (
                                <button
                                    key={item.label}
                                    type="button"
                                    ref={(el) => void itemRefs.current.set(item.label, el)}
                                    onClick={() => navigate(item.to ? setPath(accountSetId, `/${item.to}`) : setPath(accountSetId))}
                                    className={
                                        "flex cursor-pointer items-center gap-1.5 px-4 text-[14px] whitespace-nowrap transition-colors " +
                                        (active
                                            ? "font-semibold text-(--pk-brand-text)"
                                            : "text-(--pk-text-2) hover:text-(--pk-text)")
                                    }
                                >
                                    {item.icon}
                                    {item.label}
                                </button>
                            );
                        })}
                        {navLayout === "top" && (
                            <TopGroupNav groups={category.groups} tabKey={tabKey} accountSetId={accountSetId} />
                        )}
                        {indicator && (
                            <span
                                aria-hidden
                                className="pointer-events-none absolute bottom-0 h-[2px] bg-(--pk-brand-text) transition-[left,width] duration-300 ease-out"
                                style={{ left: indicator.left, width: indicator.width }}
                            />
                        )}
                    </div>
                )}
                <div className="min-w-0 flex-1" />
                {/* 面包屑已从主题中移除支持，页面不再展示。如需恢复请一并还原 theme-provider/theme-menu 的相关状态。
                {showBreadcrumb && tabKey && (
                    <span className="hidden min-w-0 items-center gap-1.5 text-[12px] text-(--pk-text-2) lg:flex">
                        <span className="max-w-[140px] truncate">{category.label}</span>
                        <span className="opacity-60">/</span>
                        <span className="max-w-[180px] truncate text-(--pk-text)">
                            {ROUTE_TITLES[tabKey] ?? category.label}
                        </span>
                    </span>
                )}
                */}
                {category.to ? (
                    <>
                        <TaxCreditGradeBadge />
                        <TaxPeriodPicker />
                    </>
                ) : (
                    <PeriodLabel />
                )}
                <ThemeMenu />
                <AnnouncementBell />
                <FeedbackMenu />
                <UserMenu />
            </div>
            {loading && (
                <div className="pointer-events-none absolute inset-x-0 bottom-0 z-10 h-0.5 overflow-hidden">
                    <div className="kj-route-progress h-full w-1/3 bg-(--pk-brand-text)" />
                </div>
            )}
        </header>
    );
}

/**
 * 顶部布局的二级菜单：与一级分类同处顶栏一行，但用「前置竖线分隔 + 更小字号 + 选中浅色药丸（非下划线）」
 * 明确压成低一级，避免和分类混淆。直达分组（有 to）是普通按钮；带子项的分组用下拉浮层列出叶子。
 */
export function TopGroupNav({ groups, tabKey, accountSetId }: { groups: MenuGroup[]; tabKey: string; accountSetId: string }) {
    const navigate = useNavigate();
    const { has } = usePermissions();
    const visible = useMemo(() => filterGroupsByPermission(groups, has), [groups, has]);
    const go = (to: string) => navigate(to ? setPath(accountSetId, `/${to}`) : setPath(accountSetId));

    const itemClass = (active: boolean) =>
        "flex h-8 shrink-0 cursor-pointer items-center gap-1 self-center rounded-md px-3 text-[14px] whitespace-nowrap transition-colors " +
        (active
            ? "bg-(--pk-brand-soft) font-medium text-(--pk-brand-text)"
            : "text-(--pk-text-2) hover:bg-(--pk-gray-bg) hover:text-(--pk-text)");

    return (
        <>
            <span aria-hidden className="h-6 w-px shrink-0 self-center bg-(--pk-border)" />
            {visible.map((group) => {
                if (!group.children) {
                    return (
                        <button
                            key={group.label}
                            type="button"
                            onClick={() => go(group.to ?? "")}
                            className={itemClass(tabKey === group.to)}
                        >
                            {group.label}
                        </button>
                    );
                }
                const containsActive = group.children.some((leaf) => leaf.to === tabKey);
                return (
                    <Dropdown
                        key={group.label}
                        trigger={["hover", "click"]}
                        placement="bottomLeft"
                        menu={{
                            selectable: true,
                            selectedKeys: containsActive ? [tabKey] : [],
                            items: group.children.map((leaf) => ({ key: leaf.to, label: leaf.label })),
                            onClick: ({ key }) => go(String(key)),
                        }}
                    >
                        <button type="button" className={itemClass(containsActive)}>
                            {group.label}
                            <ChevronDownIcon className="text-[10px]" />
                        </button>
                    </Dropdown>
                );
            })}
        </>
    );
}

/* ------------------------------------------------------------------ */
/*  当前会计期间                                                       */
/* ------------------------------------------------------------------ */

function PeriodLabel() {
    const period = useDefaultAccountingPeriod();
    return (
        <span className="flex h-6 shrink-0 items-center gap-1.5 rounded-md border border-(--pk-border) px-2.5 text-[12px] whitespace-nowrap text-(--pk-text-2)">
            <CalendarIcon className="size-3.5" />
            <span className="hidden md:inline">会计期间</span>
            {period.year}年{period.month}月
            <Tooltip title="账套当前会计期间：尚未结账的最新期间。">
                <HelpCircleIcon className="cursor-help text-[11px]" />
            </Tooltip>
        </span>
    );
}

/* ------------------------------------------------------------------ */
/*  纳税信用等级（报税分类，税款所属期左侧）                              */
/* ------------------------------------------------------------------ */

/**
 * 顶栏只做一个紧凑标记：等级由管理员在「公司税务信息」里填写，缺值显示「未设置」。
 * 窄屏交给「公司税务信息」弹窗查看，所以与顶栏账套切换器同用 md 断点隐藏，不挤占分类菜单。
 */
function TaxCreditGradeBadge() {
    const grade = useCurrentAccountSet()?.taxCreditGrade;
    return (
        <Tooltip title="纳税信用等级由电子税务局评价，管理员可在「公司税务信息」中填写。">
            <span className="hidden h-6 shrink-0 cursor-help items-center gap-1 text-[12px] whitespace-nowrap text-(--pk-brand-text) md:flex">
                <span className="text-(--pk-text-2)">纳税信用等级</span>
                {grade ? `${grade}级` : "未设置"}
            </span>
        </Tooltip>
    );
}

/* ------------------------------------------------------------------ */
/*  税款所属期（报税分类）                                              */
/* ------------------------------------------------------------------ */

/**
 * 报税分类的顶栏控件：税款所属期由报税各页共用，公司税务信息对应原工作台的「详情」。
 * 文案与【会计期间】同一口径（标签 + YYYY年M月 + 提示），两个分类的顶栏才对齐。
 */
function TaxPeriodPicker() {
    const period = useTaxPeriod();
    const accountSetId = useCurrentAccountSetId() ?? "";
    const accountSet = useCurrentAccountSet();
    const [detailOpen, setDetailOpen] = useState(false);

    return (
        <>
            <span className="flex h-6 shrink-0 items-center gap-1.5 rounded-md border border-(--pk-border) px-2.5 text-[12px] whitespace-nowrap text-(--pk-text-2)">
                <CalendarIcon className="size-3.5" />
                <span className="hidden md:inline">税款所属期</span>
                <DatePicker
                    picker="month"
                    allowClear={false}
                    size="small"
                    variant="borderless"
                    className="w-[86px] [&_.ant-picker-input>input]:text-[12px]"
                    value={dayjs(period.startDate)}
                    format="YYYY年M月"
                    suffixIcon={null}
                    onChange={(value) => {
                        if (value) setTaxPeriod(accountSetId, makePeriod(value.year(), value.month() + 1));
                    }}
                />
                <Tooltip title="默认按税费种认定里主税种的申报期限推算：按月申报取上月，按季申报取上一季度末月。认定可在【税费种管理】更新，也可以在这里直接改月份。">
                    <HelpCircleIcon className="cursor-help text-[11px]" />
                </Tooltip>
            </span>
            <button
                type="button"
                onClick={() => setDetailOpen(true)}
                aria-label="公司税务信息"
                className="flex h-6 shrink-0 cursor-pointer items-center rounded-md border border-(--pk-border) px-1.5 text-[12px] whitespace-nowrap text-(--pk-text) hover:border-(--pk-brand-border) hover:text-(--pk-brand-text) md:px-2.5"
            >
                <span className="md:hidden">税务信息</span>
                <span className="hidden md:inline">公司税务信息</span>
            </button>
            <CompanyInfoModal
                open={detailOpen}
                accountSet={accountSet}
                onClose={() => setDetailOpen(false)}
            />
        </>
    );
}

/* ------------------------------------------------------------------ */
/*  用户                                                              */
/* ------------------------------------------------------------------ */

function UserMenu() {
    const { user, token, logout } = useAuth();
    const navigate = useNavigate();
    const accountSetId = useCurrentAccountSetId() ?? "";
    const [pwdOpen, setPwdOpen] = useState(false);
    const name = user?.displayName || user?.username || "";

    // 系统管理员：轮询待处理工单数，红点挂在头像与「平台管理」入口上（与后台外壳同口径）。
    const [pendingTickets, setPendingTickets] = useState(0);
    const tokenRef = useRef(token);
    tokenRef.current = token;
    useEffect(() => {
        if (!user?.isSystemAdmin) return;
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
    }, [user?.isSystemAdmin]);

    function handleLogout() {
        logout();
        // 主动退出登录回官网首页（GET / 由 nginx/Vite 直接返回静态稿 home.html）；
        // 用整页跳转而非客户端 navigate——退出后彻底离开 SPA，不会被 RequireAuth 再拦回 /login。
        // 会话过期（401）仍由 RequireAuth 带来源跳 /login，方便重新登录，与此不同。
        window.location.replace("/");
    }

    const items = [
        {
            key: "profile",
            icon: <UserIcon />,
            label: "个人中心",
            onClick: () => navigate(setPath(accountSetId, "/profile")),
        },
        {
            key: "password",
            icon: <KeyIcon />,
            label: "修改密码",
            onClick: () => setPwdOpen(true),
        },
        ...(user?.isSystemAdmin
            ? [
                  {
                      key: "admin",
                      icon: <UsergroupIcon />,
                      label:
                          pendingTickets > 0 ? (
                              <Badge count={pendingTickets} size="small" offset={[6, 0]}>
                                  平台管理
                              </Badge>
                          ) : (
                              "平台管理"
                          ),
                      onClick: () => navigate("/admin"),
                  },
              ]
            : []),
        { type: "divider" as const },
        { key: "logout", icon: <LogoutIcon />, label: "退出登录", onClick: handleLogout },
    ];

    return (
        <>
            <Dropdown
                trigger={["click"]}
                placement="bottomRight"
                menu={{ items }}
            >
                <button type="button" className="flex shrink-0 cursor-pointer items-center gap-2">
                    {user?.isSystemAdmin && pendingTickets > 0 ? (
                        <Badge count={pendingTickets} size="small" offset={[2, -2]}>
                            <span className="flex size-7 items-center justify-center rounded-full bg-(--pk-brand) text-[12px] font-medium text-white">
                                {name.slice(0, 1)}
                            </span>
                        </Badge>
                    ) : (
                        <span className="flex size-7 items-center justify-center rounded-full bg-(--pk-brand) text-[12px] font-medium text-white">
                            {name.slice(0, 1)}
                        </span>
                    )}
                    <span className="hidden text-[13px] text-(--pk-text) md:inline">{name}</span>
                </button>
            </Dropdown>
            <ChangePasswordModal open={pwdOpen} onClose={() => setPwdOpen(false)} />
        </>
    );
}

/* ------------------------------------------------------------------ */
/*  账套切换（侧栏底部）                                                */
/* ------------------------------------------------------------------ */

/**
 * 账套切换器：把选中的账套设为后端「当前账套」，刷新账套上下文（保证各页面「（当前）」标记不失真），
 * 并跳到该账套下的同一子页面。页面取数以路由第一段为准，因此即使设置当前失败也照常跳转，只弹错误提示。
 * collapsed 为侧栏图标栏形态，只留一个账套图标。
 */
const ADD_ACCOUNT_SET_KEY = "__add_account_set__";

export function AccountSetSwitcher({
    collapsed = false,
    variant = "sidebar",
}: {
    collapsed?: boolean;
    variant?: "sidebar" | "top";
}) {
    const accountSetId = useCurrentAccountSetId() ?? "";
    const location = useLocation();
    const navigate = useNavigate();
    const { token } = useAuth();
    const { accountSets, refresh } = useAccountSets();
    const { message } = App.useApp();
    const [busy, setBusy] = useState(false);

    if (accountSets.length === 0) return null;
    const current = accountSets.find((set) => set.id === accountSetId);

    async function choose(id: string) {
        if (!id || id === accountSetId || busy) return;
        setBusy(true);
        try {
            await new AccountSetsApi(apiConfig(token)).accountSetsIdCurrentPost({ id });
            // 切换成功后刷新上下文，各页面「（当前）」标记随之更新。
            refresh();
        } catch (err) {
            message.error(err instanceof Error ? err.message : "设为当前账套失败。");
            return;
        } finally {
            setBusy(false);
        }
        const base = setPath(accountSetId);
        const rest = location.pathname.startsWith(base) ? location.pathname.slice(base.length) : "";
        navigate(setPath(id, rest));
    }

    // 列表底部固定一条「添加账套」入口：跳到账套管理页并自动打开新增抽屉。
    function openCreate() {
        navigate(setPath(accountSetId, "/settings/account-sets"), { state: { create: true } });
    }

    const items: MenuProps["items"] = [
        ...accountSets.map((set) => ({
            key: set.id,
            label: (
                <span className="flex items-start justify-between gap-2">
                    <span className="min-w-0">
                        <span className="block truncate text-[13px]">{set.name}</span>
                        {set.companyName && set.companyName !== set.name && (
                            <span className="block truncate text-[11px] text-slate-400">{set.companyName}</span>
                        )}
                    </span>
                    {set.id === accountSetId && <CheckIcon className="shrink-0 text-(--pk-brand-text)" />}
                </span>
            ),
        })),
        { type: "divider" },
        {
            key: ADD_ACCOUNT_SET_KEY,
            label: (
                <span className="flex items-center gap-2 py-0.5">
                    <span className="flex size-6 shrink-0 items-center justify-center rounded-md bg-(--brand-soft) text-[14px] text-(--brand)">
                        <AddIcon />
                    </span>
                    <span className="flex min-w-0 flex-col leading-tight">
                        <span className="text-[13px] text-(--pk-brand-text)">添加账套</span>
                        <span className="truncate text-[11px] text-slate-400">新建一个账套开始记账</span>
                    </span>
                </span>
            ),
        },
    ];

    const menu = {
        style: { minWidth: 240 },
        selectable: false,
        items,
        onClick: ({ key }: { key: string }) => {
            if (key === ADD_ACCOUNT_SET_KEY) openCreate();
            else void choose(key);
        },
    };

    // 顶栏形态：logo 右侧的紧凑药丸，与其它顶栏控件同高；窄屏交给抽屉，这里隐藏。
    if (variant === "top") {
        return (
            <Dropdown trigger={["click"]} placement="bottomLeft" menu={menu}>
                <button
                    type="button"
                    disabled={busy}
                    aria-label="切换账套"
                    title={current?.companyName}
                    className="hidden h-8 max-w-[220px] shrink-0 cursor-pointer items-center gap-1.5 rounded-md bg-transparent px-2.5 text-[13px] text-(--pk-text) hover:bg-(--pk-gray-bg) disabled:cursor-wait disabled:opacity-60 md:flex"
                >
                    <LayersIcon className="size-3.5 shrink-0 text-(--pk-text-2)" />
                    <span className="min-w-0 flex-1 truncate">{current?.name ?? "选择账套"}</span>
                    <ChevronDownIcon className="shrink-0 text-[10px] text-(--pk-text-2)" />
                </button>
            </Dropdown>
        );
    }

    const switcher = (
        <button
            type="button"
            disabled={busy}
            aria-label="切换账套"
            title={collapsed ? undefined : current?.companyName}
            className={cn(
                "flex min-w-0 flex-1 cursor-pointer mx-1.5 text-left text-[12px] text-(--pk-text-2) hover:text-(--pk-brand-text) disabled:cursor-wait disabled:opacity-60",
                collapsed ? "items-center justify-center" : "items-center gap-1.5",
            )}
        >
            <Building1Icon className="size-3 shrink-0" />
            {!collapsed && <span className="min-w-0 flex-1 truncate">{current?.name ?? "选择账套"}</span>}
            {!collapsed && <ChevronDownIcon className="text-[9px]" />}
        </button>
    );

    return (
        <div
            className={cn(
                // 账套切换是侧栏页脚；「经典线框」风格下由 CSS 补回上边框，与上方菜单行分界。
                "pk-shell-foot flex shrink-0 items-center py-2",
                collapsed ? "gap-1 px-2" : "gap-1 px-3",
            )}
        >
            <Dropdown trigger={["click"]} placement={collapsed ? "top" : "topLeft"} menu={menu}>
                {/* 账套切换是脚注式控件：小字、无底色、无块状图标，和 46px 菜单行区分开。 */}
                {collapsed ? (
                    <Tooltip title={current?.name ?? "选择账套"} placement="right">
                        {switcher}
                    </Tooltip>
                ) : (
                    switcher
                )}
            </Dropdown>
        </div>
    );
}
