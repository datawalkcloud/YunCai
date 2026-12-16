import { useEffect, type ReactNode } from "react";
import { useLocation } from "react-router";

import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext";
import { findCategoryOf, ROUTE_TITLES } from "@/components/layout/dashboard/menu-model";
import { tabKeyOf, useKeepAliveActive } from "@/components/layout/dashboard/route-tabs-context";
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
                // 尺寸与控制台对齐：标题行 32px，上留白 10px；无页签时下留白 12px，
                // 有页签时不留下留白，由 42px 的页签行直接压在带子下沿（页签样式见 parking.css）。
                // 不再画 border-b：白色带子落在灰色内容底上已自成分界，与顶栏/页签条不再叠出重复横线。
                "page-title-band -mx-4 -mt-4 mb-4 bg-(--pk-surface) pt-2.5 md:-mx-5 md:-mt-5",
                tabs ? "pb-0" : "pb-3",
                className,
            )}
        >
            <div className="flex h-8 flex-wrap items-center justify-between gap-3 px-5">
                <h1 className="truncate text-[16px] leading-6 font-semibold tracking-tight text-(--pk-text)">{title}</h1>
                {actions && <div className="flex flex-wrap items-center gap-2">{actions}</div>}
            </div>
            {tabs}
        </div>
    );
}