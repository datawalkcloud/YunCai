/**
 * 发票识别统一入口：按内容魔数嗅探格式，再分发到对应解析器。
 *
 * 与各格式解析器的调用契约：
 *   parseXml(xmlText: string, sourceFile: string): InvoiceDraft
 *   parseOfd(buffer: ArrayBuffer, sourceFile: string): Promise<InvoiceDraft>
 *   parsePdf(buffer: ArrayBuffer, sourceFile: string): Promise<InvoiceDraft>
 * 本文件负责把 XML 字节解码成文本再交给 parseXml。解析器负责填充草稿字段
 * 并附带自身的 issues；对"整个文件不可识别 / 解压失败 / 超资源"这类
 * 无法归属到某张票的失败，由本文件兜底生成占位草稿。
 *
 * 与 ./zip 存在模块环引用（zip.ts 用 detectFormatBytes 嗅探条目格式），
 * 双方导出均为运行期才调用的函数声明，ESM 循环绑定安全。
 */
import type { DraftIssue, InvoiceDraft } from "../types";
import { LIMITS } from "../limits";
import { parseXml } from "./xml";
import { parseOfd } from "./ofd";
import { parsePdf } from "./pdf";
import { parseZip, containsOfdRoot, ZipParseError, type ZipEntry } from "./zip";

/** 内容嗅探得到的文件格式。 */
export type DetectedFormat = "pdf" | "zip" | "ofd" | "xml" | "image" | "unknown";

/**
 * InvoiceDraft.format 只有 xml/ofd/pdf 三个槽位；整体文件级失败（不支持的格式、
 * 空压缩包、超资源）产生的占位草稿没有真实格式，用该占位值标记，UI 侧按
 * issues 呈现、禁止直接提交。
 */
const FALLBACK_FORMAT = "unknown" as unknown as InvoiceDraft["format"];

// ─── 批次资源预算 ─────────────────────────────────────────────────────────

/** 超预算时抛出，携带可直接落入草稿的 issue。 */
export class BatchBudgetError extends Error {
  readonly issue: DraftIssue;

  constructor(message: string) {
    super(message);
    this.name = "BatchBudgetError";
    this.issue = { code: "RESOURCE_EXCEEDED", message };
  }
}

/**
 * 一次批量识别共享的预算：跨所有文件统计文件数、解压条目数与总字节，
 * 对齐 LIMITS（maxFilesPerBatch / maxZipEntries / maxSingleFileSize /
 * maxBatchTotalSize）。调用方在同一批次内复用同一个实例。
 */
export class BatchBudget {
  private fileCount = 0;
  private zipEntryCount = 0;
  private totalBytes = 0;

  get files(): number {
    return this.fileCount;
  }

  get entries(): number {
    return this.zipEntryCount;
  }

  get bytes(): number {
    return this.totalBytes;
  }

  /** 认领一个待解析文件；超限抛 BatchBudgetError，不落账。 */
  addFile(name: string, size: number): void {
    if (this.fileCount + 1 > LIMITS.maxFilesPerBatch) {
      throw new BatchBudgetError(
        `单批次文件数超过上限 ${LIMITS.maxFilesPerBatch}，请分批上传`,
      );
    }
    if (size > LIMITS.maxSingleFileSize) {
      throw new BatchBudgetError(
        `文件 "${name}" 大小 ${toMb(size)}MB 超过单文件上限 ${toMb(LIMITS.maxSingleFileSize)}MB`,
      );
    }
    if (this.totalBytes + size > LIMITS.maxBatchTotalSize) {
      throw new BatchBudgetError(
        `批次总大小超过上限 ${toMb(LIMITS.maxBatchTotalSize)}MB，请分批上传`,
      );
    }
    this.fileCount += 1;
    this.totalBytes += size;
  }

  /** 认领一批 ZIP 解压条目；批次内所有压缩包的条目合计受 maxZipEntries 约束。 */
  addZipEntries(sourceFile: string, count: number): void {
    if (this.zipEntryCount + count > LIMITS.maxZipEntries) {
      throw new BatchBudgetError(
        `批次内压缩包条目总数超过上限 ${LIMITS.maxZipEntries}（来自 "${sourceFile}" 的 ${count} 个条目）`,
      );
    }
    this.zipEntryCount += count;
  }

