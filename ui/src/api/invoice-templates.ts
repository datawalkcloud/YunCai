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

/** 单张发票的生成凭证模板试算结果（供弹窗预选）。 */
export interface InvoiceVoucherPreviewDto {
  invoiceId: string;
  templateName?: string | null;
  counterAccountId?: string | null;
  subjectAccountId?: string | null;
  taxAccountId?: string | null;
  /** 后端按业务角色解析后的真实科目「编码 名称」，用于确认前展示。 */
  counterAccountText?: string | null;
  subjectAccountText?: string | null;
  taxAccountText?: string | null;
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

/** 生成凭证前的模板试算（只读）。 */
export function previewVouchers(
  accountSetId: string,
  ids: string[],
  token?: string | null,
): Promise<InvoiceVoucherPreviewDto[]> {
  return apiRequest(`/accountsets/${accountSetId}/invoices/voucher-preview`, token, {
    method: "POST",
    body: JSON.stringify({ ids }),
  });
}
