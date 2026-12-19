/**
 * 科目层级路径工具：把扁平科目表拼成「上级名称-本级名称」，供各处科目选择器展示，
 * 让用户在选科目时一眼看清它挂在哪个上级下（如 应收账款-国内（人民币））。
 */

/** 构造路径所需的最小科目字段；AccountDto 等生成模型均可直接传入。 */
export interface AccountLike {
    id?: string | null
    code?: string | null
    name?: string | null
    parentId?: string | null
}

/**
 * 按 parentId 把扁平科目拼成「上级名称-本级名称」的层级名称（与主流代账软件一致，
 * 如 管理费用 / 办公费 → 管理费用-办公费）。只拼名称，编码在展示时单独取末级编码。
 */
export function buildAccountPaths(accounts: AccountLike[]): Map<string, string> {
    const byId = new Map(accounts.filter((a) => a.id).map((a) => [a.id as string, a]))
    const paths = new Map<string, string>()
    const build = (account: AccountLike, visiting: Set<string>): string => {
        const id = account.id ?? ""
        const cached = paths.get(id)
        if (cached) return cached
        const own = (account.name ?? "").trim()
        const parentId = account.parentId
        const parent = parentId && parentId !== id && !visiting.has(parentId) ? byId.get(parentId) : undefined
        const parentPath = parent ? build(parent, new Set([...visiting, id])) : ""
        // 科目名本身已含上级全名（导入数据常见「管理费用-办公费」）时不再叠加，避免重复。
        const path = parentPath && !own.startsWith(`${parentPath}-`) ? `${parentPath}-${own}` : own
        if (id) paths.set(id, path)
        return path
    }
    for (const account of accounts) {
        if (account.id) build(account, new Set())
    }
    return paths
}

/** 凭证里展示的科目文案：末级编码 + 层级名称，如 `5602004 管理费用-办公费`。 */
export function accountLabel(account: AccountLike, paths?: Map<string, string>): string {
    const name = (paths?.get(account.id ?? "") || account.name || "").trim()
    const code = (account.code ?? "").trim()
    return code ? `${code} ${name}`.trim() : name
}
