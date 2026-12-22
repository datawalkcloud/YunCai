/**
 * 浏览器端 OFD 发票解析器（GB/T 33190-2016）。
 *
 * OFD 本质是一个 ZIP 包。两条解析路径：
 *  1. P0 首选：Attachments/ 下根节点为 EInvoice 的结构化 XML（数电票标准数据），
 *     字段直接按标签取值，可靠性最高。
 *  2. 兜底：从各页 Content.xml 的 TextObject/TextCode 提取带坐标文本，
 *     按 Y 坐标分行后做标签-值模式匹配。精度有限。
 *
 * 安全约定：不执行 OFD 内任何脚本 / 外部引用；不解析外部实体；
 * Stamp/ 图片与 Signs/ 签名只做存在性感知，不处理内容。
 */

import { unzipSync } from "fflate";
import { normalizeInvoiceNo, normalizeDecimal, parseAmountToCents } from "../normalize";
import type { DraftIssue, DraftIssueCode, DraftLine, InvoiceDraft, Totals } from "../types";

const OFD_NS = "http://www.ofdspec.org/2016";
// EInvoice 数据规范命名空间为 http://www.chinatax.gov.cn/dataspec/，
// 实际样本存在缺省命名空间的情况，按标签名匹配即可。

const MAX_ZIP_ENTRIES = 1000;
const MAX_TOTAL_DECOMPRESSED = 200 * 1024 * 1024;
const MAX_PAGES = 20;
const MAX_LINES = 500;
/** 同一行文本的 Y 坐标容差（mm）。 */
const LINE_TOL = 2;

interface ZipEntryMeta {
  name: string;
  encrypted: boolean;
  uncompressedSize: number;
}

// ─── 入口 ────────────────────────────────────────────────────────────────

export async function parseOfd(buffer: ArrayBuffer, sourceFile: string): Promise<InvoiceDraft> {
  const draft = emptyDraft(sourceFile);
  try {
    return parseInner(buffer, draft);
  } catch (e) {
    pushIssue(draft, "UNSUPPORTED_LAYOUT", `OFD 解析失败：${e instanceof Error ? e.message : String(e)}`);
    return draft;
  }
}

function parseInner(buffer: ArrayBuffer, draft: InvoiceDraft): InvoiceDraft {
  if (!buffer || buffer.byteLength < 22) {
    pushIssue(draft, "UNSUPPORTED_LAYOUT", "文件过小，不是有效的 OFD（ZIP）包");
    return draft;
  }

  const bytes = new Uint8Array(buffer);
  const metas = scanCentralDirectory(bytes);
  if (!metas) {
    pushIssue(draft, "UNSUPPORTED_LAYOUT", "未找到 ZIP 目录结构，无法作为 OFD 打开");
    return draft;
  }
  if (metas.length > MAX_ZIP_ENTRIES) {
    pushIssue(draft, "RESOURCE_EXCEEDED", `ZIP 条目数 ${metas.length} 超过上限 ${MAX_ZIP_ENTRIES}`);
    return draft;
  }
  if (metas.some((m) => m.encrypted)) {
    pushIssue(draft, "ENCRYPTED", "OFD 内含加密条目，无法在浏览器端解密");
    return draft;
  }
  const declaredTotal = metas.reduce((s, m) => s + m.uncompressedSize, 0);
  if (declaredTotal > MAX_TOTAL_DECOMPRESSED) {
    pushIssue(draft, "RESOURCE_EXCEEDED", "OFD 声明的解压后大小超过 200MB，已拒绝解压");
    return draft;
  }

  // 目录名非法（绝对路径 / ..）的条目直接丢弃，不解引用其内容。
  const allowed = new Set<string>();
  for (const m of metas) {
    const name = normalizeEntryName(m.name);
    if (name === null) continue;
    allowed.add(name);
  }

  let files: Record<string, Uint8Array>;
  try {
    files = unzipSync(bytes);
  } catch (e) {
    const msg = e instanceof Error ? e.message : String(e);
    if (/encrypt/i.test(msg)) {
      pushIssue(draft, "ENCRYPTED", "OFD ZIP 条目已加密");
    } else {
      pushIssue(draft, "UNSUPPORTED_LAYOUT", `ZIP 解压失败：${msg}`);
    }
    return draft;
  }

  const entries = new Map<string, Uint8Array>();
  let actualTotal = 0;
  for (const [rawName, data] of Object.entries(files)) {
    const name = normalizeEntryName(rawName);
    if (name === null || !allowed.has(name)) continue;
    if (name.endsWith("/")) continue; // 目录项
    actualTotal += data.byteLength;
    entries.set(name, data);
  }
  if (actualTotal > MAX_TOTAL_DECOMPRESSED) {
    pushIssue(draft, "RESOURCE_EXCEEDED", "解压后总大小超过 200MB");
    return draft;
  }

  // P0：Attachments/ 结构化 XML。
  const einvoiceXml = findEInvoiceAttachment(entries);
  if (einvoiceXml) {
    return fillFromEInvoice(einvoiceXml, draft);
  }

  // 兜底：Content.xml 文本层。
  return fillFromTextLayer(entries, draft);
}

