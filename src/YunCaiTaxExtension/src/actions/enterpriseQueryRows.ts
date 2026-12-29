export type EnterpriseQueryKind = 'declarations' | 'payments' | 'certificates';

export interface EnterpriseDeclarationRow {
  key: string;
  declareKind: string;
  periodStart: string;
  periodEnd: string;
  status: string;
  declareDate: string;
  feedback: string;
  payable: number;
}

export interface EnterprisePaymentRow {
  key: string;
  project: string;
  item: string;
  periodStart: string;
  periodEnd: string;
  taxKind: string;
  paidOn: string;
  treasuryDate?: string;
  method: string;
  voucherKind: string;
  voucherNo: string;
  eTicketNo: string;
  amount: number;
}

export interface EnterpriseCertificateRow {
  key: string;
  name: string;
  voucherNo: string;
  authority: string;
  periodStart: string;
  periodEnd: string;
  paidOn: string;
  treasuryDate?: string;
  issuedOn: string;
  format: string;
  amount: number;
}

export type EnterpriseQueryRow =
  | EnterpriseDeclarationRow
  | EnterprisePaymentRow
  | EnterpriseCertificateRow;

type FieldValue = unknown;

function asRecord(value: unknown): Record<string, FieldValue> {
  if (typeof value !== 'object' || value === null || Array.isArray(value)) {
    throw new Error('数据格式无效：记录必须为对象');
  }
  return value as Record<string, FieldValue>;
}

function getTrimmed(
  record: Record<string, FieldValue>,
  field: string,
  required: boolean,
): string {
  const raw = record[field];
  if (typeof raw === 'string') {
    const trimmed = raw.trim();
    if (trimmed !== '') return trimmed;
  } else if (typeof raw === 'number' && Number.isFinite(raw)) {
    return String(raw);
  } else if (raw !== undefined && raw !== null && typeof raw !== 'boolean') {
    throw new Error(`字段 ${field} 格式无效`);
  }
  if (required) {
    throw new Error(`缺少必填字段 ${field}`);
  }
  return '';
}

function getDecimal(record: Record<string, FieldValue>, field: string): number {
  const raw = record[field];
  let text: string;
  if (typeof raw === 'number') {
    if (!Number.isFinite(raw)) {
      throw new Error(`字段 ${field} 不是合法的十进制金额`);
    }
    text = String(raw);
  } else if (typeof raw === 'string') {
    text = raw.trim();
  } else {
    throw new Error(`缺少必填字段 ${field}`);
  }
  if (!/^-?\d+(\.\d+)?$/.test(text)) {
    throw new Error(`字段 ${field} 不是合法的十进制金额`);
  }
  const amount = Number(text);
  if (!Number.isFinite(amount)) throw new Error(`字段 ${field} 的金额超出支持范围`);
  return amount;
}

function isRealDate(year: number, month: number, day: number): boolean {
  if (month < 1 || month > 12 || day < 1) return false;
  const daysInMonth = [31, 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31];
  const leap = year % 4 === 0 && (year % 100 !== 0 || year % 400 === 0);
  const maxDay = month === 2 && leap ? 29 : daysInMonth[month - 1];
  return day <= maxDay;
}

function toIsoDate(text: string): string {
  let matched = /^(\d{4})-(\d{2})-(\d{2})(?:[ T]\d{2}:\d{2}(?::\d{2}(?:\.\d+)?)?(?:Z|[+-]\d{2}:?\d{2})?)?$/.exec(text);
  if (matched) {
    const year = Number(matched[1]);
    const month = Number(matched[2]);
    const day = Number(matched[3]);
    if (!isRealDate(year, month, day)) {
      throw new Error('日期无效：不是真实存在的日历日期');
    }
    return `${matched[1]}-${matched[2]}-${matched[3]}`;
  }
  matched = /^(\d{4})(\d{2})(\d{2})$/.exec(text);
  if (matched) {
    const year = Number(matched[1]);
    const month = Number(matched[2]);
    const day = Number(matched[3]);
    if (!isRealDate(year, month, day)) {
      throw new Error('日期无效：不是真实存在的日历日期');
    }
    return `${matched[1]}-${matched[2]}-${matched[3]}`;
  }
  throw new Error('日期无效：无法识别的日期格式');
}

function getDate(
  record: Record<string, FieldValue>,
  field: string,
  required: boolean,
): string {
  const raw = getTrimmed(record, field, required);
  if (raw === '') {
    if (required) {
      throw new Error(`缺少必填字段 ${field}`);
    }
    return '';
  }
  return toIsoDate(raw);
}

// 仅当存在明确分隔（数字编码后紧跟连字符）时剔除前缀编码。
function stripLeadingCode(text: string): string {
  const matched = /^\d+-(.+)$/.exec(text);
  return matched ? matched[1].trim() : text;
}

function joinKey(parts: string[]): string {
  return parts.join('|');
}

