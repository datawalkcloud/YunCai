/**
 * 发票域 chunk：主流代账软件发票相关页面（取票、销项、进项、费用单、汇总、风险），
 * 以及同源于 legacy-invoice 的税务凭证、银企互联、税局登录三个页面——
 * 同一个源模块无法拆到不同 chunk，故一并归入发票域。
 * 仅供 router 动态 import，禁止静态引入。
 */
export {
    LegacySoftwareInvoiceFetch,
    LegacySoftwareSalesInvoice,
    LegacySoftwarePurchaseInvoice,
    LegacySoftwareExpenseBill,
    LegacySoftwareInvoiceSummary,
    LegacySoftwareInvoiceRisk,
    LegacySoftwareSpb,
    LegacySoftwareBankLink,
    LegacySoftwareTaxLogin,
} from "@/pages/legacy/legacy-invoice";

export { LegacySoftwareVatCalc } from "@/pages/legacy/legacy-vat-calc";
