/**
 * 纳税信用等级同步。
 *
 * 等级由报税助手从电子税务局首页自动读取，用户不在账套里手工填写；
 * 读到的等级写回账套（TaxPortal 的专用同步接口，权限同税局取数 tax.edit），
 * 供报税分类顶栏与「公司税务信息」展示。
 */
import { probeExtension } from "./tax-extension";
import { readTaxCreditGradeViaPlugin } from "./plugin-bridge";

export const TAX_CREDIT_GRADES = ["A", "B", "M", "C", "D"] as const;

export function isTaxCreditGrade(value: unknown): value is string {
    return typeof value === "string" && /^[ABCDM]$/.test(value);
}

/** 保存插件读到的纳税信用等级；grade 传空串表示清除。 */
export async function saveTaxCreditGrade(accountSetId: string, token: string | null, grade: string): Promise<void> {
    const response = await fetch(`/api/TaxPortal/${encodeURIComponent(accountSetId)}/tax-credit-grade`, {
        method: "PUT",
        headers: {
            "Content-Type": "application/json",
            ...(token ? { Authorization: `Bearer ${token}` } : {}),
        },
        body: JSON.stringify({ taxCreditGrade: grade }),
    });
    if (response.ok) return;

    let message = `保存纳税信用等级失败（HTTP ${response.status}）。`;
    try {
        const body = (await response.json()) as { message?: unknown };
        if (typeof body?.message === "string" && body.message.trim()) message = body.message;
    } catch {
        // 非 JSON 错误响应时保留带状态码的兜底文案。
    }
    throw new Error(message);
}

/**
 * 通过报税助手从电子税务局首页同步纳税信用等级并写回账套。
 * 返回读到的等级；首页未展示等级时返回 null（不猜测、不清空已有值）。
 */
export async function syncTaxCreditGradeFromPlugin(
    accountSetId: string,
    token: string | null,
    taxpayerNumber?: string | null,
    options?: { silent?: boolean },
): Promise<string | null> {
    if (!accountSetId || !token) throw new Error("请先登录云财并选择账套。");
    const taxpayer = taxpayerNumber?.trim().toUpperCase() ?? "";
    if (!/^[0-9A-Z]{18}$/.test(taxpayer)) throw new Error("请先在当前账套维护 18 位纳税人识别号。");

    const plugin = await probeExtension();
    if (!plugin.ready) throw new Error("未检测到云财报税助手，请先安装或启用后重试。");

    const result = await readTaxCreditGradeViaPlugin(taxpayer, options);
    if (!result.taxCreditGrade) return null;
    if (result.taxpayerNumber !== taxpayer) {
        if (options?.silent) return null;
        throw new Error("电子税务局当前登录的纳税人与当前账套不一致，未更新纳税信用等级。");
    }
    await saveTaxCreditGrade(accountSetId, token, result.taxCreditGrade);
    return result.taxCreditGrade;
}
