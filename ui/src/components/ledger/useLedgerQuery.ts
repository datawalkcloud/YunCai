import { useCallback, useEffect, useMemo, useRef, useState } from "react"

import type { LedgerMetaDto } from "@/apis-gen"
import { useDefaultAccountingPeriod } from "@/accountSets/useCurrentAccountSet"
import { apiErrorMessage } from "@/lib/api-client"
import type { LedgerConditions } from "./types"

/** 未指定期间的账页默认查账套当前会计期间（而非自然当月）；下钻带过来的区间原样保留。 */
function withDefaultPeriod(
    initial?: LedgerConditions,
    base?: { startDate: string; endDate: string },
): LedgerConditions {
    return {
        ...initial,
        startDate: initial?.startDate || base?.startDate,
        endDate: initial?.endDate || base?.endDate,
    }
}

/** 所有账页返回体都带 meta，据此约束泛型。 */
export interface LedgerResponse {
    meta: LedgerMetaDto
}

export interface UseLedgerQueryArgs<T extends LedgerResponse> {
    accountSetId: string
    token?: string | null
    /** 进入页面时的条件（含总账下钻带过来的科目区间）。 */
    initial?: LedgerConditions
    /** 账页把条件翻译成具体接口调用。 */
    fetch: (args: {
        accountSetId: string
        conditions: LedgerConditions
        token?: string | null
    }) => Promise<T>
    /** 后端未给出 message 时的兜底文案。 */
    fallbackError?: string
    /**
     * 已提交条件是否足以发起请求；为假时跳过请求并清空数据。
     * 用于「不选就报错」的账页（核算项目账页必须先选辅助核算类别）。
     */
    canQuery?: (conditions: LedgerConditions) => boolean
}

export interface LedgerQueryState<T> {
    /** 面板编辑中的条件。 */
    conditions: LedgerConditions
    /** 已提交、即当前表体数据对应的条件（导出沿用同一口径）。 */
    committed: LedgerConditions
    /** 局部更新条件；immediate 为真时同时提交并立即重查。 */
    patch: (next: Partial<LedgerConditions>, immediate?: boolean) => void
    /** 立即应用单独的显示设置，保留其余筛选草稿。 */
    patchCommitted: (next: Partial<LedgerConditions>) => void
    /** 把面板条件提交给后端。 */
    query: () => void
    /** 丢弃未提交的编辑，回到已提交条件（不重查）。 */
    cancel: () => void
    /** 回到进入页面时的条件并重查。 */
    reset: () => void
    /** 用当前已提交的条件重查。 */
    reload: () => void
    data: T | null
    meta: LedgerMetaDto | null
    loading: boolean
    error: string | null
}

/**
 * 账页共用的查询状态与取数样板：维护「草稿条件 / 已提交条件」两段状态，
 * 进入页面时未指定期间一律默认当月，并统一处理 loading / error。
 */
