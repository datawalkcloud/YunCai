/**
 * 发票域 chunk：发票相关页面（取票、销项、进项、费用单、汇总、风险），
 * 以及同源于发票模块 的税务凭证、银企互联两个页面——
 * 同一个源模块无法拆到不同 chunk，故一并归入发票域。
 * 仅供 router 动态 import，禁止静态引入。
 */
export {
    SalesInvoice,
    PurchaseInvoice,
    ExpenseBill,
    InvoiceSummary,
    InvoiceRisk,
    BankLink,
} from "@/pages/business/invoice";

export { VatCalc } from "@/pages/business/vat-calc";
