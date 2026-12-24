/**
 * 浏览器端 PDF 发票解析（pdfjs-dist 文本层）。
 *
 * 仅处理带文本层的 PDF：按 Y 坐标聚行 → 标签-值匹配提取票头字段 →
 * 按表头列位置提取明细行。扫描件 / 加密 / 超页数均落 issues 而非抛错。
 */
import * as pdfjsLib from "pdfjs-dist";
import type { InvoiceDraft } from "../types";
import { normalizeInvoiceNo, normalizeTaxRateToPercent } from "../normalize";

// ─── Worker 配置 ─────────────────────────────────────────────────────────

/** worker 文件由构建脚本复制到 public/vendor/pdfjs/ 下。 */
const WORKER_SRC = "/vendor/pdfjs/pdf.worker.min.js";
let workerConfigured = false;

function ensureWorkerConfigured(): void {
  if (workerConfigured) return;
  pdfjsLib.GlobalWorkerOptions.workerSrc = WORKER_SRC;
  workerConfigured = true;
}

// ─── 常量 ────────────────────────────────────────────────────────────────

/** 与设计文档 §4.1 对齐（limits.ts 同值，此处内联保持模块自包含）。 */
const MAX_PAGES = 20;
const MAX_LINES = 500;
/** 同一视觉行的 Y 容差（PDF 用户坐标单位）。 */
const Y_TOLERANCE = 3;
/** 数据行 piece 左缘归入表头列的最大 X 距离。 */
const COLUMN_TOLERANCE = 60;
/** 文本项总数低于该值视为扫描件。 */
const SCAN_MIN_TEXT_ITEMS = 5;
/** 首页图像绘制指令占比超过该值视为扫描件。 */
const SCAN_IMAGE_OP_RATIO = 0.9;

// ─── 局部类型（避免依赖 pdfjs 内部导出类型名）───────────────────────────

export interface RawTextItem {
  str: string;
  /** 左边缘 X（transform[4]）。 */
  x: number;
  /** 基线 Y（transform[5]）。 */
  y: number;
  width: number;
}

interface LinePiece {
  str: string;
  /** 水平中心点。 */
  center: number;
  /** 左边缘 X。列归属按左边缘对齐比较（表头列名与列值左缘基本对齐），比中心点准。 */
  x0: number;
}

export interface TextLine {
  page: number;
  y: number;
  text: string;
  pieces: LinePiece[];
}

// ─── 正则 ────────────────────────────────────────────────────────────────

const RE_INVOICE_NO = /(?:发票号码|No\.?)[：:\s]*(\d{8,20})/i;
const RE_INVOICE_NO_DIGITAL = /(?<!\d)(\d{20})(?!\d)/;
const RE_INVOICE_CODE = /(?:发票代码|Code)[：:\s]*(\d{10,12})/i;
const RE_ISSUE_DATE = /(?:开票日期|Date)[：:\s]*(\d{4})[年\-/.](\d{1,2})[月\-/.](\d{1,2})/i;
const RE_TAX_NO = /(?:纳税人识别号|税\s*号)[：:\s]*([A-Za-z0-9]{15,20})/gi;
const RE_BUYER_LABEL = /购\s*买\s*方|买\s*方/;
const RE_SELLER_LABEL = /销\s*售\s*方|卖\s*方/;
const RE_TOTALS_WITH_TAX =
  /(?:价税合计|合计)[（(]\s*大\s*写\s*[)）][：:\s]*.*?[（(]\s*小\s*写\s*[)）][：:\s]*[¥￥]?\s*([\d,，.]+)/;
const RE_TOTALS_WITH_TAX_LOOSE = /价\s*税\s*合\s*计.*?[¥￥]\s*([\d,，]*\d(?:\.\d{1,2})?)/;
const RE_TOTALS_AMOUNT = /(?:合计金额|不含税金额|金额合计)[：:\s]*[¥￥]?\s*([\d,，.]+)/;
const RE_TOTALS_TAX = /(?:合计税额|税额合计|税\s*额)[：:\s]*[¥￥]?\s*([\d,，.]+)/;
const RE_SUMMARY_ROW = /^合\s*计|^小\s*计|^总\s*计/;
const RE_TAIL_SECTION = /价\s*税\s*合\s*计|备\s*注|收\s*款\s*人|复\s*核|开\s*票\s*人/;
const RE_AMOUNT_LIKE = /^-?[¥￥]?\d[\d,，]*(?:\.\d+)?$/;
/** 明细表头：名称列 + 金额 + 税率 + 税额 同行出现。 */
const RE_TABLE_HEADER_NAME = /货物或应税劳务|商品名称|项目名称|服务名称|劳务名称/;

