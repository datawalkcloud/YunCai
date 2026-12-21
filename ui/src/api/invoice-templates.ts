/**
 * 统一凭证模板的手写 API 封装 + 发票生成凭证的智能试算 / 批量出票。
 *
 * 模板已统一为「凭证模板」：日记账按「摘要 + 备注」命中摘要关键字，发票按商品 / 客户 / 种类命中关键字，
 * 命中后按模板行（科目 / 方向 / 取值来源 / 比例）自动出凭证。走 /vouchertemplates 一套接口。
 */
import { apiRequest } from "./request";

/** 模板适用发票方向：0=不限，1=销项，2=进项。 */
export type TemplateDirection = 0 | 1 | 2;

/** 模板行取值来源：1=流水金额，2=发票金额，3=税额，4=价税合计。 */
export type TemplateValueSource = 1 | 2 | 3 | 4;

export interface VoucherTemplateLineDto {
  id: string;
  lineNumber: number;
  summary: string;
  accountId: string;
  accountCode: string;
  accountName: string;
  directionText: string;
  isDebit: boolean;
  valueSource: TemplateValueSource;
  valueSourceText: string;
  ratio: number;
}

export interface VoucherTemplateDto {
  id: string;
  name: string;
  type: number;
  typeText: string;
  summary?: string | null;
  direction: TemplateDirection;
  directionText: string;
  summaryKeywords?: string | null;
  goodsKeywords?: string | null;
  partnerKeywords?: string | null;
  typeKeywords?: string | null;
  priority: number;
  isEnabled: boolean;
  lines: VoucherTemplateLineDto[];
}

export interface SaveVoucherTemplateLineRequest {
  summary: string;
  accountId: string;
  isDebit: boolean;
  valueSource?: TemplateValueSource;
  ratio?: number;
}

export interface SaveVoucherTemplateRequest {
  name: string;
  type: number;
  summary?: string | null;
  direction?: TemplateDirection;
  summaryKeywords?: string | null;
  goodsKeywords?: string | null;
  partnerKeywords?: string | null;
  typeKeywords?: string | null;
  priority?: number;
  isEnabled?: boolean;
  lines: SaveVoucherTemplateLineRequest[];
}

function templatesPath(accountSetId: string, suffix = ""): string {
  return `/accountsets/${accountSetId}/vouchertemplates${suffix}`;
}

export function listTemplates(
  accountSetId: string,
  token?: string | null,
): Promise<VoucherTemplateDto[]> {
  return apiRequest(templatesPath(accountSetId), token);
}

export function createTemplate(
  accountSetId: string,
  body: SaveVoucherTemplateRequest,
  token?: string | null,
): Promise<VoucherTemplateDto> {
  return apiRequest(templatesPath(accountSetId), token, { method: "POST", body: JSON.stringify(body) });
}

export function updateTemplate(
  accountSetId: string,
  id: string,
  body: SaveVoucherTemplateRequest,
  token?: string | null,
): Promise<VoucherTemplateDto> {
  return apiRequest(templatesPath(accountSetId, `/${id}`), token, { method: "PUT", body: JSON.stringify(body) });
}

export function setTemplateEnabled(
  accountSetId: string,
  id: string,
  enabled: boolean,
  token?: string | null,
): Promise<VoucherTemplateDto> {
  return apiRequest(templatesPath(accountSetId, `/${id}/enabled`), token, {
    method: "PUT",
    body: JSON.stringify({ isEnabled: enabled }),
  });
}

export function deleteTemplate(accountSetId: string, id: string, token?: string | null): Promise<void> {
  return apiRequest(templatesPath(accountSetId, `/${id}`), token, { method: "DELETE" });
}

/** 单张发票的生成凭证智能试算结果（含来源说明与解析后的真实科目）。 */
export interface InvoiceVoucherPreviewDto {
  invoiceId: string;
  invoiceNo?: string | null;
  partnerName?: string | null;
  issueDate?: string | null;
  direction?: number;
  amount?: number;
  tax?: number;
  totalWithTax?: number;
  /** 是否可出票；false 时计入跳过并展示 ineligibleReason。 */
  eligible?: boolean;
  ineligibleReason?: string | null;
  templateName?: string | null;
  counterAccountId?: string | null;
  subjectAccountId?: string | null;
  taxAccountId?: string | null;
  /** 后端按模板 / 业务角色解析后的真实科目「编码 名称」，用于确认前展示。 */
  counterAccountText?: string | null;
  subjectAccountText?: string | null;
  taxAccountText?: string | null;
  /** 科目来源或解析失败提示。 */
  reason?: string | null;
  /** 模板实际分摊出的完整分录行（预览即所记）；为空表示未走多行分摊，按三档全额生成。 */
  entries?: InvoiceVoucherEntryPreviewDto[] | null;
}

/** 预览里展示的单条模板分摊分录行。 */
export interface InvoiceVoucherEntryPreviewDto {
  accountId: string;
  isDebit: boolean;
  amount: number;
  summary: string;
  /** 取值来源：1=流水金额 / 2=发票金额 / 3=税额 / 4=价税合计。 */
  source: number;
}

/** 智能预览结果：科目建议 + 可改选科目 + 提交校验用的预览标识。 */
export interface InvoiceVoucherPreviewResultDto {
  token: string;
  suggestions: InvoiceVoucherPreviewDto[];
  accounts: InvoiceVoucherAccountOptionDto[];
}

export interface InvoiceVoucherAccountOptionDto {
  id: string;
  code: string;
  name: string;
}

/** 逐张发票人工改选的三档科目；未填写的档位沿用预览建议。 */
export interface InvoiceVoucherAccountOverride {
  invoiceId: string;
  counterAccountId?: string | null;
  subjectAccountId?: string | null;
  taxAccountId?: string | null;
}

export interface GenerateInvoiceVouchersPayload {
  ids: string[];
  options?: { word?: string; date?: string };
  previewToken?: string;
  overrides?: InvoiceVoucherAccountOverride[];
}

export interface InvoiceVoucherRefDto {
  invoiceId?: string;
  voucherId?: string;
  voucherNo?: string;
}

export interface InvoiceVoucherFailureDto {
  invoiceId?: string;
  invoiceNo?: string | null;
  reason?: string;
}

export interface InvoiceVoucherBatchResultDto {
  created?: number;
  skipped?: number;
  failures?: InvoiceVoucherFailureDto[];
  vouchers?: InvoiceVoucherRefDto[];
}

/** 生成凭证前的智能试算（只读）：返回逐张科目建议、可改选科目与预览标识。 */
export function previewVouchers(
  accountSetId: string,
  ids: string[],
  token?: string | null,
  signal?: AbortSignal,
): Promise<InvoiceVoucherPreviewResultDto> {
  return apiRequest(`/accountsets/${accountSetId}/invoices/voucher-preview`, token, {
    method: "POST",
    body: JSON.stringify({ ids }),
    signal,
  });
}

/** 批量生成发票凭证：带预览标识时按智能预览逐张科目出票。 */
export function generateInvoiceVouchers(
  accountSetId: string,
  body: GenerateInvoiceVouchersPayload,
  token?: string | null,
): Promise<InvoiceVoucherBatchResultDto> {
  return apiRequest(`/accountsets/${accountSetId}/invoices/vouchers`, token, {
    method: "POST",
    body: JSON.stringify(body),
  });
}
