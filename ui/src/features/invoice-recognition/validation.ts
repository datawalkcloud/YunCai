import type { InvoiceDraft, DraftIssue, ValidationResult } from "./types";
import { normalizeInvoiceNo, parseAmountToCents } from "./normalize";

/**
 * 对草稿执行本地校验（设计文档 §5），返回是否可提交及具体问题。
 * 纯函数，不依赖外部状态。
 */
export function validateDraft(draft: InvoiceDraft): ValidationResult {
  const issues: DraftIssue[] = [...draft.issues];

  if (!draft.invoiceNo || normalizeInvoiceNo(draft.invoiceNo).length === 0) {
    issues.push(missing("invoiceNo", "发票号码不能为空。"));
  } else if (normalizeInvoiceNo(draft.invoiceNo).length > 50) {
    issues.push({ code: "MISSING_FIELD", message: "发票号码超过 50 个字符。", field: "invoiceNo" });
  }

  if (!draft.issueDate || !/^\d{4}-\d{2}-\d{2}$/.test(draft.issueDate)) {
    issues.push(missing("issueDate", "开票日期格式无效。"));
  }

  if (!draft.invoiceType) {
    issues.push(missing("invoiceType", "发票种类未识别。"));
  } else if (draft.invoiceType.includes("未开具") || draft.invoiceType.includes("未取得")) {
    issues.push({
      code: "UNSUPPORTED_LAYOUT",
      message: "识别导入不支持「未开具/未取得」占位发票。",
      field: "invoiceType",
    });
  }

  if (!draft.buyer.name) {
    issues.push(missing("buyer.name", "购买方名称缺失。"));
  }
  if (!draft.seller.name) {
    issues.push(missing("seller.name", "销售方名称缺失。"));
  }

  validateAmounts(draft, issues);
  validateLines(draft, issues);

  // 可提交 = 无问题，或剩余问题全部被用户显式确认（税号缺失 / 1 分级尾差）。
  const submittable =
    issues.length === 0 ||
    issues.every((i) => hasConfirmation(draft, i));

  return {
    level: issues.length === 0 ? "ok" : submittable ? "warning" : "error",
    issues,
    submittable,
  };
}

function validateAmounts(draft: InvoiceDraft, issues: DraftIssue[]): void {
  const amountC = parseAmountToCents(draft.totals.amount);
  const taxC = parseAmountToCents(draft.totals.taxAmount);
  const withTaxC = parseAmountToCents(draft.totals.withTax);

  if (amountC === null) {
    issues.push({ code: "MISSING_FIELD", message: "票面不含税金额格式无效。", field: "totals.amount" });
    return;
  }
  if (taxC === null) {
    issues.push({ code: "MISSING_FIELD", message: "票面税额格式无效。", field: "totals.taxAmount" });
    return;
  }
  if (withTaxC === null) {
    issues.push({ code: "MISSING_FIELD", message: "票面价税合计格式无效。", field: "totals.withTax" });
    return;
  }

  if (amountC + taxC !== withTaxC) {
    issues.push({
      code: "MISSING_FIELD",
      message: `不含税金额 + 税额 (${(amountC + taxC) / 100}) ≠ 价税合计 (${withTaxC / 100})。`,
      field: "totals.withTax",
    });
  }
}

