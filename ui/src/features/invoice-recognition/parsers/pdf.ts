/**
 * 浏览器端 PDF 发票解析（pdfjs-dist 文本层）。
 *
 * 仅处理带文本层的 PDF：按 Y 坐标聚行 → 标签-值匹配提取票头字段 →
 * 按表头列位置提取明细行。扫描件 / 加密 / 超页数均落 issues 而非抛错。
 */
import * as pdfjsLib from "pdfjs-dist";
import type { InvoiceDraft } from "../types";
import { normalizeInvoiceNo } from "../normalize";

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
/** 数据行 piece 归入表头列的最大 X 距离。 */
const COLUMN_TOLERANCE = 60;
/** 文本项总数低于该值视为扫描件。 */
const SCAN_MIN_TEXT_ITEMS = 5;
/** 首页图像绘制指令占比超过该值视为扫描件。 */
const SCAN_IMAGE_OP_RATIO = 0.9;

// ─── 局部类型（避免依赖 pdfjs 内部导出类型名）───────────────────────────

interface RawTextItem {
  str: string;
  /** 左边缘 X（transform[4]）。 */
  x: number;
  /** 基线 Y（transform[5]）。 */
  y: number;
  width: number;
}

interface LinePiece {
  str: string;
  /** 水平中心点，列归属用。 */
  center: number;
}