const COLUMN_DEFS: ReadonlyArray<{ key: keyof ColumnMap; re: RegExp }> = [
  { key: "goodsName", re: /名称|货物|劳务|服务/ },
  { key: "spec", re: /规格/ },
  { key: "unit", re: /单\s*位/ },
  { key: "quantity", re: /数\s*量/ },
  { key: "taxRate", re: /税\s*率|征收率/ },
  { key: "taxAmount", re: /税\s*额/ },
  { key: "amount", re: /金\s*额/ },
];

type ColumnMap = {
  goodsName: number | null;
  spec: number | null;
  unit: number | null;
  quantity: number | null;
  amount: number | null;
  taxRate: number | null;
  taxAmount: number | null;
};

// ─── 入口 ────────────────────────────────────────────────────────────────

export async function parsePdf(buffer: ArrayBuffer, sourceFile: string): Promise<InvoiceDraft> {
  const draft = createDraft(sourceFile);
  ensureWorkerConfigured();

  let doc: pdfjsLib.PDFDocumentProxy;
  const loadingTask = pdfjsLib.getDocument({ data: buffer });
  try {
    doc = await loadingTask.promise;
  } catch (err) {
    const name = (err as { name?: string } | null)?.name ?? "";
    if (name === "PasswordException" || name === "PasswordExceptionOnLoad") {
      draft.issues.push({ code: "ENCRYPTED", message: "PDF 已加密，无法读取文本层" });
    } else {
      draft.issues.push({
        code: "UNSUPPORTED_LAYOUT",
        message: `PDF 打开失败：${(err as Error)?.message ?? "未知错误"}`,
      });
    }
    return draft;
  }

  try {
    return await parseDocument(doc, draft);
  } catch (err) {
    // 文本提取过程中 pdfjs 抛出（损坏字体、异常内容流等）：按不支持版式处理。
    draft.issues.push({
      code: "UNSUPPORTED_LAYOUT",
      message: `PDF 文本提取失败：${(err as Error)?.message ?? "未知错误"}`,
    });
    return draft;
  } finally {
    // loadingTask.destroy() 同时终止 worker 与文档资源。
    void loadingTask.destroy().catch(() => undefined);
  }
}

// ─── 文档级流程 ──────────────────────────────────────────────────────────

async function parseDocument(doc: pdfjsLib.PDFDocumentProxy, draft: InvoiceDraft): Promise<InvoiceDraft> {
  if (doc.numPages > MAX_PAGES) {
    draft.issues.push({
      code: "RESOURCE_EXCEEDED",
      message: `PDF 共 ${doc.numPages} 页，超出 ${MAX_PAGES} 页上限，仅解析前 ${MAX_PAGES} 页`,
    });
  }
  const pageCount = Math.min(doc.numPages, MAX_PAGES);

  // 逐页收集带坐标的文本项（跨页行序保留 pageNo，续页合并用）。
  const itemsPerPage: RawTextItem[][] = [];
  let totalItems = 0;
  for (let i = 1; i <= pageCount; i++) {
    const page = await doc.getPage(i);
    const items = await extractPageItems(page);
    itemsPerPage.push(items);
    totalItems += items.length;
  }

  if (totalItems < SCAN_MIN_TEXT_ITEMS) {
    // 无文字层：本地 OCR 兜底（设计 §1 P1 提前落地）。模型加载失败退回原提示，保留手工录入。
    try {
      const { ocrPdfPages } = await import("./ocr");
      const linesPerPage = await ocrPdfPages(doc, pageCount);
      if (linesPerPage.some((l) => l.length > 0)) {
        draft.recognizedBy = "ocr";
        return draftFromTextLines(draft, linesPerPage);
      }
      draft.issues.push({ code: "SCAN_DETECTED", message: "扫描件 OCR 未识别出任何文字，请手工录入" });
    } catch (err) {
      draft.issues.push({
        code: "SCAN_DETECTED",
        message: `扫描件暂不支持，请选择原始电子发票或手工录入${err instanceof Error && err.message ? `（${err.message}）` : ""}`,
      });
    }
    return draft;
  }
  if (await looksLikeScannedImage(doc)) {
    draft.issues.push({ code: "SCAN_DETECTED", message: "首页以图像绘制为主，疑似扫描件叠加文本层" });
    // 不中断：仍尝试解析，产出可编辑草稿供人工修正。
  }

  // 每页独立成行（跨页表格在续页重新找表头；同票号的续页无购销方标签，
  // 明细合并进同一草稿，票头字段以首次出现为准）。
  const linesPerPage: TextLine[][] = itemsPerPage.map((items, i) => buildLines(items, i + 1));

  return draftFromTextLines(draft, linesPerPage);
}