function validateLines(draft: InvoiceDraft, issues: DraftIssue[]): void {
  if (draft.lines.length === 0) {
    issues.push(missing("lines", "至少需要一行商品明细。"));
    return;
  }

  let sumAmount = 0;
  let sumTax = 0;

  for (let i = 0; i < draft.lines.length; i++) {
    const line = draft.lines[i];
    const a = parseAmountToCents(line.amount);
    const t = parseAmountToCents(line.taxAmount);
    const r = parseTaxRate(line.taxRate);

    if (!line.goodsName) {
      issues.push({ code: "MISSING_FIELD", message: `第 ${i + 1} 行商品名称为空。`, field: `lines[${i}].goodsName`, lineIndex: i });
    }
    if (a === null || a <= 0) {
      issues.push({ code: "MISSING_FIELD", message: `第 ${i + 1} 行金额须为正数。`, field: `lines[${i}].amount`, lineIndex: i });
    }
    if (t === null || t < 0) {
      issues.push({ code: "MISSING_FIELD", message: `第 ${i + 1} 行税额须 ≥ 0。`, field: `lines[${i}].taxAmount`, lineIndex: i });
    }
    if (r === null) {
      // 解析器已按 §4 统一为百分数口径；0.5%、1.5% 等征收率合法，≤1 不再视为小数口径重放大。
      issues.push({ code: "TAX_RATE_AMBIGUOUS", message: `第 ${i + 1} 行税率「${line.taxRate || "空"}」不是 0–100 的可识别数值（免税/不征税不得自动按 0 处理），请人工确认。`, field: `lines[${i}].taxRate`, lineIndex: i });
    } else if (r < 0 || r > 100) {
      issues.push({ code: "TAX_RATE_AMBIGUOUS", message: `第 ${i + 1} 行税率须在 0–100 之间。`, field: `lines[${i}].taxRate`, lineIndex: i });
    }

    // 行级参考值（设计 §5）：ref = round(行金额 × 税率 ÷ 100, 2)，差 1 分须确认保留票面值，更大差异整票拦截。
    if (a !== null && t !== null && r !== null && r >= 0 && r <= 100) {
      if (r === 0 && t > 0) {
        issues.push({ code: "MISSING_FIELD", message: `第 ${i + 1} 行税率为 0 但税额非零，请核对票面后人工处理。`, field: `lines[${i}].taxAmount`, lineIndex: i });
      } else {
        const ref = Math.round((a * r) / 100);
        const diff = Math.abs(t - ref);
        if (diff > 1) {
          issues.push({ code: "MISSING_FIELD", message: `第 ${i + 1} 行税额 ${(t / 100).toFixed(2)} 与金额×税率参考值 ${(ref / 100).toFixed(2)} 差 ${(diff / 100).toFixed(2)}，超出 1 分，请核对票面。`, field: `lines[${i}].taxAmount`, lineIndex: i });
        } else if (diff === 1 && !draft.confirmations.has("taxRounding")) {
          issues.push({ code: "PARSE_INCOMPLETE", message: `第 ${i + 1} 行税额与金额×税率差 1 分（票面为准），确认保留票面原值。`, field: `lines[${i}].taxAmount`, lineIndex: i });
        }
      }
    }

    if (a !== null) sumAmount += a;
    if (t !== null) sumTax += t;
  }

  if (sumAmount === 0 || sumTax === 0) {
    return;
  }

  const totalAmountC = parseAmountToCents(draft.totals.amount);
  const totalTaxC = parseAmountToCents(draft.totals.taxAmount);
  const totalWithTaxC = parseAmountToCents(draft.totals.withTax);
  if (totalAmountC === null || totalTaxC === null || totalWithTaxC === null) {
    return;
  }

  // 不含税金额：精确比较（±1 分）
  const amountDiff = Math.abs(sumAmount - totalAmountC);
  if (amountDiff > 1) {
    issues.push({
      code: "MISSING_FIELD",
      message: `Σ行金额 ${(sumAmount / 100).toFixed(2)} ≠ 票面不含税额 ${(totalAmountC / 100).toFixed(2)}，差 ${(amountDiff / 100).toFixed(2)}。`,
      field: "totals.amount",
    });
  }

  // 税额：容差 = max(行数, 1) × 1 分
  const taxTolerance = Math.max(draft.lines.length, 1);
  const taxDiff = Math.abs(sumTax - totalTaxC);
  if (taxDiff > taxTolerance) {
    issues.push({
      code: "MISSING_FIELD",
      message: `Σ行税额 ${(sumTax / 100).toFixed(2)} 与票面税额 ${(totalTaxC / 100).toFixed(2)} 差 ${(taxDiff / 100).toFixed(2)}，超出容差 ${(taxTolerance / 100).toFixed(2)}。`,
      field: "totals.taxAmount",
    });
  } else if (taxDiff > 0 && !draft.confirmations.has("taxRounding")) {
    issues.push({
      code: "PARSE_INCOMPLETE",
      message: `Σ行税额与票面税额差 ${(taxDiff / 100).toFixed(2)}（逐行四舍五入累积尾差），确认保留票面原值。`,
      field: "totals.taxAmount",
    });
  }
}

function parseTaxRate(s: string): number | null {
  if (!s) return null;
  const cleaned = s.replace(/[％%\s]/g, "");
  if (!/^-?\d+(\.\d+)?$/.test(cleaned)) return null;
  return Number(cleaned);
}

/** 提交口径：仅去 % 并规范数字形式，禁止任何单位换算（归一唯一入口在 normalize.ts，解析阶段已完成）。 */
function normalizeTaxRateForApi(s: string): string {
  const cleaned = s.replace(/[％%\s]/g, "");
  return /^-?\d+(\.\d+)?$/.test(cleaned) ? cleaned : s;
}

/** 问题是否已被对应的用户确认覆盖。仅两类可确认：税号缺失、1 分级税额尾差。 */
function hasConfirmation(draft: InvoiceDraft, issue: DraftIssue): boolean {
  if (issue.code === "PARSE_INCOMPLETE" && (issue.field?.includes("totals.taxAmount") || issue.field?.includes("].taxAmount")))
    return draft.confirmations.has("taxRounding");
  if (issue.code === "MISSING_FIELD" && issue.field?.includes("taxNo")) return draft.confirmations.has("missingTaxNo");
  return false;
}

function missing(field: string, message: string): DraftIssue {
  return { code: "MISSING_FIELD", message, field };
}

/** 将草稿转换为 API 确认请求的单条目。 */
export function draftToConfirmItem(draft: InvoiceDraft) {
  return {
    clientId: draft.clientId,
    format: draft.format,
    invoiceType: draft.invoiceType,
    invoiceCode: draft.invoiceCode,
    invoiceNo: normalizeInvoiceNo(draft.invoiceNo),
    issueDate: draft.issueDate,
    inputDate: draft.inputDate,
    buyer: draft.buyer,
    seller: draft.seller,
    totals: draft.totals,
    lines: draft.lines.map((l) => ({
      goodsName: l.goodsName,
      amount: l.amount,
      taxRate: normalizeTaxRateForApi(l.taxRate),
      taxAmount: l.taxAmount,
      spec: l.spec,
      unit: l.unit,
      quantity: l.quantity,
    })),
    confirmations: Array.from(draft.confirmations),
    remark: draft.remark,
    bizType: draft.bizType,
  };
}
