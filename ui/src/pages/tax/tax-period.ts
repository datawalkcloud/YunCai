/**
 * 税款所属期：报税各页共用的当前所属期，与记账期间相互独立。
 *
 * 默认按税费种认定里主税种的申报期限推算（顶栏选择器可改），改过一次就一直沿用，
 * 页面之间跳转、刷新前都在同一份内存值上取数，避免每页各自推算出不同月份。
 */
import { useSyncExternalStore } from "react";
import { useCurrentAccountSetId } from "@/accountSets/AccountSetsContext";

import { makePeriod, type AccountingPeriod } from "@/accountSets/useCurrentAccountSet";
import { defaultFilingPeriod } from "@/lib/tax-format";
import { getCachedTaxKinds, subscribeTaxKinds, type TaxKindRow } from "@/lib/tax-portal";

const chosen = new Map<string, AccountingPeriod>();
const defaults = new Map<string, { kinds: readonly TaxKindRow[]; period: AccountingPeriod }>();
const listeners = new Set<() => void>();

function currentPeriod(accountSetId: string): AccountingPeriod {
    const selection = chosen.get(accountSetId);
    if (selection) return selection;
    const kinds = getCachedTaxKinds(accountSetId);
    const cached = defaults.get(accountSetId);
    if (cached?.kinds === kinds) return cached.period;
    const { year, month } = defaultFilingPeriod(kinds);
    const period = makePeriod(year, month);
    defaults.set(accountSetId, { kinds, period });
    return period;
}

/** 顶栏选择器改所属期，报税各页同时收到新值。 */
export function setTaxPeriod(accountSetId: string, period: AccountingPeriod): void {
    chosen.set(accountSetId, period);
    for (const notify of listeners) notify();
}

export function useTaxPeriod(): AccountingPeriod {
    const accountSetId = useCurrentAccountSetId() ?? "";
    return useSyncExternalStore(subscribe, () => currentPeriod(accountSetId));
}

function subscribe(listener: () => void): () => void {
    listeners.add(listener);
    const unsubscribeTaxKinds = subscribeTaxKinds(listener);
    return () => {
        listeners.delete(listener);
        unsubscribeTaxKinds();
    };
}