/** 行序列 → 票头/购销方/合计/明细/备注 提取尾段。OCR 路径与文字层路径共用。 */
export function draftFromTextLines(draft: InvoiceDraft, linesPerPage: TextLine[][]): InvoiceDraft {
  trimToFirstInvoice(draft, linesPerPage);
  const allLines = linesPerPage.flat();

  extractHeaderFields(draft, allLines);
  extractParties(draft, allLines);
  extractTotals(draft, allLines);
  extractLineItems(draft, linesPerPage);
  extractRemark(draft, allLines);

  // OCR 票号混淆映射（设计 §4）：仅当原值不合目标格式时做保守替换，替换后仍不合则放弃、留给人工核对。
  if (draft.recognizedBy === "ocr" && draft.invoiceNo && !/^\d{8}$|^\d{20}$/.test(draft.invoiceNo)) {
    const mapped = draft.invoiceNo.replace(/[OIZSB]/g, (ch) => ({ O: "0", I: "1", Z: "2", S: "5", B: "8" })[ch] ?? ch)
      .replace(/[L]/g, "1");
    if (/^\d{8}$|^\d{20}$/.test(mapped)) {
      draft.invoiceNo = mapped;
    }
  }
  return draft;
}

/** 多票 PDF：只保留第一张，后续不同票号处截断并记录 PARSE_INCOMPLETE。 */
function trimToFirstInvoice(draft: InvoiceDraft, linesPerPage: TextLine[][]): void {
  let firstNo: string | null = null;
  for (let p = 0; p < linesPerPage.length; p++) {
    const lines = linesPerPage[p];
    for (let i = 0; i < lines.length; i++) {
      const m = RE_INVOICE_NO.exec(lines[i].text);
      if (!m) continue;
      const no = normalizeInvoiceNo(m[1]);
      if (!no) continue;
      if (firstNo === null) {
        firstNo = no;
        continue;
      }
      if (no !== firstNo) {
        lines.splice(i); // 丢弃第二张起始行及其后全部内容
        linesPerPage.length = p + 1;
        draft.issues.push({
          code: "PARSE_INCOMPLETE",
          message: "同一 PDF 检测到多张发票，仅识别第一张，其余请拆分后重新上传",
          page: lines[i]?.page ?? p + 1,
        });
        return;
      }
    }
  }
}

// ─── 文本项与视觉行 ──────────────────────────────────────────────────────

interface PdfTextContentItemLike {
  str?: string;
  transform?: number[];
  width?: number;
}

async function extractPageItems(page: pdfjsLib.PDFPageProxy): Promise<RawTextItem[]> {
  // pdfjs v6 已移除 normalizeWhitespace（默认即归一化），disableNormalization:false 等价。
  const content = await page.getTextContent({ disableNormalization: false });
  const items: RawTextItem[] = [];
  for (const raw of content.items as PdfTextContentItemLike[]) {
    const str = (raw.str ?? "").replace(/\s+/g, " ").trim();
    if (!str) continue;
    const t = raw.transform;
    if (!t || t.length < 6) continue;
    items.push({ str, x: t[4], y: t[5], width: raw.width ?? 0 });
  }
  return items;
}

