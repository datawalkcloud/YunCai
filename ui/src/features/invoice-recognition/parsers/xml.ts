/**
 * 浏览器端中国增值税发票 XML 解析：XML 文本 → InvoiceDraft。
 *
 * 支持三类结构，按优先级探测：
 *  1. 数电票（chinatax 命名空间，根元素 <EInvoice> / <发票>，
 *     Header / Buyer / Seller / BasicItemInfo / IssuItemInformation）；
 *  2. 金税盘/税控盘经典导出（<VATInvoice> / <Invoice>，InvoiceHeader / InvoiceDetail）；
 *  3. 通用兜底：在全树内按可识别标签名（票号、日期、金额、购销方）尽力提取。
 *
 * 未知结构不抛异常，返回带 UNSUPPORTED_LAYOUT 问题的草稿供人工处理。
 */

import { normalizeInvoiceNo, parseAmountToCents } from "../normalize";
import { LIMITS } from "../limits";
import type { DraftIssue, DraftLine, InvoiceDraft, Party, Totals } from "../types";

// ─── 候选标签表（一律与 localName 的小写形式比较） ────────────────────

/** 明细行数上限，与全局资源限制保持一致。 */
const MAX_LINES = LIMITS.maxLinesPerInvoice;

/** DTD / 实体声明一律拒绝解析，防 XXE 与实体膨胀（billion laughs）。 */
const DTD_PATTERN = /<!DOCTYPE|<!ENTITY|<!ELEMENT|<!ATTLIST/i;

/** 已知可识别的根元素（不区分大小写）。不在表内仍走通用提取，但记 UNSUPPORTED_LAYOUT。 */
const KNOWN_ROOTS = new Set([
  "einvoice",
  "发票",
  "invoice",
  "vatinvoice",
  "paperinvoice",
  "electronicinvoice",
  "fpxx",
  "datagram",
]);

/** 数电票常用票号标签。 */
const DIGITAL_NO_TAGS = ["invono", "einvoicecode", "billnum", "fapiaono", "发票号码"];
/** 金税盘经典票号标签。 */
const CLASSIC_NO_TAGS = ["invoiceno", "invoicenumber", "发票号"];
const INVOICE_CODE_TAGS = [
  "invoicecode",
  "invocecode", // 部分税控软件导出历史拼写
  "invcod",
  "fapiaocode",
  "发票代码",
];
const DATE_TAGS = [
  "invoicedate",
  "issuedate",
  "issuetime",
  "issuebilltime",
  "billdate",
  "recertime",
  "开票日期",
];
const INVOICE_TYPE_TAGS = [
  "invoicetypecode",
  "invoicetype",
  "invtype",
  "billtype",
  "发票种类",
  "发票类型",
];
const REMARK_TAGS = ["remark", "bz", "备注"];

// 购销方：先找作用域节点，作用域内再找通用字段；作用域缺失时全局找带方别前缀的标签。
const BUYER_SCOPES = ["buyer", "buyerinformation", "buyerinfo", "purchaser", "购买方"];
const SELLER_SCOPES = ["seller", "sellerinformation", "sellerinfo", "vendor", "销售方", "卖方"];
const PARTY_NAME_GENERIC = ["name", "mc", "纳税人名称", "名称"];
const PARTY_TAX_GENERIC = ["taxno", "idnum", "nsrsbh", "registerNo".toLowerCase(), "纳税人识别号", "税号"];
const BUYER_NAME_TAGS = ["buyername", "purchasername", "购买方名称", "购货单位", "买方名称"];
const SELLER_NAME_TAGS = ["sellername", "vendorname", "销售方名称", "销货单位", "卖方名称"];
const BUYER_TAX_TAGS = ["buyertaxno", "buyerno", "purchasertaxno", "buyerregisterno", "购买方纳税人识别号"];
const SELLER_TAX_TAGS = ["sellertaxno", "sellerno", "vendorregisterno", "销售方纳税人识别号"];

// 三项合计（不含税金额 / 税额 / 价税合计）。三组候选刻意使用不同字符串，避免互相误匹配。
const TOTAL_AMOUNT_TAGS = [
  "totaltaxfreeamount",
  "invtotaltaxfreeamount",
  "totalprice",
  "invoiceamount",
  "合计金额",
  "不含税金额合计",
];
const TOTAL_TAX_TAGS = [
  "totaltax",
  "invtaxtotal",
  "taxtotalamount",
  "sumtax",
  "合计税额",
  "税额合计",
];
const TOTAL_WITH_TAX_TAGS = [
  "totaltax-includedamount", // <TotalTax-includedAmount>
  "totaltaxincludedamount",
  "pricetaxsum",
  "价税合计",
  "taxincludedamount",
];

