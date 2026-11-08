import { createBrowserRouter, Navigate, Outlet, useLocation } from "react-router";
import type { ComponentType, ReactNode } from "react";

import Landing from "@/pages/landing";
import { PrivacyPage, TermsPage } from "@/pages/legal";
import DashboardLayout from "@/components/layout/dashboard/DashboardLayout";
import { ContentErrorElement, ErrorBoundary, RouteErrorElement } from "@/components/error/ErrorBoundary";
import { useAuth } from "@/auth/AuthContext";
import { AccountSetsProvider, useAccountSets } from "@/accountSets/AccountSetsContext";

// 首屏关键路径保持静态引入：官网首页、登录页、账套外壳布局。
// 账套下的业务页面按功能域拆成动态 chunk（见 ./groups/*），同域页面落进同一个 chunk，
// 避免 70 多个路由各生成一个碎片文件。

/** 校验令牌期间的占位界面，避免闪烁跳转。 */
function AuthLoading() {
    return (
        <div className="flex min-h-svh items-center justify-center text-muted-foreground">
            正在加载…
        </div>
    );
}

/** 需要登录才能访问；未登录时跳转到登录页并记录来源。 */
function RequireAuth({ children }: { children: ReactNode }) {
    const { status } = useAuth();
    const location = useLocation();

    if (status === "loading") return <AuthLoading />;
    if (status !== "authenticated") {
        return <Navigate to="/login" replace state={{ from: location.pathname }} />;
    }
    return <>{children}</>;
}

/** 已登录用户访问登录页时直接回到首页。 */
function RedirectIfAuthed({ children }: { children: ReactNode }) {
    const { status } = useAuth();

    if (status === "loading") return <AuthLoading />;
    if (status === "authenticated") return <Navigate to="/app" replace />;
    return <>{children}</>;
}

/**
 * 根路径落地：解析默认账套后跳转到「/{accountSetId}」。
 * 无任何账套时提示先创建账套。
 */
function DefaultAccountSetRedirect() {
    const { loading, defaultId, error } = useAccountSets();

    if (loading) return <AuthLoading />;
    if (error) {
        return (
            <div className="flex min-h-svh items-center justify-center text-destructive">
                {error}
            </div>
        );
    }
    if (!defaultId) {
        return (
            <div className="flex min-h-svh flex-col items-center justify-center gap-2 text-muted-foreground">
                <span>尚未创建任何账套。</span>
                <span className="text-sm">请联系管理员在后台创建账套后再使用。</span>
            </div>
        );
    }
    return <Navigate to={`/${defaultId}`} replace />;
}

/**
 * 懒加载叶子路由：交给 react-router 的 route.lazy——导航会等模块加载完再提交，
 * 加载期间旧页面原样留在屏幕上，不会先闪一块「正在加载…」再出内容。
 * errorElement 兜住该页的渲染异常与 chunk 拉取失败，出错时只替换内容区、绝不白屏。
 */
function lazyRoute<M extends { [K in keyof M]: ComponentType }, K extends keyof M>(
    loader: () => Promise<M>,
    key: K,
): { lazy: () => Promise<{ Component: ComponentType }>; errorElement: ReactNode } {
    return {
        lazy: async () => ({ Component: (await loader())[key] }),
        errorElement: <ContentErrorElement />,
    };
}