/** 按 Y 聚行（容差 Y_TOLERANCE），行内按 X 排序，空格拼接。 */
function buildLines(items: RawTextItem[], pageNo: number): TextLine[] {
  const sorted = [...items].sort((a, b) => b.y - a.y || a.x - b.x);
  const lines: TextLine[] = [];
  let group: RawTextItem[] = [];
  let groupY = 0;

  const flush = () => {
    if (group.length === 0) return;
    group.sort((a, b) => a.x - b.x);
    lines.push({
      page: pageNo,
      y: groupY,
      text: group.map((it) => it.str).join(" "),
      pieces: group.map((it) => ({ str: it.str, center: it.x + it.width / 2, x0: it.x })),
    });
    group = [];
  };

  for (const item of sorted) {
    if (group.length === 0) {
      groupY = item.y;
      group.push(item);
    } else if (Math.abs(item.y - groupY) <= Y_TOLERANCE) {
      group.push(item);
      // 漂移抑制：用组内均值作锚点，避免长行逐字下移导致断裂。
      groupY = group.reduce((s, it) => s + it.y, 0) / group.length;
    } else {
      flush();
      groupY = item.y;
      group.push(item);
    }
  }
  flush();
  return lines;
}

/** 首页图像绘制指令占比过高 → 扫描件启发式。 */
async function looksLikeScannedImage(doc: pdfjsLib.PDFDocumentProxy): Promise<boolean> {
  try {
    const page = await doc.getPage(1);
    const { fnArray } = await page.getOperatorList();
    const imageOps = new Set<number>([
      pdfjsLib.OPS.paintImageXObject,
      pdfjsLib.OPS.paintInlineImageXObject,
      pdfjsLib.OPS.paintInlineImageXObjectGroup,
      pdfjsLib.OPS.paintImageXObjectRepeat,
    ]);
    let count = 0;
    for (const fn of fnArray) {
      if (imageOps.has(fn)) count++;
    }
    return fnArray.length > 0 && count / fnArray.length > SCAN_IMAGE_OP_RATIO;
  } catch {
    return false;
  }
}

// ─── 票头字段 ────────────────────────────────────────────────────────────

function extractHeaderFields(draft: InvoiceDraft, lines: TextLine[]): void {
  // 发票类型：只看前 5 行（标题区）。数电票标题为「电子发票（增值税专用发票）／电子发票（普通发票）」，按专/普关键词区分。
  const head = lines.slice(0, 5).map((l) => l.text).join(" ");
  if (/增值税专用发票/.test(head)) {
    draft.invoiceType = "增值税专用发票";
  } else if (/普通发票/.test(head)) {
    draft.invoiceType = "增值税普通发票";
  } else {
    draft.issues.push({ code: "MISSING_FIELD", field: "invoiceType", message: "未识别到发票类型，请人工确认" });
  }

  for (const line of lines) {
    if (!draft.invoiceNo) {
      const m = RE_INVOICE_NO.exec(line.text);
      if (m) draft.invoiceNo = normalizeInvoiceNo(m[1]);
    }
    if (!draft.invoiceCode) {
      const m = RE_INVOICE_CODE.exec(line.text);
      if (m) draft.invoiceCode = m[1];
    }
    if (!draft.issueDate) {
      const m = RE_ISSUE_DATE.exec(line.text);
      if (m) draft.issueDate = formatDate(m[1], m[2], m[3]);
    }
  }

  // 数电票常见无「发票号码」标签，兜底找独立 20 位数字串。
  if (!draft.invoiceNo) {
    for (const line of lines) {
      const m = RE_INVOICE_NO_DIGITAL.exec(line.text);
      if (m) {
        draft.invoiceNo = normalizeInvoiceNo(m[1]);
        break;
      }
    }
  }
  if (!draft.invoiceNo) {
    draft.issues.push({ code: "MISSING_FIELD", field: "invoiceNo", message: "未识别到发票号码" });
  }
}

function formatDate(y: string, mo: string, d: string): string {
  return `${y}-${mo.padStart(2, "0")}-${d.padStart(2, "0")}`;
}

// ─── 购销方 ──────────────────────────────────────────────────────────────

