export interface DocumentDetail {
  voucherNo: string;
  treasuryDate: string;
  project: string;
  item: string;
  periodStart: string;
  periodEnd: string;
  amount: number;
}

export interface DocumentRow {
  parent: string[];
  details: string[][];
}

const DATE_RE = /^(\d{4})-(\d{2})-(\d{2})$/;
const VOUCHER_RE = /^\d{6,35}$/;
const AMOUNT_RE = /^-?(?:0|[1-9]\d{0,2}(?:,\d{3})*|[1-9]\d*)(?:\.\d{1,2})?$/;

function fail(message: string): never {
  throw new Error(message);
}

function isRealDate(value: string): boolean {
  const m = DATE_RE.exec(value);
  if (!m) return false;
  const year = Number(m[1]);
  const month = Number(m[2]);
  const day = Number(m[3]);
  if (month < 1 || month > 12) return false;
  const leap = year % 4 === 0 && (year % 100 !== 0 || year % 400 === 0);
  const daysInMonth = [31, leap ? 29 : 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31];
  return day >= 1 && day <= daysInMonth[month - 1];
}

function requireString(value: unknown, message: string): string {
  if (typeof value !== 'string') fail(message);
  return (value as string).trim();
}

function requireIndex(value: unknown, expected: number): void {
  const s = requireString(value, '序号必须为字符串');
  if (s !== String(expected)) fail('序号必须从1开始连续编号');
}

function requireDate(value: unknown, label: string): string {
  const s = requireString(value, `${label}必须为字符串`);
  if (!isRealDate(s)) fail(`${label}必须为合法的yyyy-MM-dd日期`);
  return s;
}

function requirePeriod(value: string[], label: string, from: string, to: string): [string, string] {
  const start = requireDate(value[0], `${label}起`);
  const end = requireDate(value[1], `${label}止`);
  if (start > end) fail(`${label}起始日期不能晚于结束日期`);
  if (start < from || end > to) fail(`${label}不在允许的日期区间内`);
  return [start, end];
}

function parseAmountCents(value: unknown): bigint {
  const s = requireString(value, '金额必须为字符串');
  if (!AMOUNT_RE.test(s)) fail('金额格式不合法');
  const negative = s.startsWith('-');
  const body = negative ? s.slice(1) : s;
  const dot = body.indexOf('.');
  const intPart = dot === -1 ? body : body.slice(0, dot);
  const decPart = dot === -1 ? '' : body.slice(dot + 1);
  const cents = BigInt(intPart.replace(/,/g, '') + (decPart + '00').slice(0, 2));
  if (cents > BigInt(Number.MAX_SAFE_INTEGER)) fail('金额超出安全整数范围');
  if (negative) {
    if (cents === 0n) fail('金额格式不合法');
    return -cents;
  }
  return cents;
}

export function parseDocumentRows(raw: DocumentRow[], from: string, to: string): DocumentDetail[] {
  const rangeFrom = requireDate(from, '区间起始日期');
  const rangeTo = requireDate(to, '区间结束日期');
  if (rangeFrom > rangeTo) fail('区间起始日期不能晚于结束日期');

  if (!Array.isArray(raw)) fail('原始数据必须为数组');
  const result: DocumentDetail[] = [];

  raw.forEach((row, parentIndex) => {
    if (row === null || typeof row !== 'object' || Array.isArray(row)) fail('父级记录结构不合法');
    const parent = (row as DocumentRow).parent;
    const details = (row as DocumentRow).details;
    if (!Array.isArray(parent) || parent.length !== 6) fail('父级记录字段数量不正确');
    if (!Array.isArray(details) || details.length === 0) fail('父级记录必须包含明细');

    requireIndex(parent[0], parentIndex + 1);

    const voucherNo = requireString(parent[1], '原凭证号必须为字符串');
    if (!VOUCHER_RE.test(voucherNo)) fail('原凭证号必须为6至35位数字');

    const [pStart, pEnd] = requirePeriod(parent.slice(2, 4), '父级税款所属期', rangeFrom, rangeTo);
    const treasuryDate = requireDate(parent[4], '入退库日期');
    const parentCents = parseAmountCents(parent[5]);

    let sum = 0n;
    // 从首条明细起算，若从父行值起算则父行向外扩的异常无法被发现
    let minStart: string | null = null;
    let maxEnd: string | null = null;

    details.forEach((detail, detailIndex) => {
      if (!Array.isArray(detail) || detail.length !== 6) fail('明细记录字段数量不正确');
      requireIndex(detail[0], detailIndex + 1);

      const project = requireString(detail[1], '征收项目');
      const item = requireString(detail[2], '征收品目');
      if (!project) fail('征收项目不能为空');
      if (!item) fail('征收品目不能为空');

      const [dStart, dEnd] = requirePeriod(detail.slice(3, 5), '明细税款所属期', rangeFrom, rangeTo);
      const detailCents = parseAmountCents(detail[5]);

      sum += detailCents;
      if (minStart === null || dStart < minStart) minStart = dStart;
      if (maxEnd === null || dEnd > maxEnd) maxEnd = dEnd;

      result.push({
        voucherNo,
        treasuryDate,
        project,
        item,
        periodStart: dStart,
        periodEnd: dEnd,
        amount: Number(detailCents) / 100,
      });
    });

    if (minStart !== pStart || maxEnd !== pEnd) fail('父级税款所属期与明细最早最晚日期不一致');
    if (sum !== parentCents) fail('明细金额合计与父级金额不一致');
  });

  return result;
}