// 明细行字段。
const ITEM_NAME_TAGS = [
  "itemname",
  "goodsname",
  "merchandisename",
  "productname",
  "项目名称",
  "货物名称",
  "商品名称",
  "品名",
  "name",
];
const ITEM_SPEC_TAGS = ["specmodel", "ggxh", "specification", "spec", "规格型号"];
const ITEM_UNIT_TAGS = ["meaunits", "unit", "dw", "计量单位", "单位"];
const ITEM_QTY_TAGS = ["num", "quantity", "qty", "count", "数量"];
const ITEM_AMOUNT_TAGS = ["taxfreeamount", "amount", "detailamount", "jine", "金额"];
const ITEM_RATE_TAGS = ["taxrate", "taxratio", "sl", "税率"];
const ITEM_TAX_TAGS = ["taxamount", "detailtax", "tax", "se", "税额"];

/** 明细行容器标签（按深度优先收集，保留最深匹配即真实行节点）。 */
const ITEM_TAGS = [
  "issuiteminformation",
  "invoiceitemdetail",
  "invoicedetail",
  "invoiceitem",
  "itemdetail",
  "detailitem",
  "item",
  "goods",
  "明细",
  "项目",
];
/** 兜底：若没匹配到行标签，把明细容器的直接子元素当行。 */
const ITEM_CONTAINER_TAGS = ["basiciteminfo", "invoiceitems", "invoicedetails", "details", "items", "明细"];

type Schema = "digital" | "classic" | "generic";

// ─── 通用 DOM 工具 ──────────────────────────────────────────────────────

function nn<T>(v: T | null | undefined): T | null {
  return v ?? null;
}

/** 深度优先收集全部子元素（不含 root 自身时用调用方控制）。 */
function walkElements(root: Element, visit: (el: Element) => void): void {
  for (let i = 0; i < root.children.length; i++) {
    const child = root.children[i];
    visit(child);
    walkElements(child, visit);
  }
}

/**
 * 在 scope 子树内（含 scope 自身）按候选标签找第一个非空文本。
 * 候选顺序即优先级：rank 小的标签胜出，同级取文档序在前者。
 */
function findText(scope: Element, candidates: readonly string[]): string | null {
  let best: string | null = null;
  let bestRank = candidates.length;
  const visit = (el: Element) => {
    const rank = candidates.indexOf(el.localName.toLowerCase());
    if (rank >= 0 && rank < bestRank) {
      const text = (el.textContent ?? "").trim();
      if (text) {
        best = text;
        bestRank = rank;
      }
    }
  };
  visit(scope);
  walkElements(scope, visit);
  return best;
}

/** 找第一个名称匹配的作用域节点（深度优先）。 */
function findScope(root: Element, names: readonly string[]): Element | null {
  let found: Element | null = null;
  const visit = (el: Element) => {
    if (found) return;
    if (names.includes(el.localName.toLowerCase())) found = el;
  };
  visit(root);
  if (!found) walkElements(root, visit);
  return found;
}

// ─── 数值 / 日期归一 ────────────────────────────────────────────────────

/** 去货币符号与千分位，校验十进制格式。不四舍五入、不截断，原样返回字符串。 */
function cleanAmount(raw: string | null): string | null {
  if (!raw) return null;
  const s = raw.replace(/[¥￥$,\s\u00a0，]/g, "");
  return /^-?\d+(\.\d+)?$/.test(s) ? s : null;
}

/**
 * 税率归一为百分数口径的十进制字符串：
 * XML 可能写 0.13（小数）或 13（百分数）。0 < v ≤ 1 时按小数处理乘 100（字符串移位，避免浮点误差）。
 * "13%" 先去 % 再走同一路径。
 */
function normalizeTaxRate(raw: string | null): string {
  if (!raw) return "";
  const s = raw.replace(/[％%\s]/g, "");
  if (!/^-?\d+(\.\d+)?$/.test(s)) return raw.trim();
  const n = Number(s);
  if (n > 0 && n <= 1) return shiftDecimalRight(s, 2);
  return s;
}