  snapshot(): { files: number; entries: number; bytes: number } {
    return {
      files: this.fileCount,
      entries: this.zipEntryCount,
      bytes: this.totalBytes,
    };
  }
}

// ─── 格式嗅探 ─────────────────────────────────────────────────────────────

/** 按内容（而非扩展名）判定格式。PDF 与 ZIP 用魔数；OFD 是 ZIP 容器，需查根目录 OFD.xml。 */
export function detectFormat(buffer: ArrayBuffer): DetectedFormat {
  return detectFormatBytes(new Uint8Array(buffer));
}

/** Uint8Array 入口，供 zip.ts 对解压出的条目复用同一套判定。 */
export function detectFormatBytes(bytes: Uint8Array): DetectedFormat {
  if (bytes.length >= 4) {
    // %PDF
    if (bytes[0] === 0x25 && bytes[1] === 0x50 && bytes[2] === 0x44 && bytes[3] === 0x46) {
      return "pdf";
    }
    // PK\x03\x04 —— ZIP 或 OFD（OFD 也是 ZIP 容器，按根目录 OFD.xml 区分）
    if (bytes[0] === 0x50 && bytes[1] === 0x4b && bytes[2] === 0x03 && bytes[3] === 0x04) {
      return containsOfdRoot(bytes) ? "ofd" : "zip";
    }
  }
  // JPEG：FF D8 FF
  if (bytes.length >= 3 && bytes[0] === 0xff && bytes[1] === 0xd8 && bytes[2] === 0xff) {
    return "image";
  }
  // PNG：89 50 4E 47
  if (bytes.length >= 4 && bytes[0] === 0x89 && bytes[1] === 0x50 && bytes[2] === 0x4e && bytes[3] === 0x47) {
    return "image";
  }
  if (looksLikeXml(bytes)) return "xml";
  return "unknown";
}

/** 已知的发票 XML 根元素（小写、去命名空间前缀后比较）。 */
const INVOICE_XML_ROOTS = new Set([
  "einvoice",
  "invoice",
  "invoices",
  "invoicedata",
  "einvoiceinfo",
  "invoicecollection",
  "datapackage",
  "response",
  "发票",
  "数电发票",
  "增值税电子发票",
]);

/** 起始标签里出现这些子串也认定为发票 XML（各省平台命名空间不一）。 */
const INVOICE_XMLNS_MARKERS = ["chinatax", "ofdspec", "einvoice", "invoice", "发票"];

/**
 * XML 判定：剥 BOM/空白后以 "<" 开头，且满足其一 ——
 * 带 <?xml 声明，或根元素 / xmlns 命中已知发票特征。
 * 只检查开头一小段，避免为嗅探解码整个文件。
 */
function looksLikeXml(bytes: Uint8Array): boolean {
  const head = decodeXmlProlog(bytes);
  if (head === null) return false;
  const s = head.text.trimStart();
  if (s.startsWith("<?xml")) return true;
  if (!s.startsWith("<")) return false;

  // 取起始标签整体（含属性里的 xmlns），最多 4096 字符足够覆盖命名空间声明
  const tagEnd = s.indexOf(">", 1);
  const openTag = tagEnd > 0 ? s.slice(0, tagEnd) : s.slice(0, 4096);
  const lower = openTag.toLowerCase();

  const rootMatch = /^<([\p{L}\p{N}_][\p{L}\p{N}_.:\-]*)/u.exec(s);
  if (rootMatch) {
    const localName = rootMatch[1].split(":").pop() ?? rootMatch[1];
    if (INVOICE_XML_ROOTS.has(localName.toLowerCase())) return true;
  }
  return INVOICE_XMLNS_MARKERS.some((m) => lower.includes(m));
}

const XML_SNIFF_BYTES = 4096;