// ─── ZIP 中央目录扫描（解压前预检） ──────────────────────────────────────

/** 读中央目录获取条目名、加密位与解压尺寸；非 ZIP 返回 null。 */
function scanCentralDirectory(bytes: Uint8Array): ZipEntryMeta[] | null {
  const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  const EOCD_SIG = 0x06054b50;
  let eocd = -1;
  const searchStart = Math.max(0, bytes.byteLength - 65557);
  for (let i = bytes.byteLength - 22; i >= searchStart; i--) {
    if (view.getUint32(i, true) === EOCD_SIG) {
      eocd = i;
      break;
    }
  }
  if (eocd < 0) return null;

  let total = view.getUint16(eocd + 10, true);
  let cdOffset = view.getUint32(eocd + 16, true);

  // ZIP64 兜底：字段为 0xFFFF/0xFFFFFFFF 时查 zip64 EOCD。
  if (total === 0xffff || cdOffset === 0xffffffff) {
    const LOCATOR_SIG = 0x07064b50;
    if (eocd >= 20 && view.getUint32(eocd - 20, true) === LOCATOR_SIG) {
      const z64Off = Number(view.getBigUint64(eocd - 20 + 8, true));
      const Z64_SIG = 0x06064b50;
      if (z64Off + 56 <= bytes.byteLength && view.getUint32(z64Off, true) === Z64_SIG) {
        total = Number(view.getBigUint64(z64Off + 32, true));
        cdOffset = Number(view.getBigUint64(z64Off + 48, true));
      }
    }
  }

  const CD_SIG = 0x02014b50;
  const out: ZipEntryMeta[] = [];
  let p = cdOffset;
  for (let i = 0; i < total; i++) {
    if (p + 46 > bytes.byteLength || view.getUint32(p, true) !== CD_SIG) break;
    const flag = view.getUint16(p + 8, true);
    const compressedSize = view.getUint32(p + 20, true);
    const uncompressedSize = view.getUint32(p + 24, true);
    const nameLen = view.getUint16(p + 28, true);
    const extraLen = view.getUint16(p + 30, true);
    const commentLen = view.getUint16(p + 32, true);
    if (p + 46 + nameLen > bytes.byteLength) break;
    // ZIP 文件名按 CP437/OEM 存储，国内开票软件常用 GBK。这里用 UTF-8 解码，
    // 失败时仅影响展示；正文内容均为 XML（UTF-8），不受影响。
    const name = utf8Decode(bytes.subarray(p + 46, p + 46 + nameLen));
    // 0xFFFFFFFF 表示真实尺寸在 zip64 extra field 里。发票 OFD 实际不会出现；
    // 出现即按超限拒绝（保守处理，也避免解压炸弹）。
    const size = uncompressedSize === 0xffffffff || compressedSize === 0xffffffff
      ? MAX_TOTAL_DECOMPRESSED + 1
      : uncompressedSize;
    out.push({ name, encrypted: (flag & 0x01) !== 0, uncompressedSize: size });
    p += 46 + nameLen + extraLen + commentLen;
  }
  return out;
}