/** 字符串小数点右移 n 位（"0.13" → "13"，"0.015" → "1.5"），全程不走浮点。 */
function shiftDecimalRight(s: string, places: number): string {
  const m = /^(-?)(\d+)(?:\.(\d+))?$/.exec(s);
  if (!m) return s;
  const [, sign, intPart, decPart = ""] = m;
  if (decPart.length >= places) {
    const newInt = intPart + decPart.slice(0, places);
    const newDec = decPart.slice(places).replace(/0+$/, "");
    const trimmed = newInt.replace(/^0+(?=\d)/, "");
    return sign + (newDec ? `${trimmed}.${newDec}` : trimmed);
  }
  const merged = (intPart + decPart + "0".repeat(places - decPart.length)).replace(/^0+(?=\d)/, "");
  return sign + merged;
}

/** 用分为单位求和（依赖 parseAmountToCents，两位小数内精确），任一值非法则返回 null。 */
function sumDecimals(values: string[]): string | null {
  let totalCents = 0;
  for (const v of values) {
    const cents = parseAmountToCents(v);
    if (cents === null) return null;
    totalCents += cents;
  }
  const sign = totalCents < 0 ? "-" : "";
  const abs = Math.abs(totalCents);
  return `${sign}${Math.floor(abs / 100)}.${String(abs % 100).padStart(2, "0")}`;
}

/** 明细某列全非空时求和；有空值或空行集返回 null（不可信推导）。 */
function sumLineField(lines: DraftLine[], pick: (l: DraftLine) => string): string | null {
  if (lines.length === 0) return null;
  const values = lines.map(pick);
  if (values.some((v) => v === "")) return null;
  return sumDecimals(values);
}

function pad2(v: string | number): string {
  return String(v).padStart(2, "0");
}

/** 开票日期归一为 YYYY-MM-DD；支持 2025-08-11 / 2025/8/11 / 2025年8月11日 / 20250811 / 时间戳前缀。 */
function normalizeDate(raw: string | null): string | null {
  if (!raw) return null;
  const s = raw.trim();
  let parts: [string, string, string] | null = null;
  const m = /^(\d{4})\D+(\d{1,2})\D+(\d{1,2})/.exec(s);
  if (m) {
    parts = [m[1], m[2], m[3]];
  } else {
    const digits = s.replace(/\D/g, "");
    if (digits.length >= 8) parts = [digits.slice(0, 4), digits.slice(4, 6), digits.slice(6, 8)];
  }
  if (!parts) return null;
  const month = Number(parts[1]);
  const day = Number(parts[2]);
  if (!Number.isFinite(month) || month < 1 || month > 12) return null;
  if (!Number.isFinite(day) || day < 1 || day > 31) return null;
  return `${parts[0]}-${pad2(parts[1])}-${pad2(parts[2])}`;
}

function todayString(): string {
  const d = new Date();
  return `${d.getFullYear()}-${pad2(d.getMonth() + 1)}-${pad2(d.getDate())}`;
}

// ─── 结构探测与明细收集 ─────────────────────────────────────────────────

/** 按根元素与命名空间判定结构类型，决定候选标签优先级。 */
function detectSchema(root: Element): Schema {
  const local = root.localName.toLowerCase();
  const ns = (root.namespaceURI ?? "").toLowerCase();
  if (local === "einvoice" || local === "发票" || ns.includes("chinatax") || ns.includes("tax.gov.cn")) {
    return "digital";
  }
  if (local === "vatinvoice" || local === "invoice" || local === "fpxx") {
    return "classic";
  }
  // 根元素未知但内部出现标志性节点时仍按对应结构处理。
  if (findScope(root, ["issuiteminformation"])) return "digital";
  if (findScope(root, ["invoiceheader", "invoicedetails"])) return "classic";
  return "generic";
}

/** 收集明细行元素：优先行标签的最深匹配；否则取明细容器的直接子元素。 */
function collectItemElements(root: Element): Element[] {
  const matches: Element[] = [];
  const collect = (el: Element) => {
    if (ITEM_TAGS.includes(el.localName.toLowerCase())) matches.push(el);
  };
  walkElements(root, collect);
  if (matches.length > 0) {
    // 去掉包含其他匹配项的外层容器节点，只保留最深的行节点。
    return matches.filter((a) => !matches.some((b) => b !== a && a.contains(b)));
  }
  const container = findScope(root, ITEM_CONTAINER_TAGS);
  if (container) {
    return Array.from(container.children);
  }
  return [];
}

