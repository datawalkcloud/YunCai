import { useEffect, type ReactNode } from "react";
import { useLocation } from "react-router";
import { ChevronRightIcon } from "tdesign-icons-react";

import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext";
import { findCategoryOf, ROUTE_TITLES } from "@/components/layout/dashboard/menu-model";
import { tabKeyOf, useKeepAliveActive } from "@/components/layout/dashboard/route-tabs-context";
import { useTheme } from "@/components/theme/theme-provider";
import { cn } from "@/lib/utils";
import { usePageHeaderOwnership } from "./page-header-ownership";

/**
 * 页面头条带：白底、通栏，标题与页内页签同处一条带子里，带子下面才是灰色内容区。
 *
 * 页面只补自己的页签（tabs）与右上操作（actions），面包屑与标题按当前路由自动出；
 * 用过这个组件的页面会把壳层默认标题让出来（见 PageHeaderOwnershipContext）。
 */
export function PageHeader({
    tabs,
    actions,
    className,
}: {
    /** 页内子页签，紧贴标题下方、与带子下边缘重合（如「销项发票 / 商品明细」）。 */
    tabs?: ReactNode;
    /** 标题右侧的操作区（控制台里放区域选择、AI 助手这类全局控件）。 */
    actions?: ReactNode;
    className?: string;
}) {
    const location = useLocation();
    const accountSetId = useCurrentAccountSetId() ?? "";
    const tabKey = tabKeyOf(location.pathname, accountSetId);
    const category = findCategoryOf(tabKey).label;
    const title = ROUTE_TITLES[tabKey] ?? category;
    const { showBreadcrumb } = useTheme();

    const active = useKeepAliveActive();
    const { setOwned } = usePageHeaderOwnership();
    useEffect(() => {
        if (!active) return;
        setOwned(true);
        return () => setOwned(false);
    }, [active, setOwned]);

    return (
        <div
            className={cn(
                // 抵消内容区留白，让带子通栏贴住内容区左右与上沿；下面留出灰底间隙。
                "-mx-4 -mt-4 mb-4 border-b border-(--pk-border) bg-(--pk-surface) md:-mx-5 md:-mt-5",
                className,
            )}
        >
            <div className="flex flex-wrap items-end justify-between gap-3 px-5 pt-4 pb-3">
                <div className="min-w-0">
                    {showBreadcrumb && (
                        <div className="mb-1 flex items-center gap-1.5 text-[12px] text-(--pk-text-2)">
                            <span>{category}</span>
                            <ChevronRightIcon className="size-3 opacity-60" />
                            <span>{title}</span>
                        </div>
                    )}
                    <h1 className="truncate text-[20px] leading-7 font-semibold tracking-tight text-(--pk-text)">
                        {title}
                    </h1>
                </div>
                {actions && <div className="flex flex-wrap items-center gap-2">{actions}</div>}
            </div>
            {tabs}
        </div>
    );
}