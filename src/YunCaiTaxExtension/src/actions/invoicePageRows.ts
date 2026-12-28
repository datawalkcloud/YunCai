export const INVOICE_QUERY_PATH = '/invoice-query/invoice-query'

export interface InvoiceRow {
  direction: 1 | 2
  invoiceType: string
  issueDate: string
  invoiceNo: string
  partnerName: string
  amount: number
  tax: number
  goodsName?: string
}

export interface InvoiceScope {
  taxpayerNumber: string
  start: string
  end: string
  direction: 1 | 2
}

const invoiceTypes: Record<string, string> = {
  '01': '增值税专用发票',
  '03': '机动车销售统一发票',
  '04': '增值税普通发票',
  '08': '增值税电子专用发票',
  '10': '增值税电子普通发票',
  '11': '增值税普通发票（卷式）',
  '14': '增值税电子普通发票（通行费）',
  '15': '二手车销售统一发票',
  '81': '数电发票（增值税专用发票）',
  '82': '数电发票（普通发票）',
  '83': '数电发票（机动车销售统一发票）',
  '84': '数电发票（二手车销售统一发票）',
  '85': '数电发票（航空运输电子客票行程单）',
  '86': '数电发票（铁路电子客票）',
  '87': '数电发票（通行费发票）',
  '88': '数电发票（机动车销售统一发票）',
}

type PageResult = { total: number; rows: InvoiceRow[] } | { error: string }

function field(record: Record<string, unknown>, ...keys: string[]): string {
  for (const key of keys) {
    const value = record[key]
    if ((typeof value === 'string' || typeof value === 'number') && String(value).trim()) return String(value).trim()
  }
  return ''
}

function money(value: string): number | undefined {
  const normalized = value.replace(/[,，\s]/g, '')
  if (!/^-?\d+(?:\.\d+)?$/.test(normalized)) return undefined
  const parsed = Number(normalized)
  return Number.isFinite(parsed) ? parsed : undefined
}

export function isInvoiceDate(value: unknown): value is string {
  if (typeof value !== 'string' || !/^\d{4}-\d{2}-\d{2}$/.test(value)) return false
  const date = new Date(value)
  return Number.isFinite(date.getTime()) && date.toISOString().slice(0, 10) === value
}

/** 把税局表格显示的票头字段转成云财导入行，并核对当前账套和开票期间。 */
export function parseInvoiceTable(
  records: Record<string, string>[], total: number, scope: InvoiceScope,
  identitySource: 'invoice' | 'verifiedPortal' = 'invoice',
): PageResult {
  const rows: InvoiceRow[] = []
  for (const row of records) {
    const party = scope.direction === 1
      ? field(row, 'xsfnsrsbh', 'xfnsrsbh', 'xsfsh', '销售方纳税人识别号')
      : field(row, 'gmfnsrsbh', 'gfnsrsbh', 'gmfsh', '购买方纳税人识别号')
    if ((party || identitySource === 'invoice') && party.replace(/\s/g, '').toUpperCase() !== scope.taxpayerNumber) {
      return { error: '税局票面的纳税人识别号与当前云财账套不一致或不完整，本次未导入。' }
    }
    const issueDate = field(row, 'kprq', '开票日期').slice(0, 10).replace(/\//g, '-')
    if (!isInvoiceDate(issueDate) || issueDate < scope.start || issueDate > scope.end) {
      return { error: '税局返回的开票日期与取票区间不一致，本次未导入。' }
    }
    const invoiceNo = field(row, 'fphm', '发票号码')
    const partnerName = scope.direction === 1 ? field(row, 'gmfmc', 'gfmc', '购买方名称') : field(row, 'xsfmc', 'xfmc', '销售方名称')
    const taxText = field(row, 'hjse', '合计税额')
    const gross = money(field(row, 'jshj', '价税合计'))
    const net = money(field(row, 'hjje', '合计金额'))
    const tax = money(taxText) ?? (net !== undefined && net === gross && /^(\*+|免税|不征税)$/.test(taxText) ? 0 : undefined)
    const amount = net ?? (gross === undefined || tax === undefined ? undefined : Number((gross - tax).toFixed(2)))
    if (!/^\d{6,32}$/.test(invoiceNo) || !partnerName || tax === undefined || amount === undefined) {
      return { error: '税局票头缺少号码、对方名称或金额税额，本次未导入。' }
    }
    const type = field(row, 'fplxmc', '发票种类')
    if (!type || /^[-—]+$/.test(partnerName)) return { error: '税局票面缺少票种或对方名称，本次未导入。' }
    const invoiceType = invoiceTypes[type] ?? type
    rows.push({ direction: scope.direction, issueDate, invoiceNo, partnerName, invoiceType, amount, tax,
      goodsName: field(row, 'hwmc', 'spmc', '商品名称') || undefined })
  }
  return { total, rows }
}