function extractParty(root: Element, side: "buyer" | "seller", issues: DraftIssue[]): Party {
  const field = side === "buyer" ? "buyer" : "seller";
  const scope = findScope(root, side === "buyer" ? BUYER_SCOPES : SELLER_SCOPES);
  const nameTags = side === "buyer" ? BUYER_NAME_TAGS : SELLER_NAME_TAGS;
  const taxTags = side === "buyer" ? BUYER_TAX_TAGS : SELLER_TAX_TAGS;

  let name: string | null = null;
  let taxNo: string | null = null;
  if (scope) {
    // 作用域内标签往往没有方别前缀（如 <Buyer><Name>…<TaxNo>…）。
    name = findText(scope, [...PARTY_NAME_GENERIC, ...nameTags]);
    taxNo = findText(scope, [...PARTY_TAX_GENERIC, ...taxTags]);
  }
  if (!name) name = findText(root, nameTags);
  if (!taxNo) taxNo = findText(root, taxTags);

  const trimmedName = name?.trim() ?? "";
  const normalizedTaxNo = (taxNo ?? "").replace(/\s+/g, "").toUpperCase();

  if (!trimmedName) {
    issues.push({
      code: "MISSING_FIELD",
      field: `${field}.name`,
      message: side === "buyer" ? "未解析到购买方名称" : "未解析到销售方名称",
    });
  }
  return { name: trimmedName, taxNo: normalizedTaxNo || null };
}

/** 从标记文本推断专/普：文字标记优先，其次数电票种类代码 01/02。 */
function mapInvoiceType(source: string | null): string | null {
  if (!source) return null;
  const s = source.trim();
  if (!s) return null;
  if (s.includes("专")) return "增值税专用发票";
  if (s.includes("普")) return "增值税普通发票";
  if (s === "01") return "增值税专用发票";
  if (s === "02") return "增值税普通发票";
  return null;
}

// ─── 入口 ───────────────────────────────────────────────────────────────

