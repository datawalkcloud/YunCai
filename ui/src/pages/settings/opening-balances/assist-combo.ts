export interface AssistRefLocal {
    type: number
    itemId: string
}

/** 与后端 OpeningAssistCombo.Normalize 保持同一组合键格式。 */
export function comboFromAssists(assists: AssistRefLocal[]): string {
    return assists
        .filter((a) => a.itemId)
        .sort((x, y) => x.type - y.type || x.itemId.localeCompare(y.itemId))
        .map((a) => `${a.type}:${a.itemId.replace(/-/g, "").toLowerCase()}`)
        .join(";")
}