interface TextLine {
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
const RE_NAME = /名\s*称[：:]\s*(.+)$/;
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
    draft.issues.push({ code: "SCAN_DETECTED", message: "PDF 文本层为空或过少，疑似扫描件" });
    return draft;
  }
  if (await looksLikeScannedImage(doc)) {
    draft.issues.push({ code: "SCAN_DETECTED", message: "首页以图像绘制为主，疑似扫描件叠加文本层" });
    // 不中断：仍尝试解析，产出可编辑草稿供人工修正。
  }

  // 每页独立成行（跨页表格在续页重新找表头；同票号的续页无购销方标签，
  // 明细合并进同一草稿，票头字段以首次出现为准）。
  const linesPerPage: TextLine[][] = itemsPerPage.map((items, i) => buildLines(items, i + 1));

  trimToFirstInvoice(draft, linesPerPage);
  const allLines = linesPerPage.flat();

  extractHeaderFields(draft, allLines);
  extractParties(draft, allLines);
  extractTotals(draft, allLines);
  extractLineItems(draft, linesPerPage);
  extractRemark(draft, allLines);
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
      pieces: group.map((it) => ({ str: it.str, center: it.x + it.width / 2 })),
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
  // 发票类型：只看前 5 行（标题区）。
  const head = lines.slice(0, 5).map((l) => l.text).join(" ");
  if (head.includes("增值税专用发票")) {
    draft.invoiceType = "增值税专用发票";
  } else if (head.includes("增值税普通发票")) {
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

  const buyerRegion = sliceRegion(lines, buyerIdx, sellerIdx);
  const sellerRegion = sliceRegion(lines, sellerIdx, -1, RE_TAIL_SECTION);

  draft.buyer.name = findName(buyerRegion) ?? findNameNth(lines, 0) ?? "";
  draft.seller.name = findName(sellerRegion) ?? findNameNth(lines, 1) ?? "";
  draft.buyer.taxNo = findTaxNo(buyerRegion) ?? findTaxNoNth(lines, 0);
  draft.seller.taxNo = findTaxNo(sellerRegion) ?? findTaxNoNth(lines, 1);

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

/** 取「名称:」后内容，截断到下一个字段标签。 */
function findName(region: TextLine[]): string | null {
  for (const line of region) {
    const m = RE_NAME.exec(line.text);
    if (!m) continue;
    const name = m[1]
      .split(/纳税人识别号|税\s*号|地\s*址|开\s*户行|账\s*号/)[0]
      .replace(/^[：:\s]+/, "")
      .trim();
    if (name) return name;
  }
  return null;
}

function findNameNth(lines: TextLine[], nth: number): string | null {
  let seen = 0;
  for (const line of lines) {
    const name = findName([line]);
    if (name) {
      if (seen === nth) return name;
      seen++;
    }
  }
  return null;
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

    const columns = locateColumns(lines[headerIdx]);
    const truncated = parseTableRows(draft, lines, headerIdx + 1, columns);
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

/** 表头行各列的中心 X。 */
function locateColumns(header: TextLine): ColumnMap {
  const columns: ColumnMap = {
    goodsName: null,
    spec: null,
    unit: null,
    quantity: null,
    amount: null,
    taxRate: null,
    taxAmount: null,
  };
  for (const piece of header.pieces) {
    for (const def of COLUMN_DEFS) {
      if (def.re.test(piece.str) && columns[def.key] === null) {
        columns[def.key] = piece.center;
        break;
      }
    }
  }
  return columns;
}

/**
 * 读取表头后的数据行，返回 true 表示因 500 行上限被截断。
 * 纯云版式行内 piece 依列中心就近归属；金额类兜底按行内数值顺序取末两枚。
 */
function parseTableRows(draft: InvoiceDraft, lines: TextLine[], from: number, columns: ColumnMap): boolean {
  for (let i = from; i < lines.length; i++) {
    const line = lines[i];
    if (RE_SUMMARY_ROW.test(line.text) || RE_TAIL_SECTION.test(line.text)) break;

    const slots: Record<keyof ColumnMap, string[]> = emptySlots();
    const numericFallback: string[] = [];
    for (const piece of line.pieces) {
      const col = nearestColumn(columns, piece.center);
      if (col) slots[col].push(piece.str);
      else if (RE_AMOUNT_LIKE.test(piece.str)) numericFallback.push(piece.str);
    }

    const goodsName = slots.goodsName.join(" ").trim();
    if (!goodsName) continue; // 表头上方杂项 / 空行

    // 列缺失（表头未识别到该列）时，从行内未归属数值兜底：金额倒数第二、税额最后一枚。
    const amount = pickAmount(columns.amount !== null, slots.amount, numericFallback, numericFallback.length - 2);
    const taxAmount = pickAmount(columns.taxAmount !== null, slots.taxAmount, numericFallback, numericFallback.length - 1);
    if (!amount && !taxAmount) continue; // 换行残段等噪声

    if (draft.lines.length >= MAX_LINES) return true;
    const taxRate = slots.taxRate.join("");
    draft.lines.push({
      goodsName,
      spec: slots.spec.join("") || null,
      unit: slots.unit.join("") || null,
      quantity: slots.quantity.join("") || null,
      amount,
      taxRate: parseTaxRate(taxRate),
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

function nearestColumn(columns: ColumnMap, center: number): keyof ColumnMap | null {
  let best: keyof ColumnMap | null = null;
  let bestDist = COLUMN_TOLERANCE;
  for (const key of Object.keys(columns) as (keyof ColumnMap)[]) {
    const x = columns[key];
    if (x === null) continue;
    const dist = Math.abs(x - center);
    if (dist < bestDist) {
      bestDist = dist;
      best = key;
    }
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

/** 税率：去 % 转数值；(0,1] 视为小数口径 ×100；免税/不征税记 0。 */
function parseTaxRate(raw: string): string {
  const s = raw.replace(/%/g, "").trim();
  if (!s) return "";
  if (/免税|不征税|普通零税率/.test(raw)) return "0";
  const n = Number(s.replace(/,/g, ""));
  if (!Number.isFinite(n)) return s;
  if (n > 0 && n <= 1) return stripTrailingZeros(String(n * 100));
  return stripTrailingZeros(String(n));
}

function stripTrailingZeros(s: string): string {
  return s.includes(".") ? s.replace(/\.?0+$/, "") : s;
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
