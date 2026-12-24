import { useEffect, useState } from "react"
import { LedgersApi } from "@/apis-gen"
import { apiConfig } from "@/lib/api-client"

/** 同一类型和档案仅计一次，选择顺序不影响请求。 */
export function selectedAssistCombo(assists: Record<number, string[]>): string {
    const refs = Object.entries(assists).flatMap(([type, ids]) => ids
        .filter(Boolean)
        .map((id) => `${type}:${id.replaceAll("-", "").toLowerCase()}`))
    return [...new Set(refs)].sort().join(";")
}

type BalanceResult = number | "error"

export function useVoucherAssistBalances({ accountSetId, token, endDate, revision, keys, active }: {
    accountSetId: string
    token: string | null
    endDate: string
    revision: number
    keys: readonly string[]
    active: boolean
}): ReadonlyMap<string, BalanceResult> {
    const signature = [...new Set(keys.filter(Boolean))].sort().join("|")
    const scope = `${accountSetId}/${endDate}/${revision}/${signature}`
    const [results, setResults] = useState<{ scope: string; values: ReadonlyMap<string, BalanceResult> }>()

    useEffect(() => {
        if (!accountSetId || !token || !signature || !active) return
        const controller = new AbortController()
        const api = new LedgersApi(apiConfig(token))
        const store = (key: string, net: BalanceResult) => {
            if (controller.signal.aborted) return
            setResults((previous) => {
                const values = new Map(previous?.scope === scope ? previous.values : undefined)
                values.set(key, net)
                return { scope, values }
            })
        }
        for (const key of signature.split("|")) {
            const [accountId, comboKey] = key.split("/")
            void api.accountsetsAccountSetIdLedgersVoucherAssistBalanceGet({
                accountSetId, accountId, comboKey, endDate: new Date(endDate),
            }, { signal: controller.signal }).then(
                (result) => store(key, result.net ?? "error"),
                () => store(key, "error"),
            )
        }
        return () => controller.abort()
    }, [accountSetId, token, endDate, active, signature, scope])

    return results?.scope === scope ? results.values : new Map()
}