const router = createBrowserRouter([
    // 公开官网首页，右上角提供登录入口，无需登录即可访问。
    {
        path: "/",
        element: <Landing />,
    },
    // 登录弹窗底部的协议链接指向这里，避免出现死链。
    {
        path: "/terms",
        element: <TermsPage />,
    },
    {
        path: "/privacy",
        element: <PrivacyPage />,
    },
    // 停车平台风格主题演示（云中停·智慧停车 1:1 复刻 layout），公开可访问。
    {
        path: "/parking-demo",
        lazy: async () => ({ Component: (await import("@/pages/parking-demo")).default }),
        errorElement: <RouteErrorElement />,
    },
    // 受保护的应用区：登录后可访问，统一挂载账套上下文。
    // 外层 ErrorBoundary 是这一块的最后一道防线（路由级兜底之上的渲染异常）。
    {
        element: (
            <ErrorBoundary>
                <RequireAuth>
                    <AccountSetsProvider>
                        <Outlet />
                    </AccountSetsProvider>
                </RequireAuth>
            </ErrorBoundary>
        ),
        errorElement: <RouteErrorElement />,
        children: [
            // 登录后的默认落地：解析默认账套并跳转到 /{accountSetId}。
            { path: "app", element: <DefaultAccountSetRedirect />, errorElement: <RouteErrorElement /> },
            {
                // 账套 id 作为路由第一段，其下所有页面均归属该账套。
                path: ":accountSetId",
                element: <DashboardLayout />,
                errorElement: <RouteErrorElement />,
                children: [
                    { index: true, ...lazyRoute(() => import("./groups/dashboard"), "DashboardHome") },
                    { path: "dev", ...lazyRoute(() => import("./groups/dashboard"), "ComingSoon") },
                    { path: "funds/cash-journal", ...lazyRoute(() => import("./groups/funds"), "CashJournal") },
                    { path: "funds/entry-categories", ...lazyRoute(() => import("./groups/funds"), "EntryCategories") },
                    { path: "funds/transfer", ...lazyRoute(() => import("./groups/funds"), "Transfer") },
                    { path: "funds/report", ...lazyRoute(() => import("./groups/funds"), "FundReport") },
                    { path: "funds/reconciliation", ...lazyRoute(() => import("./groups/funds"), "FundReconciliation") },
                    { path: "ledger/trial-balance", ...lazyRoute(() => import("./groups/ledger"), "TrialBalance") },
                    { path: "ledger/subsidiary", ...lazyRoute(() => import("./groups/ledger"), "SubsidiaryLedger") },
                    { path: "ledger/general", ...lazyRoute(() => import("./groups/ledger"), "GeneralLedger") },
                    { path: "ledger/journal", ...lazyRoute(() => import("./groups/ledger"), "VoucherJournal") },
                    { path: "ledger/voucher-summary", ...lazyRoute(() => import("./groups/ledger"), "VoucherSummary") },
                    { path: "ledger/multi-column", ...lazyRoute(() => import("./groups/ledger"), "MultiColumnLedger") },
                    { path: "ledger/assist-balance", ...lazyRoute(() => import("./groups/ledger"), "AssistBalance") },
                    { path: "ledger/assist-subsidiary", ...lazyRoute(() => import("./groups/ledger"), "AssistSubsidiary") },
                    { path: "ledger/assist-combine", ...lazyRoute(() => import("./groups/ledger"), "AssistCombine") },
                    { path: "ledger/ageing", ...lazyRoute(() => import("./groups/ledger"), "AgeingAnalysis") },
                    { path: "vouchers/manage", ...lazyRoute(() => import("./groups/vouchers"), "VoucherManage") },
                    { path: "reports/balance-sheet", ...lazyRoute(() => import("./groups/reports"), "BalanceSheet") },
                    { path: "reports/income-statement", ...lazyRoute(() => import("./groups/reports"), "IncomeStatement") },
                    { path: "settings/accounts", ...lazyRoute(() => import("./groups/settings"), "Accounts") },
                    { path: "settings/account-sets", ...lazyRoute(() => import("./groups/settings"), "AccountSets") },
                    { path: "settings/opening-balances", ...lazyRoute(() => import("./groups/settings"), "OpeningBalances") },
                    { path: "settings/assist-items", ...lazyRoute(() => import("./groups/settings"), "AssistItems") },
                    { path: "closing", ...lazyRoute(() => import("./groups/closing"), "Closing") },
                    // —— 按主流代账软件菜单层级补齐的页面（复刻实现，mock 数据） ——
                    { path: "vouchers/new", ...lazyRoute(() => import("./groups/vouchers"), "VoucherNew") },
                    { path: "vouchers/erecord", ...lazyRoute(() => import("./groups/archives"), "LegacySoftwareERecord") },
                    { path: "vouchers/spb", ...lazyRoute(() => import("./groups/invoice"), "LegacySoftwareSpb") },
                    { path: "funds/deposit-journal", ...lazyRoute(() => import("./groups/funds"), "LegacySoftwareDepositJournal") },
                    { path: "funds/draft", ...lazyRoute(() => import("./groups/funds"), "LegacySoftwareDraft") },
                    { path: "funds/bank-link", ...lazyRoute(() => import("./groups/invoice"), "LegacySoftwareBankLink") },
                    { path: "funds/account", ...lazyRoute(() => import("./groups/funds"), "LegacySoftwareAccountSettings") },
                    { path: "invoices/fetch", ...lazyRoute(() => import("./groups/invoice"), "LegacySoftwareInvoiceFetch") },
                    { path: "invoices/sales", ...lazyRoute(() => import("./groups/invoice"), "LegacySoftwareSalesInvoice") },
                    { path: "invoices/purchase", ...lazyRoute(() => import("./groups/invoice"), "LegacySoftwarePurchaseInvoice") },
                    { path: "invoices/expense", ...lazyRoute(() => import("./groups/invoice"), "LegacySoftwareExpenseBill") },
                    { path: "invoices/summary", ...lazyRoute(() => import("./groups/invoice"), "LegacySoftwareInvoiceSummary") },
                    { path: "invoices/vat-calc", ...lazyRoute(() => import("./groups/invoice"), "LegacySoftwareVatCalc") },
                    { path: "invoices/risk", ...lazyRoute(() => import("./groups/invoice"), "LegacySoftwareInvoiceRisk") },
                    { path: "salary/manage", ...lazyRoute(() => import("./groups/salary"), "LegacySoftwareSalaryManage") },
                    { path: "salary/employee", ...lazyRoute(() => import("./groups/salary"), "LegacySoftwareSalaryEmployee") },
                    { path: "salary/summary", ...lazyRoute(() => import("./groups/salary"), "LegacySoftwareSalarySummary") },
                    { path: "salary/insurance", ...lazyRoute(() => import("./groups/salary"), "LegacySoftwareSalaryInsurance") },
                    { path: "assets/manage", ...lazyRoute(() => import("./groups/assets"), "LegacySoftwareAssetManage") },
                    { path: "assets/depreciation", ...lazyRoute(() => import("./groups/assets"), "LegacySoftwareAssetDepreciation") },
                    { path: "assets/summary", ...lazyRoute(() => import("./groups/assets"), "LegacySoftwareAssetSummary") },
                    { path: "assets/category", ...lazyRoute(() => import("./groups/assets"), "LegacySoftwareAssetCategory") },
                    { path: "assets/check", ...lazyRoute(() => import("./groups/assets"), "LegacySoftwareAssetCheck") },
                    { path: "reports/income-quarter", ...lazyRoute(() => import("./groups/reports"), "LegacySoftwareIncomeQuarter") },
                    { path: "reports/cash-flow", ...lazyRoute(() => import("./groups/reports"), "LegacySoftwareCashFlow") },
                    { path: "reports/cash-flow-quarter", ...lazyRoute(() => import("./groups/reports"), "LegacySoftwareCashFlowQuarter") },
                    { path: "reports/standard-cash-flow", ...lazyRoute(() => import("./groups/reports"), "LegacySoftwareStandardCashFlow") },
                    { path: "reports/department-income", ...lazyRoute(() => import("./groups/reports"), "LegacySoftwareDepartmentIncome") },
                    { path: "reports/project-income", ...lazyRoute(() => import("./groups/reports"), "LegacySoftwareProjectIncome") },
                    { path: "reports/pivot", ...lazyRoute(() => import("./groups/reports"), "LegacySoftwarePivot") },
                    { path: "reports/expense", ...lazyRoute(() => import("./groups/reports"), "LegacySoftwareExpenseDetail") },
                    { path: "reports/equity-change", ...lazyRoute(() => import("./groups/reports"), "LegacySoftwareEquityChange") },
                    { path: "reports/tax", ...lazyRoute(() => import("./groups/reports"), "LegacySoftwareTaxReport") },
                    { path: "reports/financial-summary", ...lazyRoute(() => import("./groups/reports"), "LegacySoftwareFinancialSummary") },
                    // 报税分类：原智能报税工作台的各板块拆成独立页面，与记账页共用外壳。
                    { path: "tax/fetch", ...lazyRoute(() => import("./groups/tax"), "InvoiceFetchPage") },
                    { path: "tax/declare", ...lazyRoute(() => import("./groups/tax"), "TaxDeclarePage") },
                    { path: "tax/correction", ...lazyRoute(() => import("./groups/tax"), "TaxCorrectionPage") },
                    { path: "tax/pay", ...lazyRoute(() => import("./groups/tax"), "TaxPaymentPayPage") },
                    { path: "tax/payment-query", ...lazyRoute(() => import("./groups/tax"), "TaxPaymentPage") },
                    { path: "tax/certificate", ...lazyRoute(() => import("./groups/tax"), "TaxCertificatePage") },
                    { path: "tax/certificate-download", ...lazyRoute(() => import("./groups/tax"), "TaxCertificateDownloadPage") },
                    { path: "tax/reports", ...lazyRoute(() => import("./groups/tax"), "TaxReportQueryPage") },
                    { path: "tax/iit/people", ...lazyRoute(() => import("./groups/tax"), "TaxIitPage") },
                    { path: "tax/iit/report", ...lazyRoute(() => import("./groups/tax"), "TaxIitReportPage") },
                    { path: "tax/iit/pay", ...lazyRoute(() => import("./groups/tax"), "TaxIitDeclarePage") },
                    { path: "tax/iit/stats", ...lazyRoute(() => import("./groups/tax"), "TaxIitStatsPage") },
                    { path: "tax/kinds", ...lazyRoute(() => import("./groups/tax"), "TaxKindsPage") },
                    { path: "tax/settings", ...lazyRoute(() => import("./groups/tax"), "TaxSettingsPage") },
                    { path: "tax/tasks", ...lazyRoute(() => import("./groups/tax"), "TaxTaskCenterPage") },
                    { path: "tax/login", ...lazyRoute(() => import("./groups/invoice"), "LegacySoftwareTaxLogin") },
                    { path: "settings/currency", ...lazyRoute(() => import("./groups/settings"), "LegacySoftwareCurrency") },
                    { path: "settings/voucher-word", ...lazyRoute(() => import("./groups/settings"), "VoucherWord") },
                    { path: "settings/voucher-template", ...lazyRoute(() => import("./groups/settings"), "LegacySoftwareVoucherTemplate") },
                    { path: "settings/permission", ...lazyRoute(() => import("./groups/settings"), "LegacySoftwarePermission") },
                    { path: "settings/boss", ...lazyRoute(() => import("./groups/settings"), "LegacySoftwareBoss") },
                    { path: "settings/backup", ...lazyRoute(() => import("./groups/settings"), "LegacySoftwareBackup") },
                    { path: "settings/log", ...lazyRoute(() => import("./groups/settings"), "OperationLog") },
                    { path: "settings/eis-relation", ...lazyRoute(() => import("./groups/settings"), "LegacySoftwareEisRelation") },
                    { path: "settings/scm-relation", ...lazyRoute(() => import("./groups/settings"), "LegacySoftwareScmRelation") },
                    { path: "settings/import-old", ...lazyRoute(() => import("./groups/settings"), "LegacySoftwareImportOld") },
                    { path: "settings/reinit", ...lazyRoute(() => import("./groups/settings"), "LegacySoftwareReinit") },
                ],
            },
        ],
    },
    {
        // 登录不再是独立页面：/login 直接落在官网上并自动打开登录弹窗，
        // 保护区回跳时带上的 state.from 由弹窗在登录成功后消费。
        path: "/login",
        element: (
            <RedirectIfAuthed>
                <Landing autoOpenLogin />
            </RedirectIfAuthed>
        ),
    },
]);

export default router;