/** 解码文件头部若干字节供嗅探；按 BOM 选择 UTF-16/UTF-8。 */
function decodeXmlProlog(bytes: Uint8Array): { text: string } | null {
  if (bytes.length < 2) return null;
  const head = bytes.subarray(0, XML_SNIFF_BYTES);
  try {
    if (bytes[0] === 0xff && bytes[1] === 0xfe) {
      return { text: new TextDecoder("utf-16le").decode(head).replace(/^\uFEFF/, "") };
    }
    if (bytes[0] === 0xfe && bytes[1] === 0xff) {
      return { text: new TextDecoder("utf-16be").decode(head).replace(/^\uFEFF/, "") };
    }
    return { text: new TextDecoder("utf-8").decode(head).replace(/^\uFEFF/, "") };
  } catch {
    return null;
  }
}

// ─── 统一分发 ─────────────────────────────────────────────────────────────

/**
 * 识别一个上传文件，返回其中解析出的全部发票草稿。
 *
 * - ZIP：展开后对每个 xml/ofd/pdf 条目递归识别；
 * - XML / OFD / PDF：单票直出；
 * - 未知格式 / 解包失败 / 超预算：返回一张带对应 issue 的占位草稿，
 *   让批次里每个文件都有可见的结果，而不是整批中断。
 *
 * @param budget 同一批次共享的预算实例；缺省新建（等价于单文件批次）。
 */
export async function recognizeFile(
  file: File,
  budget: BatchBudget = new BatchBudget(),
): Promise<InvoiceDraft[]> {
  try {
    budget.addFile(file.name, file.size);
    const buffer = await file.arrayBuffer();
    return await recognizeBuffer(buffer, file.name, undefined, budget);
  } catch (err) {
    if (err instanceof ZipParseError) {
      return [issueDraft(FALLBACK_FORMAT, file.name, err.issues)];
    }
    if (err instanceof BatchBudgetError) {
      return [issueDraft(FALLBACK_FORMAT, file.name, [err.issue])];
    }
    return [
      issueDraft(FALLBACK_FORMAT, file.name, [
        {
          code: "PARSE_INCOMPLETE",
          message: `读取文件失败：${err instanceof Error ? err.message : String(err)}`,
        },
      ]),
    ];
  }
}

/**
 * 识别一段已按格式分发的字节。ZIP 条目路径在这里继续路由；
 * notes 用于把压缩包级的非致命说明（如跳过的内层 ZIP）挂到结果上。
 */
async function recognizeBuffer(
  data: ArrayBuffer,
  sourceFile: string,
  hint?: ZipEntry["format"],
  budget?: BatchBudget,
): Promise<InvoiceDraft[]> {
  const format: DetectedFormat = hint ?? detectFormat(data);

  if (format === "zip") {
    const notes: DraftIssue[] = [];
    const entries = await parseZip(data, sourceFile, notes);
    if (budget) budget.addZipEntries(sourceFile, entries.length);

    const drafts: InvoiceDraft[] = [];
    for (const entry of entries) {
      const entryPath = `${sourceFile}/${entry.relativePath}`;
      const entryFormat = entry.format === "unknown" ? FALLBACK_FORMAT : entry.format;
      try {
        drafts.push(...(await runParser(entry.data, entry.format, entryPath)));
      } catch (err) {
        // 单条目失败不拖垮整个压缩包
        drafts.push(
          issueDraft(entryFormat, entryPath, [
            {
              code: "PARSE_INCOMPLETE",
              message: `条目解析失败：${err instanceof Error ? err.message : String(err)}`,
            },
          ]),
        );
      }
    }

    if (drafts.length === 0) {
      const message =
        notes.length > 0
          ? `压缩包内没有可识别的发票文件：${notes.map((n) => n.message).join("；")}`
          : "压缩包内未找到发票文件（支持 xml / ofd / pdf / jpg / png）";
      return [issueDraft(FALLBACK_FORMAT, sourceFile, [{ code: "UNSUPPORTED_LAYOUT", message }])];
    }
    // 非致命跳过说明（内层 ZIP、非法路径）随首个草稿一并呈现，避免静默丢信息
    if (notes.length > 0) drafts[0].issues.push(...notes);
    return drafts;
  }

  if (format === "unknown") {
    return [
      issueDraft(FALLBACK_FORMAT, sourceFile, [
        {
          code: "UNSUPPORTED_LAYOUT",
          message: "无法识别的文件格式（按内容嗅探），目前支持 xml / ofd / pdf / jpg / png 及其 zip 打包件",
        },
      ]),
    ];
  }

  const drafts = await runParser(data, format, sourceFile);
  // 兜底再兜底：解析器漏填 issues 数组时保证可追加
  for (const d of drafts) {
    if (!d.sourceFile) d.sourceFile = sourceFile;
  }
  return drafts;
}

