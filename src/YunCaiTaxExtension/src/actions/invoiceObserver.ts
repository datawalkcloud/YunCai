import { observeInvoiceQuery } from './invoiceDirectPage'

try {
  observeInvoiceQuery(JSON.parse)
} catch {
  // 观察失败时仍可读取浏览器记录的查询活动。
}
