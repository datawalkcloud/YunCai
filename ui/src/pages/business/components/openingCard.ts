/** 期初卡片草稿的数据形状与只读试算口径（列表与编辑抽屉共用）。 */

/** 卡片费用分摊行：按百分比拆分借方科目，合计需为 100。 */
export type OpeningAllocationDraft = {
    debitAccountId: string; percent: number; deptId: string | null; projectId: string | null;
};

export type OpeningCardDraft = {
    code: string; name: string; categoryId: string; startDate: string; originValue: number;
    accumulated: number; impairment: number;
    /** 当年已提：null 表示未填（待补），0 表示明确无计提，两者语义不同。 */
    ytdCharge: number | null;
    usedMonths: number;
    totalMonths: number | null; residualRate: number | null; method: number; debitAccountId: string | null;
    usedQty: number; totalQty: number | null; allocations: OpeningAllocationDraft[];
    location?: string | null; manager?: string | null; occupant?: string | null;
    model?: string | null; acquisitionMethod?: number | null; vendorAssistItemId?: string | null; remark?: string | null;
    deptId?: string | null; projectId?: string | null; sourceRef?: string | null; excelRow?: number;
};

export const emptyOpeningCard = (): OpeningCardDraft => ({
    code: "", name: "", categoryId: "", startDate: "", originValue: 0, accumulated: 0,
    impairment: 0, ytdCharge: null, usedMonths: 0, totalMonths: null, residualRate: null,
    method: 1, debitAccountId: null, usedQty: 0, totalQty: null, allocations: [],
});

export const OPENING_METHODS: Array<{ value: number; label: string }> = [
    { value: 1, label: "平均年限法" },
    { value: 2, label: "工作量法" },
    { value: 3, label: "双倍余额递减法" },
    { value: 4, label: "年数总和法" },
];

/** 增加方式选项：与日常新增资产卡片保持一致。 */
export const OPENING_ACQUISITION_METHODS: Array<{ value: number; label: string }> = [
    { value: 1, label: "购入" },
    { value: 2, label: "自行建造" },
    { value: 3, label: "投资者投入" },
    { value: 4, label: "接受捐赠" },
    { value: 5, label: "其他" },
];

/** 残值、剩余可提额、剩余月数、首月试算（只读预览，不落库）。 */
export function calcOpeningCard(card: OpeningCardDraft) {
    const origin = Number(card.originValue) || 0;
    const accum = Number(card.accumulated) || 0;
    const impair = Number(card.impairment) || 0;
    const rate = card.residualRate ?? 0;
    const residual = Math.round((origin * rate / 100) * 100) / 100;
    const remainingBase = Math.max(0, origin - accum - impair - residual);
    const total = card.totalMonths ?? 0;
    const used = Number(card.usedMonths) || 0;
    const remainingMonths = Math.max(0, total - used);
    const firstMonth = total > 0 && used < total && remainingMonths > 0
        ? Math.min(Math.round((remainingBase / remainingMonths) * 100) / 100, remainingBase)
        : 0;
    return { residual, remainingBase, remainingMonths, firstMonth };
}