function parseDeclaration(value: unknown): EnterpriseDeclarationRow {
  const record = asRecord(value);

  const declareKind = stripLeadingCode(getTrimmed(record, 'yzpzzlMc', true).replace(/^《|》$/g, '').trim());
  const periodStart = getDate(record, 'skssqq', true);
  const periodEnd = getDate(record, 'skssqz', true);
  const payable = getDecimal(record, 'ybtse');
  const declareDate = getDate(record, 'nssbrq', false);

  const zfbz = getTrimmed(record, 'zfbz', false).toUpperCase();
  const zfrq = getDate(record, 'zfrq', false);
  const gzlx = getTrimmed(record, 'gzlx', false);
  let status: string;
  if (zfbz === 'Y' || zfrq !== '') {
    status = '已作废';
  } else if (gzlx.includes('更正')) {
    status = '已更正';
  } else {
    status = '已申报';
  }
  const feedback = status === '已作废' ? zfrq ? `作废日期 ${zfrq}` : '申报表已作废' :
    status === '已更正' ? gzlx : getTrimmed(record, 'sbjgMc', false);

  const sbuuid = getTrimmed(record, 'sbuuid', false);
  const key =
    sbuuid !== ''
      ? sbuuid
      : joinKey([declareKind, periodStart, periodEnd, String(payable), declareDate]);

  return { key, declareKind, periodStart, periodEnd, status, declareDate, feedback, payable };
}

function parsePayment(value: unknown): EnterprisePaymentRow {
  const record = asRecord(value);

  const project = getTrimmed(record, 'zsxmMc', true);
  const item = getTrimmed(record, 'zspmMc', false);
  const periodStart = getDate(record, 'skssqq', false);
  const periodEnd = getDate(record, 'skssqz', false);
  const taxKind = getTrimmed(record, 'skzlMc', false);

  const treasuryDate = getDate(record, 'rkrq', false);
  // 历史报文可能仅有入库日，保留原查询回退，但绝不从缴款日推算入库日。
  const paidOn = getDate(record, 'jkrq', !treasuryDate) || treasuryDate;

  const method = getTrimmed(record, 'skjnfsMc', false);
  const voucherKind = getTrimmed(record, 'pzzlMc', false);
  let voucherNo = getTrimmed(record, 'pzhm', false);
  if (voucherNo === '') {
    voucherNo = getTrimmed(record, 'pzh', false);
  }
  const eTicketNo = getTrimmed(record, 'dzsphm', false);
  const amount = getDecimal(record, 'sjje');

  const key = joinKey([
    project,
    item,
    periodStart,
    periodEnd,
    paidOn,
    String(amount),
    voucherNo,
    eTicketNo,
  ]);

  return {
    key,
    project,
    item,
    periodStart,
    periodEnd,
    taxKind,
    paidOn,
    ...(treasuryDate ? { treasuryDate } : {}),
    method,
    voucherKind,
    voucherNo,
    eTicketNo,
    amount,
  };
}

function parseCertificate(value: unknown): EnterpriseCertificateRow {
  const record = asRecord(value);

  let name = getTrimmed(record, 'zmmx', false);
  if (name === '') {
    name = '税收完税证明';
  }
  const voucherNo = getTrimmed(record, 'pzhm', true);
  const authority = getTrimmed(record, 'kjswjgMc', false);
  const periodStart = getDate(record, 'skssqq', false);
  const periodEnd = getDate(record, 'skssqz', false);
  const paidOn = getDate(record, 'jkrq', false);
  const treasuryDate = getDate(record, 'rkrq', false);
  const issuedOn = getDate(record, 'kjrq', true);
  let format = getTrimmed(record, 'pzzlMc', false);
  if (format === '') {
    format = getTrimmed(record, 'pzzl', false);
  }
  const amount = getDecimal(record, 'kjje');

  return {
    key: voucherNo,
    name,
    voucherNo,
    authority,
    periodStart,
    periodEnd,
    paidOn,
    ...(treasuryDate ? { treasuryDate } : {}),
    issuedOn,
    format,
    amount,
  };
}

export function parseEnterpriseRow(
  kind: 'declarations',
  value: unknown,
): EnterpriseDeclarationRow;
export function parseEnterpriseRow(
  kind: 'payments',
  value: unknown,
): EnterprisePaymentRow;
export function parseEnterpriseRow(
  kind: 'certificates',
  value: unknown,
): EnterpriseCertificateRow;
export function parseEnterpriseRow(
  kind: EnterpriseQueryKind,
  value: unknown,
): EnterpriseQueryRow;
export function parseEnterpriseRow(
  kind: EnterpriseQueryKind,
  value: unknown,
): EnterpriseQueryRow {
  switch (kind) {
    case 'declarations':
      return parseDeclaration(value);
    case 'payments':
      return parsePayment(value);
    case 'certificates':
      return parseCertificate(value);
    default:
      throw new Error('无效的查询类型');
  }
}
