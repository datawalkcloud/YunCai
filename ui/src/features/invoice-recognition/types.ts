import type { InvoiceDirection } from "./api";

/** 浏览器解析后的单张发票草稿。 */
export interface InvoiceDraft {
  /** 批内唯一标识，贯穿校验→预检→确认。 */
  clientId: string;
  /** 来源格式。 */
  format: "xml" | "ofd" | "pdf" | "image";
  /** 来源文件名（含压缩包内相对路径）。 */
  sourceFile: string;
  /** 无文字层内容经本地 OCR 识别（图片 / 扫描 PDF），UI 需标注提示人工核对。 */
  recognizedBy?: "ocr";

  invoiceType: string;
  invoiceCode: string | null;
  invoiceNo: string;
  issueDate: string;
  inputDate: string;

  buyer: Party;
  seller: Party;

  /** 票面三项合计，十进制字符串。 */
  totals: Totals;

  lines: DraftLine[];

  /** 解析阶段发现的问题（未进入提交状态）。 */
  issues: DraftIssue[];

  /** 用户已确认的特殊项。 */
  confirmations: Set<"missingTaxNo" | "taxRounding">;

  /** 用户在预览中修改过的字段路径集合。 */
  editedFields: Set<string>;

  remark: string | null;
  bizType: string | null;
}

export interface Party {
  name: string;
  taxNo: string | null;
}

export interface Totals {
  amount: string;
  taxAmount: string;
  withTax: string;
}

export interface DraftLine {
  goodsName: string;
  spec: string | null;
  unit: string | null;
  quantity: string | null;
  amount: string;
  taxRate: string;
  taxAmount: string;
}

export type DraftIssueCode =
  | "PARSE_INCOMPLETE"
  | "MISSING_FIELD"
  | "TAX_RATE_AMBIGUOUS"
  | "UNSUPPORTED_LAYOUT"
  | "SCAN_DETECTED"
  | "ENCRYPTED"
  | "RESOURCE_EXCEEDED";

export interface DraftIssue {
  code: DraftIssueCode;
  message: string;
  field?: string;
  /** 来源页码（1-based），PDF/OFD 定位用。 */
  page?: number;
  /** 明细行下标（0-based）。 */
  lineIndex?: number;
}

// ─── 校验状态 ────────────────────────────────────────────────────────────

/** 本地校验结果。 */
export type ValidationLevel = "ok" | "warning" | "error";

export interface ValidationResult {
  level: ValidationLevel;
  issues: DraftIssue[];
  /** 校验通过且可提交。 */
  submittable: boolean;
}

// ─── 业务状态 ────────────────────────────────────────────────────────────

export type InvoiceStatus =
  | "queued"
  | "parsing"
  | "validating"
  | "checking"
  | "ready"
  | "needs-review"
  | "duplicate"
  | "failed"
  | "submitting"
  | "submitted";

/** 批量识别中每张票的状态项。 */
export interface StatusItem {
  draft: InvoiceDraft;
  status: InvoiceStatus;
  /** 查重/提交后服务端返回的 issues。 */
  serverIssues: RecognitionIssue[];
  /** 服务端返回的发票 ID（提交成功时）。 */
  invoiceId: string | null;
}

// ─── 服务端 API 类型 ────────────────────────────────────────────────────

export interface RecognitionCheckRequest {
  direction: InvoiceDirection;
  invoiceNos: string[];
}

export interface RecognitionCheckResponse {
  existingInvoiceNos: string[];
}

export interface RecognitionConfirmRequest {
  direction: InvoiceDirection;
  items: ConfirmItem[];
}

export interface ConfirmItem {
  clientId: string;
  format: string;
  invoiceType: string;
  invoiceCode: string | null;
  invoiceNo: string;
  issueDate: string;
  inputDate: string;
  buyer: Party;
  seller: Party;
  totals: Totals;
  lines: ConfirmLine[];
  confirmations: string[];
  remark: string | null;
  bizType: string | null;
}

export interface ConfirmLine {
  goodsName: string;
  amount: string;
  taxRate: string;
  taxAmount: string;
  spec: string | null;
  unit: string | null;
  quantity: string | null;
}

export interface RecognitionConfirmResponse {
  results: RecognitionResult[];
}

export interface RecognitionResult {
  clientId: string;
  status: "created" | "duplicate" | "rejected";
  invoiceId: string | null;
  issues: RecognitionIssue[];
}

export interface RecognitionIssue {
  code: string;
  field: string | null;
  message: string;
}

// ─── 批量任务汇总 ────────────────────────────────────────────────────────

export interface BatchSummary {
  totalFiles: number;
  totalInvoices: number;
  ready: number;
  needsReview: number;
  duplicate: number;
  failed: number;
}