function extractParties(draft: InvoiceDraft, lines: TextLine[]): void {
  const buyerIdx = lines.findIndex((l) => RE_BUYER_LABEL.test(l.text));
  const sellerIdx = lines.findIndex((l) => RE_SELLER_LABEL.test(l.text));

  // 数电票的「购/买/方/信/息」「销/售/方/信/息」可能是竖排单字，按 Y 聚行后左右两栏挤在同一行，
  // RE_BUYER_LABEL / RE_SELLER_LABEL 均匹配不到；此时用「名称：」双栏锚点按 X 切分左右栏。
  const vertical = buyerIdx < 0 || sellerIdx < 0 ? extractVerticalParties(lines) : null;
  const buyerRegion = vertical ? vertical.buyer : sliceRegion(lines, buyerIdx, sellerIdx);
  const sellerRegion = vertical ? vertical.seller : sliceRegion(lines, sellerIdx, -1, RE_TAIL_SECTION);

  // 竖排分栏成功时禁止全局「第 N 个」顺序兜底：票面可能只有一方有税号（如联调测试票），
  // 顺序兜底会把唯一的销售方税号错归购买方，并让销售方税号缺失。
  draft.buyer.name = findName(buyerRegion) ?? (vertical ? null : findNameNth(lines, 0)) ?? "";
  draft.seller.name = findName(sellerRegion) ?? (vertical ? null : findNameNth(lines, 1)) ?? "";
  draft.buyer.taxNo = findTaxNo(buyerRegion) ?? (vertical ? null : findTaxNoNth(lines, 0));
  draft.seller.taxNo = findTaxNo(sellerRegion) ?? (vertical ? null : findTaxNoNth(lines, 1));

  if (!draft.buyer.name) {
    draft.issues.push({ code: "MISSING_FIELD", field: "buyer.name", message: "未识别到购买方名称" });
  }
  if (!draft.seller.name) {
    draft.issues.push({ code: "MISSING_FIELD", field: "seller.name", message: "未识别到销售方名称" });
  }
  if (!draft.buyer.taxNo) {
    draft.issues.push({ code: "MISSING_FIELD", field: "buyer.taxNo", message: "未识别到购买方纳税人识别号" });
  }
  if (!draft.seller.taxNo) {
    draft.issues.push({ code: "MISSING_FIELD", field: "seller.taxNo", message: "未识别到销售方纳税人识别号" });
  }
}

/** 竖排票头分栏：取同一行两个「名称：」标签的 X 中线，将票头行按 X 拆成购买方/销售方两栏。 */
function extractVerticalParties(lines: TextLine[]): { buyer: TextLine[]; seller: TextLine[] } | null {
  const anchor = lines.find((l) => l.pieces.filter((p) => /^名\s*称[：:]?$/.test(p.str.trim())).length >= 2);
  if (!anchor) return null;
  const labelXs = anchor.pieces.filter((p) => /^名\s*称[：:]?$/.test(p.str.trim())).map((p) => p.x0);
  const splitX = (labelXs[0] + labelXs[labelXs.length - 1]) / 2;

  const headerEnd = lines.findIndex(
    (l) => RE_TABLE_HEADER_NAME.test(l.text) && /金\s*额/.test(l.text) && /税\s*率/.test(l.text),
  );
  const head = headerEnd > 0 ? lines.slice(0, headerEnd) : lines;

  const buyer: TextLine[] = [];
  const seller: TextLine[] = [];
  for (const line of head) {
    const left = line.pieces.filter((p) => p.x0 < splitX);
    const right = line.pieces.filter((p) => p.x0 >= splitX);
    if (left.length) buyer.push({ ...line, text: left.map((p) => p.str).join(" "), pieces: left });
    if (right.length) seller.push({ ...line, text: right.map((p) => p.str).join(" "), pieces: right });
  }
  return { buyer, seller };
}

function sliceRegion(
  lines: TextLine[],
  from: number,
  to: number,
  stopRe?: RegExp,
): TextLine[] {
  if (from < 0) return [];
  let end = to >= 0 && to > from ? to : lines.length;
  if (stopRe) {
    for (let i = from + 1; i < end; i++) {
      if (stopRe.test(lines[i].text)) {
        end = i;
        break;
      }
    }
  }
  return lines.slice(from, end);
}

/** 「名称：」值可能被切成相邻文本项，遇到后续字段标签即截断（单字竖排标签「购」「销」也截断）。 */
const RE_NAME_STOP = /^(购|销|统一社会信用代码|纳税人识别号|税\s*号|地\s*址|开户行|账\s*号|名\s*称)/;

