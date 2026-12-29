import type { ReactNode } from "react";
import { ErrorCircleFilledIcon } from "tdesign-icons-react";

/** 报税各页统一的黄色温馨提示条，固定在筛选与操作区同一行。 */
export function TaxTip({ children }: { children: ReactNode }) {
    return (
        <div className="flex min-w-[260px] flex-1 items-start gap-2 rounded-md border border-(--warn-border) bg-(--warn-bg) px-3 py-2 text-[13px] leading-[22px] text-(--warn-text)">
            <ErrorCircleFilledIcon className="mt-[4px] shrink-0 text-[14px] text-(--warn-icon)" />
            <div className="min-w-0">{children}</div>
        </div>
    );
}