/** 按格式调用解析器。解析器抛错时向上冒泡，由调用方按条目/文件粒度兜底。 */
async function runParser(
  data: ArrayBuffer,
  format: "xml" | "ofd" | "pdf" | "image" | "unknown",
  sourceFile: string,
): Promise<InvoiceDraft[]> {
  switch (format) {
    case "xml":
      return [await parseXml(decodeXmlText(data), sourceFile)];
    case "ofd":
      return [await parseOfd(data, sourceFile)];
    case "pdf":
      return [await parsePdf(data, sourceFile)];
    case "image": {
      // OCR 引擎与模型（~7MB）只在真的遇到图片/扫描件时才下载。
      const { parseImage } = await import("./ocr");
      return [await parseImage(data, sourceFile)];
    }
    default:
      return [
        issueDraft(FALLBACK_FORMAT, sourceFile, [
          { code: "UNSUPPORTED_LAYOUT", message: `不支持的条目格式：${sourceFile}` },
        ]),
      ];
  }
}

// ─── XML 文本解码 ────────────────────────────────────────────────────────

/**
 * XML 字节 → 文本。按 BOM 优先，其次读 <?xml encoding="..."> 声明
 * （国内开票平台大量输出 GB2312/GBK），声明缺失或不支持时回退 UTF-8。
 * TextDecoder("gb2312") 在 WHATWG 编码规范下即映射到 GBK 解码器。
 */
function decodeXmlText(data: ArrayBuffer): string {
  const bytes = new Uint8Array(data);
  if (bytes.length >= 2 && bytes[0] === 0xff && bytes[1] === 0xfe) {
    return new TextDecoder("utf-16le").decode(bytes);
  }
  if (bytes.length >= 2 && bytes[0] === 0xfe && bytes[1] === 0xff) {
    return new TextDecoder("utf-16be").decode(bytes);
  }
  const head = new TextDecoder("utf-8").decode(bytes.subarray(0, 512));
  const decl = /<\?xml[^>]*encoding\s*=\s*["']([\w.-]+)["']/i.exec(head);
  const label = decl?.[1];
  if (label && !/^utf-8$/i.test(label)) {
    try {
      return new TextDecoder(label).decode(bytes);
    } catch {
      // 环境不支持该编码标签，落回 UTF-8
    }
  }
  return new TextDecoder("utf-8").decode(bytes);
}

// ─── 占位草稿 ─────────────────────────────────────────────────────────────

/** 生成一张空草稿并挂上给定的 issues，用于文件级失败的可见结果。 */
function issueDraft(
  format: InvoiceDraft["format"],
  sourceFile: string,
  issues: DraftIssue[],
): InvoiceDraft {
  return {
    clientId: newClientId(),
    format,
    sourceFile,
    invoiceType: "",
    invoiceCode: null,
    invoiceNo: "",
    issueDate: "",
    inputDate: new Date().toISOString().slice(0, 10),
    buyer: { name: "", taxNo: null },
    seller: { name: "", taxNo: null },
    totals: { amount: "0.00", taxAmount: "0.00", withTax: "0.00" },
    lines: [],
    issues: [...issues],
    confirmations: new Set(),
    editedFields: new Set(),
    remark: null,
    bizType: null,
  };
}

/** 批内唯一 ID。优先原生 UUID，回退到时间戳+随机数。 */
function newClientId(): string {
  const c = globalThis.crypto;
  if (c && typeof c.randomUUID === "function") return c.randomUUID();
  return `inv-${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 10)}`;
}

function toMb(n: number): number {
  return Math.round(n / (1024 * 1024));
}
