/**
 * 发票凭证模板的手写 API 封装。
 *
 * 这些接口的 DTO 是本期新增的（apis-gen 尚未重新生成），为避免与生成代码互相覆盖，
 * 页面直接走 fetch；后端契约改动时同步维护这里的类型。
 */
import { apiRequest } from "./request";

/** 模板适用方向：0=不限，1=销项，2=进项。 */
export type TemplateDirection = 0 | 1 | 2;

export interface InvoiceVoucherTemplateDto {
  id: string;
  name: string;
  direction: TemplateDirection;
  directionText: string;
  goodsKeywords?: string | null;
  partnerKeywords?: string | null;
  typeKeywords?: string | null;
  counterAccountId?: string | null;
  counterAccountCode?: string | null;
  counterAccountName?: string | null;
  subjectAccountId?: string | null;
  subjectAccountCode?: string | null;
  subjectAccountName?: string | null;
  taxAccountId?: string | null;
  taxAccountCode?: string | null;
  taxAccountName?: string | null;
  priority: number;
  isEnabled: boolean;
}

export interface CreateInvoiceVoucherTemplateRequest {
  name: string;
  direction?: TemplateDirection;
  goodsKeywords?: string | null;
  partnerKeywords?: string | null;
  typeKeywords?: string | null;
  counterAccountId?: string | null;
  subjectAccountId?: string | null;
  taxAccountId?: string | null;
  priority?: number;
}

export interface UpdateInvoiceVoucherTemplateRequest {
  name: string;
  direction?: TemplateDirection | null;
  goodsKeywords?: string | null;
  partnerKeywords?: string | null;
  typeKeywords?: string | null;
  counterAccountId?: string | null;
  subjectAccountId?: string | null;
  taxAccountId?: string | null;
  priority?: number | null;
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

function templatesPath(accountSetId: string, suffix = ""): string {
  return `/accountsets/${accountSetId}/invoice-voucher-templates${suffix}`;
}

export function listTemplates(
  accountSetId: string,
  token?: string | null,
): Promise<InvoiceVoucherTemplateDto[]> {
  return apiRequest(templatesPath(accountSetId), token);
}

export function createTemplate(
  accountSetId: string,
  body: CreateInvoiceVoucherTemplateRequest,
  token?: string | null,
): Promise<InvoiceVoucherTemplateDto> {
  return apiRequest(templatesPath(accountSetId), token, { method: "POST", body: JSON.stringify(body) });
}

export function updateTemplate(
  accountSetId: string,
  id: string,
  body: UpdateInvoiceVoucherTemplateRequest,
  token?: string | null,
): Promise<InvoiceVoucherTemplateDto> {
  return apiRequest(templatesPath(accountSetId, `/${id}`), token, { method: "PUT", body: JSON.stringify(body) });
}

export function setTemplateEnabled(
  accountSetId: string,
  id: string,
  enabled: boolean,
  token?: string | null,
): Promise<InvoiceVoucherTemplateDto> {
  return apiRequest(templatesPath(accountSetId, `/${id}/enabled`), token, {
    method: "PATCH",
    body: JSON.stringify({ enabled }),
  });
}

export function deleteTemplate(accountSetId: string, id: string, token?: string | null): Promise<void> {
  return apiRequest(templatesPath(accountSetId, `/${id}`), token, { method: "DELETE" });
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
