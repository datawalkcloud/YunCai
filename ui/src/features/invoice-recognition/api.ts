/** 后端识别接口调用，经 Vite 代理 /api → 主站。 */
import type {
  RecognitionCheckRequest,
  RecognitionCheckResponse,
  RecognitionConfirmRequest,
  RecognitionConfirmResponse,
} from "./types";

const BASE = (accountSetId: string) => `/api/accountsets/${accountSetId}/invoices`;

export type InvoiceDirection = 1 | 2;

export async function checkInvoiceNos(
  accountSetId: string,
  params: RecognitionCheckRequest,
  signal?: AbortSignal,
  token?: string | null,
): Promise<RecognitionCheckResponse> {
  const res = await fetch(`${BASE(accountSetId)}/recognition/check`, {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
      ...(token ? { Authorization: `Bearer ${token}` } : {}),
    },
    body: JSON.stringify(params),
    signal,
  });
  if (!res.ok) {
    throw await toError(res);
  }
  return res.json();
}

export async function confirmInvoices(
  accountSetId: string,
  params: RecognitionConfirmRequest,
  signal?: AbortSignal,
  token?: string | null,
): Promise<RecognitionConfirmResponse> {
  const res = await fetch(`${BASE(accountSetId)}/recognition/confirm`, {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
      ...(token ? { Authorization: `Bearer ${token}` } : {}),
    },
    body: JSON.stringify(params),
    signal,
  });
  if (!res.ok) {
    throw await toError(res);
  }
  return res.json();
}

async function toError(res: Response): Promise<Error> {
  try {
    const body = await res.json();
    const msg = body?.message ?? body?.title ?? res.statusText;
    return new Error(msg);
  } catch {
    return new Error(`${res.status} ${res.statusText}`);
  }
}