export function useLedgerQuery<T extends LedgerResponse>({
    accountSetId,
    token,
    initial,
    fetch,
    fallbackError = "加载账页数据失败，请重试。",
    canQuery,
}: UseLedgerQueryArgs<T>): LedgerQueryState<T> {
    // 默认期间取账套当前会计期间（随结账进度推进）；账套信息是异步加载的，
    // 就绪前先用自然当月兜底，就绪后由下方跟随效果自动修正并重查。
    const basePeriod = useDefaultAccountingPeriod()
    const baseRange = useMemo(
        () => ({ startDate: basePeriod.startDate, endDate: basePeriod.endDate }),
        [basePeriod.startDate, basePeriod.endDate],
    )
    const baseRangeRef = useRef(baseRange)
    baseRangeRef.current = baseRange
    // 下钻带来的区间不参与默认跟随；用户手动改过期间后也不再覆盖（切账套视为重新进入）。
    const seedOwnsRange = useRef(Boolean(initial?.startDate || initial?.endDate))
    const userTouchedRange = useRef(false)
    // hook 代填的默认区间快照，用于区分「期间还是默认值」与「用户已改」。
    const appliedRangeRef = useRef<{ startDate?: string; endDate?: string } | null>(
        seedOwnsRange.current ? null : baseRange,
    )
    const prevSetIdRef = useRef(accountSetId)

    const [draft, setDraft] = useState<LedgerConditions>(() => withDefaultPeriod(initial, baseRange))
    const [committed, setCommitted] = useState<LedgerConditions>(() => withDefaultPeriod(initial, baseRange))
    const [data, setData] = useState<T | null>(null)
    const [meta, setMeta] = useState<LedgerMetaDto | null>(null)
    const [loading, setLoading] = useState(false)
    const [error, setError] = useState<string | null>(null)

    // fetch 由账页内联传入，每次渲染都是新函数；放进 ref 避免它触发重查。
    const fetchRef = useRef(fetch)
    fetchRef.current = fetch
    // canQuery 同样是内联闭包，用 ref 持有最新值，不参与依赖数组。
    const canQueryRef = useRef(canQuery)
    canQueryRef.current = canQuery
    const draftRef = useRef(draft)
    draftRef.current = draft

    const run = useCallback(() => setCommitted({ ...draftRef.current }), [])

    const cancel = useCallback(() => {
        draftRef.current = { ...committed }
        setDraft({ ...committed })
    }, [committed])

    const patch = useCallback(
        (next: Partial<LedgerConditions>, immediate = false) => {
            if (next.startDate !== undefined || next.endDate !== undefined) {
                userTouchedRange.current = true
            }
            const merged = { ...draftRef.current, ...next }
            draftRef.current = merged
            setDraft(merged)
            if (immediate) setCommitted(merged)
        },
        [],
    )

    const reset = useCallback(() => {
        // 重置回到「进入页面时的条件 + 当前账套默认期间」。
        const seed = withDefaultPeriod(initial, baseRangeRef.current)
        draftRef.current = seed
        setDraft(seed)
        setCommitted(seed)
    }, [])

    const patchCommitted = useCallback((next: Partial<LedgerConditions>) => {
        const merged = { ...draftRef.current, ...next }
        draftRef.current = merged
        setDraft(merged)
        setCommitted((current) => ({ ...current, ...next }))
    }, [])

    // 账套当前会计期间就绪或切换账套后：期间仍是代填的默认值时跟随更新并重查；
    // 用户手动改过期间则不再覆盖。seedOwnsRange 的账页（下钻带来的区间）不参与。
    useEffect(() => {
        if (!accountSetId || seedOwnsRange.current) return
        if (prevSetIdRef.current !== accountSetId) {
            prevSetIdRef.current = accountSetId
            userTouchedRange.current = false
        }
        if (userTouchedRange.current) return
        const applied = appliedRangeRef.current
        if (applied && applied.startDate === baseRange.startDate && applied.endDate === baseRange.endDate) return
        appliedRangeRef.current = baseRange
        const merged = { ...draftRef.current, startDate: baseRange.startDate, endDate: baseRange.endDate }
        draftRef.current = merged
        setDraft(merged)
        setCommitted(merged)
    }, [accountSetId, baseRange])

    useEffect(() => {
        if (!accountSetId) {
            setData(null)
            setMeta(null)
            return
        }
        let cancelled = false
        if (canQueryRef.current && !canQueryRef.current(committed)) {
            setData(null)
            setMeta(null)
            setLoading(false)
            setError(null)
            return
        }
        setLoading(true)
        setError(null)
        fetchRef
            .current({ accountSetId, conditions: committed, token })
            .then((res) => {
                if (cancelled) return
                setData(res)
                setMeta(res.meta)
            })
            .catch(async (err) => {
                if (cancelled) return
                setData(null)
                setMeta(null)
                const message = await apiErrorMessage(err, fallbackError)
                if (!cancelled) setError(message)
            })
            .finally(() => {
                if (!cancelled) setLoading(false)
            })
        return () => {
            cancelled = true
        }
    }, [accountSetId, token, committed, fallbackError])

    return { conditions: draft, committed, patch, patchCommitted, query: run, cancel, reset, reload: run, data, meta, loading, error }
}
