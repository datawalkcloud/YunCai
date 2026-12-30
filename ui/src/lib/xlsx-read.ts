import { unzipSync } from "fflate"

/**
 * 轻量 xlsx 读取：把上传的 .xlsx 首个工作表解析成字符串二维表，供导入场景复用。
 *
 * 只取单元格显示文本（sharedStrings / inlineStr / 数值原样），不做日期与数字格式化——
 * 导入模板均为文本列；纯数字编码（如 0001 被 Excel 存成 1）由调用方按编码规则补零。
 * 不支持旧版二进制 .xls 与加密工作簿，遇到时抛出用户可读的错误文案。
 * 解析基于字符串扫描（xlsx XML 由机器生成、结构固定），不依赖 DOMParser，可在 Node 中测试。
 */
export async function readXlsxRows(file: File): Promise<string[][]> {
    const bytes = new Uint8Array(await file.arrayBuffer())
    if (isOleCompoundFile(bytes)) {
        throw new Error("暂不支持旧版 .xls 格式，请在 Excel 中另存为 .xlsx 或 .csv 后再导入。")
    }

    let entries: Record<string, Uint8Array>
    try {
        entries = unzipSync(bytes)
    } catch {
        throw new Error("无法读取该 xlsx 文件，请确认文件未损坏、未加密。")
    }

    const decode = (name: string): string => {
        const data = entries[name]
        return data ? new TextDecoder("utf-8").decode(data) : ""
    }

    const shared = parseSharedStrings(decode("xl/sharedStrings.xml"))
    const sheetPath = resolveFirstSheetPath(decode("xl/workbook.xml"), decode("xl/_rels/workbook.xml.rels"), entries)
    const sheetXml = decode(sheetPath)
    if (!sheetXml) throw new Error("xlsx 文件中没有找到工作表内容。")

    const rows: string[][] = []
    for (const rowInner of matchAllTags(sheetXml, "row")) {
        const cells: string[] = []
        for (const cell of matchAllTags(rowInner, "c", true)) {
            const attrs = cell.tag
            const ref = attrOf(attrs, "r")
            const col = ref ? columnIndex(ref) : cells.length
            if (col < 0) continue
            const type = attrOf(attrs, "t")
            let value = ""
            if (type === "s") {
                const index = Number(matchFirstTag(cell.body, "v").trim())
                value = Number.isInteger(index) ? (shared[index] ?? "") : ""
            } else if (type === "inlineStr") {
                value = matchAllTags(cell.body, "t").map(decodeEntities).join("")
            } else {
                value = decodeEntities(matchFirstTag(cell.body, "v"))
            }
            while (cells.length < col) cells.push("")
            cells[col] = value
        }
        rows.push(cells)
    }
    return rows.filter((row) => row.some((cell) => (cell ?? "").trim() !== ""))
}

/** 共享字符串表：每个 <si> 可能含多个 <t>（富文本），按顺序拼接。 */
function parseSharedStrings(xml: string): string[] {
    if (!xml) return []
    return matchAllTags(xml, "si").map((si) => matchAllTags(si, "t").map(decodeEntities).join(""))
}

/** 定位第一个工作表的 zip 条目路径；解析失败时回退 sheet1.xml。 */
function resolveFirstSheetPath(workbookXml: string, relsXml: string, entries: Record<string, Uint8Array>): string {
    const firstSheet = workbookXml.match(/<sheet\b[^>]*>/)?.[0] ?? ""
    const rid = attrOf(firstSheet, "r:id") || attrOf(firstSheet, "id")
    if (rid) {
        for (const rel of matchAllTags(relsXml, "Relationship", true)) {
            if (attrOf(rel.tag, "Id") !== rid) continue
            const target = attrOf(rel.tag, "Target").replace(/^\/+/, "")
            const path = target.startsWith("xl/") ? target : `xl/${target}`
            if (entries[path]) return path
        }
    }
    return "xl/worksheets/sheet1.xml"
}

/** 收集 `<name ...>body</name>` 的 body；selfClosing=true 时返回开标签与 body（自闭合 body 为空）。 */
function matchAllTags(xml: string, name: string): string[]
function matchAllTags(xml: string, name: string, withTag: true): Array<{ tag: string; body: string }>
function matchAllTags(
    xml: string,
    name: string,
    withTag?: true,
): Array<string | { tag: string; body: string }> {
    const out: Array<string | { tag: string; body: string }> = []
    // 属性串允许引号内出现 >，开标签以最后一个 > 结束；属性串以 / 结尾即自闭合。
    const openRe = new RegExp(`<${name}\\b((?:[^>"']|"[^"]*"|'[^']*')*)>`, "g")
    let m: RegExpExecArray | null
    while ((m = openRe.exec(xml))) {
        const attrs = m[1]
        if (attrs.endsWith("/")) {
            out.push(withTag ? { tag: attrs.slice(0, -1), body: "" } : "")
            continue
        }
        const closeIdx = xml.indexOf(`</${name}>`, openRe.lastIndex)
        if (closeIdx === -1) break
        const body = xml.slice(openRe.lastIndex, closeIdx)
        openRe.lastIndex = closeIdx + name.length + 3
        out.push(withTag ? { tag: attrs, body } : body)
    }
    return out
}

/** 取第一个 `<name>` 的文本内容（无则空串）。 */
function matchFirstTag(xml: string, name: string): string {
    return matchAllTags(xml, name)[0] ?? ""
}

/** 从开标签属性串里取属性值，如 attrOf(' r="A1" t="s"', "r") → "A1"。 */
function attrOf(tagAttrs: string, attr: string): string {
    const m = tagAttrs.match(new RegExp(`(?:^|\\s)${attr.replace(/[.*+?^${}()|[\]\\]/g, "\\$&")}="([^"]*)"`))
    return m ? m[1] : ""
}

/** XML 实体还原（含数字引用）。单次替换避免 &amp;lt; 二次解码。 */
function decodeEntities(text: string): string {
    if (!text.includes("&")) return text
    return text.replace(/&(amp|lt|gt|quot|apos|#\d+|#x[0-9a-fA-F]+);/g, (_whole, entity: string) => {
        switch (entity) {
            case "amp":
                return "&"
            case "lt":
                return "<"
            case "gt":
                return ">"
            case "quot":
                return '"'
            case "apos":
                return "'"
            default:
                return String.fromCodePoint(
                    entity[1] === "x" || entity[1] === "X"
                        ? Number.parseInt(entity.slice(2), 16)
                        : Number.parseInt(entity.slice(1), 10),
                )
        }
    })
}

/** "AB12" → 列下标 27；无列字母返回 -1。 */
function columnIndex(ref: string): number {
    let index = 0
    let seen = false
    for (const ch of ref) {
        if (ch >= "A" && ch <= "Z") {
            index = index * 26 + (ch.charCodeAt(0) - 64)
            seen = true
        } else if (ch >= "a" && ch <= "z") {
            index = index * 26 + (ch.charCodeAt(0) - 96)
            seen = true
        } else {
            break
        }
    }
    return seen ? index - 1 : -1
}

/** OLE2 复合文件头（D0 CF 11 E0 A1 B1 1A E1）＝旧版 .xls 二进制格式。 */
function isOleCompoundFile(bytes: Uint8Array): boolean {
    if (bytes.length < 8) return false
    const magic = [0xd0, 0xcf, 0x11, 0xe0, 0xa1, 0xb1, 0x1a, 0xe1]
    return magic.every((b, i) => bytes[i] === b)
}