function normalizeEntryName(raw: string): string | null {
  const name = raw.replace(/\\/g, "/");
  if (name.startsWith("/") || /^[A-Za-z]:\//.test(name)) return null; // 绝对路径
  const segments = name.split("/");
  if (segments.some((s) => s === "..")) return null;
  return segments.filter((s) => s !== "." && s !== "").join("/") || null;
}

function utf8Decode(data: Uint8Array): string {
  return new TextDecoder("utf-8").decode(data);
}

// ─── XML 工具 ────────────────────────────────────────────────────────────

/** 拒绝含 DOCTYPE/外部实体的 XML（XXE 防线；浏览器解析器也不该给机会）。 */
function containsExternalEntity(text: string): boolean {
  return /<!DOCTYPE[\s\S]*?>|<!ENTITY[^>]*\b(SYSTEM|PUBLIC)\b/i.test(text);
}

function parseXml(text: string): Document | null {
  if (containsExternalEntity(text)) return null;
  const doc = new DOMParser().parseFromString(text, "application/xml");
  if (doc.getElementsByTagName("parsererror").length > 0) return null;
  return doc;
}

function localName(el: Element): string {
  return el.localName || el.tagName.split(":").pop() || el.tagName;
}

/** 按文档序收集 叶子标签名 → 首个非空文本值。 */
function collectLeafTags(root: Element, map: Map<string, string>): void {
  for (const child of Array.from(root.children)) {
    const name = localName(child);
    if (child.children.length === 0) {
      const text = (child.textContent ?? "").trim();
      if (text && !map.has(name)) map.set(name, text);
    } else {
      collectLeafTags(child, map);
    }
  }
}

function firstTag(map: Map<string, string>, keys: string[]): string | null {
  for (const k of keys) {
    const v = map.get(k);
    if (v) return v;
  }
  return null;
}

/** 收集 root 子树中所有 localName 匹配的元素（文档序）。 */
function tagsByName(node: Document | Element, name: string): Element[] {
  const root = node.nodeType === 9 ? (node as Document).documentElement : (node as Element);
  if (!root) return [];
  const out: Element[] = [];
  const walk = (el: Element): void => {
    for (const c of Array.from(el.children)) {
      if (localName(c) === name) out.push(c);
      walk(c);
    }
  };
  walk(root);
  return out;
}

// ─── 路径 P0：Attachments EInvoice 结构化 XML ────────────────────────────

function findEInvoiceAttachment(entries: Map<string, Uint8Array>): Element | null {
  const dec = new TextDecoder("utf-8");
  for (const [name, data] of entries) {
    // 只认 Attachments/（含子目录）下的 .xml；Signs/、Stamp/、Res/ 一律跳过。
    if (!/^attachments\//i.test(name)) continue;
    if (!/\.xml$/i.test(name)) continue;
    if (data.byteLength > 4 * 1024 * 1024) continue;
    const doc = parseXml(dec.decode(data));
    if (!doc || !doc.documentElement) continue;
    const rootName = localName(doc.documentElement);
    if (rootName === "EInvoice") return doc.documentElement;
    // 少数包裹层：根不是 EInvoice 但内含 EInvoice。
    const inner = tagsByName(doc, "EInvoice")[0];
    if (inner) return inner;
  }
  return null;
}

function fillFromEInvoice(root: Element, draft: InvoiceDraft): InvoiceDraft {
  const map = new Map<string, string>();
  collectLeafTags(root, map);

  const rawNo = firstTag(map, ["InvoiceNo", "EIINumber", "EInvoiceNumber", "DocumentNumber"]);
  draft.invoiceNo = rawNo ? normalizeInvoiceNo(rawNo) : "";

  const rawCode = firstTag(map, ["InvoiceCode", "FpDm"]);
  draft.invoiceCode = rawCode && /^\d{10,12}$/.test(rawCode.trim()) ? rawCode.trim() : null;

  draft.invoiceType =
    firstTag(map, ["InvoiceType", "ElectronicInvoiceType", "InvoType", "发票种类"]) ?? "电子发票";

  draft.issueDate = toIsoDate(firstTag(map, ["InvoTime", "InvoiceDate", "IssueDate", "RequestTime"]));

  draft.buyer = {
    name: firstTag(map, ["BuyerName", "PurchaserName", "BuyerTitle"]) ?? "",
    taxNo: firstTag(map, ["BuyerTaxId", "BuyerTaxpayerNumber", "PurchaserTaxNo", "BuyerIdNum"]) ?? null,
  };
  draft.seller = {
    name: firstTag(map, ["SellerName", "SellerTitle", "SellerTaxName"]) ?? "",
    taxNo: firstTag(map, ["SellerTaxId", "SellerTaxpayerNumber", "SellerTaxpayerId"]) ?? null,
  };

  const amount = firstTag(map, ["TotalAmWithoutTax", "TotalTaxableAmount", "SumAmount", "TotalAmount"]);
  const taxAmount = firstTag(map, ["TotalTaxAm", "TotalTaxAmount", "SumTaxAmount"]);
  const withTax = firstTag(map, ["TotalAmWithTax", "TotalTaxAfterAmount", "SumPriceTax", "TotalWithTax"]);
  draft.totals = fillTotals(draft, amount, taxAmount, withTax);

  draft.remark = firstTag(map, ["Remark", "Remarks", "Note"]);

  // 明细行：Item / detailItem / Detail 子节点。
  const itemEls = tagsByName(root, "Item");
  const altEls = itemEls.length > 0
    ? itemEls
    : [...tagsByName(root, "detailItem"), ...tagsByName(root, "Detail")];
  for (const el of altEls) {
    if (draft.lines.length >= MAX_LINES) {
      pushIssue(draft, "RESOURCE_EXCEEDED", `明细行数超过 ${MAX_LINES}，已截断`);
      break;
    }
    const im = new Map<string, string>();
    collectLeafTags(el, im);
    const goodsName = firstTag(im, ["GoodsName", "MerchandiseName", "ItemName", "ProductName"]);
    if (!goodsName) continue;
    draft.lines.push({
      goodsName,
      spec: firstTag(im, ["SpecMod", "Specification", "SpecType", "Model"]) ?? null,
      unit: firstTag(im, ["GoodsUnit", "MeasureUnit", "Unit"]) ?? null,
      quantity: firstTag(im, ["GoodsNum", "Quantity", "Num"]) ?? null,
      amount: firstTag(im, ["Amount", "TaxFreeAmount", "Jine"]) ?? "",
      taxRate: normalizeTaxRate(firstTag(im, ["TaxRate", "LevyRate", "TaxRatePercent"]) ?? ""),
      taxAmount: firstTag(im, ["TaxAmount", "Tax", "ShuiE"]) ?? "",
    });
  }

  finalizeDraft(draft, { requireLines: draft.lines.length === 0 });
  return draft;
}

// ─── 路径兜底：Content.xml 文本层 ────────────────────────────────────────

interface TextItem {
  x: number;
  y: number;
  text: string;
}

function boundaryNumbers(value: string | null): [number, number] | null {
  if (!value) return null;
  const parts = value.trim().split(/\s+/).map(Number);
  if (parts.length >= 2 && Number.isFinite(parts[0]) && Number.isFinite(parts[1])) {
    return [parts[0], parts[1]];
  }
  return null;
}

function extractPageItems(contentDoc: Document): TextItem[] {
  const items: TextItem[] = [];
  for (const obj of tagsByName(contentDoc, "TextObject")) {
    const [ox, oy] = boundaryNumbers(obj.getAttribute("boundary")) ?? [0, 0];
    const codes = tagsByName(obj, "TextCode");
    if (codes.length === 0) {
      // 极少数把文本直接放 TextObject 上。
      const t = (obj.textContent ?? "").trim();
      if (t) items.push({ x: ox, y: oy, text: t });
      continue;
    }
    let x0 = ox;
    let y0 = oy;
    for (const code of codes) {
      const own = boundaryNumbers(code.getAttribute("boundary"));
      const ax = code.getAttribute("X");
      const ay = code.getAttribute("Y");
      if (own) {
        x0 = own[0];
        y0 = own[1];
      } else if (ax !== null || ay !== null) {
        x0 = parseFloat(ax ?? "") || x0;
        y0 = parseFloat(ay ?? "") || y0;
      }
      const text = (code.textContent ?? "").replace(/\s+/g, " ").trim();
      if (text) items.push({ x: x0, y: y0, text });
    }
  }
  return items;
}

/** 找齐各页 Content.xml 文本项，按文档页序返回（最多 MAX_PAGES 页）。 */
function collectTextItems(
  entries: Map<string, Uint8Array>,
  draft: InvoiceDraft,
): { pages: string[][]; scanned: boolean } {
  const dec = new TextDecoder("utf-8");

  // 1. 通过 OFD.xml → Document.xml 定位页面顺序。
  let contentPaths: string[] = [];
  const ofdXml = entries.get("OFD.xml");
  let ofdDoc: Document | null = null;
  if (ofdXml) {
    const text = dec.decode(ofdXml);
    if (containsExternalEntity(text)) {
      pushIssue(draft, "UNSUPPORTED_LAYOUT", "OFD.xml 含外部实体引用，已拒绝");
      return { pages: [], scanned: false };
    }
    ofdDoc = parseXml(text);
  }
  if (!ofdDoc || !ofdDoc.documentElement) {
    pushIssue(draft, "UNSUPPORTED_LAYOUT", "OFD.xml 缺失或格式错误");
  } else {
    const nsOk = ofdDoc.documentElement.namespaceURI === OFD_NS || ofdDoc.documentElement.namespaceURI === null;
    if (!nsOk) {
      pushIssue(draft, "UNSUPPORTED_LAYOUT", `OFD.xml 命名空间异常：${ofdDoc.documentElement.namespaceURI}`);
    }
    const docBase = tagsByName(ofdDoc, "DocBase")[0]?.textContent?.trim();
    if (docBase) {
      const docDir = docBase.replace(/\/Document\.xml$/i, "").replace(/\/+$/, "");
      const documentXml = entries.get(joinPath(docDir, "Document.xml"));
      if (documentXml) {
        const docDoc = parseXml(dec.decode(documentXml));
        if (docDoc) {
          const pageEls = tagsByName(docDoc, "Page");
          contentPaths = pageEls.map((p) => {
            const baseLoc = p.getAttribute("BaseLoc") ?? "";
            return joinPath(docDir, baseLoc, "Content.xml");
          });
        }
      }
    }
  }

  // 2. 导航失败时按模式扫描全部 Content.xml。
  if (contentPaths.length === 0) {
    for (const name of entries.keys()) {
      if (/\/Pages\/[^/]+\/Content\.xml$/i.test(name) || /^Doc_\d+\/Pages\/[^/]+\/Content\.xml$/i.test(name)) {
        contentPaths.push(name);
      }
    }
    contentPaths.sort();
  }

  if (contentPaths.length === 0) {
    pushIssue(draft, "SCAN_DETECTED", "未找到任何 OFD 页面内容（Content.xml）");
    return { pages: [], scanned: true };
  }
  if (contentPaths.length > MAX_PAGES) {
    pushIssue(draft, "PARSE_INCOMPLETE", `页面数 ${contentPaths.length} 超过 ${MAX_PAGES}，仅解析前 ${MAX_PAGES} 页`);
    contentPaths = contentPaths.slice(0, MAX_PAGES);
  }

  const pages: string[][] = [];
  let hasText = false;
  for (let i = 0; i < contentPaths.length; i++) {
    const data = entries.get(contentPaths[i]);
    if (!data) continue;
    const contentDoc = parseXml(dec.decode(data));
    if (!contentDoc) continue;
    const items = extractPageItems(contentDoc);
    if (items.length > 0) hasText = true;
    pages.push(groupIntoLines(items));
  }
  if (!hasText) {
    pushIssue(draft, "SCAN_DETECTED", "OFD 无文本层，疑似图片式扫描件");
    return { pages: [], scanned: true };
  }
  return { pages, scanned: false };
}

/** 文本项按 Y 分行（容差 LINE_TOL mm），行内按 X 排序拼接。 */
function groupIntoLines(items: TextItem[]): string[] {
  const sorted = [...items].sort((a, b) => a.y - b.y || a.x - b.x);
  const lines: { y: number; parts: TextItem[] }[] = [];
  for (const it of sorted) {
    const cur = lines[lines.length - 1];
    if (cur && Math.abs(it.y - cur.y) <= LINE_TOL) {
      cur.parts.push(it);
    } else {
      lines.push({ y: it.y, parts: [it] });
    }
  }
  return lines
    .map((l) =>
      l.parts
        .sort((a, b) => a.x - b.x)
        .map((p) => p.text)
        .join(""),
    )
    .filter((s) => s.length > 0);
}

function fillFromTextLayer(entries: Map<string, Uint8Array>, draft: InvoiceDraft): InvoiceDraft {
  const { pages, scanned } = collectTextItems(entries, draft);
  if (scanned) return finalizeDraft(draft, { requireLines: false });

  const allLines = pages.map((ls, pi) => ls.map((l) => ({ line: l, page: pi + 1 }))).flat();

  let partyMode: "" | "buyer" | "seller" = "";
  for (const { line } of allLines) {
    if (line.includes("购买方")) partyMode = "buyer";
    if (line.includes("销售方")) partyMode = "seller";

    if (!draft.invoiceNo) {
      const m = line.match(/发票号码[：:]?\s*(\d{8,20})/);
      if (m) draft.invoiceNo = normalizeInvoiceNo(m[1]);
    }
    if (!draft.invoiceCode) {
      const m = line.match(/发票代码[：:]?\s*(\d{10,12})/);
      if (m) draft.invoiceCode = m[1];
    }
    if (!draft.issueDate) {
      const m = line.match(/开票日期[：:]?\s*([0-9]{4}[年\-/.][0-9]{1,2}[月\-/.][0-9]{1,2}日?)/);
      if (m) draft.issueDate = toIsoDate(m[1]);
    }

    const nameM = line.match(/名称[：:]\s*(.+?)(?=(统一社会信用代码|纳税人识别号|地址|电话|开户行|收款人|复核|开票人|$))/);
    const taxM = line.match(/(统一社会信用代码|纳税人识别号)[：:]?\s*([0-9A-Z]{15,20})/);
    if (partyMode === "buyer") {
      if (!draft.buyer.name && nameM) draft.buyer.name = nameM[1].trim();
      if (!draft.buyer.taxNo && taxM) draft.buyer.taxNo = taxM[2];
    } else if (partyMode === "seller") {
      if (!draft.seller.name && nameM) draft.seller.name = nameM[1].trim();
      if (!draft.seller.taxNo && taxM) draft.seller.taxNo = taxM[2];
    }

    // 合计行：￥金额 ￥税额
    if (!draft.totals.amount) {
      const idx = line.indexOf("合计");
      if (idx >= 0) {
        const nums = line.slice(idx).match(/[¥￥]?\s*(-?\d[\d,]*\.\d{2})/g);
        if (nums && nums.length >= 2) {
          draft.totals.amount = normalizeDecimal(nums[0]);
          draft.totals.taxAmount = normalizeDecimal(nums[1]);
        } else if (nums && nums.length === 1) {
          draft.totals.amount = normalizeDecimal(nums[0]);
        }
      }
    }
    if (!draft.totals.withTax) {
      const m = line.match(/[（(]小写[)）][：:]?\s*[¥￥]?\s*(-?\d[\d,]*\.\d{2})/);
      if (m) draft.totals.withTax = normalizeDecimal(m[1]);
    }
  }

  // 明细行：找表头「项目名称」行，其后按 *分类*品名 + 金额/税率/税额 收尾的行。
  let inTable = false;
  for (const { line, page } of allLines) {
    if (line.includes("项目名称") && (line.includes("数量") || line.includes("金额"))) {
      inTable = true;
      continue;
    }
    if (inTable) {
      if (line.includes("合计") || line.includes("价税合计") || line.includes("开票人")) {
        inTable = false;
        continue;
      }
      const lineObj = parseTextDetailLine(line);
      if (lineObj) {
        if (draft.lines.length >= MAX_LINES) {
          pushIssue(draft, "RESOURCE_EXCEEDED", `明细行数超过 ${MAX_LINES}，已截断`, { page });
          break;
        }
        draft.lines.push(lineObj);
      }
    }
  }
  if (inTable && draft.lines.length === 0) {
    pushIssue(draft, "PARSE_INCOMPLETE", "识别到明细表头但未能解析出明细行，请人工核对");
  }

  if (!draft.invoiceType) draft.invoiceType = "电子发票";

  return finalizeDraft(draft, { requireLines: draft.lines.length === 0 });
}

/** 兜底明细行：*分类*品名 …… 金额 税率 税额。 */
function parseTextDetailLine(line: string): DraftLine | null {
  const m = line.match(
    /^(\*\S+?\*\S+?)\s*(.*?)\s*(-?\d[\d,]*\.\d{2})\s+(\d+(?:\.\d+)?%|不征税|免税|普通零税率)\s*(-?\d[\d,]*\.\d{2})/,
  );
  if (!m) return null;
  const middle = m[2] ?? "";
  const qtyM = middle.match(/(^|\s)(-?\d[\d,]*(?:\.\d+)?)(?=\s|$)/);
  const unitM = middle.match(/(米|千克|吨|件|个|台|套|张|只|部|辆|次|份|箱|平方米|立方米|千瓦|度|小时|天|月|年|人)/);
  return {
    goodsName: m[1],
    spec: null,
    unit: unitM ? unitM[1] : null,
    quantity: qtyM ? qtyM[2] : null,
    amount: normalizeDecimal(m[3]),
    taxRate: normalizeTaxRate(m[4]),
    taxAmount: normalizeDecimal(m[5]),
  };
}

// ─── 公共收尾与工具 ──────────────────────────────────────────────────────

function emptyDraft(sourceFile: string): InvoiceDraft {
  const d = new Date();
  return {
    clientId: `ofd-${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 8)}`,
    format: "ofd",
    sourceFile,
    invoiceType: "",
    invoiceCode: null,
    invoiceNo: "",
    issueDate: "",
    inputDate: `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`,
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

function pushIssue(draft: InvoiceDraft, code: DraftIssueCode, message: string, extra?: { field?: string; page?: number }): void {
  const issue: DraftIssue = { code, message, ...extra };
  draft.issues.push(issue);
}

function fillTotals(draft: InvoiceDraft, amount: string | null, taxAmount: string | null, withTax: string | null): Totals {
  const t: Totals = {
    amount: amount ? normalizeDecimal(amount) : "",
    taxAmount: taxAmount ? normalizeDecimal(taxAmount) : "",
    withTax: withTax ? normalizeDecimal(withTax) : "",
  };
  // 价税合计缺失但前两项可解析时按分求和补齐。
  if (!t.withTax) {
    const a = parseAmountToCents(t.amount);
    const x = parseAmountToCents(t.taxAmount);
    if (a !== null && x !== null) {
      const sum = a + x;
      const sign = sum < 0 ? "-" : "";
      const abs = Math.abs(sum);
      t.withTax = `${sign}${Math.floor(abs / 100)}.${String(abs % 100).padStart(2, "0")}`;
    }
  }
  if (!t.amount) pushIssue(draft, "MISSING_FIELD", "未解析到合计金额", { field: "totals.amount" });
  if (!t.taxAmount) pushIssue(draft, "MISSING_FIELD", "未解析到合计税额", { field: "totals.taxAmount" });
  if (!t.withTax) pushIssue(draft, "MISSING_FIELD", "未解析到价税合计", { field: "totals.withTax" });
  return t;
}

function finalizeDraft(draft: InvoiceDraft, opts: { requireLines: boolean }): InvoiceDraft {
  if (!draft.invoiceNo) {
    pushIssue(draft, "MISSING_FIELD", "未解析到发票号码", { field: "invoiceNo" });
  } else if (draft.invoiceNo.length !== 8 && draft.invoiceNo.length !== 20) {
    pushIssue(draft, "PARSE_INCOMPLETE", `发票号码长度异常（${draft.invoiceNo.length} 位），请人工核对`, { field: "invoiceNo" });
  }
  if (!draft.issueDate) {
    pushIssue(draft, "MISSING_FIELD", "未解析到开票日期", { field: "issueDate" });
  }
  if (!draft.buyer.name) {
    pushIssue(draft, "MISSING_FIELD", "未解析到购买方名称", { field: "buyer.name" });
  }
  if (!draft.seller.name) {
    pushIssue(draft, "MISSING_FIELD", "未解析到销售方名称", { field: "seller.name" });
  }
  if (opts.requireLines && draft.lines.length === 0) {
    pushIssue(draft, "PARSE_INCOMPLETE", "未解析到发票明细行，请人工核对");
  }
  return draft;
}

/** 2024年07月11日 / 2024-07-11 15:00:00 / 20240711 → 2024-07-11；异常返回空串。 */
function toIsoDate(raw: string | null): string {
  if (!raw) return "";
  const m = raw.match(/(\d{4})\D?\s?(\d{1,2})\D?\s?(\d{1,2})/);
  if (!m) return "";
  const y = Number(m[1]);
  const mo = Number(m[2]);
  const d = Number(m[3]);
  if (y < 1990 || y > 2100 || mo < 1 || mo > 12 || d < 1 || d > 31) return "";
  return `${y}-${String(mo).padStart(2, "0")}-${String(d).padStart(2, "0")}`;
}

/** 税率统一为百分数字符串："0.06" → "6%"，"13%" 原样，非数值原样。 */
function normalizeTaxRate(raw: string): string {
  const s = raw.trim();
  if (!s) return "";
  if (s.includes("%")) return s;
  const n = Number(s);
  if (Number.isFinite(n)) {
    if (n >= 0 && n < 1) {
      const pct = Math.round(n * 10000) / 100;
      return `${pct}%`;
    }
    if (n >= 1 && n <= 100) return `${n}%`;
  }
  return s;
}

function joinPath(...parts: string[]): string {
  return parts
    .filter((p) => p && p !== ".")
    .map((p) => p.replace(/^\/+|\/+$/g, ""))
    .join("/");
}
