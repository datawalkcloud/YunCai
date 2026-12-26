export interface TaxKindItem {
  name: string;
  rate: string;
  validFrom: string;
  validTo: string;
  source: string;
}

export interface TaxKindRow {
  key: string;
  project: string;
  declareKind: string;
  period: string;
  option: string;
  validFrom: string;
  validTo: string;
  source: string;
  items: TaxKindItem[];
}

const SOURCE = '税局获取';

function first(r: Record<string, unknown>, keys: string[]): string {
  for (const k of keys) {
    const v = r[k];
    if (typeof v === 'string' && v.trim()) return v.trim();
    if (typeof v === 'number' && Number.isFinite(v)) return String(v);
  }
  return '';
}

const DATE_RE = /^\d{4}-\d{2}-\d{2}(?:[ T]\d{2}:\d{2}:\d{2})?$/;

function date(s: string, label: string): string {
  if (!s) return '';
  if (!DATE_RE.test(s)) throw new Error(`${label}日期格式非法`);
  const iso = s.slice(0, 10);
  const d = new Date(iso);
  if (Number.isNaN(d.getTime()) || d.toISOString().slice(0, 10) !== iso) throw new Error(`${label}日期非法`);
  return iso;
}

function normalizePeriod(v: string): string {
  return /^(?:按)?(月|季|年|次)(?:度)?$/.exec(v)?.[1] ?? '';
}

function pickRate(r: Record<string, unknown>): string {
  return first(r, ['slhdwse', 'zsl', 'sl']);
}

export function groupTaxKindRows(rows: unknown[]): TaxKindRow[] {
  const groups = new Map<string, TaxKindRow>();
  const seen = new Map<string, Set<string>>();

  for (const raw of rows) {
    if (typeof raw !== 'object' || raw === null || Array.isArray(raw)) {
      throw new Error('行数据格式非法');
    }
    const r = raw as Record<string, unknown>;

    const project = first(r, ['zsxmmc', 'zsxm']);
    if (!project) throw new Error('缺少征收项目');
    if (!/\p{Script=Han}/u.test(project)) throw new Error('征收项目无效');

    const declareKind = first(r, ['sbzlmc', 'sbzl']);
    const option = first(r, ['sbxxmc', 'sbxx', 'sbxzmc', 'sbxz']);
    const period = normalizePeriod(first(r, ['nsqxmc', 'sbqx']));
    const validFrom = date(first(r, ['rdyxqq', 'yxqq']), '认定有效期起');
    const validTo = date(first(r, ['rdyxqz', 'yxqz']), '认定有效期止');

    const key = JSON.stringify([project, declareKind, period, option, validFrom, validTo]);
    let row = groups.get(key);
    if (!row) {
      row = {
        key,
        project,
        declareKind,
        period,
        option,
        validFrom,
        validTo,
        source: SOURCE,
        items: [],
      };
      groups.set(key, row);
      seen.set(key, new Set());
    }

    const name = first(r, ['zspmmc', 'zspm']);
    if (!name || !/\p{Script=Han}/u.test(name)) continue;
    const rate = pickRate(r);
    const itemKey = JSON.stringify([name, rate, validFrom, validTo]);
    const dedup = seen.get(key)!;
    if (!dedup.has(itemKey)) {
      dedup.add(itemKey);
      row.items.push({ name, rate, validFrom, validTo, source: SOURCE });
    }
  }

  return [...groups.values()];
}