export function parseXml(xmlText: string, sourceFile: string): InvoiceDraft {
  const draft: InvoiceDraft = {
    clientId: "xml-" + Date.now().toString(36) + "-" + Math.random().toString(36).slice(2, 8),
    format: "xml",
    sourceFile,
    invoiceType: "增值税普通发票",
    invoiceCode: null,
    invoiceNo: "",
    issueDate: "",
    inputDate: todayString(),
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
  const issues = draft.issues;

  // 1) 安全闸门：先于任何 XML 解析拒绝 DTD / 实体声明。
  if (DTD_PATTERN.test(xmlText)) {
    issues.push({
      code: "RESOURCE_EXCEEDED",
      message: "XML 包含 DTD 或实体声明，出于安全考虑（防 XXE/实体膨胀）已拒绝解析",
    });
    return draft;
  }

  // 2) 浏览器 DOMParser 解析；结构非法直接返回带问题的草稿。
  let doc: Document;
  try {
    doc = new DOMParser().parseFromString(xmlText, "application/xml");
  } catch {
    issues.push({ code: "UNSUPPORTED_LAYOUT", message: "XML 无法解析" });
    return draft;
  }
  const parseError = doc.getElementsByTagName("parsererror")[0];
  if (parseError) {
    issues.push({
      code: "UNSUPPORTED_LAYOUT",
      message: `XML 格式非法：${(parseError.textContent ?? "").replace(/\s+/g, " ").trim().slice(0, 120)}`,
    });
    return draft;
  }
  const root = doc.documentElement;
  if (!root) {
    issues.push({ code: "UNSUPPORTED_LAYOUT", message: "XML 缺少根元素" });
    return draft;
  }

  // 3) 结构探测：决定票号候选标签优先级；未知根仍尽力提取但明确标记。
  const schema = detectSchema(root);
  if (!KNOWN_ROOTS.has(root.localName.toLowerCase())) {
    issues.push({
      code: "UNSUPPORTED_LAYOUT",
      message: `未识别的 XML 根元素 <${root.localName}>，已按通用标签尽力提取，请人工核对全单`,
    });
  }
  const noTags = schema === "classic" ? [...CLASSIC_NO_TAGS, ...DIGITAL_NO_TAGS] : [...DIGITAL_NO_TAGS, ...CLASSIC_NO_TAGS];

  // 4) 票面头字段。
  const rawNo = findText(root, noTags);
  if (rawNo) {
    // 归一后仍是字符串，前导零自然保留。
    draft.invoiceNo = normalizeInvoiceNo(rawNo);
  }
  if (!draft.invoiceNo) {
    issues.push({ code: "MISSING_FIELD", field: "invoiceNo", message: "未解析到发票号码" });
  }

  const rawCode = findText(root, INVOICE_CODE_TAGS);
  const code = (rawCode ?? "").replace(/\s+/g, "");
  draft.invoiceCode = code && code !== draft.invoiceNo ? code : null;

  const rawDate = findText(root, DATE_TAGS);
  if (rawDate) {
    const date = normalizeDate(rawDate);
    if (date) {
      draft.issueDate = date;
    } else {
      issues.push({
        code: "PARSE_INCOMPLETE",
        field: "issueDate",
        message: `开票日期「${rawDate}」无法识别为 YYYY-MM-DD，请人工修正`,
      });
    }
  } else {
    issues.push({ code: "MISSING_FIELD", field: "issueDate", message: "未解析到开票日期" });
  }

  const typeFromTag = mapInvoiceType(findText(root, INVOICE_TYPE_TAGS));
  const typeFromText = typeFromTag ?? mapInvoiceType(xmlText.slice(0, 4000));
  if (typeFromText) {
    draft.invoiceType = typeFromText;
  } else {
    issues.push({
      code: "PARSE_INCOMPLETE",
      field: "invoiceType",
      message: "XML 中未找到专/普标记，默认按增值税普通发票处理，请人工确认",
    });
  }

  draft.buyer = extractParty(root, "buyer", issues);
  draft.seller = extractParty(root, "seller", issues);

  const remark = findText(root, REMARK_TAGS);
  draft.remark = nn(remark?.trim() || null);

  // 5) 明细行。
  let truncated = false;
  for (const el of collectItemElements(root)) {
    if (draft.lines.length >= MAX_LINES) {
      truncated = true;
      break;
    }
    const goodsName = (findText(el, ITEM_NAME_TAGS) ?? "").trim();
    const amount = cleanAmount(findText(el, ITEM_AMOUNT_TAGS));
    if (!goodsName && amount === null) continue; // 无名称且无金额：噪声节点

    const lineIndex = draft.lines.length;
    if (!goodsName) {
      issues.push({
        code: "MISSING_FIELD",
        field: `lines[${lineIndex}].goodsName`,
        lineIndex,
        message: "明细行缺少货物/服务名称",
      });
    }
    if (amount === null) {
      issues.push({
        code: "MISSING_FIELD",
        field: `lines[${lineIndex}].amount`,
        lineIndex,
        message: "明细行金额缺失或格式非法",
      });
    }
    const rateRaw = findText(el, ITEM_RATE_TAGS);
    const taxRate = normalizeTaxRate(rateRaw);
    if (taxRate && !/^-?\d+(\.\d+)?$/.test(taxRate)) {
      issues.push({
        code: "TAX_RATE_AMBIGUOUS",
        field: `lines[${lineIndex}].taxRate`,
        lineIndex,
        message: `税率「${taxRate}」不是可识别的数值（小数或百分数口径均不成立），请人工确认`,
      });
    }

    draft.lines.push({
      goodsName,
      spec: nn(findText(el, ITEM_SPEC_TAGS)?.trim() || null),
      unit: nn(findText(el, ITEM_UNIT_TAGS)?.trim() || null),
      quantity: nn(findText(el, ITEM_QTY_TAGS)?.trim() || null),
      amount: amount ?? "",
      taxRate,
      taxAmount: cleanAmount(findText(el, ITEM_TAX_TAGS)) ?? "",
    });
  }
  if (truncated) {
    issues.push({
      code: "RESOURCE_EXCEEDED",
      message: `明细超过 ${MAX_LINES} 行上限，已截断`,
    });
  }
  if (draft.lines.length === 0) {
    issues.push({ code: "MISSING_FIELD", field: "lines", message: "未解析到任何发票明细行" });
  }

  // 6) 三项合计：票面标签优先，缺失时用明细求和（全为两位小数才可信）。
  const totals: Totals = {
    amount: cleanAmount(findText(root, TOTAL_AMOUNT_TAGS)) ?? "",
    taxAmount: cleanAmount(findText(root, TOTAL_TAX_TAGS)) ?? "",
    withTax: cleanAmount(findText(root, TOTAL_WITH_TAX_TAGS)) ?? "",
  };
  if (!totals.amount) totals.amount = sumLineField(draft.lines, (l) => l.amount) ?? "";
  if (!totals.taxAmount) totals.taxAmount = sumLineField(draft.lines, (l) => l.taxAmount) ?? "";
  if (!totals.withTax && totals.amount && totals.taxAmount) {
    totals.withTax = sumDecimals([totals.amount, totals.taxAmount]) ?? "";
  }
  draft.totals = totals;

  return draft;
}