/** 一行内按从左到右收集所有「名称」字段值（数电票购销方名称同行分列，各是独立 piece）。 */
function namesInLine(line: TextLine): string[] {
  const out: string[] = [];
  const pieces = line.pieces;
  for (let i = 0; i < pieces.length; i++) {
    const m = /^名\s*称[：:]?\s*(.*)$/.exec(pieces[i].str);
    if (!m) continue;
    let value = m[1].trim();
    if (!value) {
      const parts: string[] = [];
      for (let j = i + 1; j < pieces.length; j++) {
        if (RE_NAME_STOP.test(pieces[j].str)) break;
        parts.push(pieces[j].str);
      }
      value = parts.join("");
    }
    value = value
      .split(/纳税人识别号|税\s*号|地\s*址|开户行|账\s*号|名\s*称/)[0]
      .replace(/^[：:\s]+/, "")
      .trim();
    if (value) out.push(value);
  }
  return out;
}

/** 取首个「名称：」字段值。 */
function findName(region: TextLine[]): string | null {
  for (const line of region) {
    const names = namesInLine(line);
    if (names.length > 0) return names[0];
  }
  return null;
}

function findNameNth(lines: TextLine[], nth: number): string | null {
  const all: string[] = [];
  for (const line of lines) all.push(...namesInLine(line));
  return all[nth] ?? null;
}

function findTaxNo(region: TextLine[]): string | null {
  for (const line of region) {
    RE_TAX_NO.lastIndex = 0;
    const m = RE_TAX_NO.exec(line.text);
    if (m) return m[1].toUpperCase();
  }
  return null;
}

function findTaxNoNth(lines: TextLine[], nth: number): string | null {
  const all: string[] = [];
  for (const line of lines) {
    RE_TAX_NO.lastIndex = 0;
    let m: RegExpExecArray | null;
    while ((m = RE_TAX_NO.exec(line.text)) !== null) {
      all.push(m[1].toUpperCase());
    }
  }
  return all[nth] ?? null;
}

// ─── 合计金额 ────────────────────────────────────────────────────────────

function extractTotals(draft: InvoiceDraft, allLines: TextLine[]): void {
  for (const line of allLines) {
    if (!draft.totals.withTax) {
      const m = RE_TOTALS_WITH_TAX.exec(line.text) ?? RE_TOTALS_WITH_TAX_LOOSE.exec(line.text);
      if (m) draft.totals.withTax = cleanAmount(m[1]);
    }
    if (!draft.totals.amount) {
      const m = RE_TOTALS_AMOUNT.exec(line.text);
      if (m) draft.totals.amount = cleanAmount(m[1]);
    }
    if (!draft.totals.taxAmount) {
      const m = RE_TOTALS_TAX.exec(line.text);
      if (m) draft.totals.taxAmount = cleanAmount(m[1]);
    }
  }

  // 兜底：「合 计 ¥金额 ¥税额」行按数值出现顺序取前两枚。
  if (!draft.totals.amount || !draft.totals.taxAmount) {
    for (const line of allLines) {
      if (!RE_SUMMARY_ROW.test(line.text)) continue;
      const amounts = line.pieces
        .map((p) => p.str)
        .filter((s) => RE_AMOUNT_LIKE.test(s))
        .map(cleanAmount);
      if (amounts.length < 2) continue;
      draft.totals.amount ||= amounts[amounts.length - 2];
      draft.totals.taxAmount ||= amounts[amounts.length - 1];
      break;
    }
  }

  for (const field of ["withTax", "amount", "taxAmount"] as const) {
    if (!draft.totals[field]) {
      draft.issues.push({
        code: "MISSING_FIELD",
        field: `totals.${field}`,
        message: `未识别到票面${field === "withTax" ? "价税合计" : field === "amount" ? "合计金额" : "合计税额"}`,
      });
    }
  }
}

/** 去货币符号 / 千分位 / 空白，保持十进制字符串。 */
function cleanAmount(raw: string): string {
  return raw.replace(/[¥￥,，\s]/g, "");
}

// ─── 明细行 ──────────────────────────────────────────────────────────────

function extractLineItems(draft: InvoiceDraft, linesPerPage: TextLine[][]): void {
  for (const lines of linesPerPage) {
    if (draft.lines.length >= MAX_LINES) {
      draft.issues.push({
        code: "RESOURCE_EXCEEDED",
        message: `明细行超过 ${MAX_LINES} 行上限，后续行已截断`,
      });
      return;
    }
    const headerIdx = lines.findIndex(
      (l) => RE_TABLE_HEADER_NAME.test(l.text) && /金\s*额/.test(l.text) && /税\s*率/.test(l.text) && /税\s*额/.test(l.text),
    );
    if (headerIdx < 0) continue;

    const loc = locateColumns(lines[headerIdx]);
    const truncated = parseTableRows(draft, lines, headerIdx + 1, loc);
    if (truncated) {
      draft.issues.push({
        code: "RESOURCE_EXCEEDED",
        message: `明细行超过 ${MAX_LINES} 行上限，后续行已截断`,
        page: lines[headerIdx].page,
      });
      return;
    }
  }
}

