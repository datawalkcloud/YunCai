/**
 * 币别期间汇率的手写 API 封装。
 *
 * 对应后端 accountsets/{id}/currency-rates 契约（本期新增，apis-gen 尚未重新生成），
 * 页面直接走 fetch；后端契约改动时同步维护这里的类型。
 */
import { apiRequest } from "./request";

/** 折算方式：1 = 原币*汇率=本位币，2 = 原币/汇率=本位币。 */
export type CurrencyConvertType = 1 | 2;

export interface CurrencyRateDto {
  id: string;
  currencyId: string;
  currencyCode: string;
  currencyName: string;
  /** 会计期间 yyyyMM。 */
  period: number;
  rate: number;
  convertType: CurrencyConvertType;
  /** manual / chinamoney。 */
  source: string;
  fetchedAt?: string | null;
}

export interface SaveCurrencyRateRequest {
  currencyId: string;
  period: number;
  rate: number;
  convertType?: CurrencyConvertType;
}

export interface FetchRatesResult {
  period: number;
  /** 实际取用的中间价公布日 yyyy-MM-dd。 */
  quoteDate: string;
  updated: string[];
  skipped: string[];
}

function ratesPath(accountSetId: string, suffix = ""): string {
  return `/accountsets/${accountSetId}/currency-rates${suffix}`;
}

export function listCurrencyRates(accountSetId: string, token?: string | null): Promise<CurrencyRateDto[]> {
  return apiRequest(ratesPath(accountSetId), token);
}

export function saveCurrencyRate(
  accountSetId: string,
  body: SaveCurrencyRateRequest,
  token?: string | null,
): Promise<CurrencyRateDto> {
  return apiRequest(ratesPath(accountSetId), token, { method: "POST", body: JSON.stringify(body) });
}

export function deleteCurrencyRate(accountSetId: string, id: string, token?: string | null): Promise<void> {
  return apiRequest(ratesPath(accountSetId, `/${id}`), token, { method: "DELETE" });
}

/** 按「币别 + 期间」取汇率：命中汇率表返回其值，否则回落币别档案默认。 */
export function resolveCurrencyRate(
  accountSetId: string,
  currencyId: string,
  period: number,
  token?: string | null,
): Promise<{ rate: number; convertType: CurrencyConvertType } | null> {
  return apiRequest(ratesPath(accountSetId, `/resolve?currencyId=${encodeURIComponent(currencyId)}&period=${period}`), token);
}

/** 取指定期间的央行中间价并覆盖写入汇率表。 */
export function fetchPeriodRates(accountSetId: string, period: number, token?: string | null): Promise<FetchRatesResult> {
  return apiRequest(ratesPath(accountSetId, `/fetch?period=${period}`), token, { method: "POST" });
}
