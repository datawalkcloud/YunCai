import { createContext, useContext } from "react";

/**
 * 页面是否自带「白头条带」（PageHeader）。
 *
 * 壳层默认会渲染一条标题（PageHeading）；页面用 PageHeader 自己出「标题 + 页签」时，
 * 通过这里把壳层那条让出来，避免出现两遍标题。keep-alive 的页面共用同一 context，
 * 因此只有当前激活页声明占用，切走后自动归还。
 */
export const PageHeaderOwnershipContext = createContext<{ setOwned: (owned: boolean) => void }>({
    setOwned: () => {},
});

export function usePageHeaderOwnership() {
    return useContext(PageHeaderOwnershipContext);
}