/** 表头列定位结果。 */
interface ColumnLoc {
  columns: ColumnMap;
  /** 未匹配到已知列的表头列名左缘（单价、产权证号等），值落得更近时直接丢弃，防串列。 */
  sinks: number[];
}

/** 表头文本项可能把相邻两列粘在一起（如「额 税率/征收率」），按空白拆开并按字符占比估算 X。 */
function splitHeaderPieces(pieces: LinePiece[]): LinePiece[] {
  const out: LinePiece[] = [];
  for (const p of pieces) {
    if (!p.str.includes(" ")) {
      out.push(p);
      continue;
    }
    const parts = p.str.split(/\s+/).filter(Boolean);
    if (parts.length < 2) {
      out.push(p);
      continue;
    }
    const width = Math.max(0, 2 * (p.center - p.x0));
    let chars = 0;
    for (const part of parts) {
      const x0 = p.x0 + (width * chars) / p.str.length;
      const partWidth = (width * part.length) / p.str.length;
      out.push({ str: part, x0, center: x0 + partWidth / 2 });
      chars += part.length + 1; // 含被 split 掉的空白
    }
  }
  return out;
}

/** 表头列名可能因字距被拆成单字文本项（「金」「额」），先合并相邻单字 CJK 再匹配。 */
function mergeHeaderTokens(pieces: LinePiece[]): { text: string; x0: number; center: number }[] {
  const out: { text: string; x0: number; center: number }[] = [];
  for (const p of splitHeaderPieces(pieces)) {
    const last = out[out.length - 1];
    const singleCjk = /^[\u4e00-\u9fff]$/.test(p.str);
    const lastEndsSingle = last !== undefined && /^[\u4e00-\u9fff]$/.test(last.text.slice(-1));
    if (last && singleCjk && lastEndsSingle && last.text.length < 4 && p.center - last.center <= 25) {
      last.text += p.str;
      last.center = (last.center + p.center) / 2;
    } else {
      out.push({ text: p.str, x0: p.x0, center: p.center });
    }
  }
  return out;
}

/** 表头行各列的左缘 X；未识别列名收进 sinks。 */
function locateColumns(header: TextLine): ColumnLoc {
  const columns: ColumnMap = {
    goodsName: null,
    spec: null,
    unit: null,
    quantity: null,
    amount: null,
    taxRate: null,
    taxAmount: null,
  };
  const sinks: number[] = [];
  for (const token of mergeHeaderTokens(header.pieces)) {
    let matched = false;
    for (const def of COLUMN_DEFS) {
      if (columns[def.key] === null && def.re.test(token.text)) {
        columns[def.key] = token.x0;
        matched = true;
        break;
      }
    }
    if (!matched && token.text.length >= 2 && /[\u4e00-\u9fff]/.test(token.text)) {
      sinks.push(token.x0);
    }
  }
  return { columns, sinks };
}

/**
 * 读取表头后的数据行，返回 true 表示因 500 行上限被截断。
 * 纯云版式行内 piece 按左缘就近归属表头列；金额类兜底按行内数值顺序取末两枚。
 */
function parseTableRows(draft: InvoiceDraft, lines: TextLine[], from: number, loc: ColumnLoc): boolean {
  for (let i = from; i < lines.length; i++) {
    const line = lines[i];
    if (RE_SUMMARY_ROW.test(line.text) || RE_TAIL_SECTION.test(line.text)) break;

    const slots: Record<keyof ColumnMap, string[]> = emptySlots();
    const numericFallback: string[] = [];
    for (const piece of line.pieces) {
      const col = nearestColumn(loc, piece.x0);
      if (col) slots[col].push(piece.str);
      else if (RE_AMOUNT_LIKE.test(piece.str)) numericFallback.push(piece.str);
    }

    const goodsName = slots.goodsName.join(" ").trim();
    if (!goodsName) continue; // 表头上方杂项 / 空行

    // 列缺失（表头未识别到该列）时，从行内未归属数值兜底：金额倒数第二、税额最后一枚。
    const amount = pickAmount(loc.columns.amount !== null, slots.amount, numericFallback, numericFallback.length - 2);
    const taxAmount = pickAmount(loc.columns.taxAmount !== null, slots.taxAmount, numericFallback, numericFallback.length - 1);
    if (!amount && !taxAmount) continue; // 换行残段等噪声

    if (draft.lines.length >= MAX_LINES) return true;
    const taxRateRaw = slots.taxRate.join("");
    // 免税 / 不征税 / 星号不得自动映射为零税率（设计 §4），原样带出由校验层标记人工确认。
    const taxRate = normalizeTaxRateToPercent(taxRateRaw);
    draft.lines.push({
      goodsName,
      spec: slots.spec.join("") || null,
      unit: slots.unit.join("") || null,
      quantity: slots.quantity.join("") || null,
      amount,
      taxRate,
      taxAmount,
    });
    if (taxRate.trim() === "") {
      draft.issues.push({
        code: "TAX_RATE_AMBIGUOUS",
        message: "明细行未识别到税率，请人工确认",
        lineIndex: draft.lines.length - 1,
        page: line.page,
      });
    }
  }
  return false;
}

function emptySlots(): Record<keyof ColumnMap, string[]> {
  return { goodsName: [], spec: [], unit: [], quantity: [], amount: [], taxRate: [], taxAmount: [] };
}

function nearestColumn(loc: ColumnLoc, x0: number): keyof ColumnMap | null {
  let best: keyof ColumnMap | null = null;
  let bestDist = COLUMN_TOLERANCE;
  for (const key of Object.keys(loc.columns) as (keyof ColumnMap)[]) {
    const x = loc.columns[key];
    if (x === null) continue;
    const dist = Math.abs(x - x0);
    if (dist < bestDist) {
      bestDist = dist;
      best = key;
    }
  }
  if (best === null) return null;
  for (const s of loc.sinks) {
    if (Math.abs(s - x0) < bestDist) return null; // 更靠近未归属列 → 丢弃该值
  }
  return best;
}

/** 优先取列内数值；该列未从表头定位到时按行内兜底数值下标取值。 */
function pickAmount(columnFound: boolean, slot: string[], fallback: string[], fallbackIndex: number): string {
  const direct = slot.filter((s) => RE_AMOUNT_LIKE.test(s)).pop();
  if (direct) return cleanAmount(direct);
  if (!columnFound && fallback.length >= 2 && fallbackIndex >= 0) {
    const v = fallback[fallbackIndex];
    if (v !== undefined) return cleanAmount(v);
  }
  return "";
}

// ─── 备注 ────────────────────────────────────────────────────────────────

function extractRemark(draft: InvoiceDraft, lines: TextLine[]): void {
  const idx = lines.findIndex((l) => /备\s*注/.test(l.text));
  if (idx < 0) return;
  const first = lines[idx].text.split(/备\s*注[：:]?/)[1]?.trim() ?? "";
  const parts = first ? [first] : [];
  for (let i = idx + 1; i < lines.length && parts.length < 4; i++) {
    const t = lines[i].text.trim();
    if (!t || RE_TAIL_SECTION.test(t) || RE_SELLER_LABEL.test(t)) break;
    parts.push(t);
  }
  const remark = parts.join(" ").trim();
  if (remark) draft.remark = remark.slice(0, 300);
}

// ─── 草稿工厂 ────────────────────────────────────────────────────────────

function createDraft(sourceFile: string): InvoiceDraft {
  return {
    clientId: `pdf-${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 8)}`,
    format: "pdf",
    sourceFile,
    invoiceType: "",
    invoiceCode: null,
    invoiceNo: "",
    issueDate: "",
    inputDate: todayISO(),
    buyer: { name: "", taxNo: null },
    seller: { name: "", taxNo: null },
    totals: { amount: "", taxAmount: "", withTax: "" },
    lines: [],
    issues: [],
    confirmations: new Set(),
    editedFields: new Set(),
    remark: null,
    bizType: null,
  };
}

/** 本地时区 YYYY-MM-DD（禁止 UTC 跨界导致录票日期错位）。 */
function todayISO(): string {
  const now = new Date();
  const m = String(now.getMonth() + 1).padStart(2, "0");
  const d = String(now.getDate()).padStart(2, "0");
  return `${now.getFullYear()}-${m}-${d}`;
}
